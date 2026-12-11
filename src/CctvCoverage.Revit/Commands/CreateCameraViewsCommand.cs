using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using CctvCoverage.Core.Coverage;
using CctvCoverage.Revit.Adapters;
using Units = CctvCoverage.Revit.Adapters.Units;

namespace CctvCoverage.Revit.Commands;

/// <summary>
/// Creates (or updates) a perspective 3D view "CCTV - {Mark}" from each selected camera, or every camera
/// if nothing is selected, looking along the camera's pan and tilt. Walls hide what the camera can't see.
/// The crop region is set to the sensor aspect ratio; the exact field of view still needs the calibration
/// described in docs/PLAN.md M5.
/// </summary>
[Transaction(TransactionMode.Manual)]
public sealed class CreateCameraViewsCommand : IExternalCommand
{
    public const string ViewPrefix = "CCTV - ";

    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        var uidoc = commandData.Application.ActiveUIDocument;
        var doc = uidoc?.Document;
        if (doc == null || doc.IsFamilyDocument)
        {
            TaskDialog.Show("CCTV Coverage", "Open a project first.");
            return Result.Cancelled;
        }

        var selected = uidoc!.Selection.GetElementIds()
            .Select(id => doc.GetElement(id))
            .OfType<FamilyInstance>()
            .Where(CameraReader.IsCamera)
            .ToList();
        var instances = selected.Count > 0 ? selected : CameraReader.AllCameraInstances(doc).ToList();
        if (instances.Count == 0)
        {
            TaskDialog.Show("CCTV Coverage", "No cameras found. Run Setup Parameters and fill in the CCTV_* values.");
            return Result.Cancelled;
        }

        var vft = new FilteredElementCollector(doc)
            .OfClass(typeof(ViewFamilyType))
            .Cast<ViewFamilyType>()
            .First(t => t.ViewFamily == ViewFamily.ThreeDimensional);
        var existingViews = new FilteredElementCollector(doc)
            .OfClass(typeof(View3D))
            .Cast<View3D>()
            .Where(v => v.IsPerspective && !v.IsTemplate)
            .ToDictionary(v => v.Name, v => v, StringComparer.Ordinal);

        var warnings = new List<string>();
        int created = 0, updated = 0;
        using (var t = new Transaction(doc, "CCTV: camera views"))
        {
            t.Start();
            foreach (var fi in instances)
            {
                try
                {
                    var level = doc.GetElement(CameraReader.ResolveLevelId(fi)) as Level;
                    if (level == null)
                    {
                        warnings.Add($"{RevitParams.Label(fi)}: level could not be determined — skipped.");
                        continue;
                    }
                    var camera = CameraReader.TryRead(fi, level, warnings);
                    if (camera == null) continue;

                    var name = ViewPrefix + camera.Mark;
                    var isNew = !existingViews.TryGetValue(name, out var view);
                    if (isNew)
                    {
                        view = View3D.CreatePerspective(doc, vft.Id);
                        view.Name = UniqueName(name, existingViews, fi.Id);
                        existingViews[view.Name] = view;
                    }

                    view!.SetOrientation(Orientation(camera, level));
                    TrySetAspect(view, camera, fi, warnings);
                    if (isNew) created++; else updated++;
                }
                catch (Exception ex)
                {
                    warnings.Add($"{RevitParams.Label(fi)}: {ex.Message}");
                }
            }
            t.Commit();
        }

        TaskDialog.Show("CCTV Coverage",
            $"Camera views: {created} created, {updated} updated (Project Browser → 3D Views → '{ViewPrefix}…')." +
            (warnings.Count > 0 ? "\n\nWarnings:\n" + string.Join("\n", warnings.Take(30)) : ""));
        return Result.Succeeded;
    }

    /// <summary>Eye at the lens; forward/up from pan (anticlockwise from +X) and tilt (down from horizontal).</summary>
    private static ViewOrientation3D Orientation(CameraSpec c, Level level)
    {
        var eye = Units.ToXyz(c.Position, level.ProjectElevation + Units.MetresToFeet(c.MountHeight));
        double cp = Math.Cos(c.PanRadians), sp = Math.Sin(c.PanRadians);
        double ct = Math.Cos(c.TiltRadians), st = Math.Sin(c.TiltRadians);
        var forward = new XYZ(cp * ct, sp * ct, -st);
        var up = new XYZ(cp * st, sp * st, ct);
        return new ViewOrientation3D(eye, up, forward);
    }

    /// <summary>
    /// Sets the crop region to the sensor aspect ratio around its current centre. The width that gives the
    /// exact HFOV is not yet calibrated (PLAN M5) — record the formula in Findings once measured.
    /// </summary>
    private static void TrySetAspect(View3D view, CameraSpec camera, FamilyInstance fi, List<string> warnings)
    {
        try
        {
            view.CropBoxActive = true;
            view.CropBoxVisible = true;
            if (camera.HfovRadians >= Math.PI) return; // panoramic: Revit can't show >180°; leave default crop

            var vPx = RevitParams.GetInt(fi, "CCTV_VerticalResolution") ?? 0;
            var aspect = vPx > 0 ? (double)vPx / camera.HorizontalPixels : Math.Tan(camera.VfovRadians / 2) / Math.Tan(camera.HfovRadians / 2);

            var box = view.CropBox;
            var width = box.Max.X - box.Min.X;
            var cy = (box.Max.Y + box.Min.Y) / 2;
            var half = width * aspect / 2;
            box.Min = new XYZ(box.Min.X, cy - half, box.Min.Z);
            box.Max = new XYZ(box.Max.X, cy + half, box.Max.Z);
            view.CropBox = box;
        }
        catch (Exception ex)
        {
            warnings.Add($"{camera.Mark}: view created but crop region not set ({ex.Message}).");
        }
    }

    private static string UniqueName(string name, IReadOnlyDictionary<string, View3D> existing, ElementId id) =>
        existing.ContainsKey(name) ? $"{name} ({id})" : name;
}
