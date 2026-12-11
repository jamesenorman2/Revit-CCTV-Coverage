using Autodesk.Revit.DB;

namespace CctvCoverage.Revit.Adapters;

/// <summary>
/// ReferenceIntersector needs a non-template 3D view; it only "sees" elements visible in that view.
/// We own a dedicated view so users' views never affect results, and users can deliberately hide
/// things (e.g. glazing, furniture) in it.
/// </summary>
public static class RaycastViewProvider
{
    public const string ViewName = "CCTV Raycast";

    /// <summary>Finds or creates the view. Opens its own transaction — call it OUTSIDE any open transaction.</summary>
    public static View3D GetOrCreate(Document doc)
    {
        var existing = new FilteredElementCollector(doc)
            .OfClass(typeof(View3D))
            .Cast<View3D>()
            .FirstOrDefault(v => !v.IsTemplate && !v.IsPerspective && v.Name == ViewName);
        if (existing != null) return existing;

        var vft = new FilteredElementCollector(doc)
            .OfClass(typeof(ViewFamilyType))
            .Cast<ViewFamilyType>()
            .First(t => t.ViewFamily == ViewFamily.ThreeDimensional);

        using var t = new Transaction(doc, "CCTV: create raycast view");
        t.Start();
        var view = View3D.CreateIsometric(doc, vft.Id);
        view.Name = ViewName;
        view.IsSectionBoxActive = false;
        view.DetailLevel = ViewDetailLevel.Fine;
        t.Commit();
        return view;
    }
}
