// FileTagger: add and remove tags in file names.
// Copyright (C) 2026 Craig
// SPDX-License-Identifier: GPL-3.0-or-later
// Additional permission under GPLv3 section 7: see LICENSE-EXCEPTION.

using Eto.Forms;

namespace FileTagger.Linux;

/// <summary>
/// Linux launcher: runs the shared window on Eto's GTK 3 backend, whose controls are native
/// GTK widgets. Files to tag can be passed as arguments: FileTagger file1 file2 …
/// </summary>
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // An error inside one GTK event (e.g. a toolkit bug during drag and drop) would otherwise end
        // the whole program. Report it on the terminal and keep running: nothing is renamed except by
        // an explicit Commit, so carrying on is safe.
        GLib.ExceptionManager.UnhandledException += e =>
        {
            Console.Error.WriteLine("FileTagger: error in a GTK event, continuing:\n" + e.ExceptionObject);
            ErrorLog.Write(e.ExceptionObject);
            e.ExitApplication = false;
        };

        var app = new Application(new Eto.GtkSharp.Platform());
        app.Run(new MainForm(new LinuxServices(), args));
    }
}
