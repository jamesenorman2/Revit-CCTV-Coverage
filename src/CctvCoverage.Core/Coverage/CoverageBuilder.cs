using CctvCoverage.Core.Geometry;
using CctvCoverage.Core.Optics;
using CctvCoverage.Core.Standards;
using CctvCoverage.Core.Visibility;

namespace CctvCoverage.Core.Coverage;

/// <summary>
/// Turns a camera + obstacles into DORI band polygons. This is the heart of the tool.
/// Read docs/PLAN.md §"Algorithm" before touching it.
/// </summary>
public sealed class CoverageBuilder
{
    private readonly CoverageSettings _settings;

    public CoverageBuilder(CoverageSettings settings) => _settings = settings;

    /// <summary>
    /// MILESTONE M2. Steps:
    ///
    /// 1. h = camera.MountHeight − settings.TargetHeight.
    ///    fp = VerticalFootprint.Compute(h, camera.TiltRadians, camera.VfovRadians).
    ///
    /// 2. Band radii (PLAN distances). Sort settings.LevelsToDraw most-demanding first.
    ///    For each level L: outer(L) = min( PixelDensity.PlanDistanceFromSlant(
    ///          PixelDensity.MaxSlantDistance(px, hfov, DoriLevels.RequiredPixelsPerMetre(L)), h),
    ///        fp.Far, settings.MaxRange ).
    ///    inner(first level) = fp.Near; inner(next level) = outer(previous level).
    ///    Clamp: inner = max(inner, fp.Near). If outer &lt;= inner the band is empty (no polygons, still return it).
    ///
    /// 3. Azimuth samples: n = max(2, ceil(hfov / settings.RayStepRadians)) + 1 samples evenly from
    ///    pan − hfov/2 to pan + hfov/2 INCLUSIVE.
    ///    For each sample i: dir_i = Vec2.FromAngle(θ_i);
    ///    vis_i = rayCaster.Cast(camera.Position, dir_i, maxOuter) ?? maxOuter
    ///    where maxOuter = largest outer radius over all bands. Cast ONCE per azimuth, reuse for every band.
    ///
    /// 4. For each band, per sample: o_i = min(outer, vis_i), n_i = inner.
    ///    Sample i is "lit" if o_i &gt; n_i + 1e-6.
    ///    Each maximal run of consecutive lit samples [s..e] (needs e − s &gt;= 1) becomes one polygon:
    ///      vertices = [P(θ_s, o_s) .. P(θ_e, o_e)]  then  [P(θ_e, n_e) .. P(θ_s, n_s)]  (reverse)
    ///    where P(θ, r) = camera.Position + r·Vec2.FromAngle(θ).
    ///    If inner == 0 the inner arc collapses to the camera point: emit camera.Position once instead.
    ///    Run each polygon through Polygon2.Simplify(); drop nulls.
    ///
    /// 5. Return new CoverageResult(camera, bands) with bands in most-demanding-first order.
    ///
    /// Note: an obstacle closer than `inner` blocks the whole band along that azimuth (o_i &lt;= n_i) — correct.
    /// </summary>
    public CoverageResult Build(CameraSpec camera, IRayCaster rayCaster)
    {
        // 1. Vertical geometry.
        var h = camera.MountHeight - _settings.TargetHeight;
        var fp = VerticalFootprint.Compute(h, camera.TiltRadians, camera.VfovRadians);

        // 2. Band radii, most demanding first.
        var levels = _settings.LevelsToDraw.Distinct().OrderByDescending(l => l).ToList();
        var radii = new List<(DoriLevel Level, double Inner, double Outer)>(levels.Count);
        double? previousOuter = null;
        foreach (var level in levels)
        {
            var slant = PixelDensity.MaxSlantDistanceAnyLens(
                camera.HorizontalPixels, camera.HfovRadians, DoriLevels.RequiredPixelsPerMetre(level));
            var outer = Math.Min(Math.Min(PixelDensity.PlanDistanceFromSlant(slant, h), fp.Far), _settings.MaxRange);
            var inner = Math.Max(previousOuter ?? fp.Near, fp.Near);
            radii.Add((level, inner, outer));
            previousOuter = outer;
        }

        var maxOuter = radii.Where(r => r.Outer > r.Inner).Select(r => r.Outer).DefaultIfEmpty(0).Max();
        if (maxOuter <= 0 || double.IsInfinity(maxOuter))
            return new CoverageResult(camera, radii.Select(r => Empty(r)).ToList());

        // 3. One ray per azimuth, shared by every band.
        var n = Math.Max(2, (int)Math.Ceiling(camera.HfovRadians / _settings.RayStepRadians)) + 1;
        var start = camera.PanRadians - camera.HfovRadians / 2.0;
        var step = camera.HfovRadians / (n - 1);
        var theta = new double[n];
        var vis = new double[n];
        for (int i = 0; i < n; i++)
        {
            theta[i] = start + i * step;
            vis[i] = rayCaster.Cast(camera.Position, Vec2.FromAngle(theta[i]), maxOuter) ?? maxOuter;
        }

        // 4. Polygons per band.
        var bands = new List<CoverageBand>(radii.Count);
        foreach (var r in radii)
        {
            if (r.Outer <= r.Inner)
            {
                bands.Add(Empty(r));
                continue;
            }

            var polygons = new List<Polygon2>();
            int runStart = -1;
            for (int i = 0; i <= n; i++)
            {
                var lit = i < n && Math.Min(r.Outer, vis[i]) > r.Inner + 1e-6;
                if (lit && runStart < 0) runStart = i;
                if (!lit && runStart >= 0)
                {
                    var runEnd = i - 1;
                    if (runEnd - runStart >= 1)
                    {
                        // Split runs wider than 180° (360° cameras) into chunks that share their boundary
                        // sample, so every polygon stays simple (no self-touching ring or slit).
                        var maxSamples = Math.Max(1, (int)Math.Floor(Math.PI / step));
                        for (int s = runStart; s < runEnd; s += maxSamples)
                        {
                            var e = Math.Min(runEnd, s + maxSamples);
                            var poly = BuildRun(camera.Position, theta, vis, r.Inner, r.Outer, s, e).Simplify();
                            if (poly is not null) polygons.Add(poly);
                        }
                    }
                    runStart = -1;
                }
            }
            bands.Add(new CoverageBand(r.Level, r.Inner, r.Outer, polygons));
        }

        // 5. Already most demanding first.
        return new CoverageResult(camera, bands);
    }

    private static CoverageBand Empty((DoriLevel Level, double Inner, double Outer) r) =>
        new(r.Level, r.Inner, r.Outer, Array.Empty<Polygon2>());

    private static Polygon2 BuildRun(Vec2 origin, double[] theta, double[] vis, double inner, double outer, int s, int e)
    {
        var pts = new List<Vec2>((e - s + 1) * 2);
        for (int i = s; i <= e; i++)
            pts.Add(origin + Math.Min(outer, vis[i]) * Vec2.FromAngle(theta[i]));

        if (inner < 1e-9)
        {
            pts.Add(origin); // inner arc collapses to the camera point
        }
        else
        {
            for (int i = e; i >= s; i--)
                pts.Add(origin + inner * Vec2.FromAngle(theta[i]));
        }
        return new Polygon2(pts);
    }
}
