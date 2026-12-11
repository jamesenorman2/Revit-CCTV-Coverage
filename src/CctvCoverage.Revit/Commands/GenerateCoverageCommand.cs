using System.Text;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using CctvCoverage.Core.Coverage;
using CctvCoverage.Revit.Adapters;
using CctvCoverage.Revit.Settings;

namespace CctvCoverage.Revit.Commands;

/// <summary>
/// Main command. In the ACTIVE FLOOR PLAN, draws wall-clipped DORI coverage for every camera on the
/// view's level, replacing any coverage this tool drew there before.
/// </summary>
[Transaction(TransactionMode.Manual)]
public sealed class GenerateCoverageCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        var doc = commandData.Application.ActiveUIDocument?.Document;
        if (doc?.ActiveView is not ViewPlan view || view.ViewType != ViewType.FloorPlan || view.GenLevel == null)
        {
            TaskDialog.Show("CCTV Coverage", "Open a floor plan view first. Coverage is drawn in the active floor plan.");
            return Result.Cancelled;
        }

        var level = view.GenLevel;
        var warnings = new List<string>();
        try
        {
            var settings = SettingsStore.Load(doc);
            var raycastView = RaycastViewProvider.GetOrCreate(doc); // own transaction — before anything else
            var results = CoverageRunner.Run(doc, level, raycastView, settings, out var cameras, warnings);

            if (cameras.Count == 0)
            {
                TaskDialog.Show("CCTV Coverage",
                    $"No cameras found on level '{level.Name}'.\n\n" +
                    "A camera is any Security / Data / Communication Device family instance with " +
                    "CCTV_HorizontalResolution > 0. Run 'Setup Parameters' and fill in the CCTV_* values." +
                    (warnings.Count > 0 ? "\n\n" + string.Join("\n", warnings) : ""));
                return Result.Cancelled;
            }

            int created;
            using (var t = new Transaction(doc, "CCTV: generate coverage"))
            {
                t.Start();
                FilledRegionWriter.DeleteExisting(doc, view);
                created = FilledRegionWriter.Write(doc, view, results, warnings);
                t.Commit();
            }

            ShowSummary(level, settings, cameras.Count, created, results, warnings);
            return Result.Succeeded;
        }
        catch (Exception ex)
        {
            message = ex.Message;
            return Result.Failed;
        }
    }

    private static void ShowSummary(Level level, CoverageSettings settings, int cameraCount, int created,
        IReadOnlyList<CoverageResult> results, List<string> warnings)
    {
        var details = new StringBuilder();
        foreach (var r in results.OrderBy(r => r.Camera.Mark, StringComparer.OrdinalIgnoreCase))
        {
            var bands = string.Join(", ", r.Bands.Select(b => $"{b.Level} {b.Area:0.0} m²"));
            details.Append(r.Camera.Mark).Append(": ").Append(bands);
            if (r.Camera.RequiredLevel is { } req && r.AreaAtLeast(req) <= 0)
                details.Append($"  ⚠ does not achieve required {req}");
            details.AppendLine();
        }
        if (warnings.Count > 0)
        {
            details.AppendLine().AppendLine("Warnings:");
            foreach (var w in warnings) details.AppendLine(" • " + w);
        }

        var dialog = new TaskDialog("CCTV Coverage")
        {
            MainInstruction = $"Coverage drawn for {cameraCount} camera(s) on {level.Name}",
            MainContent = $"{created} region(s) created. Mode: {settings.DrawMode}. Target height {settings.TargetHeight:0.0} m." +
                          (warnings.Count > 0 ? $"\n{warnings.Count} warning(s) — expand for details." : ""),
            ExpandedContent = details.ToString(),
        };
        dialog.Show();
    }
}
