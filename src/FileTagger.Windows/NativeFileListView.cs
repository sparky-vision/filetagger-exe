// FileTagger: add and remove tags in file names.
// Copyright (C) 2026 Craig
// SPDX-License-Identifier: GPL-3.0-or-later
// Additional permission under GPLv3 section 7: see LICENSE-EXCEPTION.

using Eto.Forms;
using Swf = System.Windows.Forms;

namespace FileTagger.Windows;

/// <summary>
/// The file list on Windows: a real Win32 ListView (the control Explorer uses) in Details view,
/// with a tick box per file, hosted inside the Eto window.
/// </summary>
internal sealed class NativeFileListView : IFileListView
{
    private readonly Swf.ListView list = new()
    {
        View = Swf.View.Details,
        CheckBoxes = true,
        FullRowSelect = true,
        HideSelection = false,
        HeaderStyle = Swf.ColumnHeaderStyle.Nonclickable,
        AllowDrop = true,
    };
    private readonly Control etoControl;
    private List<FileRow> rows = [];

    /// <summary>Above zero while we fill the list, so our own changes don't raise IncludeChanged.</summary>
    private int suppress;

    public event EventHandler? IncludeChanged;
    public event EventHandler<IReadOnlyList<string>>? FilesDropped;

    public NativeFileListView()
    {
        list.Columns.Add("Original");
        list.Columns.Add("Renamed");

        list.ItemChecked += (_, e) =>
        {
            // Windows also reports each tick box when it first creates the list (and while rows are
            // still being built), so only a real change counts as the user ticking or unticking.
            if (suppress > 0 || e.Item.Tag is not FileRow row || row.Include == e.Item.Checked) return;
            row.Include = e.Item.Checked;
            IncludeChanged?.Invoke(this, EventArgs.Empty);
        };
        list.Resize += (_, _) => SizeColumns();
        list.DragEnter += (_, e) =>
            e.Effect = e.Data?.GetDataPresent(Swf.DataFormats.FileDrop) == true ? Swf.DragDropEffects.Copy : Swf.DragDropEffects.None;
        list.DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(Swf.DataFormats.FileDrop) is string[] dropped)
                FilesDropped?.Invoke(this, dropped);
        };

        etoControl = list.ToEto();
    }

    public Control Control => etoControl;

    public IReadOnlyList<FileRow> SelectedRows =>
        list.SelectedItems.Cast<Swf.ListViewItem>().Select(i => (FileRow)i.Tag!).ToList();

    public void SetRows(IReadOnlyList<FileRow> newRows)
    {
        rows = [.. newRows];
        suppress++;
        list.BeginUpdate();
        list.Items.Clear();
        foreach (var r in rows)
            list.Items.Add(new Swf.ListViewItem([r.Original, r.Renamed]) { Checked = r.Include, Tag = r });
        list.EndUpdate();
        suppress--;
    }

    public void RefreshRows()
    {
        list.BeginUpdate();
        foreach (Swf.ListViewItem item in list.Items)
        {
            // Skip a row that isn't fully built yet; SetRows fills it in.
            if (item.Tag is not FileRow r || item.SubItems.Count < 2) continue;
            item.SubItems[0].Text = r.Original;
            item.SubItems[1].Text = r.Renamed;
        }
        list.EndUpdate();
    }

    /// <summary>Original and Renamed share the width equally.</summary>
    private void SizeColumns()
    {
        int w = list.ClientSize.Width - Swf.SystemInformation.VerticalScrollBarWidth;
        if (w <= 0) return;
        list.Columns[0].Width = w / 2;
        list.Columns[1].Width = w - list.Columns[0].Width;
    }
}
