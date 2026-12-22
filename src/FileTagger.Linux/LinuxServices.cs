// FileTagger: add and remove tags in file names.
// Copyright (C) 2026 Craig
// SPDX-License-Identifier: GPL-3.0-or-later
// Additional permission under GPLv3 section 7: see LICENSE-EXCEPTION.

using Eto.Forms;

namespace FileTagger.Linux;

/// <summary>Linux-specific touch-ups.</summary>
internal sealed class LinuxServices : PlatformServices
{
    /// <summary>The standard way to offer a list of files when dragging, used by every Linux file manager.</summary>
    private const string UriList = "text/uri-list";

    /// <summary>
    /// GTK's standard style class for a dialog's main action. Themes draw it in their accent colour
    /// (Breeze, Adwaita and most others); a theme without it just shows a normal button.
    /// </summary>
    public override void MarkMainAction(Button main, Button other)
    {
        ((Gtk.Widget)other.ControlObject).StyleContext.RemoveClass("suggested-action");
        ((Gtk.Widget)main.ControlObject).StyleContext.AddClass("suggested-action");
    }

    /// <summary>
    /// Accepts dropped files using GTK's own drop support instead of Eto's.
    ///
    /// Eto's GTK layer asks the dragging program for its data in every format it offers, and only
    /// accepts the drop once all of them have arrived. File managers such as Dolphin offer several
    /// formats, and if any one never arrives the drop is refused without any message. Here we ask
    /// for the one format we need, and GTK handles the hover, the drop and the hand-off
    /// (DestDefaults.All).
    /// </summary>
    public override void EnableFileDrop(Control target, Action<IReadOnlyList<string>> onFiles)
    {
        var widget = (Gtk.Widget)target.ControlObject;
        Gtk.Drag.DestSet(widget, Gtk.DestDefaults.All, [new Gtk.TargetEntry(UriList, 0, 0)], Gdk.DragAction.Copy);

        widget.DragDataReceived += (_, args) =>
        {
            // Each entry is a URI such as file:///home/me/Plan%20B.pdf; keep local files only.
            var paths = new List<string>();
            foreach (var text in args.SelectionData.Uris ?? [])
            {
                if (Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.IsFile)
                    paths.Add(uri.LocalPath);
            }
            if (paths.Count > 0)
                onFiles(paths);
        };
    }
}
