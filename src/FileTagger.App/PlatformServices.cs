// FileTagger: add and remove tags in file names.
// Copyright (C) 2026 Craig
// SPDX-License-Identifier: GPL-3.0-or-later
// Additional permission under GPLv3 section 7: see LICENSE-EXCEPTION.

using Eto.Forms;

namespace FileTagger;

/// <summary>
/// The few places where one platform needs something the shared Eto code can't express.
/// The defaults here suit Linux (GTK) and macOS (Cocoa), where Eto already uses native controls.
/// Each platform's launcher passes in its own subclass; see FileTagger.Windows/WindowsServices.cs.
/// </summary>
public class PlatformServices
{
    /// <summary>Creates the file list (Original | Renamed | Notes). The default uses Eto's GridView.</summary>
    public virtual IFileListView CreateFileList() => new EtoFileListView(this);

    /// <summary>
    /// Makes <paramref name="target"/> accept files dragged in from the file manager, calling
    /// <paramref name="onFiles"/> with their local paths. The default uses Eto's drag-and-drop events;
    /// Linux replaces it (see FileTagger.Linux/LinuxServices.cs).
    /// </summary>
    public virtual void EnableFileDrop(Control target, Action<IReadOnlyList<string>> onFiles)
    {
        target.AllowDrop = true;
        target.DragEnter += (_, e) => e.Effects = e.Data.ContainsUris ? DragEffects.Copy : DragEffects.None;
        target.DragOver += (_, e) => e.Effects = e.Data.ContainsUris ? DragEffects.Copy : DragEffects.None;
        target.DragDrop += (_, e) =>
        {
            if (!e.Data.ContainsUris) return;
            var paths = e.Data.Uris.Where(u => u.IsFile).Select(u => u.LocalPath).ToList();
            if (paths.Count > 0) onFiles(paths);
        };
    }

    /// <summary>Called once the main window exists, before it is shown, for platform touch-ups.</summary>
    public virtual void PrepareWindow(Window window) { }

    /// <summary>
    /// Makes sure the command box receives the keys it wants (Tab for completion, Esc to clear,
    /// Up/Down for history) instead of the platform using them to move focus or close the window.
    /// <paramref name="wantsKey"/> is asked about each key, including modifiers, at the moment it's pressed.
    /// </summary>
    public virtual void PrepareCommandBox(TextBox box, Func<Keys, bool> wantsKey) { }
}
