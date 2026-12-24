using System.Text.Json;
using System.Text.Json.Nodes;

namespace Meetings.Data;

/// <summary>settings.json in the data folder, shared with the Python app (same keys: theme, image_dir,
/// last_pdf_dir, last_pictures_dir, geometry as "WxH+X+Y"). Unknown keys are kept.</summary>
public sealed class Settings(string path)
{
    private JsonObject _data = Load(path);

    private static JsonObject Load(string path)
    {
        try { return JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? new JsonObject(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new JsonObject(); }
    }

    public string? Get(string key) => _data[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    public void Set(string key, string value)
    {
        if (Get(key) == value) return;
        _data = Load(path);                     // keep what the other app wrote meanwhile
        _data[key] = value;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, _data.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>The folder last used for this kind of file dialog, if it still exists.</summary>
    public string? Folder(string key) => Get(key) is { } d && Directory.Exists(d) ? d : null;
}
