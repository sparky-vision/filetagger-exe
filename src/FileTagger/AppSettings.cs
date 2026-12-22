using System.Text.Json;

namespace FileTagger;

/// <summary>
/// Per-user settings in %APPDATA%\FileTagger\settings.json. If the user has none yet, a
/// settings.json next to the exe is used as the default, so a preconfigured copy can be handed out.
/// </summary>
internal sealed class AppSettings
{
    public string TagsUrl { get; set; } = "";
    public string JobsUrl { get; set; } = "";

    public static string Dir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FileTagger");

    private static string UserFile => Path.Combine(Dir, "settings.json");
    private static string DefaultFile => Path.Combine(AppContext.BaseDirectory, "settings.json");

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static AppSettings Load()
    {
        foreach (var file in new[] { UserFile, DefaultFile })
        {
            try
            {
                if (File.Exists(file))
                    return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(file), Json) ?? new();
            }
            catch (Exception)
            {
                // Unreadable settings: fall through to the next file or defaults.
            }
        }
        return new();
    }

    public void Save()
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(UserFile, JsonSerializer.Serialize(this, Json));
    }
}
