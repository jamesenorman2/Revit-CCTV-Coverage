using Autodesk.Revit.DB;
using CctvCoverage.Core.Coverage;
using CctvCoverage.Core.Geometry;
using CctvCoverage.Core.Standards;

namespace CctvCoverage.Revit.Adapters;

/// <summary>
/// Draws coverage as FilledRegions (view-specific 2D detail elements) in a plan view.
/// Must be called inside an open Transaction.
/// </summary>
public static class FilledRegionWriter
{
    /// <summary>Marker written into each region's Comments so we can find and replace our own output.</summary>
    public const string CommentPrefix = "CCTV-COVERAGE";

    /// <summary>Surface transparency (0–100) requested for each region. See PLAN Findings.</summary>
    private const int Transparency = 50;

    /// <summary>Band colours (R, G, B), matching common DORI drawings.</summary>
    public static (byte R, byte G, byte B) ColourFor(DoriLevel level) => level switch
    {
        DoriLevel.Inspect => (128, 0, 128),
        DoriLevel.Identify => (230, 60, 60),
        DoriLevel.Recognise => (40, 190, 60),
        DoriLevel.Observe => (240, 200, 0),
        DoriLevel.Detect => (0, 200, 220),
        DoriLevel.Monitor => (0, 110, 255),
        _ => (128, 128, 128),
    };

    public static string TypeName(DoriLevel level) => $"CCTV - {level}";

    /// <summary>Delete every FilledRegion in <paramref name="view"/> previously created by this tool.</summary>
    public static int DeleteExisting(Document doc, View view)
    {
        var ids = new FilteredElementCollector(doc, view.Id)
            .OfClass(typeof(FilledRegion))
            .Where(e => (e.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.AsString() ?? "")
                .StartsWith(CommentPrefix, StringComparison.Ordinal))
            .Select(e => e.Id)
            .ToList();
        if (ids.Count > 0) doc.Delete(ids);
        return ids.Count;
    }

    /// <summary>
    /// Creates the regions. Least demanding levels are drawn first so Identify ends up on top.
    /// Returns the number of regions created. Failures are recorded in <paramref name="warnings"/>.
    /// </summary>
    public static int Write(Document doc, ViewPlan view, IReadOnlyList<CoverageResult> results, List<string> warnings)
    {
        var typeIds = new Dictionary<DoriLevel, ElementId>();
        var levelZ = view.GenLevel?.ProjectElevation ?? 0;
        var created = 0;

        foreach (var level in Enum.GetValues<DoriLevel>().OrderBy(l => l))
        {
            foreach (var result in results)
            {
                foreach (var band in result.Bands.Where(b => b.Level == level))
                {
                    foreach (var polygon in band.Polygons)
                    {
                        try
                        {
                            if (!typeIds.TryGetValue(level, out var typeId))
                                typeIds[level] = typeId = GetOrCreateRegionType(doc, level);

                            var region = CreateRegion(doc, view, typeId, polygon, levelZ);
                            region.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)
                                ?.Set($"{CommentPrefix}|{result.Camera.Id}|{band.Level}");
                            TrySetTransparency(view, region.Id);
                            created++;
                        }
                        catch (Exception ex)
                        {
                            warnings.Add($"{result.Camera.Mark}: could not draw a {band.Level} region ({ex.Message}).");
                        }
                    }
                }
            }
        }
        return created;
    }

    private static FilledRegion CreateRegion(Document doc, View view, ElementId typeId, Polygon2 polygon, double z)
    {
        try
        {
            return FilledRegion.Create(doc, typeId, view.Id, new List<CurveLoop> { ToLoop(polygon, z) });
        }
        catch (Autodesk.Revit.Exceptions.ArgumentException)
        {
            // Some views want the sketch at z = 0 rather than the level elevation. See PLAN Findings.
            return FilledRegion.Create(doc, typeId, view.Id, new List<CurveLoop> { ToLoop(polygon, 0) });
        }
    }

    private static CurveLoop ToLoop(Polygon2 polygon, double zFeet)
    {
        var loop = new CurveLoop();
        var v = polygon.Vertices;
        for (int i = 0; i < v.Count; i++)
            loop.Append(Line.CreateBound(Units.ToXyz(v[i], zFeet), Units.ToXyz(v[(i + 1) % v.Count], zFeet)));
        return loop;
    }

    private static void TrySetTransparency(View view, ElementId id)
    {
        try
        {
            var ogs = new OverrideGraphicSettings();
            ogs.SetSurfaceTransparency(Transparency);
            view.SetElementOverrides(id, ogs);
        }
        catch (Exception)
        {
            // Not supported for this element/view — the colours are still readable. See PLAN Findings.
        }
    }

    /// <summary>
    /// Finds FilledRegionType "CCTV - {level}", or creates it: solid background in the band colour with a
    /// diagonal hatch on top (like typical planned-views drawings). Non-masking so walls show through edges.
    /// </summary>
    public static ElementId GetOrCreateRegionType(Document doc, DoriLevel level)
    {
        var name = TypeName(level);
        var types = new FilteredElementCollector(doc).OfClass(typeof(FilledRegionType)).Cast<FilledRegionType>().ToList();
        var existing = types.FirstOrDefault(t => t.Name == name);
        if (existing != null) return existing.Id;

        var template = types.FirstOrDefault()
            ?? throw new InvalidOperationException("The project has no Filled Region types to copy.");
        var type = (FilledRegionType)template.Duplicate(name);

        var patterns = new FilteredElementCollector(doc).OfClass(typeof(FillPatternElement)).Cast<FillPatternElement>().ToList();
        var solid = patterns.First(p => p.GetFillPattern().IsSolidFill);
        var hatch = patterns.FirstOrDefault(p =>
            p.GetFillPattern().Target == FillPatternTarget.Drafting &&
            p.Name.Contains("Diagonal", StringComparison.OrdinalIgnoreCase) &&
            !p.Name.Contains("cross", StringComparison.OrdinalIgnoreCase));

        var (r, g, b) = ColourFor(level);
        var colour = new Color(r, g, b);
        var dark = new Color((byte)(r * 0.6), (byte)(g * 0.6), (byte)(b * 0.6));

        type.BackgroundPatternId = solid.Id;
        type.BackgroundPatternColor = colour;
        if (hatch != null)
        {
            type.ForegroundPatternId = hatch.Id;
            type.ForegroundPatternColor = dark;
        }
        else
        {
            type.ForegroundPatternId = solid.Id;
            type.ForegroundPatternColor = colour;
        }
        type.IsMasking = false;
        return type.Id;
    }
}
