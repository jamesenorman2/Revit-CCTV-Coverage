using System.Windows.Forms;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using CctvCoverage.Revit.Settings;
using TaskDialog = Autodesk.Revit.UI.TaskDialog;

namespace CctvCoverage.Revit.Commands;

/// <summary>Edits the per-model coverage settings.</summary>
[Transaction(TransactionMode.Manual)]
public sealed class SettingsCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        var doc = commandData.Application.ActiveUIDocument?.Document;
        if (doc == null || doc.IsFamilyDocument)
        {
            TaskDialog.Show("CCTV Coverage", "Open a project first.");
            return Result.Cancelled;
        }

        using var form = new SettingsForm(SettingsStore.Load(doc));
        if (form.ShowDialog() != DialogResult.OK) return Result.Cancelled;

        using var t = new Transaction(doc, "CCTV: save settings");
        t.Start();
        SettingsStore.Save(doc, form.Result);
        t.Commit();
        return Result.Succeeded;
    }
}
