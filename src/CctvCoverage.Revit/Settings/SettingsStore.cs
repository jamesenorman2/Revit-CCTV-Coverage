using System.Text.Json;
using System.Text.Json.Serialization;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using CctvCoverage.Core.Coverage;

namespace CctvCoverage.Revit.Settings;

/// <summary>
/// Saves <see cref="CoverageSettings"/> inside the model (Extensible Storage on Project Information),
/// as one JSON string, so everyone working on the model gets identical results.
/// </summary>
public static class SettingsStore
{
    private static readonly Guid SchemaGuid = new("b3f1c2d4-5e6f-4a7b-8c9d-0e1f2a3b4c5d");
    private const string SchemaName = "CctvCoverageSettings";
    private const string FieldName = "Json";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() },
    };

    public static CoverageSettings Load(Document doc)
    {
        try
        {
            var schema = Schema.Lookup(SchemaGuid);
            if (schema == null) return new CoverageSettings();
            var entity = doc.ProjectInformation.GetEntity(schema);
            if (entity == null || !entity.IsValid()) return new CoverageSettings();
            var text = entity.Get<string>(schema.GetField(FieldName));
            return string.IsNullOrWhiteSpace(text)
                ? new CoverageSettings()
                : JsonSerializer.Deserialize<CoverageSettings>(text, Json) ?? new CoverageSettings();
        }
        catch (Exception)
        {
            return new CoverageSettings(); // corrupt/old data never blocks the tool
        }
    }

    /// <summary>Must be called inside an open Transaction.</summary>
    public static void Save(Document doc, CoverageSettings settings)
    {
        var schema = Schema.Lookup(SchemaGuid) ?? BuildSchema();
        var entity = new Entity(schema);
        entity.Set(schema.GetField(FieldName), JsonSerializer.Serialize(settings, Json));
        doc.ProjectInformation.SetEntity(entity);
    }

    private static Schema BuildSchema()
    {
        var builder = new SchemaBuilder(SchemaGuid);
        builder.SetSchemaName(SchemaName);
        builder.SetReadAccessLevel(AccessLevel.Public);
        builder.SetWriteAccessLevel(AccessLevel.Public);
        builder.AddSimpleField(FieldName, typeof(string));
        return builder.Finish();
    }
}
