using System.Reflection;
using Autodesk.Revit.UI;

namespace CctvCoverage.Revit;

/// <summary>Creates the "CCTV" ribbon tab. Each button maps to one command class.</summary>
public sealed class App : IExternalApplication
{
    private const string TabName = "CCTV";

    public Result OnStartup(UIControlledApplication application)
    {
        application.CreateRibbonTab(TabName);
        var dll = Assembly.GetExecutingAssembly().Location;

        var coverage = application.CreateRibbonPanel(TabName, "Coverage");
        AddButton(coverage, dll, "GenerateCoverage", "Generate\nCoverage", typeof(Commands.GenerateCoverageCommand),
            "Draw EN 62676-4 coverage (Identify / Recognise / Observe / Detect), clipped by walls, for every camera on the active floor plan's level.");
        AddButton(coverage, dll, "CameraViews", "Camera\nViews", typeof(Commands.CreateCameraViewsCommand),
            "Create a perspective 3D view from each selected camera (or all cameras), looking along its pan and tilt.");
        AddButton(coverage, dll, "Report", "Coverage\nReport", typeof(Commands.ExportReportCommand),
            "Export a CSV of wall-clipped coverage area per camera and DORI level, for every level.");

        var setup = application.CreateRibbonPanel(TabName, "Setup");
        AddButton(setup, dll, "SetupParameters", "Setup\nParameters", typeof(Commands.SetupParametersCommand),
            "Add the CCTV_* camera parameters (resolution, field of view, tilt, required DORI level…) to this project.");
        AddButton(setup, dll, "Settings", "Settings", typeof(Commands.SettingsCommand),
            "Draw mode, target height, maximum range, and whether doors and glazing block the view. Saved in the model.");

        return Result.Succeeded;
    }

    public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;

    private static void AddButton(RibbonPanel panel, string dll, string name, string text, Type command, string tooltip)
    {
        var data = new PushButtonData(name, text, dll, command.FullName) { ToolTip = tooltip };
        panel.AddItem(data);
    }
}
