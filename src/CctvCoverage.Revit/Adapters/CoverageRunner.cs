using Autodesk.Revit.DB;
using CctvCoverage.Core.Coverage;

namespace CctvCoverage.Revit.Adapters;

/// <summary>Computes coverage for all cameras on one level. Pure read: no transaction needed.</summary>
public static class CoverageRunner
{
    public static List<CoverageResult> Run(
        Document doc, Level level, View3D raycastView, CoverageSettings settings,
        out IReadOnlyList<CameraSpec> cameras, List<string> warnings)
    {
        cameras = CameraReader.ReadCamerasOnLevel(doc, level, out var readWarnings);
        warnings.AddRange(readWarnings);

        var planeFt = level.ProjectElevation + Units.MetresToFeet(settings.TargetHeight);
        var caster = new RevitRayCaster(raycastView, planeFt, settings);

        var results = new List<CoverageResult>(cameras.Count);
        foreach (var camera in cameras)
        {
            try
            {
                results.Add(new CoverageBuilder(settings.ForCamera(camera)).Build(camera, caster));
            }
            catch (Exception ex)
            {
                warnings.Add($"{camera.Mark}: coverage failed ({ex.Message}).");
            }
        }
        return results;
    }
}
