using System.Globalization;
using System.Media;
using FileTagger.Core;

namespace FileTagger;

/// <summary>
/// Command line across the top (for power users) and tag toggle buttons on the left (for everyone).
/// Both edit the same thing: the text in the command line is the pending change, and clicking a
/// button writes into it. On the right, files show their current name, their name after the
/// change, and notes. Enter previews; Enter again commits. "Last operation" says what was last
/// done, and Undo reverses it.
/// </summary>
internal sealed class MainForm : Form
{
    private sealed class FileEntry(string path, DateTime lastWrite)
    {
        public string Path { get; set; } = path;
        public string Name => System.IO.Path.GetFileName(Path);
        public DateTime LastWrite { get; set; } = lastWrite;
        public TaggedName Parsed { get; set; } = null!;
        public string NewName { get; set; } = "";
        public string? Problem { get; set; }   // prevents this file from being renamed
        public string? Result { get; set; }    // outcome of the last Commit/Undo
        public ListViewItem Item { get; set; } = null!;
        public bool Changes => NewName != Name && Problem is null;
    }

    private sealed record RenameRecord(string OldPath, string NewPath);

    private const string RemoveJobItem = "(remove job number)";
    private static readonly string[] DateItems = ["Leave as is", "Add or update (from last modified)", "Remove"];

    private const string SyntaxHelp =
        "Type what you want to change, separated by spaces:\n\n" +
        "  render      add the tag (files that already have it are left alone)\n" +
        "  -render     remove the tag\n" +
        "  24-117      set the job number\n" +
        "  -@job       remove the job number\n" +
        "  @date       add or update the date (from the file's last-modified time)\n" +
        "  -@date      remove the date\n\n" +
        "Tab completes a word; press it again to cycle through matches.\n" +
        "Enter shows the preview, then Enter again commits.\n" +
        "Up/Down: earlier commands.   Esc: clear the line.";

    private readonly AppSettings settings;
    private Vocabulary vocab = Vocabulary.Empty;
    private readonly List<FileEntry> entries = [];
    private List<RenameRecord> lastBatch = [];
    private CommandResult current = new(TagEdit.None, []);
    private string? stagedLine;   // the line as it was when last previewed with Enter
    private int suppressEvents;
    private bool refreshPending;

    // Tab completion state
    private IReadOnlyList<string>? cycle;
    private int cycleIndex, cycleStart, cycleLength;
    private string? matchesHint;
    private bool completing;

    // Command history
    private readonly List<string> history = [];
    private int historyIndex;
    private string historyDraft = "";

    // ---- Controls, in tab order
    private readonly Label prompt = Ui.Label(">", anchorLeft: true);
    private readonly CommandBox commandBox = new() { Dock = DockStyle.Fill };
    private readonly Label hintLabel = Ui.Label("");
    private readonly FlowLayoutPanel tagPanel = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(2) };
    private readonly List<CheckBox> tagButtons = [];
    private readonly Label flaggedHeading = Ui.Label("Not approved, found on these files:");
    private readonly ComboBox jobCombo = new()
    {
        Dock = DockStyle.Fill,
        DropDownStyle = ComboBoxStyle.DropDown,
        AutoCompleteMode = AutoCompleteMode.SuggestAppend,
        AutoCompleteSource = AutoCompleteSource.ListItems,
    };
    private readonly ComboBox dateCombo = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Button previewButton = Ui.Button("&Preview");
    private readonly Button commitButton = Ui.Button("&Commit");
    private readonly ListView fileList = Ui.DetailsList(checkBoxes: true);
    private readonly Button addFilesButton = Ui.Button("Add f&iles…");
    private readonly Button removeFilesButton = Ui.Button("Remove from &list");
    private readonly Button clearButton = Ui.Button("Clear li&st");
    private readonly Label listsLabel = Ui.Label("", anchorLeft: true);
    private readonly Button refreshButton = Ui.Button("Re&fresh lists");
    private readonly Button settingsButton = Ui.Button("S&ettings…");
    private readonly Label lastOpLabel = Ui.Label("None yet.");
    private readonly Button undoButton = Ui.Button("&Undo");
    private readonly Button closeButton = Ui.Button("Close");

    private readonly ToolTip toolTip = new() { AutoPopDelay = 30_000 };

    public MainForm(AppSettings settings, IReadOnlyList<string> initialPaths)
    {
        this.settings = settings;
        LoadHistory();
        BuildLayout();
        WireEvents();

        // Lists from the last download are used straight away; fresh copies load once the window is up.
        SetVocabulary(ListSource.LoadCached("tags"), ListSource.LoadCached("jobs"));
        AddPaths(initialPaths);
    }

    // ================================================================== layout

    private void BuildLayout()
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        Text = "Edit tags";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1180, 700);
        MinimumSize = new Size(860, 540);
        CancelButton = closeButton;
        closeButton.DialogResult = DialogResult.Cancel;
        try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!); } catch (Exception) { }

        var mono = MonospaceFont();
        commandBox.Font = mono;
        prompt.Font = mono;

        int tab = 0;
        T(root());

        ResumeLayout(false);
        PerformLayout();

        // Sets TabIndex in creation order: the order controls are built below is the tab order.
        Control T(Control c) { c.TabIndex = tab++; return c; }

        TableLayoutPanel root()
        {
            var r = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Padding = new Padding(8) };
            r.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34));
            r.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 66));
            r.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            r.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            r.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(r);

            // ---- 1. Command line (top, full width)
            var cmd = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0, 0, 0, 6) };
            cmd.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            cmd.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            T(cmd);
            r.Controls.Add(cmd, 0, 0);
            r.SetColumnSpan(cmd, 2);
            cmd.Controls.Add(T(prompt), 0, 0);
            cmd.Controls.Add(T(commandBox), 1, 0);
            hintLabel.AutoSize = false;
            hintLabel.Dock = DockStyle.Fill;
            hintLabel.Height = FontHeight * 2 + 4;
            cmd.Controls.Add(hintLabel, 1, 1);
            toolTip.SetToolTip(commandBox, SyntaxHelp);
            toolTip.SetToolTip(hintLabel, SyntaxHelp);

            // ---- 2. Left: tags, job, date, preview/commit
            var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = new Padding(0, 0, 6, 0) };
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            T(left);
            r.Controls.Add(left, 0, 1);

            var tagGroup = T(Ui.Group("&Tags", autoSize: false));
            tagGroup.Controls.Add(T(tagPanel));
            left.Controls.Add(tagGroup);
            toolTip.SetToolTip(tagPanel,
                "Click a tag to add it to all files; click again to remove it from all; once more to leave it as is.\n" +
                "Arrow keys move between tags, Space clicks.");

            var jobGroup = T(Ui.Group("&Job number"));
            jobGroup.Controls.Add(T(jobCombo));
            left.Controls.Add(jobGroup);

            var dateGroup = T(Ui.Group("&Date"));
            dateCombo.Items.AddRange(DateItems);
            dateCombo.SelectedIndex = 0;
            dateGroup.Controls.Add(T(dateCombo));
            left.Controls.Add(dateGroup);

            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.RightToLeft, Margin = new Padding(0, 4, 0, 0) };
            T(actions);
            // RightToLeft flow: add in reverse so Preview sits left of Commit, but tab order stays Preview → Commit.
            actions.Controls.Add(commitButton);
            actions.Controls.Add(previewButton);
            T(previewButton);
            T(commitButton);
            left.Controls.Add(actions);

            // ---- 3. Right: files (Original | Renamed | Notes), file and list buttons
            var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(6, 0, 0, 0) };
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            T(right);
            r.Controls.Add(right, 1, 1);

            fileList.Columns.Add("Original");
            fileList.Columns.Add("Renamed");
            fileList.Columns.Add("Notes");
            fileList.AllowDrop = true;
            right.Controls.Add(T(fileList));
            toolTip.SetToolTip(fileList, "Untick a file to leave it out. You can also drag files here.");

            var fileButtons = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, Margin = Padding.Empty };
            T(fileButtons);
            fileButtons.Controls.Add(T(addFilesButton));
            fileButtons.Controls.Add(T(removeFilesButton));
            fileButtons.Controls.Add(T(clearButton));
            fileButtons.Controls.Add(listsLabel);
            listsLabel.Margin = new Padding(16, 8, 3, 3);
            fileButtons.Controls.Add(T(refreshButton));
            fileButtons.Controls.Add(T(settingsButton));
            right.Controls.Add(fileButtons);

            // ---- 4. Bottom: last operation, undo, close
            var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0, 6, 0, 0) };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            T(bottom);
            r.Controls.Add(bottom, 0, 2);
            r.SetColumnSpan(bottom, 2);

            var lastGroup = T(Ui.Group("Last operation"));
            lastOpLabel.AutoSize = false;
            lastOpLabel.Dock = DockStyle.Fill;
            lastOpLabel.Height = FontHeight * 2 + 4;
            lastGroup.Controls.Add(lastOpLabel);
            bottom.Controls.Add(lastGroup, 0, 0);

            var endButtons = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Anchor = AnchorStyles.Bottom | AnchorStyles.Right, WrapContents = false };
            T(endButtons);
            endButtons.Controls.Add(T(undoButton));
            endButtons.Controls.Add(T(closeButton));
            bottom.Controls.Add(endButtons, 1, 0);

            undoButton.Enabled = false;
            toolTip.SetToolTip(undoButton, "Put back the names from the last Commit.");
            return r;
        }
    }

    /// <summary>Consolas if installed (every Windows since Vista), otherwise the system's monospace font.</summary>
    private Font MonospaceFont()
    {
        float size = Font.SizeInPoints + 2;
        using var installed = new System.Drawing.Text.InstalledFontCollection();
        return installed.Families.Any(f => f.Name == "Consolas")
            ? new Font("Consolas", size)
            : new Font(FontFamily.GenericMonospace, size);
    }

    private void WireEvents()
    {
        commandBox.WantsTab = WantsTab;
        commandBox.KeyDown += OnCommandKeyDown;
        commandBox.TextChanged += (_, _) =>
        {
            if (!completing) ResetCompletion();
            if (suppressEvents == 0) historyIndex = history.Count;
            UpdateAll();
        };
        // The word under the caret counts as "still typing" only while the box has focus.
        commandBox.Leave += (_, _) => UpdateAll();
        commandBox.Click += (_, _) => UpdateAll();

        jobCombo.TextChanged += (_, _) => OnJobChanged();
        jobCombo.SelectedIndexChanged += (_, _) => OnJobChanged();
        dateCombo.SelectedIndexChanged += (_, _) =>
        {
            if (suppressEvents > 0) return;
            var op = dateCombo.SelectedIndex switch { 1 => ChangeOp.Set, 2 => ChangeOp.Remove, _ => ChangeOp.None };
            SetLine(CommandLine.SetDate(commandBox.Text, op));
        };

        previewButton.Click += (_, _) => Preview();
        commitButton.Click += (_, _) => Commit();

        fileList.ItemChecked += (_, _) =>
        {
            // Fires once per item when the list is first created, so coalesce into one refresh.
            if (suppressEvents > 0 || refreshPending || !IsHandleCreated) return;
            refreshPending = true;
            BeginInvoke(() => { refreshPending = false; UpdateAll(); });
        };
        fileList.Resize += (_, _) => SizeFileColumns();
        fileList.DragEnter += (_, e) =>
            e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        fileList.DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] dropped)
                AddPaths(dropped);
        };

        addFilesButton.Click += (_, _) => BrowseForFiles();
        removeFilesButton.Click += (_, _) => RemoveFiles(fileList.SelectedItems.Cast<ListViewItem>().Select(i => (FileEntry)i.Tag!).ToList());
        clearButton.Click += (_, _) => RemoveFiles(entries.ToList());
        refreshButton.Click += async (_, _) => await RefreshListsAsync();
        settingsButton.Click += async (_, _) => await ShowSettingsAsync();
        undoButton.Click += (_, _) => UndoLast();
        closeButton.Click += (_, _) => Close();
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        SizeFileColumns();
        ActiveControl = commandBox;
        SingleInstance.Listen(ReceivePaths);
        if (string.IsNullOrWhiteSpace(settings.TagsUrl) && string.IsNullOrWhiteSpace(settings.JobsUrl))
            await ShowSettingsAsync();
        else
            await RefreshListsAsync();
    }

    private void SizeFileColumns()
    {
        int w = fileList.ClientSize.Width - SystemInformation.VerticalScrollBarWidth;
        if (w <= 0) return;
        fileList.Columns[0].Width = (int)(w * 0.38);
        fileList.Columns[1].Width = (int)(w * 0.38);
        fileList.Columns[2].Width = w - fileList.Columns[0].Width - fileList.Columns[1].Width;
    }

    // ================================================================== the one update path

    private void SetLine(string line)
    {
        commandBox.Text = line;
        commandBox.SelectionStart = line.Length;
    }

    /// <summary>
    /// Everything on screen follows from the command line: parse it, then refresh the tag buttons,
    /// job and date boxes, file preview, hint and buttons.
    /// </summary>
    private void UpdateAll()
    {
        if (suppressEvents > 0) return;
        var line = commandBox.Text;
        bool staged = stagedLine == line;
        int caret = commandBox.Focused && !staged ? commandBox.SelectionStart : -1;
        current = CommandLine.Parse(line, vocab, caret);

        SyncTagButtons();
        SyncJobAndDate();
        UpdatePreview();
        UpdateHintAndButtons();
    }

    private void UpdateHintAndButtons()
    {
        var full = CommandLine.Parse(commandBox.Text, vocab);
        int changing = entries.Count(e => e.Changes);
        bool staged = stagedLine == commandBox.Text;
        bool canCommit = full.IsValid && changing > 0;

        commitButton.Enabled = canCommit;
        commitButton.Text = changing > 0 ? $"&Commit {changing}" : "&Commit";
        previewButton.Enabled = commandBox.TextLength > 0;

        // The default button (Enter) is Commit only once the current line has been previewed.
        AcceptButton = staged && canCommit ? commitButton : previewButton;

        string hint;
        if (matchesHint is not null)
            hint = matchesHint;
        else if (!current.IsValid)
            hint = string.Join(" · ", current.Problems);
        else if (staged && !full.IsValid)
            hint = string.Join(" · ", full.Problems);
        else if (commandBox.TextLength == 0)
            hint = "Type tags to add, -tag to remove, a job number, @date or -@date. Tab completes. Hover for help.";
        else if (staged && canCommit)
            hint = $"Enter: commit, renaming {Count(changing, "file")}.";
        else if (staged)
            hint = entries.Count == 0 ? "No files yet: add some with \"Add files…\" or by dragging them in." : "Nothing would change.";
        else
            hint = changing > 0 ? $"Enter: preview ({Count(changing, "file")} would change)." : "Enter: preview.";
        hintLabel.Text = hint;
    }

    private void Preview()
    {
        var full = CommandLine.Parse(commandBox.Text, vocab);
        if (!full.IsValid)
        {
            stagedLine = null;
            current = full;
            SystemSounds.Beep.Play();
            commandBox.Focus();
            UpdatePreview();
            UpdateHintAndButtons();
            return;
        }
        stagedLine = commandBox.Text;
        UpdateAll();
    }

    // ================================================================== tag buttons

    private List<FileEntry> Included => entries.Where(e => e.Item.Checked).ToList();

    private IEnumerable<string> TagsOnFiles() =>
        Included.SelectMany(e => e.Parsed.Others.Select(t => t.Text)).Distinct(StringComparer.Ordinal);

    /// <summary>Approved tags, then non-approved ones found on the files.</summary>
    private (List<string> Approved, List<string> Flagged) WantedButtons()
    {
        var flagged = TagsOnFiles()
            .Where(t => !vocab.IsTag(t) && !vocab.IsJob(t) && !TaggedName.IsDateToken(t))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return ([.. vocab.Tags], flagged);
    }

    private void SyncTagButtons()
    {
        var (approved, flagged) = WantedButtons();
        var wanted = approved.Concat(flagged).ToList();
        if (!tagButtons.Select(b => (string)b.Tag!).SequenceEqual(wanted))
            RebuildTagButtons(approved, flagged);

        var included = Included;
        int n = included.Count;
        foreach (var button in tagButtons)
        {
            var tag = (string)button.Tag!;
            int have = included.Count(e => e.Parsed.Has(tag));
            var op = current.Edit.OpFor(tag);
            int after = op == ChangeOp.Set ? n : op == ChangeOp.Remove ? 0 : have;

            button.Checked = n > 0 ? after == n : op == ChangeOp.Set;
            button.Text = op switch
            {
                ChangeOp.Set => "+ " + tag,
                ChangeOp.Remove => "− " + tag,
                _ when have > 0 && have < n => $"{tag} ({have}/{n})",
                _ => tag,
            };
            toolTip.SetToolTip(button, op switch
            {
                ChangeOp.Set => $"Will be added to every file that doesn't have it. Click to remove it from all files instead.",
                ChangeOp.Remove => $"Will be removed from all files. Click to leave it as is.",
                _ when have == 0 => $"No files have \"{tag}\". Click to add it.",
                _ when have == n => $"All files have \"{tag}\". Click to remove it.",
                _ => $"{have} of {n} files have \"{tag}\". Click to add it to all.",
            });
        }
    }

    private void RebuildTagButtons(List<string> approved, List<string> flagged)
    {
        var focusedTag = tagButtons.FirstOrDefault(b => b.Focused)?.Tag as string;
        var rovingTag = tagButtons.FirstOrDefault(b => b.TabStop)?.Tag as string;

        tagPanel.SuspendLayout();
        foreach (var b in tagButtons) { tagPanel.Controls.Remove(b); b.Dispose(); }
        tagButtons.Clear();
        tagPanel.Controls.Remove(flaggedHeading);

        foreach (var tag in approved)
            AddTagButton(tag);
        if (flagged.Count > 0)
        {
            if (tagButtons.Count > 0)
                tagPanel.SetFlowBreak(tagButtons[^1], true);
            tagPanel.Controls.Add(flaggedHeading);
            tagPanel.SetFlowBreak(flaggedHeading, true);
            foreach (var tag in flagged)
                AddTagButton(tag);
        }
        tagPanel.ResumeLayout();

        // One tab stop for the whole set ("roving"); arrow keys move between buttons.
        var keep = tagButtons.FirstOrDefault(b => (string)b.Tag! == rovingTag) ?? tagButtons.FirstOrDefault();
        if (keep is not null) keep.TabStop = true;
        tagButtons.FirstOrDefault(b => (string)b.Tag! == focusedTag)?.Focus();
    }

    private void AddTagButton(string tag)
    {
        var b = new CheckBox
        {
            Tag = tag,
            Text = tag,
            Appearance = Appearance.Button,   // Win32 BS_PUSHLIKE: a real toggle button
            FlatStyle = FlatStyle.System,
            AutoCheck = false,                // state comes from the command line
            AutoSize = true,
            TabStop = false,
            Margin = new Padding(2),
        };
        b.Click += (_, _) => OnTagClicked(tag);
        b.Enter += (_, _) => { foreach (var o in tagButtons) o.TabStop = o == b; };
        tagButtons.Add(b);
        tagPanel.Controls.Add(b);
    }

    /// <summary>Cycles a tag: leave as is → add to all → remove from all → leave as is, skipping steps that change nothing.</summary>
    private void OnTagClicked(string tag)
    {
        var included = Included;
        int n = included.Count, have = included.Count(e => e.Parsed.Has(tag));
        bool approved = vocab.IsTag(tag);
        var op = current.Edit.OpFor(tag);

        var next = op switch
        {
            ChangeOp.None when approved && (n == 0 || have < n) => ChangeOp.Set,
            ChangeOp.None => ChangeOp.Remove,
            ChangeOp.Set when have > 0 => ChangeOp.Remove,
            _ => ChangeOp.None,
        };
        SetLine(CommandLine.SetTag(commandBox.Text, tag, next));
    }

    // ================================================================== job and date boxes

    private void SyncJobAndDate()
    {
        suppressEvents++;
        try
        {
            var edit = current.Edit;
            string jobText = edit.Job switch
            {
                ChangeOp.Set => edit.JobNumber!,
                ChangeOp.Remove => RemoveJobItem,
                _ => "",
            };
            // Don't overwrite a job number the user is still typing in the box.
            if (!jobCombo.Focused && jobCombo.Text != jobText)
                jobCombo.Text = jobText;

            int dateIndex = edit.Date switch { ChangeOp.Set => 1, ChangeOp.Remove => 2, _ => 0 };
            if (dateCombo.SelectedIndex != dateIndex)
                dateCombo.SelectedIndex = dateIndex;
        }
        finally
        {
            suppressEvents--;
        }
    }

    private void OnJobChanged()
    {
        if (suppressEvents > 0) return;
        var text = jobCombo.Text.Trim();
        if (text.Length == 0)
            SetLine(CommandLine.SetJob(commandBox.Text, ChangeOp.None, null, vocab));
        else if (text == RemoveJobItem)
            SetLine(CommandLine.SetJob(commandBox.Text, ChangeOp.Remove, null, vocab));
        else if (vocab.IsJob(text))
            SetLine(CommandLine.SetJob(commandBox.Text, ChangeOp.Set, text, vocab));
        // Otherwise it's a partial job number; wait for a complete one.
    }

    // ================================================================== command line keys

    private (int Start, string Partial) WordAtCaret()
    {
        var text = commandBox.Text;
        int caret = commandBox.SelectionStart;
        int start = caret;
        while (start > 0 && !char.IsWhiteSpace(text[start - 1]))
            start--;
        return (start, text[start..caret]);
    }

    private bool WantsTab(bool shift) => cycle is not null || (!shift && WordAtCaret().Partial.Length > 0);

    private void OnCommandKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Tab:
                Complete(e.Shift);
                e.Handled = e.SuppressKeyPress = true;
                return;
            case Keys.Escape:
                SetLine("");
                e.Handled = e.SuppressKeyPress = true;
                return;
            case Keys.Up:
            case Keys.Down:
                BrowseHistory(e.KeyCode == Keys.Up ? -1 : 1);
                e.Handled = e.SuppressKeyPress = true;
                return;
            case Keys.ShiftKey:
                return;
            default:
                ResetCompletion();
                return;
        }
    }

    private void Complete(bool shift)
    {
        if (cycle is not null)
        {
            cycleIndex = (cycleIndex + (shift ? -1 : 1) + cycle.Count) % cycle.Count;
            ReplaceWord(cycleStart, cycleLength, cycle[cycleIndex]);
            cycleLength = cycle[cycleIndex].Length;
            return;
        }

        var (start, partial) = WordAtCaret();
        var matches = CommandLine.Complete(partial, vocab, TagsOnFiles());
        if (matches.Count == 0)
        {
            SystemSounds.Beep.Play();
            return;
        }
        if (matches.Count == 1)
        {
            ReplaceWord(start, partial.Length, matches[0] + " ");
            return;
        }

        matchesHint = "Tab: " + string.Join("  ", matches.Take(12)) + (matches.Count > 12 ? $"  … ({matches.Count} matches)" : "");
        var prefix = CommandLine.CommonPrefix(matches);
        if (prefix.Length > partial.Length)
        {
            ReplaceWord(start, partial.Length, prefix);
            UpdateHintAndButtons();
            return;
        }

        cycle = matches;
        cycleIndex = shift ? matches.Count - 1 : 0;
        cycleStart = start;
        ReplaceWord(start, partial.Length, cycle[cycleIndex]);
        cycleLength = cycle[cycleIndex].Length;
        UpdateHintAndButtons();
    }

    private void ReplaceWord(int start, int length, string replacement)
    {
        var text = commandBox.Text;
        completing = true;
        try
        {
            commandBox.Text = text[..start] + replacement + text[(start + length)..];
            commandBox.SelectionStart = start + replacement.Length;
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
        catch (Exception) { }
        historyIndex = history.Count;
    }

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
        catch (Exception) { }
    }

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

    // ================================================================== files

    private void ReceivePaths(IReadOnlyList<string> paths)
    {
        if (IsDisposed) return;
        try
        {
            BeginInvoke(() =>
            {
                AddPaths(paths);
                if (WindowState == FormWindowState.Minimized)
                    WindowState = FormWindowState.Normal;
                Activate();
            });
        }
        catch (Exception) { /* window closing */ }
    }

    private void AddPaths(IEnumerable<string> paths)
    {
        int folders = 0, missing = 0;
        var added = new List<FileEntry>();
        foreach (var raw in paths)
        {
            string full;
            try { full = Path.GetFullPath(raw); }
            catch (Exception) { missing++; continue; }

            if (Directory.Exists(full)) { folders++; continue; }
            if (!File.Exists(full)) { missing++; continue; }
            if (entries.Any(e => string.Equals(e.Path, full, StringComparison.OrdinalIgnoreCase))) continue;

            var entry = new FileEntry(full, SafeLastWrite(full));
            entry.Parsed = TaggedName.Parse(entry.Name, vocab);
            entries.Add(entry);
            added.Add(entry);
        }

        suppressEvents++;
        fileList.BeginUpdate();
        foreach (var entry in added)
        {
            entry.Item = new ListViewItem([entry.Name, "", ""]) { Checked = true, Tag = entry };
            fileList.Items.Add(entry.Item);
        }
        fileList.EndUpdate();
        suppressEvents--;

        if (folders > 0 || missing > 0)
        {
            var parts = new List<string>();
            if (folders > 0) parts.Add($"{Count(folders, "folder")} skipped (only files can be tagged)");
            if (missing > 0) parts.Add($"{Count(missing, "item")} not found");
            MessageBox.Show(this, string.Join("\n", parts), "FileTagger", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        UpdateTitle();
        UpdateAll();
    }

    private void BrowseForFiles()
    {
        using var dialog = new OpenFileDialog { Multiselect = true, Title = "Add files to tag" };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            AddPaths(dialog.FileNames);
    }

    private void RemoveFiles(List<FileEntry> toRemove)
    {
        suppressEvents++;
        fileList.BeginUpdate();
        foreach (var e in toRemove)
        {
            fileList.Items.Remove(e.Item);
            entries.Remove(e);
        }
        fileList.EndUpdate();
        suppressEvents--;
        UpdateTitle();
        UpdateAll();
    }

    private void UpdateTitle() =>
        Text = entries.Count == 0 ? "Edit tags" : $"Edit tags – {Count(entries.Count, "file")}";

    private static DateTime SafeLastWrite(string path)
    {
        try { return File.GetLastWriteTime(path); }
        catch (Exception) { return DateTime.Now; }
    }

    // ================================================================== lists

    private async Task ShowSettingsAsync()
    {
        using var dialog = new SettingsForm(settings);
        if (dialog.ShowDialog(this) == DialogResult.OK)
            await RefreshListsAsync();
    }

    private async Task RefreshListsAsync()
    {
        refreshButton.Enabled = false;
        listsLabel.Text = "Updating lists…";
        var tagsTask = ListSource.FetchAsync("tags", settings.TagsUrl);
        var jobsTask = ListSource.FetchAsync("jobs", settings.JobsUrl);
        SetVocabulary(await tagsTask, await jobsTask);
        refreshButton.Enabled = true;
    }

    private void SetVocabulary(ListSource.Result tags, ListSource.Result jobs)
    {
        vocab = new Vocabulary(tags.Items, jobs.Items);
        listsLabel.Text = $"{Count(tags.Items.Count, "tag")}, {Count(jobs.Items.Count, "job number")}";

        var details = $"Tags: {tags.Status}\nJob numbers: {jobs.Status}";
        var rejected = tags.Rejected.Concat(jobs.Rejected).ToList();
        if (rejected.Count > 0)
            details += "\n\nIgnored because they can't be used as a tag (spaces, characters Windows forbids, \"--\", or a date):\n"
                + string.Join("\n", rejected.Take(20));
        toolTip.SetToolTip(listsLabel, details);
        toolTip.SetToolTip(refreshButton, details);

        foreach (var e in entries)
            e.Parsed = TaggedName.Parse(e.Name, vocab);

        suppressEvents++;
        var text = jobCombo.Text;
        jobCombo.BeginUpdate();
        jobCombo.Items.Clear();
        jobCombo.Items.Add(RemoveJobItem);
        jobCombo.Items.AddRange([.. vocab.Jobs]);
        jobCombo.EndUpdate();
        jobCombo.Text = text;
        suppressEvents--;

        UpdateAll();
    }

    // ================================================================== preview

    /// <summary>Works out every file's new name and fills in the Renamed and Notes columns.</summary>
    private void UpdatePreview()
    {
        var edit = current.Edit;
        var now = DateTime.Now;
        var newPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in entries)
        {
            e.Problem = null;
            e.NewName = e.Name;
            if (!e.Item.Checked || edit.IsEmpty)
                continue;

            e.NewName = TaggedName.Apply(e.Name, edit, vocab, e.LastWrite, now);
            if (e.NewName == e.Name)
                continue;

            var newPath = Path.Combine(Path.GetDirectoryName(e.Path)!, e.NewName);
            if (e.NewName.Length > 255)
                e.Problem = "new name would be too long";
            else if (!newPaths.Add(newPath))
                e.Problem = "another file here would get the same name";
            else if ((File.Exists(newPath) || Directory.Exists(newPath))
                     && !string.Equals(newPath, e.Path, StringComparison.OrdinalIgnoreCase))
                e.Problem = "a file with the new name already exists";
        }

        fileList.BeginUpdate();
        foreach (var e in entries)
        {
            e.Item.SubItems[0].Text = e.Name;
            e.Item.SubItems[1].Text = e.NewName != e.Name ? e.NewName : "";
            e.Item.SubItems[2].Text = NotesFor(e);
        }
        fileList.EndUpdate();
    }

    private string NotesFor(FileEntry e)
    {
        var notes = new List<string>();
        if (!e.Item.Checked)
            notes.Add("Left out");
        else if (e.Problem is not null)
            notes.Add("Won't rename: " + e.Problem);
        else if (e.NewName == e.Name && e.Result is not null)
            notes.Add(e.Result);

        // Flags describe the name the file will end up with.
        var shown = e.Changes ? TaggedName.Parse(e.NewName, vocab) : e.Parsed;
        foreach (var group in shown.Flagged.GroupBy(t => t.Flag))
        {
            var label = group.Key switch
            {
                TaggedName.FlagExtraDate => "Extra date",
                TaggedName.FlagExtraJob => "Extra job number",
                _ => "Not approved",
            };
            notes.Add($"{label}: {string.Join(", ", group.Select(t => t.Text))}");
        }
        return string.Join(" · ", notes);
    }

    // ================================================================== commit / undo

    private void Commit()
    {
        var full = CommandLine.Parse(commandBox.Text, vocab);
        if (!full.IsValid)
        {
            Preview(); // shows the problems
            return;
        }

        // Re-read modified times so a date tag reflects the file as it is now.
        foreach (var e in entries)
            e.LastWrite = SafeLastWrite(e.Path);
        current = full;
        UpdatePreview();

        var todo = entries.Where(e => e.Changes).ToList();
        var blocked = entries.Where(e => e.Item.Checked && e.Problem is not null).ToList();
        if (todo.Count == 0)
            return;

        foreach (var e in entries)
            e.Result = null;

        var batch = new List<RenameRecord>();
        int failed = 0;
        UseWaitCursor = true;
        try
        {
            foreach (var e in todo)
            {
                var oldPath = e.Path;
                var newPath = Path.Combine(Path.GetDirectoryName(oldPath)!, e.NewName);
                try
                {
                    File.Move(oldPath, newPath);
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
        }
        finally
        {
            UseWaitCursor = false;
        }
        foreach (var e in blocked)
            e.Result = "Not renamed: " + e.Problem;

        lastBatch = batch;
        undoButton.Enabled = batch.Count > 0;

        int notDone = failed + blocked.Count;
        var summary = $"{full.Edit.Describe()}. Renamed {Count(batch.Count, "file")}";
        if (notDone > 0) summary += $"; {notDone} not renamed (see Notes)";
        SetLastOperation(summary + ".");

        RememberCommand(commandBox.Text);
        foreach (var e in entries)
            e.Parsed = TaggedName.Parse(e.Name, vocab);
        stagedLine = null;
        SetLine("");
        commandBox.Focus();
        hintLabel.Text = "Done. Type the next change, or Undo.";
    }

    private void UndoLast()
    {
        if (lastBatch.Count == 0) return;
        foreach (var e in entries)
            e.Result = null;

        int restored = 0, failed = 0;
        foreach (var r in Enumerable.Reverse(lastBatch))
        {
            var entry = entries.FirstOrDefault(e => string.Equals(e.Path, r.NewPath, StringComparison.OrdinalIgnoreCase));
            try
            {
                File.Move(r.NewPath, r.OldPath);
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
        if (failed > 0) summary += $"; {failed} couldn't be put back (see Notes)";
        SetLastOperation(summary + ".");
        lastBatch = [];
        undoButton.Enabled = false;

        foreach (var e in entries)
            e.Parsed = TaggedName.Parse(e.Name, vocab);
        UpdateAll();
        commandBox.Focus();
    }

    private void SetLastOperation(string text) =>
        lastOpLabel.Text = $"{DateTime.Now.ToString("t", CultureInfo.CurrentCulture)} – {text}";

    private static string Explain(Exception ex) => ex switch
    {
        UnauthorizedAccessException => "you don't have permission to rename it",
        FileNotFoundException or DirectoryNotFoundException => "it no longer exists",
        PathTooLongException => "the full path would be too long",
        IOException io when (io.HResult & 0xFFFF) is 32 or 33 => "it's open in another program",
        IOException io when (io.HResult & 0xFFFF) is 80 or 183 => "a file with that name already exists",
        _ => ex.Message,
    };

    /// <summary>Every rename is appended to %APPDATA%\FileTagger\rename-log.tsv as a safety net.</summary>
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

    protected override void Dispose(bool disposing)
    {
        if (disposing) toolTip.Dispose();
        base.Dispose(disposing);
    }
}
