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

        var app = new Application(new Eto.WinForms.Platform());
        app.Run(new MainForm(new WindowsServices(), args));
    }
}
