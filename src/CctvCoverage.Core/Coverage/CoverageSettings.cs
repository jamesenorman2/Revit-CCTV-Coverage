using CctvCoverage.Core.Standards;

namespace CctvCoverage.Core.Coverage;

/// <summary>Project-wide calculation settings. Defaults are sensible; expose in UI in M6.</summary>
public sealed record CoverageSettings
{
    /// <summary>Height above floor at which pixel density and occlusion are evaluated (face height ≈ 1.6 m).</summary>
    public double TargetHeight { get; init; } = 1.6;

    /// <summary>Angular step between rays. 0.5° gives smooth output; smaller = slower.</summary>
    public double RayStepRadians { get; init; } = 0.5 * Math.PI / 180.0;

    /// <summary>Hard cap on drawn range, metres (stops Monitor bands from running 100 m+ down corridors).</summary>
    public double MaxRange { get; init; } = 80.0;

    /// <summary>
    /// RequiredLevelOnly (default, matches typical "planned views" drawings): one wedge per camera, coloured by
    /// its CCTV_RequiredDORI, from the blind zone out to where that level stops being achieved.
    /// Cameras with no required level fall back to AllBands. AllBands: nested bands for every level in LevelsToDraw.
    /// </summary>
    public CoverageDrawMode DrawMode { get; init; } = CoverageDrawMode.RequiredLevelOnly;

    /// <summary>Whether closed doors block view (doors are usually modelled closed).</summary>
    public bool DoorsBlockView { get; init; } = true;

    /// <summary>Whether curtain wall panels / glazing block view. Turn off to see through glass.</summary>
    public bool GlazingBlocksView { get; init; } = true;

    /// <summary>
    /// Settings actually used for one camera: in RequiredLevelOnly mode a camera with a required level
    /// gets a single band for that level (inner = blind zone, outer = that level's range).
    /// </summary>
    public CoverageSettings ForCamera(CameraSpec camera) =>
        DrawMode == CoverageDrawMode.RequiredLevelOnly && camera.RequiredLevel is { } required
            ? this with { LevelsToDraw = new[] { required } }
            : this;

    /// <summary>Levels to draw as bands. Default = the four DORI levels.</summary>
    public IReadOnlyList<DoriLevel> LevelsToDraw { get; init; } = new[]
    {
        DoriLevel.Identify, DoriLevel.Recognise, DoriLevel.Observe, DoriLevel.Detect,
    };
}
