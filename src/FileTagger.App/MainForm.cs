// FileTagger: add and remove tags in file names.
// Copyright (C) 2026 Craig
// SPDX-License-Identifier: GPL-3.0-or-later
// Additional permission under GPLv3 section 7: see LICENSE-EXCEPTION.

using System.Globalization;
using Eto.Drawing;
using Eto.Forms;
using FileTagger.Core;

namespace FileTagger;

/// <summary>
/// The main window.
///
/// Layout (top to bottom, which is also the Tab order, following the usual order of work):
///   1. Command line, for people who'd rather type, with a hint line under it saying what Enter does next.
///   2. Left: tag toggle buttons, job number, date, then Preview and Commit.
///      Right: the files (Include | Original | Renamed), and file and list buttons.
///   3. "Last operation" box, Undo, Close.
///
/// Single source of truth: the text in the command line IS the pending change. Clicking a tag
/// button, or choosing a job number or date option, edits that text; typing in it updates the
/// buttons. Everything else on screen is recalculated from it in <see cref="UpdateAll"/>.
///
/// Enter first previews (checks the whole line), then commits. The window is an Eto Dialog so
/// the Enter key and the highlighted default button are handled natively on every platform.
/// </summary>
public sealed class MainForm : Dialog
{
    // ---------------------------------------------------------------- state

    /// <summary>A file in the list, with what we know about it.</summary>
    private sealed class FileEntry(string path, DateTime lastWrite)
    {
        public string Path { get; set; } = path;
        public string Name => System.IO.Path.GetFileName(Path);
        /// <summary>Read when the file is added and again just before committing; used for the date tag.</summary>
        public DateTime LastWrite { get; set; } = lastWrite;
        /// <summary>The current name, split into stem, date, job and tags.</summary>
        public TaggedName Parsed { get; set; } = null!;
        /// <summary>The name after the pending change (equal to Name if nothing changes).</summary>
        public string NewName { get; set; } = "";
        /// <summary>Why this file can't be renamed (e.g. the new name is taken). Null if fine.</summary>
        public string? Problem { get; set; }
        /// <summary>What happened to this file in the last Commit or Undo, shown in the Renamed column.</summary>
        public string? Result { get; set; }
        public FileRow Row { get; } = new();
        public bool Included => Row.Include;
        public bool Changes => NewName != Name && Problem is null;
    }

    /// <summary>One successful rename, kept so Undo can reverse it.</summary>
    private sealed record RenameRecord(string OldPath, string NewPath);

    private const string RemoveJobItem = "(remove job number)";
    private static readonly string[] DateItems = ["Leave as is", "Add or update (from last modified)", "Remove"];

    /// <summary>Shown as a tooltip on the command line and its hint.</summary>
    /// <summary>The help shown by the "?" button and F1. List status is added below it.</summary>
    private const string HelpText =
        "COMMAND LINE\n" +
        "Type what you want to change, separated by spaces:\n" +
        "   render  –  add the tag (files that already have it are left alone)\n" +
        "   -render  –  remove the tag\n" +
        "   900636  –  set the job number\n" +
        "   -@job  –  remove the job number\n" +
        "   @date  –  add or update the date (from the file's last-modified time)\n" +
        "   -@date  –  remove the date\n" +
        "Tab completes a word; press it again to cycle through matches. Typing part of a show " +
        "name and pressing Tab fills in its job number. Up/Down: earlier commands. Esc: clear the line.\n\n" +
        "PREVIEW, THEN COMMIT\n" +
        "Enter (or Preview) shows every new name in the Renamed column. Once previewed, Commit " +
        "becomes the active button and Enter renames the files. Undo puts the last commit back.\n\n" +
        "TAG BUTTONS\n" +
        "Click a tag to add it to every file; click again to remove it from every file; once more to " +
        "leave it as is. \"+ tag\" will be added, \"− tag\" will be removed, and \"tag (1/3)\" means " +
        "1 of 3 files has it now. Arrow keys move between tags; Space clicks.\n\n" +
        "FILES\n" +
        "Untick a file to leave it out. Add files with Add files… or by dragging them onto the list.";

    private readonly AppSettings settings;
    private readonly PlatformServices platform;
    private Vocabulary vocab = Vocabulary.Empty;
    private readonly List<FileEntry> entries = [];
    private List<RenameRecord> lastBatch = [];

    /// <summary>The parsed command line, as used for the live preview.</summary>
    private CommandResult current = new(TagEdit.None, []);

    /// <summary>The command line as it was when last previewed with Enter. Equal to the current text = "staged".</summary>
    private string? stagedLine;

    /// <summary>Above zero while we change controls ourselves, so their change events don't loop back.</summary>
    private int suppressEvents;

    // Tab completion state: the list being cycled through, where we are in it, and the hint to show.
    private IReadOnlyList<string>? cycle;
    private int cycleIndex, cycleStart, cycleLength;
    private string? matchesHint;
    private bool completing;

    // Command history (Up/Down), saved between sessions.
    private readonly List<string> history = [];
    private int historyIndex;
    private string historyDraft = "";

    // ---------------------------------------------------------------- controls, in Tab order

    private readonly TextBox commandBox = new();
    private readonly Label hintLabel = new() { Wrap = WrapMode.Word };
    /// <summary>The tag buttons, as a column of rows; LayoutTagButtons decides which button goes in which row.</summary>
    private readonly StackLayout tagRows = new() { Orientation = Orientation.Vertical, Spacing = 4 };
    private readonly Scrollable tagScroll = new() { Border = BorderType.None, ExpandContentHeight = false };
    /// <summary>The row breaks last used, so the rows are only rebuilt when they would change.</summary>
    private string tagRowsSignature = "";
    private readonly List<ToggleButton> tagButtons = [];
    private readonly Label flaggedHeading = new() { Text = "Not approved, found on these files:", Font = SystemFonts.Bold() };
    /// <summary>One heading per tag category, made when first needed.</summary>
    private readonly Dictionary<string, Label> categoryHeadings = [];
    private readonly ComboBox jobCombo = new() { AutoComplete = true };
    private readonly DropDown dateDrop = new();
    private readonly Button previewButton = new() { Text = "&Preview" };
    private readonly Button commitButton = new() { Text = "&Commit" };
    private readonly IFileListView fileList;
    private readonly Button addFilesButton = new() { Text = "Add f&iles…" };
    private readonly Button removeFilesButton = new() { Text = "Remove from &list" };
    private readonly Button clearButton = new() { Text = "Clear li&st" };
    private readonly Label listsLabel = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Button refreshButton = new() { Text = "Re&fresh lists" };
    private readonly Button settingsButton = new() { Text = "S&ettings…" };
    private readonly Label lastOpLabel = new() { Text = "None yet.", Wrap = WrapMode.Word };
    private readonly Button undoButton = new() { Text = "&Undo", Enabled = false };
    private readonly Button closeButton = new() { Text = "Close" };
    /// <summary>Opens the help. Not a Tab stop, so Tab goes straight from the command line to the tags; F1 also opens it.</summary>
    private readonly Button helpButton = new() { Text = "?", TabStop = false, MinimumSize = Size.Empty };
    /// <summary>Where each list came from and what was ignored, for the help box.</summary>
    private string listDetails = "";

    public MainForm(PlatformServices platform, IReadOnlyList<string> initialPaths)
    {
        this.platform = platform;
        settings = AppSettings.Load();
        fileList = platform.CreateFileList();

        LoadHistory();
        BuildLayout();
        WireEvents();

        // Lists from the last download are used straight away; fresh copies load once the window is up.
        SetVocabulary(ListSource.LoadCached(ListKind.Tags), ListSource.LoadCached(ListKind.Jobs));
        AddPaths(initialPaths);
    }

    // ================================================================ layout

    private void BuildLayout()
    {
        Title = "Edit tags";
        Resizable = true;
        Minimizable = true;
        Maximizable = true;
        ShowInTaskbar = true;
        ClientSize = new Size(1180, 700);
        MinimumSize = new Size(860, 540);
        Padding = 8;

        // The command line uses the platform's monospace font, a little larger than normal text.
        commandBox.Font = Fonts.Monospace(SystemFonts.Default().Size + 2);
        tagScroll.Content = tagRows;

        dateDrop.Items.AddRange(DateItems.Select(t => new ListItem { Text = t }));
        dateDrop.SelectedIndex = 0;

        // Enter = default button (Preview, then Commit once previewed); Esc = Close. Both native.
        DefaultButton = previewButton;
        AbortButton = closeButton;

        // 1. Command line
        var commandArea = new TableLayout
        {
            Spacing = new Size(6, 2),
            Rows =
            {
                new TableRow(
                    new Label { Text = ">", Font = commandBox.Font, VerticalAlignment = VerticalAlignment.Center },
                    new TableCell(commandBox, scaleWidth: true),
                    helpButton),
                // An empty cell under the ">" (a bare null would stretch and push the box to the right).
                new TableRow(new TableCell(null, scaleWidth: false), hintLabel),
            },
        };

        // 2a. Left column
        var left = new TableLayout
        {
            Spacing = new Size(6, 6),
            Rows =
            {
                new Label { Text = "Tags" },
                new TableRow(tagScroll) { ScaleHeight = true },
                new Label { Text = "Job number" },
                jobCombo,
                new Label { Text = "Date" },
                dateDrop,
                new StackLayout
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    Items = { new StackLayoutItem(null, expand: true), previewButton, commitButton },
                },
            },
        };

        // 2b. Right column
        var right = new TableLayout
        {
            Spacing = new Size(6, 6),
            Rows =
            {
                new TableRow(fileList.Control) { ScaleHeight = true },
                new StackLayout
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    Items = { addFilesButton, removeFilesButton, clearButton, refreshButton, settingsButton },
                },
                listsLabel,
            },
        };

        // 3. Bottom row: Undo on the left beside what it would undo; Close at the far right.
        var bottom = new TableLayout
        {
            Spacing = new Size(6, 2),
            Rows =
            {
                new TableRow(new Label { Text = "Last operation" }),
                new TableRow(undoButton, new TableCell(lastOpLabel, scaleWidth: true), closeButton),
            },
        };

        // Left : right = about 1 : 2. Eto scales columns evenly, so the left column gets a fixed width.
        var middle = new TableLayout
        {
            Spacing = new Size(10, 6),
            Rows = { new TableRow(new TableCell(left) { ScaleWidth = false }, new TableCell(right, scaleWidth: true)) },
        };
        left.Width = 360;

        Content = new TableLayout
        {
            Spacing = new Size(6, 8),
            Rows =
            {
                commandArea,
                new TableRow(middle) { ScaleHeight = true },
                bottom,
            },
        };
    }

    private void WireEvents()
    {
        platform.PrepareCommandBox(commandBox, WantsKey);
        commandBox.KeyDown += OnCommandKeyDown;
        commandBox.TextChanged += (_, _) =>
        {
            if (!completing) ResetCompletion();
            if (suppressEvents == 0) historyIndex = history.Count;
            UpdateAll();
        };
        // The word at the caret only counts as "still being typed" while the box has focus.
        commandBox.LostFocus += (_, _) => UpdateAll();

        jobCombo.TextChanged += (_, _) => OnJobChanged();
        jobCombo.SelectedIndexChanged += (_, _) => OnJobChanged();
        dateDrop.SelectedIndexChanged += (_, _) =>
        {
            if (suppressEvents > 0) return;
            var op = dateDrop.SelectedIndex switch { 1 => ChangeOp.Set, 2 => ChangeOp.Remove, _ => ChangeOp.None };
            SetLine(CommandLine.SetDate(commandBox.Text, op));
        };

        previewButton.Click += (_, _) => Preview();
        commitButton.Click += (_, _) => Commit();

        fileList.IncludeChanged += (_, _) => UpdateAll();
        fileList.FilesDropped += (_, paths) => AddPaths(paths);
        addFilesButton.Click += (_, _) => BrowseForFiles();
        removeFilesButton.Click += (_, _) =>
            RemoveFiles(fileList.SelectedRows.Select(r => (FileEntry)r.Tag!).ToList());
        clearButton.Click += (_, _) => RemoveFiles(entries.ToList());
        refreshButton.Click += async (_, _) => await RefreshListsAsync();
        settingsButton.Click += async (_, _) => await ShowSettingsAsync();
        undoButton.Click += (_, _) => UndoLast();
        helpButton.Click += (_, _) => ShowHelp();
        // F1 is the usual help key. PreviewKeyDown sees it whichever control has focus.
        PreviewKeyDown += (_, e) => { if (e.Key == Keys.F1 && e.Modifiers == Keys.None) ShowHelp(); };
        closeButton.Click += (_, _) => Close();

        tagScroll.SizeChanged += (_, _) => LayoutTagButtons();

        Load += (_, _) => platform.PrepareWindow(this);
        Shown += async (_, _) =>
        {
            commandBox.Focus();
            if (string.IsNullOrWhiteSpace(settings.TagsUrl) && string.IsNullOrWhiteSpace(settings.JobsUrl))
                await ShowSettingsAsync();
            else
                await RefreshListsAsync();
        };
    }

    // ================================================================ the one update path

    /// <summary>Replaces the command line text and puts the caret at the end.</summary>
    private void SetLine(string line)
    {
        commandBox.Text = line;
        commandBox.CaretIndex = line.Length;
    }

    /// <summary>
    /// Everything on screen follows from the command line: parse it, then refresh the tag buttons,
    /// the job and date boxes, the file preview, the hint and the buttons.
    /// </summary>
    private void UpdateAll()
    {
        if (suppressEvents > 0) return;
        var line = commandBox.Text;
        bool staged = stagedLine == line;
        // While the user is typing, an unrecognised word at the caret isn't reported yet.
        int caret = commandBox.HasFocus && !staged ? commandBox.CaretIndex : -1;
        current = CommandLine.Parse(line, vocab, caret);

        SyncTagButtons();
        SyncJobAndDate();
        UpdatePreview();
        UpdateHintAndButtons();
    }

    /// <summary>Sets the hint line, the Commit button's count, and which button Enter presses.</summary>
    private void UpdateHintAndButtons()
    {
        var full = CommandLine.Parse(commandBox.Text, vocab);
        int changing = entries.Count(e => e.Changes);
        bool staged = stagedLine == commandBox.Text;
        bool canCommit = full.IsValid && changing > 0;

        // Preview first, then Commit: only the next step's button is enabled, and it gets the
        // platform's own "main action" look, so the switch is hard to miss.
        bool readyToCommit = staged && canCommit;
        commitButton.Enabled = readyToCommit;
        commitButton.Text = changing > 0 ? $"&Commit {changing}" : "&Commit";
        previewButton.Enabled = commandBox.Text.Length > 0 && !staged;

        // Enter presses Commit only once the current line has been previewed.
        var next = readyToCommit ? commitButton : previewButton;
        DefaultButton = next;
        platform.MarkMainAction(next, readyToCommit ? previewButton : commitButton);

        string hint;
        if (matchesHint is not null)
            hint = matchesHint;
        else if (TypingHint() is { } typing)
            hint = typing;
        else if (!current.IsValid)
            hint = string.Join(" · ", current.Problems);
        else if (staged && !full.IsValid)
            hint = string.Join(" · ", full.Problems);
        else if (commandBox.Text.Length == 0)
            hint = "Type tags to add, -tag to remove, a job number, @date or -@date. Tab completes. Press ? for help.";
        else if (staged && canCommit)
            hint = $"Enter: commit, renaming {Count(changing, "file")}.";
        else if (staged)
            hint = entries.Count == 0 ? "No files yet: add some with \"Add files…\" or by dragging them in." : "Nothing would change.";
        else
            hint = changing > 0 ? $"Enter: preview ({Count(changing, "file")} would change)." : "Enter: preview.";
        hintLabel.Text = Literal(hint);
    }

    /// <summary>Enter, first press: check the whole line. If it's valid, the next Enter commits.</summary>
    private void Preview()
    {
        var full = CommandLine.Parse(commandBox.Text, vocab);
        if (!full.IsValid)
        {
            stagedLine = null;
            current = full;
            commandBox.Focus();
            UpdatePreview();
            UpdateHintAndButtons();
            return;
        }
        stagedLine = commandBox.Text;
        UpdateAll();
    }

    /// <summary>Shows the help, followed by where the lists came from and anything they contained that was ignored.</summary>
    private void ShowHelp() =>
        MessageBox.Show(this, HelpText + "\n\nLISTS\n" + listDetails, "FileTagger help", MessageBoxType.Information);

    // ================================================================ tag buttons

    private List<FileEntry> Included => entries.Where(e => e.Included).ToList();

    /// <summary>Every tag currently on the included files, approved or not.</summary>
    private IEnumerable<string> TagsOnFiles() =>
        Included.SelectMany(e => e.Parsed.Others.Select(t => t.Text)).Distinct(StringComparer.Ordinal);

    /// <summary>The buttons we should have: approved tags, then non-approved ones found on the files.</summary>
    private (List<string> Approved, List<string> Flagged) WantedButtons()
    {
        var flagged = TagsOnFiles()
            .Where(t => !vocab.IsTag(t) && !vocab.IsJob(t) && !TaggedName.IsDateToken(t))
            .ToList();
        return ([.. vocab.TagGroups.SelectMany(g => g.Tags)], flagged);
    }

    /// <summary>Updates each tag button's pressed state, text and tooltip from the pending change.</summary>
    private void SyncTagButtons()
    {
        var (approved, flagged) = WantedButtons();
        if (!tagButtons.Select(b => (string)b.Tag).SequenceEqual(approved.Concat(flagged)))
            RebuildTagButtons(approved, flagged);

        var included = Included;
        int n = included.Count;
        foreach (var button in tagButtons)
        {
            var tag = (string)button.Tag;
            int have = included.Count(e => e.Parsed.Has(tag));
            var op = current.Edit.OpFor(tag);
            int after = op == ChangeOp.Set ? n : op == ChangeOp.Remove ? 0 : have;

            // Pressed = every file will have this tag after the change.
            button.Checked = n > 0 ? after == n : op == ChangeOp.Set;
            button.Text = op switch
            {
                ChangeOp.Set => "+ " + tag,
                ChangeOp.Remove => "− " + tag,
                _ when have > 0 && have < n => $"{tag} ({have}/{n})",
                _ => tag,
            };
        }
        LayoutTagButtons();
    }

    /// <summary>Replaces the buttons when the set of tags changes (new lists, different files).</summary>
    private void RebuildTagButtons(List<string> approved, List<string> flagged)
    {
        var focusedTag = tagButtons.FirstOrDefault(b => b.HasFocus)?.Tag as string;
        var rovingTag = tagButtons.FirstOrDefault(b => b.TabStop)?.Tag as string;

        ClearTagRows();
        foreach (var b in tagButtons) b.Dispose();
        tagButtons.Clear();
        hasFlagged = flagged.Count > 0;

        foreach (var tag in approved) AddTagButton(tag);
        foreach (var tag in flagged) AddTagButton(tag);

        // One tab stop for the whole set ("roving"), so Tab doesn't have to walk through every tag.
        var keep = tagButtons.FirstOrDefault(b => (string)b.Tag == rovingTag) ?? tagButtons.FirstOrDefault();
        foreach (var b in tagButtons) b.TabStop = b == keep;

        LayoutTagButtons();
        tagButtons.FirstOrDefault(b => (string)b.Tag == focusedTag)?.Focus();
    }

    /// <summary>True when some files carry tags that aren't on the approved list (shown under a heading).</summary>
    private bool hasFlagged;

    private void AddTagButton(string tag)
    {
        // ToggleButton is the platform's own toggle (Win32 push-like check box, GtkToggleButton, NSButton).
        var b = new ToggleButton { Text = tag, Tag = tag };
        b.Click += (_, _) => OnTagClicked(tag);
        b.GotFocus += (_, _) => { foreach (var o in tagButtons) o.TabStop = o == b; };
        b.KeyDown += (_, e) => OnTagKeyDown(b, e);
        tagButtons.Add(b);
    }

    /// <summary>Arrow keys move between tag buttons, since only one of them is a Tab stop.</summary>
    private void OnTagKeyDown(ToggleButton b, KeyEventArgs e)
    {
        int step = e.Key switch { Keys.Left or Keys.Up => -1, Keys.Right or Keys.Down => 1, _ => 0 };
        if (step == 0 || e.Modifiers != Keys.None) return;
        int i = tagButtons.IndexOf(b) + step;
        if (i >= 0 && i < tagButtons.Count) tagButtons[i].Focus();
        e.Handled = true;
    }

    /// <summary>Takes every button and the heading out of their rows, so they can be placed again.</summary>
    private void ClearTagRows()
    {
        // Empty every row first, so the buttons and headings are free to go into new rows.
        foreach (var row in tagRows.Items.Select(i => i.Control).OfType<StackLayout>())
            row.Items.Clear();
        tagRows.Items.Clear();
        tagRowsSignature = "";
    }

    /// <summary>
    /// Arranges the buttons left to right in rows that fit the available width (Eto has no
    /// wrapping panel, so this works out the row breaks itself). Each tag category starts with its
    /// own heading, in the order the tags list gives them; tags that aren't approved come last under
    /// theirs. Runs again whenever the tag area changes width.
    /// </summary>
    private void LayoutTagButtons()
    {
        const int gap = 4;
        // Width available inside the scrolling area, leaving room for a vertical scroll bar.
        int avail = tagScroll.Width > 0 ? tagScroll.Width - 24 : 320;
        avail = Math.Max(avail, 100);

        var categoryOf = vocab.TagGroups
            .SelectMany(g => g.Tags.Select(t => (Tag: t, g.Category)))
            .ToDictionary(x => x.Tag, x => x.Category, StringComparer.Ordinal);

        // Work out the lines: a heading (Label) or a row of buttons.
        var lines = new List<object>();
        List<ToggleButton>? row = null;
        string? group = null;
        int x = 0;
        foreach (var b in tagButtons)
        {
            var tag = (string)b.Tag;
            var heading = categoryOf.TryGetValue(tag, out var category) ? (category.Length > 0 ? Heading(category) : null) : flaggedHeading;
            var key = heading?.Text ?? "";
            if (key != group)
            {
                if (heading is not null) lines.Add(heading);
                group = key;
                row = null;
            }
            int w = (int)Math.Ceiling(b.GetPreferredSize().Width);
            if (row is null || (row.Count > 0 && x + w > avail))
            {
                row = [];
                lines.Add(row);
                x = 0;
            }
            row.Add(b);
            x += w + gap;
        }

        // Rebuild only if the layout changed, so resizing doesn't keep re-creating the rows.
        var signature = string.Join("|", lines.Select(l =>
            l is Label h ? "#" + h.Text : string.Join(",", ((List<ToggleButton>)l).Select(b => b.Tag))));
        if (signature == tagRowsSignature) return;

        var focused = tagButtons.FirstOrDefault(b => b.HasFocus);
        ClearTagRows();
        bool first = true;
        foreach (var line in lines)
        {
            if (line is Label heading)
            {
                // A little space above every heading but the first separates the groups.
                tagRows.Items.Add(first ? heading : new StackLayout { Padding = new Padding(0, 6, 0, 0), Items = { heading } });
            }
            else
            {
                var stack = new StackLayout { Orientation = Orientation.Horizontal, Spacing = gap };
                foreach (var b in (List<ToggleButton>)line) stack.Items.Add(b);
                tagRows.Items.Add(stack);
            }
            first = false;
        }
        tagRowsSignature = signature;
        focused?.Focus();
    }

    /// <summary>The heading label for a tag category (text from the tags list, shown as-is).</summary>
    private Label Heading(string category)
    {
        if (!categoryHeadings.TryGetValue(category, out var label))
            categoryHeadings[category] = label = new Label { Text = Literal(category), Font = SystemFonts.Bold() };
        return label;
    }

    /// <summary>
    /// Text for a Label, shown exactly as given. Labels treat "&amp;" as a keyboard-shortcut marker,
    /// so a category like "Client &amp; Status" needs it doubled.
    /// </summary>
    private static string Literal(string text) => text.Replace("&", "&&");

    /// <summary>
    /// Clicking cycles a tag: leave as is → add to all → remove from all → leave as is,
    /// skipping steps that would change nothing. The click edits the command line, which then
    /// updates everything else.
    /// </summary>
    private void OnTagClicked(string tag)
    {
        var included = Included;
        int n = included.Count, have = included.Count(e => e.Parsed.Has(tag));
        bool approved = vocab.IsTag(tag);
        var op = current.Edit.OpFor(tag);

        var next = op switch
        {
            ChangeOp.None when approved && (n == 0 || have < n) => ChangeOp.Set,
            ChangeOp.None => ChangeOp.Remove,               // all files have it, or it's not approved (remove only)
            ChangeOp.Set when have > 0 => ChangeOp.Remove,
            _ => ChangeOp.None,
        };
        SetLine(CommandLine.SetTag(commandBox.Text, tag, next));
    }

    // ================================================================ job and date boxes

    /// <summary>Shows the job number and date option that the command line currently asks for.</summary>
    private void SyncJobAndDate()
    {
        suppressEvents++;
        try
        {
            var edit = current.Edit;
            string jobText = edit.Job switch
            {
                ChangeOp.Set => JobChoice(edit.JobNumber!),
                ChangeOp.Remove => RemoveJobItem,
                _ => "",
            };
            // Don't overwrite a job number the user is still typing in the box itself.
            if (!jobCombo.HasFocus && jobCombo.Text != jobText)
                jobCombo.Text = jobText;

            int dateIndex = edit.Date switch { ChangeOp.Set => 1, ChangeOp.Remove => 2, _ => 0 };
            if (dateDrop.SelectedIndex != dateIndex)
                dateDrop.SelectedIndex = dateIndex;
        }
        finally
        {
            suppressEvents--;
        }
    }

    /// <summary>A job number typed or picked in the box is written into the command line once it's complete.</summary>
    private void OnJobChanged()
    {
        if (suppressEvents > 0) return;
        var text = (jobCombo.Text ?? "").Trim();
        if (text.Length == 0)
            SetLine(CommandLine.SetJob(commandBox.Text, ChangeOp.None, null, vocab));
        else if (text == RemoveJobItem)
            SetLine(CommandLine.SetJob(commandBox.Text, ChangeOp.Remove, null, vocab));
        else if (JobFromBox(text) is { } job)
            SetLine(CommandLine.SetJob(commandBox.Text, ChangeOp.Set, job, vocab));
        // Otherwise it's a partial job number: wait for a complete one.
    }

    /// <summary>
    /// A job as listed in the job box: the show name first, so typing a name finds it
    /// ("Spring Gala – 900636"), or just the number if the list gives no name.
    /// </summary>
    private string JobChoice(string job) =>
        vocab.ShowName(job) is { Length: > 0 } name ? $"{name} – {job}" : job;

    /// <summary>
    /// The job number in the job box's text: either a bare job number, or one of the box's items.
    /// Null while the text is anything else (e.g. still being typed).
    /// </summary>
    private string? JobFromBox(string text)
    {
        if (vocab.IsJob(text)) return text;
        var number = text.Length > 6 ? text[^6..] : "";
        return vocab.IsJob(number) && text == JobChoice(number) ? number : null;
    }

    // ================================================================ command line keys

    /// <summary>The start of the word at the caret, and the part of it before the caret.</summary>
    private (int Start, string Partial) WordAtCaret()
    {
        var text = commandBox.Text;
        int caret = Math.Clamp(commandBox.CaretIndex, 0, text.Length);
        int start = caret;
        while (start > 0 && !char.IsWhiteSpace(text[start - 1]))
            start--;
        return (start, text[start..caret]);
    }

    /// <summary>
    /// Which keys the command box keeps for itself rather than letting the platform use them:
    /// Tab/Shift+Tab only when there's a word to complete (otherwise Tab moves focus as usual),
    /// Esc only when there's text to clear (otherwise it closes the window), and Up/Down for history.
    /// </summary>
    private bool WantsKey(Keys keyData)
    {
        var key = keyData & Keys.KeyMask;
        var mods = keyData & Keys.ModifierMask;
        return key switch
        {
            Keys.Tab when mods == Keys.None => cycle is not null || WordAtCaret().Partial.Length > 0,
            Keys.Tab when mods == Keys.Shift => cycle is not null,
            Keys.Escape when mods == Keys.None => commandBox.Text.Length > 0,
            Keys.Up or Keys.Down when mods == Keys.None => true,
            _ => false,
        };
    }

    private void OnCommandKeyDown(object? sender, KeyEventArgs e)
    {
        if (!WantsKey(e.KeyData))
        {
            // Any other key ends a Tab-completion cycle (Shift alone doesn't, so Shift+Tab can follow).
            if (e.Key != Keys.Shift && e.Key != Keys.LeftShift && e.Key != Keys.RightShift) ResetCompletion();
            return;
        }

        switch (e.Key)
        {
            case Keys.Tab: Complete(e.Shift); break;
            case Keys.Escape: SetLine(""); break;
            case Keys.Up: BrowseHistory(-1); break;
            case Keys.Down: BrowseHistory(1); break;
        }
        e.Handled = true;
    }

    /// <summary>
    /// Tab completion. One match: complete it and add a space. Several: complete as far as they
    /// agree, show them in the hint, and on the next Tab start cycling through them.
    /// </summary>
    private void Complete(bool backwards)
    {
        if (cycle is not null)
        {
            cycleIndex = (cycleIndex + (backwards ? -1 : 1) + cycle.Count) % cycle.Count;
            ReplaceWord(cycleStart, cycleLength, cycle[cycleIndex]);
            cycleLength = cycle[cycleIndex].Length;
            return;
        }

        var (start, partial) = WordAtCaret();
        var (matches, byName) = Suggestions(partial);

        if (matches.Count == 0)
        {
            matchesHint = $"Nothing matches \"{partial}\".";
            UpdateHintAndButtons();
            return;
        }
        if (matches.Count == 1)
        {
            ReplaceWord(start, partial.Length, matches[0] + " ");
            return;
        }

        matchesHint = "Tab: " + DescribeMatches(matches, byName.Count > 0);

        // Typed letters can only be extended while every match starts with them; a show name match doesn't.
        var prefix = byName.Count == 0 ? CommandLine.CommonPrefix(matches) : "";
        if (prefix.Length > partial.Length)
        {
            ReplaceWord(start, partial.Length, prefix);
            UpdateHintAndButtons();
            return;
        }

        cycle = matches;
        cycleIndex = backwards ? matches.Count - 1 : 0;
        cycleStart = start;
        ReplaceWord(start, partial.Length, cycle[cycleIndex]);
        cycleLength = cycle[cycleIndex].Length;
        UpdateHintAndButtons();
    }

    /// <summary>
    /// What Tab would offer for the word being typed: tags, job numbers and @words that start with
    /// it, then job numbers whose show name matches it ("polaris" → 100943).
    /// </summary>
    private (List<string> Matches, List<string> ByName) Suggestions(string partial)
    {
        var matches = CommandLine.Complete(partial, vocab, TagsOnFiles()).ToList();
        var byName = partial.StartsWith('-') || partial.StartsWith('@')
            ? []
            : vocab.FindJobsByName(partial).Where(j => !matches.Contains(j)).ToList();
        matches.AddRange(byName);
        return (matches, byName);
    }

    /// <summary>A list of matches for the hint line; job numbers carry their show names.</summary>
    private string DescribeMatches(IReadOnlyList<string> matches, bool hasNames)
    {
        string Show(string m) => vocab.IsJob(m) && vocab.ShowName(m) is { Length: > 0 } name ? $"{m} ({name})" : m;
        int shown = hasNames ? 6 : 12;
        return string.Join("   ", matches.Take(shown).Select(Show))
            + (matches.Count > shown ? $"   … ({matches.Count} matches)" : "");
    }

    /// <summary>
    /// While a word is being typed, the hint line shows what Tab would do with it, so a show name
    /// visibly "finds" its job number before Tab is pressed. Null when there's nothing to suggest.
    /// </summary>
    private string? TypingHint()
    {
        if (!commandBox.HasFocus) return null;
        var (_, partial) = WordAtCaret();
        if (partial.Length < 2) return null;
        var (matches, byName) = Suggestions(partial);
        matches.Remove(partial);   // already complete: nothing to suggest
        if (matches.Count == 0) return null;
        return matches.Count == 1
            ? $"Tab → {DescribeMatches(matches, byName.Count > 0)}"
            : $"Tab: {DescribeMatches(matches, byName.Count > 0)}";
    }

    private void ReplaceWord(int start, int length, string replacement)
    {
        var text = commandBox.Text;
        completing = true;
        try
        {
            commandBox.Text = text[..start] + replacement + text[(start + length)..];
            commandBox.CaretIndex = start + replacement.Length;
        }
        finally
        {
            completing = false;
        }
        UpdateAll();
    }

    private void ResetCompletion()
    {
        bool hadHint = matchesHint is not null;
        cycle = null;
        matchesHint = null;
        if (hadHint) UpdateHintAndButtons();
    }

    private static string HistoryFile => Path.Combine(AppSettings.Dir, "history.txt");

    private void LoadHistory()
    {
        try
        {
            if (File.Exists(HistoryFile))
                history.AddRange(File.ReadAllLines(HistoryFile).Where(l => l.Trim().Length > 0));
        }
        catch (Exception) { /* history is a convenience; start empty if unreadable */ }
        historyIndex = history.Count;
    }

    /// <summary>Adds a committed line to the history (most recent last, no duplicates, last 100 kept).</summary>
    private void RememberCommand(string line)
    {
        line = line.Trim();
        if (line.Length == 0) return;
        history.Remove(line);
        history.Add(line);
        if (history.Count > 100) history.RemoveRange(0, history.Count - 100);
        historyIndex = history.Count;
        try
        {
            Directory.CreateDirectory(AppSettings.Dir);
            File.WriteAllLines(HistoryFile, history);
        }
        catch (Exception) { /* not worth interrupting the user over */ }
    }

    /// <summary>Up/Down through earlier commands, like a terminal. Down past the newest restores what was being typed.</summary>
    private void BrowseHistory(int step)
    {
        if (history.Count == 0) return;
        if (historyIndex == history.Count)
            historyDraft = commandBox.Text;
        int next = Math.Clamp(historyIndex + step, 0, history.Count);
        if (next == historyIndex) return;
        historyIndex = next;
        suppressEvents++;
        SetLine(historyIndex == history.Count ? historyDraft : history[historyIndex] + " ");
        suppressEvents--;
        UpdateAll();
    }

    // ================================================================ files

    /// <summary>
    /// Adds files to the list (from the command line, Add files…, or drag and drop).
    /// Folders are skipped for now, as are paths that don't exist and files already listed.
    /// </summary>
    private void AddPaths(IEnumerable<string> paths)
    {
        int folders = 0, missing = 0;
        foreach (var raw in paths)
        {
            string full;
            try { full = Path.GetFullPath(raw); }
            catch (Exception) { missing++; continue; }

            if (Directory.Exists(full)) { folders++; continue; }
            if (!File.Exists(full)) { missing++; continue; }
            if (entries.Any(e => string.Equals(e.Path, full, PathComparison))) continue;

            var entry = new FileEntry(full, SafeLastWrite(full));
            entry.Parsed = TaggedName.Parse(entry.Name, vocab);
            entry.Row.Tag = entry;
            entries.Add(entry);
        }
        fileList.SetRows(entries.Select(e => e.Row).ToList());

        if (folders > 0 || missing > 0)
        {
            var parts = new List<string>();
            if (folders > 0) parts.Add($"{Count(folders, "folder")} skipped (only files can be tagged)");
            if (missing > 0) parts.Add($"{Count(missing, "item")} not found");
            Application.Instance.AsyncInvoke(() =>
                MessageBox.Show(this, string.Join("\n", parts), "FileTagger", MessageBoxType.Information));
        }

        UpdateTitle();
        UpdateAll();
    }

    /// <summary>Windows and macOS file names ignore case by default; Linux's don't.</summary>
    private static StringComparison PathComparison =>
        OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    private void BrowseForFiles()
    {
        using var dialog = new OpenFileDialog { MultiSelect = true, Title = "Add files to tag" };
        if (dialog.ShowDialog(this) == DialogResult.Ok)
            AddPaths(dialog.Filenames);
    }

    private void RemoveFiles(List<FileEntry> toRemove)
    {
        foreach (var e in toRemove)
            entries.Remove(e);
        fileList.SetRows(entries.Select(e => e.Row).ToList());
        UpdateTitle();
        UpdateAll();
    }

    private void UpdateTitle() =>
        Title = entries.Count == 0 ? "Edit tags" : $"Edit tags – {Count(entries.Count, "file")}";

    private static DateTime SafeLastWrite(string path)
    {
        try { return File.GetLastWriteTime(path); }
        catch (Exception) { return DateTime.Now; }
    }

    // ================================================================ lists

    private async Task ShowSettingsAsync()
    {
        using var dialog = new SettingsDialog(settings);
        if (dialog.ShowModal(this))
            await RefreshListsAsync();
    }

    /// <summary>Downloads both lists (in parallel) and applies them on the UI thread.</summary>
    private async Task RefreshListsAsync()
    {
        refreshButton.Enabled = false;
        listsLabel.Text = "Updating lists…";
        var tagsTask = ListSource.FetchAsync(ListKind.Tags, settings.TagsUrl);
        var jobsTask = ListSource.FetchAsync(ListKind.Jobs, settings.JobsUrl);
        var tags = await tagsTask;
        var jobs = await jobsTask;
        Application.Instance.Invoke(() =>
        {
            SetVocabulary(tags, jobs);
            refreshButton.Enabled = true;
        });
    }

    /// <summary>Applies freshly loaded lists: re-reads every file name against them and refreshes the screen.</summary>
    private void SetVocabulary(ListSource.Result tags, ListSource.Result jobs)
    {
        vocab = new Vocabulary(tags.Items, jobs.Items);
        // Counts; if a list came back empty, say why right there rather than only in the tooltip.
        static string Part(ListSource.Result r, string noun) =>
            r.Items.Count > 0 ? Count(r.Items.Count, noun)
            : r.Rejected.Count > 0 ? $"0 {noun}s (all {r.Rejected.Count} entries broke the rules; press ? for details)"
            : $"0 {noun}s ({r.Status})";
        listsLabel.Text = $"{Part(tags, "tag")}, {Part(jobs, "job number")}";

        var details = $"Tags: {tags.Status}\nJob numbers: {jobs.Status}";
        var rejected = tags.Rejected.Concat(jobs.Rejected).ToList();
        if (rejected.Count > 0)
            details += "\n\nIgnored: tags may only use a–z, 0–9 and _ (up to 40 characters); job numbers must be exactly 6 digits; " +
                "categories and show names may use letters, digits, spaces and common punctuation:\n"
                + string.Join("\n", rejected.Take(20));
        listDetails = details;

        foreach (var e in entries)
            e.Parsed = TaggedName.Parse(e.Name, vocab);

        suppressEvents++;
        var text = jobCombo.Text;
        // Sorted by what's shown, so shows are listed alphabetically by name.
        jobCombo.DataStore = new[] { RemoveJobItem }
            .Concat(vocab.Jobs.Select(JobChoice).Order(StringComparer.CurrentCultureIgnoreCase)).ToList();
        jobCombo.Text = text;
        suppressEvents--;

        UpdateAll();
    }

    // ================================================================ preview

    /// <summary>Works out every file's new name and fills in the Renamed column.</summary>
    private void UpdatePreview()
    {
        var edit = current.Edit;
        var now = DateTime.Now;
        var newPaths = new HashSet<string>(OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
        foreach (var e in entries)
        {
            e.Problem = null;
            e.NewName = e.Name;
            if (!e.Included || edit.IsEmpty)
                continue;

            e.NewName = TaggedName.Apply(e.Name, edit, vocab, e.LastWrite, now);
            if (e.NewName == e.Name)
                continue;

            // Checks that would make the rename fail or clobber something; such files are skipped.
            var newPath = Path.Combine(Path.GetDirectoryName(e.Path)!, e.NewName);
            if (e.NewName.Length > 255)
                e.Problem = "new name would be too long";
            else if (!newPaths.Add(newPath))
                e.Problem = "another file here would get the same name";
            else if ((File.Exists(newPath) || Directory.Exists(newPath)) && !string.Equals(newPath, e.Path, PathComparison))
                e.Problem = "a file with the new name already exists";
        }

        foreach (var e in entries)
        {
            e.Row.Original = e.Name;
            e.Row.Renamed = RenamedText(e);
        }
        fileList.RefreshRows();
    }

    /// <summary>
    /// What the Renamed column shows: the new name, or a note in brackets saying why there isn't one
    /// (left out, can't be renamed, or the outcome of the last Commit/Undo). Not-approved tags are
    /// listed in the tag area instead.
    /// </summary>
    private static string RenamedText(FileEntry e)
    {
        if (!e.Included) return "(left out)";
        if (e.Problem is not null) return $"(won't rename: {e.Problem})";
        if (e.NewName != e.Name) return e.NewName;
        if (e.Result is not null) return $"({e.Result.ToLowerInvariant()})";
        return "";
    }

    // ================================================================ commit / undo

    /// <summary>
    /// Renames the files. Each file is renamed within its own folder and never over an existing
    /// file; failures are reported per file in the Renamed column and the rest carry on.
    /// </summary>
    private void Commit()
    {
        var full = CommandLine.Parse(commandBox.Text, vocab);
        if (!full.IsValid)
        {
            Preview(); // shows the problems instead
            return;
        }

        // Re-read modified times so a date tag reflects the file as it is now.
        foreach (var e in entries)
            e.LastWrite = SafeLastWrite(e.Path);
        current = full;
        UpdatePreview();

        var todo = entries.Where(e => e.Changes).ToList();
        var blocked = entries.Where(e => e.Included && e.Problem is not null).ToList();
        if (todo.Count == 0)
            return;

        foreach (var e in entries)
            e.Result = null;

        var batch = new List<RenameRecord>();
        int failed = 0;
        foreach (var e in todo)
        {
            var oldPath = e.Path;
            var newPath = Path.Combine(Path.GetDirectoryName(oldPath)!, e.NewName);
            try
            {
                File.Move(oldPath, newPath, overwrite: false);
                batch.Add(new RenameRecord(oldPath, newPath));
                e.Path = newPath;
                e.Result = "Renamed";
                Log("rename", oldPath, newPath);
            }
            catch (Exception ex)
            {
                failed++;
                e.Result = "Not renamed: " + Explain(ex);
            }
        }
        foreach (var e in blocked)
            e.Result = "Not renamed: " + e.Problem;

        lastBatch = batch;
        undoButton.Enabled = batch.Count > 0;

        int notDone = failed + blocked.Count;
        var summary = $"{full.Edit.Describe()}. Renamed {Count(batch.Count, "file")}";
        if (notDone > 0) summary += $"; {notDone} not renamed (see the Renamed column)";
        SetLastOperation(summary + ".");

        RememberCommand(commandBox.Text);
        foreach (var e in entries)
            e.Parsed = TaggedName.Parse(e.Name, vocab);
        stagedLine = null;
        SetLine("");
        commandBox.Focus();
        hintLabel.Text = "Done. Type the next change, or Undo.";
    }

    /// <summary>Puts back the names from the last Commit, newest first.</summary>
    private void UndoLast()
    {
        if (lastBatch.Count == 0) return;
        foreach (var e in entries)
            e.Result = null;

        int restored = 0, failed = 0;
        foreach (var r in Enumerable.Reverse(lastBatch))
        {
            var entry = entries.FirstOrDefault(e => string.Equals(e.Path, r.NewPath, PathComparison));
            try
            {
                File.Move(r.NewPath, r.OldPath, overwrite: false);
                restored++;
                Log("undo", r.NewPath, r.OldPath);
                if (entry is not null)
                {
                    entry.Path = r.OldPath;
                    entry.Result = "Name put back";
                }
            }
            catch (Exception ex)
            {
                failed++;
                if (entry is not null)
                    entry.Result = "Couldn't put name back: " + Explain(ex);
            }
        }

        var summary = $"Undo: put back {Count(restored, "file name")}";
        if (failed > 0) summary += $"; {failed} couldn't be put back (see the Renamed column)";
        SetLastOperation(summary + ".");
        lastBatch = [];
        undoButton.Enabled = false;

        foreach (var e in entries)
            e.Parsed = TaggedName.Parse(e.Name, vocab);
        UpdateAll();
        commandBox.Focus();
    }

    private void SetLastOperation(string text) =>
        lastOpLabel.Text = Literal($"{DateTime.Now.ToString("t", CultureInfo.CurrentCulture)} – {text}");

    /// <summary>Plain-English reasons for the common ways a rename fails.</summary>
    private static string Explain(Exception ex) => ex switch
    {
        UnauthorizedAccessException => "you don't have permission to rename it",
        FileNotFoundException or DirectoryNotFoundException => "it no longer exists",
        PathTooLongException => "the full path would be too long",
        IOException io when OperatingSystem.IsWindows() && (io.HResult & 0xFFFF) is 32 or 33 => "it's open in another program",
        IOException io when OperatingSystem.IsWindows() && (io.HResult & 0xFFFF) is 80 or 183 => "a file with that name already exists",
        IOException when !OperatingSystem.IsWindows() && ex.Message.Contains("exists", StringComparison.OrdinalIgnoreCase) => "a file with that name already exists",
        _ => ex.Message,
    };

    /// <summary>Every rename and undo is appended to rename-log.tsv in the settings folder, as a safety net.</summary>
    private static void Log(string action, string from, string to)
    {
        try
        {
            Directory.CreateDirectory(AppSettings.Dir);
            File.AppendAllText(Path.Combine(AppSettings.Dir, "rename-log.tsv"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\t{action}\t{from}\t{to}{Environment.NewLine}");
        }
        catch (Exception) { /* logging must never block a rename */ }
    }

    private static string Count(int n, string noun) => $"{n} {noun}{(n == 1 ? "" : "s")}";
}
