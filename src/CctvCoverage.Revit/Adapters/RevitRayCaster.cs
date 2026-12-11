using Autodesk.Revit.DB;
using CctvCoverage.Core.Coverage;
using CctvCoverage.Core.Geometry;
using CctvCoverage.Core.Visibility;

namespace CctvCoverage.Revit.Adapters;

/// <summary>
/// Implements Core's IRayCaster with Revit's ReferenceIntersector.
/// Rays are HORIZONTAL at the target plane (level elevation + target height), so anything
/// that crosses that height (walls, columns, closed doors, glazing, stairs) blocks the view.
/// Linked models are included.
/// </summary>
public sealed class RevitRayCaster : IRayCaster
{
    /// <summary>Always-blocking categories. Doors and glazing are added according to settings.</summary>
    public static readonly BuiltInCategory[] ObstacleCategories =
    {
        BuiltInCategory.OST_Walls,
        BuiltInCategory.OST_StructuralColumns,
        BuiltInCategory.OST_Columns,
        BuiltInCategory.OST_Stairs,
    };

    /// <summary>Hits closer than this are the wall/ceiling the camera is mounted on — ignored.</summary>
    private const double MinHitDistanceMetres = 0.05;

    private readonly double _zFeet;
    private readonly ReferenceIntersector _intersector;

    /// <param name="view3d">From RaycastViewProvider.GetOrCreate.</param>
    /// <param name="targetPlaneElevationFeet">level.ProjectElevation + Units.MetresToFeet(settings.TargetHeight).</param>
    public RevitRayCaster(View3D view3d, double targetPlaneElevationFeet, CoverageSettings settings)
    {
        _zFeet = targetPlaneElevationFeet;

        var categories = new List<BuiltInCategory>(ObstacleCategories);
        if (settings.DoorsBlockView) categories.Add(BuiltInCategory.OST_Doors);
        if (settings.GlazingBlocksView)
        {
            categories.Add(BuiltInCategory.OST_CurtainWallPanels);
            categories.Add(BuiltInCategory.OST_CurtainWallMullions);
            categories.Add(BuiltInCategory.OST_Windows);
        }

        _intersector = new ReferenceIntersector(new ElementMulticategoryFilter(categories), FindReferenceTarget.Face, view3d)
        {
            FindReferencesInRevitLinks = true,
        };
    }

    public double? Cast(Vec2 origin, Vec2 direction, double maxDistance)
    {
        var originFt = Units.ToXyz(origin, _zFeet);
        var dir = new XYZ(direction.X, direction.Y, 0); // unit vector: no unit conversion for directions

        double? best = null;
        foreach (var hit in _intersector.Find(originFt, dir))
        {
            var d = Units.FeetToMetres(hit.Proximity);
            if (d >= MinHitDistanceMetres && (best is null || d < best)) best = d;
        }
        return best is { } b && b <= maxDistance ? b : null;
    }
}
