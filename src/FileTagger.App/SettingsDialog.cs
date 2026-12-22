// FileTagger: add and remove tags in file names.
// Copyright (C) 2026 Craig
// SPDX-License-Identifier: GPL-3.0-or-later
// Additional permission under GPLv3 section 7: see LICENSE-EXCEPTION.

using Eto.Drawing;
using Eto.Forms;
using FileTagger.Core;

namespace FileTagger;

/// <summary>
/// Settings: the two list addresses. Returns true if the user saved changes.
/// (Adding FileTagger to each platform's file-manager menu will live here later.)
/// </summary>
public sealed class SettingsDialog : Dialog<bool>
{
    private readonly AppSettings settings;
    private readonly TextBox tagsUrl = new() { Width = 460 };
    private readonly TextBox jobsUrl = new() { Width = 460 };

    public SettingsDialog(AppSettings settings)
    {
        this.settings = settings;
        Title = "FileTagger settings";
        Resizable = false;
        Padding = 12;

        tagsUrl.Text = settings.TagsUrl;
        jobsUrl.Text = settings.JobsUrl;

        var ok = new Button { Text = "OK" };
        var cancel = new Button { Text = "Cancel" };
        ok.Click += (_, _) => SaveAndClose();
        cancel.Click += (_, _) => Close(false);

        // Native Enter/Esc behaviour on every platform.
        DefaultButton = ok;
        AbortButton = cancel;

        Content = new TableLayout
        {
            Spacing = new Size(8, 8),
            Rows =
            {
                new TableRow(new Label { Text = "Approved &tags list address:", VerticalAlignment = VerticalAlignment.Center }, tagsUrl),
                new TableRow(new Label { Text = "&Job numbers list address:", VerticalAlignment = VerticalAlignment.Center }, jobsUrl),
                new TableRow(new TableCell(null, scaleWidth: false), new Label
                {
                    Text = "Each list is a CSV file (e.g. saved from a spreadsheet) at a public https:// address.\n" +
                           "Tags list columns: tag, category. Job numbers list columns: job, name (the show name).\n" +
                           "Tags: a–z, 0–9 and _ only. Job numbers: exactly six digits.",
                    Wrap = WrapMode.Word,
                }),
                // Buttons in the platform's usual order: OK first on the right on Windows/Linux.
                new TableRow(new TableCell(null, scaleWidth: false), new StackLayout
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    HorizontalContentAlignment = HorizontalAlignment.Right,
                    Items = { new StackLayoutItem(null, expand: true), ok, cancel },
                }),
            },
        };
    }

    /// <summary>Checks both addresses are https (or empty), saves, and closes. Stays open on a problem.</summary>
    private void SaveAndClose()
    {
        foreach (var box in new[] { tagsUrl, jobsUrl })
        {
            // A GitHub "view file" link is converted to the file's own address (and shown that way next time).
            box.Text = Vocabulary.NormalizeListUrl(box.Text);
            var text = box.Text;
            if (text.Length > 0 && !ListSource.IsHttps(text))
            {
                MessageBox.Show(this, $"\"{text}\" isn't a secure web address. It must start with https://",
                    "FileTagger", MessageBoxType.Warning);
                box.Focus();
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
            MessageBox.Show(this, "Couldn't save settings:\n\n" + ex.Message, "FileTagger", MessageBoxType.Error);
        }
        Close(true);
    }
}
