namespace FileTagger;

/// <summary>List URLs and the Explorer menu item. Standard controls only.</summary>
internal sealed class SettingsForm : Form
{
    private readonly AppSettings settings;
    private readonly TextBox tagsUrl = new() { Width = 460, Anchor = AnchorStyles.Left | AnchorStyles.Right };
    private readonly TextBox jobsUrl = new() { Width = 460, Anchor = AnchorStyles.Left | AnchorStyles.Right };
    private readonly Label menuStatus = Ui.Label("");
    private readonly Button menuButton = Ui.Button("");

    public SettingsForm(AppSettings settings)
    {
        this.settings = settings;

        SuspendLayout();
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        Text = "FileTagger settings";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        tagsUrl.Text = settings.TagsUrl;
        jobsUrl.Text = settings.JobsUrl;

        var ok = Ui.Button("OK");
        ok.DialogResult = DialogResult.OK;
        var cancel = Ui.Button("Cancel");
        cancel.DialogResult = DialogResult.Cancel;
        AcceptButton = ok;
        CancelButton = cancel;

        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        grid.Controls.Add(Ui.Label("Approved &tags list URL:", anchorLeft: true), 0, 0);
        grid.Controls.Add(tagsUrl, 1, 0);
        grid.Controls.Add(Ui.Label("&Job numbers list URL:", anchorLeft: true), 0, 1);
        grid.Controls.Add(jobsUrl, 1, 1);

        var hint = Ui.Label("Each list is a plain text file with one entry per line, at a public web address.");
        grid.Controls.Add(hint, 0, 2);
        grid.SetColumnSpan(hint, 2);

        var menuGroup = Ui.Group("Explorer right-click menu");
        var menuGrid = Ui.AutoGrid(columns: 1);
        menuGrid.Controls.Add(menuStatus);
        menuGrid.Controls.Add(menuButton);
        menuGroup.Controls.Add(menuGrid);
        grid.Controls.Add(menuGroup, 0, 3);
        grid.SetColumnSpan(menuGroup, 2);

        var buttons = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill, Margin = new Padding(0, 8, 0, 0),
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        grid.Controls.Add(buttons, 0, 4);
        grid.SetColumnSpan(buttons, 2);

        Controls.Add(grid);

        menuButton.Click += (_, _) =>
        {
            if (ShellRegistration.IsRegistered) ShellRegistration.UnregisterInteractive(this);
            else ShellRegistration.RegisterInteractive(this);
            UpdateMenuStatus();
        };
        UpdateMenuStatus();

        FormClosing += OnClosingValidate;
        ResumeLayout(false);
        PerformLayout();
    }

    private void UpdateMenuStatus()
    {
        bool on = ShellRegistration.IsRegistered;
        menuStatus.Text = on
            ? $"\"{ShellRegistration.VerbText}\" is in the right-click menu for files."
            : $"\"{ShellRegistration.VerbText}\" is not in the right-click menu yet.";
        menuButton.Text = on ? "&Remove from menu" : "&Add to menu";
        menuButton.AutoSize = true;
    }

    private void OnClosingValidate(object? sender, FormClosingEventArgs e)
    {
        if (DialogResult != DialogResult.OK)
            return;
        foreach (var box in new[] { tagsUrl, jobsUrl })
        {
            var text = box.Text.Trim();
            if (text.Length == 0)
                continue;
            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || (uri.Scheme != "https" && uri.Scheme != "http"))
            {
                MessageBox.Show(this, $"\"{text}\" isn't a web address (it should start with https://).",
                    "FileTagger", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                box.Focus();
                e.Cancel = true;
                return;
            }
        }
        settings.TagsUrl = tagsUrl.Text.Trim();
        settings.JobsUrl = jobsUrl.Text.Trim();
        try
        {
            settings.Save();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Couldn't save settings:\n\n" + ex.Message,
                "FileTagger", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
