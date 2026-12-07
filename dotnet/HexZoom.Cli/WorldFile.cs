using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HexZoom.Cli;

public static class WorldFile
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        IgnoreReadOnlyProperties = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static void Save(HexWorld world, string path)
    {
        string full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        // Write then swap, so an interrupted save can't leave a half-written world.
        string temporary = full + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(world, Options));
        File.Move(temporary, full, overwrite: true);
    }

    public static HexWorld Load(string path)
    {
        if (!File.Exists(path)) throw new UsageException($"No world at {Path.GetFullPath(path)}. Make one with: hexzoom new --world {path}");
        HexWorld world;
        try { world = JsonSerializer.Deserialize<HexWorld>(File.ReadAllText(path), Options) ?? throw new JsonException("file is empty"); }
        catch (JsonException e) { throw new UsageException($"{path} isn't a valid world file: {e.Message}"); }
        if (world.Radius is < 1 or > HexWorld.MaxRadius) throw new UsageException($"{path}: radius must be 1 to {HexWorld.MaxRadius}.");
        if (world.Levels is < 1 or > HexWorld.MaxLevels) throw new UsageException($"{path}: levels must be 1 to {HexWorld.MaxLevels}.");
        return world;
    }
}

/// <summary>Something the person running the tool can fix. Shown without a stack trace.</summary>
public sealed class UsageException(string message) : Exception(message);
