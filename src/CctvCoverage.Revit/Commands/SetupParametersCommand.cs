using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using CctvCoverage.Revit.Adapters;

namespace CctvCoverage.Revit.Commands;

/// <summary>
/// Binds every parameter in CctvSharedParameters.txt (group "CCTV") as an INSTANCE parameter
/// to the camera categories. Safe to run repeatedly. Restores the user's shared parameter file setting.
/// </summary>
[Transaction(TransactionMode.Manual)]
public sealed class SetupParametersCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        var app = commandData.Application.Application;
        var doc = commandData.Application.ActiveUIDocument?.Document;
        if (doc == null || doc.IsFamilyDocument)
        {
            TaskDialog.Show("CCTV Coverage", "Open a project (not a family) first.");
            return Result.Cancelled;
        }

        var path = Path.Combine(Path.GetDirectoryName(typeof(SetupParametersCommand).Assembly.Location)!, "CctvSharedParameters.txt");
        if (!File.Exists(path))
        {
            TaskDialog.Show("CCTV Coverage", $"Shared parameter file not found:\n{path}\n\nReinstall the add-in.");
            return Result.Failed;
        }

        var original = app.SharedParametersFilename;
        var bound = new List<string>();
        try
        {
            app.SharedParametersFilename = path;
            var group = app.OpenSharedParameterFile()?.Groups.get_Item("CCTV");
            if (group == null)
            {
                TaskDialog.Show("CCTV Coverage", "The shared parameter file has no 'CCTV' group.");
                return Result.Failed;
            }

            var categories = app.Create.NewCategorySet();
            foreach (var bic in CameraReader.CameraCategories)
            {
                var category = Category.GetCategory(doc, bic);
                if (category is { AllowsBoundParameters: true }) categories.Insert(category);
            }

            using var t = new Transaction(doc, "CCTV: setup parameters");
            t.Start();
            foreach (Definition definition in group.Definitions)
            {
                var binding = app.Create.NewInstanceBinding(categories);
                if (!doc.ParameterBindings.Insert(definition, binding, GroupTypeId.Data))
                    doc.ParameterBindings.ReInsert(definition, binding, GroupTypeId.Data);
                bound.Add(definition.Name);
            }
            t.Commit();
        }
        catch (Exception ex)
        {
            message = ex.Message;
            return Result.Failed;
        }
        finally
        {
            try { app.SharedParametersFilename = original; } catch { /* leave as is if Revit refuses */ }
        }

        TaskDialog.Show("CCTV Coverage",
            $"Bound {bound.Count} parameters to Security, Data and Communication Devices:\n\n{string.Join("\n", bound)}");
        return Result.Succeeded;
    }
}
