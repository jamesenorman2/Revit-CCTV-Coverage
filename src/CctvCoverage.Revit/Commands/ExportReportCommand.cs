using System.Globalization;
using System.Text;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using CctvCoverage.Core.Standards;
using CctvCoverage.Revit.Adapters;
using CctvCoverage.Revit.Settings;

namespace CctvCoverage.Revit.Commands;

/// <summary>
/// Recomputes coverage for ALL cameras on ALL levels (nothing is drawn) and writes
/// "{ProjectName}_CCTV_Coverage.csv" next to the model (or in Documents if the model is unsaved).
/// Areas are the wall-clipped area achieving AT LEAST each level, using all DORI bands.
/// </summary>
[Transaction(TransactionMode.Manual)] // Manual: may need to create the raycast view
public sealed class ExportReportCommand : IExternalCommand
{
    private static readonly DoriLevel[] Columns = { DoriLevel.Identify, DoriLevel.Recognise, DoriLevel.Observe, DoriLevel.Detect };

    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        var doc = commandData.Application.ActiveUIDocument?.Document;
        if (doc == null || doc.IsFamilyDocument)
        {
            TaskDialog.Show("CCTV Coverage", "Open a project first.");
            return Result.Cancelled;
        }

        try
        {
            // The report always measures every band, whatever the drawing mode.
            var settings = SettingsStore.Load(doc) with
            {
                DrawMode = Core.Coverage.CoverageDrawMode.AllBands,
                LevelsToDraw = Columns,
            };
            var raycastView = RaycastViewProvider.GetOrCreate(doc);
            var warnings = new List<string>();
            var inv = CultureInfo.InvariantCulture;

            var csv = new StringBuilder();
            csv.Append("Level,Mark,Required,")
               .Append(string.Join(",", Columns.Select(c => $"{c} m²")))
               .Append(",MeetsRequirement\r\n");

            var levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => l.ProjectElevation);
            var rows = 0;
            foreach (var level in levels)
            {
                var results = CoverageRunner.Run(doc, level, raycastView, settings, out _, warnings);
                foreach (var r in results.OrderBy(r => r.Camera.Mark, StringComparer.OrdinalIgnoreCase))
                {
                    var req = r.Camera.RequiredLevel;
                    var meets = req is null ? "-" : r.AreaAtLeast(req.Value) > 0 ? "Y" : "N";
                    csv.Append(Csv(level.Name)).Append(',')
                       .Append(Csv(r.Camera.Mark)).Append(',')
                       .Append(req?.ToString() ?? "").Append(',')
                       .Append(string.Join(",", Columns.Select(c => r.AreaAtLeast(c).ToString("0.00", inv))))
                       .Append(',').Append(meets).Append("\r\n");
                    rows++;
                }
            }

            var folder = string.IsNullOrEmpty(doc.PathName)
                ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
                : Path.GetDirectoryName(doc.PathName)!;
            var file = Path.Combine(folder, $"{Sanitise(doc.Title)}_CCTV_Coverage.csv");
            File.WriteAllText(file, csv.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            TaskDialog.Show("CCTV Coverage",
                $"Wrote {rows} camera row(s) to:\n{file}" +
                (warnings.Count > 0 ? $"\n\nWarnings:\n{string.Join("\n", warnings.Take(30))}" : ""));
            return Result.Succeeded;
        }
        catch (Exception ex)
        {
            message = ex.Message;
            return Result.Failed;
        }
    }

    private static string Csv(string value) =>
        value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;

    private static string Sanitise(string name) =>
        string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
}
