using System.Text.Json;
using System.Text.Json.Serialization;

namespace SimpleFtp.Services;

sealed class JsonSettingsStore(string? path = null) : ISettingsStore
{
    static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    readonly string file = path ?? Path.Combine(AppPaths.Dir(), "settings.json");

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(file))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(file), Options);
                if (s != null) { s.Normalize(); return s; }
            }
        }
        catch { /* unreadable or corrupt: start from defaults, the next save replaces it */ }
        return new AppSettings();
    }

    public void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var tmp = file + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(settings, Options));
            File.Move(tmp, file, true);
        }
        catch { /* settings are a convenience; never crash the app over them */ }
    }
}
