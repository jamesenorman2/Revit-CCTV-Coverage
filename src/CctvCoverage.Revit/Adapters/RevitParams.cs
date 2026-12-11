using Autodesk.Revit.DB;

namespace CctvCoverage.Revit.Adapters;

/// <summary>Parameter lookup: instance first, then type. Values are returned in Revit internal units.</summary>
internal static class RevitParams
{
    public static Parameter? Find(Element element, string name)
    {
        var p = element.LookupParameter(name);
        if (p is { HasValue: true }) return p;

        var typeId = element.GetTypeId();
        if (typeId == ElementId.InvalidElementId) return null;
        var type = element.Document.GetElement(typeId);
        var tp = type?.LookupParameter(name);
        return tp is { HasValue: true } ? tp : null;
    }

    public static double? GetDouble(Element e, string name)
    {
        var p = Find(e, name);
        return p?.StorageType switch
        {
            StorageType.Double => p.AsDouble(),
            StorageType.Integer => p.AsInteger(),
            _ => null,
        };
    }

    public static int? GetInt(Element e, string name)
    {
        var p = Find(e, name);
        return p?.StorageType switch
        {
            StorageType.Integer => p.AsInteger(),
            StorageType.Double => (int)Math.Round(p.AsDouble()),
            StorageType.String when int.TryParse(p.AsString(), out var i) => i,
            _ => null,
        };
    }

    public static string? GetString(Element e, string name)
    {
        var p = Find(e, name);
        return p?.StorageType == StorageType.String ? p.AsString() : p?.AsValueString();
    }

    public static bool GetBool(Element e, string name) => GetInt(e, name) == 1;

    public static string Label(Element e)
    {
        var mark = e.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString();
        return string.IsNullOrWhiteSpace(mark) ? $"Camera id {e.Id}" : mark!;
    }
}
