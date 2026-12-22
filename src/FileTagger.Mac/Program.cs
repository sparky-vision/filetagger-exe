// FileTagger: add and remove tags in file names.
// Copyright (C) 2026 Craig
// SPDX-License-Identifier: GPL-3.0-or-later
// Additional permission under GPLv3 section 7: see LICENSE-EXCEPTION.

using Eto.Forms;

namespace FileTagger.Mac;

/// <summary>
/// macOS launcher: runs the shared window on Eto's Cocoa backend, whose controls are native
/// AppKit views. Built as a FileTagger.app bundle.
/// </summary>
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        var app = new Application(new Eto.Mac.Platform());
        app.Run(new MainForm(new PlatformServices(), args));
    }
}
