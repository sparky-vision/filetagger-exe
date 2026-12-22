// FileTagger: add and remove tags in file names.
// Copyright (C) 2026 Craig
// SPDX-License-Identifier: GPL-3.0-or-later
// Additional permission under GPLv3 section 7: see LICENSE-EXCEPTION.

using Eto.Forms;

namespace FileTagger.Windows;

/// <summary>
/// Windows launcher: runs the shared window on Eto's WinForms backend, with the touch-ups in
/// <see cref="WindowsServices"/> so every control is drawn by Windows itself.
/// Files to tag can be passed as arguments: FileTagger.exe file1 file2 …
/// </summary>
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // High-DPI mode and visual styles, from the settings in the .csproj. Must come before any window.
        ApplicationConfiguration.Initialize();

        // The user's own dialog font (Segoe UI 9pt on a default Windows 10/11 setup), never a hard-coded one.
        if (System.Drawing.SystemFonts.MessageBoxFont is { } font)
            System.Windows.Forms.Application.SetDefaultFont(font);

        // Unexpected errors: write them to error-log.txt and say where it is, instead of WinForms'
        // own crash box. Files are only ever renamed by an explicit Commit, so carrying on is safe.
        System.Windows.Forms.Application.SetUnhandledExceptionMode(System.Windows.Forms.UnhandledExceptionMode.CatchException);
        System.Windows.Forms.Application.ThreadException += (_, e) =>
        {
            ErrorLog.Write(e.Exception);
            System.Windows.Forms.MessageBox.Show(
                $"Something went wrong: {e.Exception.Message}\n\nThe details are saved in {ErrorLog.FilePath}. " +
                "Please send that file to whoever gave you FileTagger.",
                "FileTagger", System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Warning);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => ErrorLog.Write(e.ExceptionObject);

        var app = new Application(new Eto.WinForms.Platform());
        app.Run(new MainForm(new WindowsServices(), args));
    }
}
