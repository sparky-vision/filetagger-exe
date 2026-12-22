// FileTagger: add and remove tags in file names.
// Copyright (C) 2026 Craig
// SPDX-License-Identifier: GPL-3.0-or-later
// Additional permission under GPLv3 section 7: see LICENSE-EXCEPTION.

using Eto.Forms;
using Swf = System.Windows.Forms;

namespace FileTagger.Windows;

/// <summary>
/// Windows-specific touch-ups.
///
/// Eto's WinForms backend uses real Win32 controls, but WinForms normally paints buttons, labels
/// and group boxes itself to imitate Windows. Setting FlatStyle.System on them hands the drawing
/// back to Windows. That's the project's native-only rule, applied here after Eto builds the window.
/// </summary>
internal sealed class WindowsServices : PlatformServices
{
    /// <summary>The real Windows ListView rather than Eto's DataGridView-based grid (which WinForms draws itself).</summary>
    public override IFileListView CreateFileList() => new NativeFileListView();

    public override void PrepareWindow(Window window) => UseSystemDrawing(window.ToNative());

    /// <summary>
    /// Applies FlatStyle.System to a control and everything inside it, now and whenever controls are
    /// added later (the tag buttons are rebuilt when the lists or files change).
    /// </summary>
    private static void UseSystemDrawing(Swf.Control control)
    {
        switch (control)
        {
            case Swf.ButtonBase b: b.FlatStyle = Swf.FlatStyle.System; break;     // buttons, toggle buttons, check boxes
            case Swf.LinkLabel: break;                                            // (none used; WinForms-drawn by design)
            case Swf.Label l: l.FlatStyle = Swf.FlatStyle.System; break;
            case Swf.GroupBox g: g.FlatStyle = Swf.FlatStyle.System; break;
        }
        control.ControlAdded += (_, e) => { if (e.Control is { } added) UseSystemDrawing(added); };
        foreach (Swf.Control child in control.Controls)
            UseSystemDrawing(child);
    }

    /// <summary>
    /// WinForms treats Tab, Esc and the arrow keys as "dialog keys" and never shows them to the
    /// text box. Marking them as input keys, when the command box wants them, lets them through.
    /// </summary>
    public override void PrepareCommandBox(TextBox box, Func<Keys, bool> wantsKey)
    {
        var native = FindTextBox(box.ToNative(true));
        if (native is null) return;

        native.PreviewKeyDown += (_, e) =>
        {
            Keys? key = e.KeyCode switch
            {
                Swf.Keys.Tab => Keys.Tab,
                Swf.Keys.Escape => Keys.Escape,
                Swf.Keys.Up => Keys.Up,
                Swf.Keys.Down => Keys.Down,
                _ => null,
            };
            if (key is { } k && wantsKey(k | (e.Shift ? Keys.Shift : Keys.None)))
                e.IsInputKey = true;
        };
        // A single-line text box would otherwise insert a tab character or beep on Esc.
        native.KeyPress += (_, e) => { if (e.KeyChar is '\t' or '\u001b') e.Handled = true; };
    }

    /// <summary>Eto may wrap the text box in a panel; find the actual edit control.</summary>
    private static Swf.TextBoxBase? FindTextBox(Swf.Control c)
    {
        if (c is Swf.TextBoxBase t) return t;
        foreach (Swf.Control child in c.Controls)
            if (FindTextBox(child) is { } found) return found;
        return null;
    }
}
