// FileTagger: add and remove tags in file names.
// Copyright (C) 2026 Craig
// SPDX-License-Identifier: GPL-3.0-or-later
// Additional permission under GPLv3 section 7: see LICENSE-EXCEPTION.

namespace FileTagger;

/// <summary>
/// Records unexpected errors in error-log.txt in the settings folder, so a tester can send the file
/// in instead of describing a crash. Only the error and where in FileTagger's code it happened are
/// written: no file contents, and nothing is sent anywhere.
/// </summary>
public static class ErrorLog
{
    public static string FilePath => Path.Combine(AppSettings.Dir, "error-log.txt");

    /// <summary>Appends the error with a timestamp and version. Never throws.</summary>
    public static void Write(object error)
    {
        try
        {
            Directory.CreateDirectory(AppSettings.Dir);
            var version = typeof(ErrorLog).Assembly.GetName().Version;
            File.AppendAllText(FilePath,
                $"==== {DateTime.Now:yyyy-MM-dd HH:mm:ss}  FileTagger {version}  {Environment.OSVersion}\n{error}\n\n");
        }
        catch
        {
            // Logging must never cause a second error.
        }
    }
}
