// FileTagger: add and remove tags in file names.
// Copyright (C) 2026 Craig
// SPDX-License-Identifier: GPL-3.0-or-later
// Additional permission under GPLv3 section 7: see LICENSE-EXCEPTION.

using Eto.Forms;

namespace FileTagger;

/// <summary>One line in the file list. The main window fills in the text; the list only displays it.</summary>
public sealed class FileRow
{
    /// <summary>Ticked = this file takes part in the change. Users can untick a file to leave it out.</summary>
    public bool Include { get; set; } = true;
    public string Original { get; set; } = "";
    public string Renamed { get; set; } = "";
    public string Notes { get; set; } = "";
    /// <summary>The main window's own object for this file.</summary>
    public object? Tag { get; set; }
}

/// <summary>
/// The file list as the main window sees it. It's an interface so that each platform can supply
/// its most native list control: the real Windows ListView on Windows, Eto's GridView elsewhere
/// (which is a native GtkTreeView / NSTableView there).
/// </summary>
public interface IFileListView
{
    /// <summary>The control to put in the window.</summary>
    Control Control { get; }

    /// <summary>Replaces the whole list.</summary>
    void SetRows(IReadOnlyList<FileRow> rows);

    /// <summary>Re-reads every row's text after the main window changed it.</summary>
    void RefreshRows();

    /// <summary>Rows the user has selected (highlighted), for "Remove from list".</summary>
    IReadOnlyList<FileRow> SelectedRows { get; }

    /// <summary>Raised after the user ticks or unticks a row's Include box.</summary>
    event EventHandler? IncludeChanged;

    /// <summary>Raised with local file paths when files are dragged onto the list.</summary>
    event EventHandler<IReadOnlyList<string>>? FilesDropped;
}

/// <summary>The default file list, built on Eto's GridView. Used on Linux and macOS.</summary>
public sealed class EtoFileListView : IFileListView
{
    private readonly GridView grid;

    /// <summary>
    /// The panel around the grid. It, not the grid, accepts dropped files: Eto's GTK GridView crashes
    /// when files are dragged over it from outside the program (it tries to work out row-reordering
    /// info and hits a null). A drop over the grid goes to the nearest drop target, which is this panel.
    /// </summary>
    private readonly Panel dropTarget;
    private List<FileRow> rows = [];

    public event EventHandler? IncludeChanged;
    public event EventHandler<IReadOnlyList<string>>? FilesDropped;

    /// <param name="platform">Supplies the platform's way of accepting dropped files.</param>
    public EtoFileListView(PlatformServices platform)
    {
        grid = new GridView
        {
            AllowMultipleSelection = true,
            ToolTip = "Untick a file to leave it out. You can also drag files here.",
        };

        // Column 0: the Include tick box. The setter runs when the user clicks it.
        grid.Columns.Add(new GridColumn
        {
            HeaderText = "",
            Editable = true,
            DataCell = new CheckBoxCell
            {
                Binding = Binding.Delegate<FileRow, bool?>(
                    r => r.Include,
                    (r, v) => { r.Include = v ?? false; IncludeChanged?.Invoke(this, EventArgs.Empty); }),
            },
        });
        AddTextColumn("Original", r => r.Original, 380);
        AddTextColumn("Renamed", r => r.Renamed, 380);
        AddTextColumn("Notes", r => r.Notes, 260);

        // Accept files dragged in from the file manager (see dropTarget for why it isn't the grid).
        dropTarget = new Panel { Content = grid };
        platform.EnableFileDrop(dropTarget, paths => FilesDropped?.Invoke(this, paths));
    }

    private void AddTextColumn(string header, Func<FileRow, string> value, int width) =>
        grid.Columns.Add(new GridColumn
        {
            HeaderText = header,
            Resizable = true,
            Width = width,
            DataCell = new TextBoxCell { Binding = Binding.Delegate(value) },
        });

    public Control Control => dropTarget;

    public IReadOnlyList<FileRow> SelectedRows => grid.SelectedItems.OfType<FileRow>().ToList();

    public void SetRows(IReadOnlyList<FileRow> newRows)
    {
        rows = [.. newRows];
        grid.DataStore = rows;
    }

    public void RefreshRows()
    {
        if (rows.Count > 0)
            grid.ReloadData(Enumerable.Range(0, rows.Count));
    }
}
