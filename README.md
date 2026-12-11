# Revit CCTV Coverage

A Revit add-in that draws CCTV camera coverage on floor plans. The coverage is:

- **clipped by walls, columns, doors and glazing**, including those in linked models, and
- **banded by BS EN IEC 62676-4 observation level**: Identify, Recognise, Observe and Detect, based on pixels per metre at the target.

It can also create a matched **perspective "camera view"** for each camera, and export a CSV coverage report.

> Status: **M1–M6 implemented, not yet tested inside Revit.** CI compiles the add-in and runs the maths tests. The manual Revit test checklists are in [`docs/PLAN.md`](docs/PLAN.md).

## Using it

1. **CCTV → Setup Parameters** (once per project). This adds the `CCTV_*` parameters to Security, Data and Communication Devices.
2. Fill in each camera's parameters (table below). A device counts as a camera when `CCTV_HorizontalResolution` > 0.
3. Open a floor plan and click **CCTV → Generate Coverage**. Every camera on that level gets a wedge that stops at walls, columns, closed doors and glazing, including those in linked models. Running it again replaces the previous coverage in that view.
4. **Settings** chooses between the two draw modes:
   - **Required level only** (default): one wedge per camera, coloured by its `CCTV_RequiredDORI`, like a typical "planned views" drawing. Cameras without a required level get all bands.
   - **All bands**: nested Identify, Recognise, Observe and Detect bands for every camera.

   Settings also cover target height, maximum range, and whether doors or glazing block the view.
5. **Camera Views** creates a perspective view from each camera. **Coverage Report** exports a CSV.

### Band colours

| Level | Colour |
|---|---|
| Identify | Red |
| Recognise | Green |
| Observe | Yellow |
| Detect | Cyan |

Each band is drawn as a hatched filled region using the types `CCTV - <Level>`. Edit those types to change the colours.

### Camera parameters

| Parameter | Required? | Notes |
|---|---|---|
| `CCTV_HorizontalResolution` | yes | Pixels across the recorded stream, e.g. 1920. For a 360° camera, the width of the dewarped panorama. |
| `CCTV_VerticalResolution` | recommended | Used to derive the vertical FOV. |
| `CCTV_HFOV` | yes\* | From the datasheet, at the chosen zoom. Up to 360°. |
| `CCTV_FocalLength` + `CCTV_SensorWidth` | \*alternative | Used to calculate HFOV if `CCTV_HFOV` is blank. |
| `CCTV_VFOV` | optional | Derived from the HFOV and aspect ratio if blank. |
| `CCTV_Tilt` | recommended | Degrees down from horizontal. 90 means looking straight down (ceiling 360°). Default 15°. |
| `CCTV_RequiredDORI` | recommended | One of Monitor, Detect, Observe, Recognise, Identify or Inspect. |
| `CCTV_MountHeight` | optional | Lens height above the level. Blank means the instance's elevation is used. |
| `CCTV_FlipDirection` / `CCTV_PanOffset` | optional | Use these if the family's facing direction isn't the lens direction. |

**Camera types.** For a fixed camera, give its HFOV. A **corridor-format** camera (sensor rotated 90°) swaps horizontal and vertical resolution and FOV. For a **PTZ** camera, give the HFOV at the preset you want to show. For a **360° camera**, set HFOV to 360, tilt to 90, and resolution to the panorama width.

## How it works (one paragraph)

Each camera is a family instance with `CCTV_*` parameters (resolution, HFOV, tilt and so on). For each camera, the add-in fires a fan of horizontal rays at target height (default 1.6 m) through the camera's field of view, using Revit's `ReferenceIntersector`, to find how far the camera can see in each direction. It also works out the plan distance at which each DORI pixel-density threshold is reached, allowing for mounting height and the blind zone under the camera. Intersecting the two gives coloured bands, which are drawn as filled regions in the plan view.

## Layout

| Path | What |
|---|---|
| `src/CctvCoverage.Core` | Pure maths. No Revit references; unit tested on any OS. |
| `src/CctvCoverage.Revit` | The Revit 2026 add-in: ribbon, commands and Revit adapters. |
| `tests/CctvCoverage.Core.Tests` | xUnit tests. These are the specification for Core. |
| `revit/SharedParameters` | Shared parameter file for camera families. |
| `docs/PLAN.md` | Milestone-by-milestone build plan. |
| `docs/DEPLOYMENT.md` | Installing, code signing and corporate IT notes. |

## Build

```bash
dotnet test tests/CctvCoverage.Core.Tests
```

```bash
dotnet build src/CctvCoverage.Revit -c Release
```

## Install (development)

Copy `CctvCoverage.addin` to `%AppData%\Autodesk\Revit\Addins\2026\`. Then copy `CctvCoverage.Revit.dll`, `CctvCoverage.Core.dll` and `CctvSharedParameters.txt` into a `CctvCoverage\` subfolder next to it. See `docs/DEPLOYMENT.md` before rolling this out to other people.
