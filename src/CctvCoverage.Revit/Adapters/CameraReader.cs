using Autodesk.Revit.DB;
using CctvCoverage.Core.Coverage;
using CctvCoverage.Core.Optics;
using CctvCoverage.Core.Standards;

namespace CctvCoverage.Revit.Adapters;

/// <summary>Reads camera family instances into Core <see cref="CameraSpec"/>s.</summary>
public static class CameraReader
{
    /// <summary>Categories searched for cameras. Security Devices is standard; some content uses Data/Communication Devices.</summary>
    public static readonly BuiltInCategory[] CameraCategories =
    {
        BuiltInCategory.OST_SecurityDevices,
        BuiltInCategory.OST_DataDevices,
        BuiltInCategory.OST_CommunicationDevices,
    };

    private const double DefaultTiltDegrees = 15;

    /// <summary>A camera that has CCTV_HorizontalResolution &gt; 0 — that is what makes a device a "camera".</summary>
    public static bool IsCamera(Element e) => RevitParams.GetInt(e, "CCTV_HorizontalResolution") is > 0;

    public static IEnumerable<FamilyInstance> AllCameraInstances(Document doc) =>
        new FilteredElementCollector(doc)
            .OfClass(typeof(FamilyInstance))
            .WherePasses(new ElementMulticategoryFilter(CameraCategories))
            .Cast<FamilyInstance>()
            .Where(IsCamera);

    /// <summary>Level the instance belongs to (handles hosted / face-based families), or InvalidElementId.</summary>
    public static ElementId ResolveLevelId(FamilyInstance fi)
    {
        if (fi.LevelId != ElementId.InvalidElementId) return fi.LevelId;
        foreach (var bip in new[] { BuiltInParameter.INSTANCE_SCHEDULE_ONLY_LEVEL_PARAM, BuiltInParameter.FAMILY_LEVEL_PARAM })
        {
            var id = fi.get_Parameter(bip)?.AsElementId();
            if (id != null && id != ElementId.InvalidElementId) return id;
        }
        return ElementId.InvalidElementId;
    }

    public static IReadOnlyList<CameraSpec> ReadCamerasOnLevel(Document doc, Level level, out List<string> warnings)
    {
        warnings = new List<string>();
        var cameras = new List<CameraSpec>();
        foreach (var fi in AllCameraInstances(doc))
        {
            var levelId = ResolveLevelId(fi);
            if (levelId == ElementId.InvalidElementId)
            {
                warnings.Add($"{RevitParams.Label(fi)}: level could not be determined — skipped.");
                continue;
            }
            if (levelId != level.Id) continue;

            var spec = TryRead(fi, level, warnings);
            if (spec != null) cameras.Add(spec);
        }
        return cameras;
    }

    /// <summary>Reads one camera. Returns null (and adds a warning) if it cannot be used.</summary>
    public static CameraSpec? TryRead(FamilyInstance fi, Level level, List<string> warnings)
    {
        var label = RevitParams.Label(fi);
        try
        {
            if (fi.Location is not LocationPoint lp)
            {
                warnings.Add($"{label}: not a point-based family — skipped.");
                return null;
            }

            var hPx = RevitParams.GetInt(fi, "CCTV_HorizontalResolution") ?? 0;
            var vPx = RevitParams.GetInt(fi, "CCTV_VerticalResolution") ?? 0;

            // HFOV: explicit, else focal length + sensor width.
            var hfov = RevitParams.GetDouble(fi, "CCTV_HFOV") ?? 0;
            if (hfov <= 0)
            {
                var f = RevitParams.GetDouble(fi, "CCTV_FocalLength");
                var w = RevitParams.GetDouble(fi, "CCTV_SensorWidth");
                if (f is > 0 && w is > 0)
                    hfov = Lens.HorizontalFovFromFocalLength(Units.FeetToMillimetres(f.Value), Units.FeetToMillimetres(w.Value));
            }
            if (hfov <= 0 || hfov > 2 * Math.PI + 1e-6)
            {
                warnings.Add($"{label}: no valid CCTV_HFOV (or focal length + sensor width) — skipped.");
                return null;
            }

            // VFOV: explicit, else from aspect ratio, else 16:9.
            var vfov = RevitParams.GetDouble(fi, "CCTV_VFOV") ?? 0;
            if (vfov <= 0)
            {
                if (hfov >= Math.PI)
                {
                    vfov = Math.PI; // panoramic / 360°: assume hemispherical view
                }
                else
                {
                    double aspect;
                    if (vPx > 0) aspect = (double)vPx / hPx;
                    else
                    {
                        aspect = 9.0 / 16.0;
                        warnings.Add($"{label}: no CCTV_VFOV or CCTV_VerticalResolution — assumed 16:9.");
                    }
                    vfov = 2 * Math.Atan(Math.Tan(hfov / 2) * aspect);
                }
            }

            var tilt = RevitParams.GetDouble(fi, "CCTV_Tilt");
            if (tilt is null)
            {
                tilt = Lens.DegToRad(DefaultTiltDegrees);
                warnings.Add($"{label}: no CCTV_Tilt — assumed {DefaultTiltDegrees}°.");
            }

            var facing = fi.FacingOrientation;
            var pan = Math.Atan2(facing.Y, facing.X);
            if (RevitParams.GetBool(fi, "CCTV_FlipDirection")) pan += Math.PI;
            pan += RevitParams.GetDouble(fi, "CCTV_PanOffset") ?? 0;

            var mountFt = RevitParams.GetDouble(fi, "CCTV_MountHeight");
            var mountHeightFt = mountFt is > 0 ? mountFt.Value : lp.Point.Z - level.ProjectElevation;

            var requiredText = RevitParams.GetString(fi, "CCTV_RequiredDORI");
            var required = DoriLevels.TryParse(requiredText);
            if (required is null && !string.IsNullOrWhiteSpace(requiredText))
                warnings.Add($"{label}: CCTV_RequiredDORI '{requiredText}' not recognised — drawing all bands.");

            return new CameraSpec
            {
                Id = fi.UniqueId,
                Mark = label,
                Position = Units.ToPlanMetres(lp.Point),
                MountHeight = Units.FeetToMetres(mountHeightFt),
                PanRadians = pan,
                TiltRadians = tilt.Value,
                HfovRadians = hfov,
                VfovRadians = vfov,
                HorizontalPixels = hPx,
                RequiredLevel = required,
            };
        }
        catch (Exception ex)
        {
            warnings.Add($"{label}: {ex.Message}");
            return null;
        }
    }
}
