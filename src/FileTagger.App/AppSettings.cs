// FileTagger: add and remove tags in file names.
// Copyright (C) 2026 Craig
// SPDX-License-Identifier: GPL-3.0-or-later
// Additional permission under GPLv3 section 7: see LICENSE-EXCEPTION.

using System.Text.Json;

namespace FileTagger;

/// <summary>
/// The user's settings: just the two list addresses.
///
/// Stored per user in the platform's settings folder:
///   Windows: %APPDATA%\FileTagger\settings.json
///   Linux:   ~/.config/FileTagger/settings.json
///   macOS:   ~/Library/Application Support/FileTagger/settings.json
///
/// If the user has no settings yet, a settings.json sitting next to the program is used as the
/// default, so a preconfigured copy can be handed out.
/// </summary>
public sealed class AppSettings
{
    /// <summary>Address of the approved-tags list (one tag per line). Must be https.</summary>
    public string TagsUrl { get; set; } = "";

    /// <summary>Address of the job-number list (one six-digit number per line). Must be https.</summary>
    public string JobsUrl { get; set; } = "";

    /// <summary>The folder FileTagger keeps its own files in (settings, list caches, history, log).</summary>
    public static string Dir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FileTagger");

    private static string UserFile => Path.Combine(Dir, "settings.json");
    private static string DefaultFile => Path.Combine(AppContext.BaseDirectory, "settings.json");

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>Loads the user's settings, else the defaults shipped next to the program, else empty settings.</summary>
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
                // An unreadable or malformed file is skipped; we fall through to the next one.
            }
        }
        return new();
    }

    /// <summary>Saves to the per-user file, creating the folder if needed. Throws if the disk refuses.</summary>
    public void Save()
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(UserFile, JsonSerializer.Serialize(this, Json));
    }
}
