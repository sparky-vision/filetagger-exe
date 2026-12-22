// FileTagger: add and remove tags in file names.
// Copyright (C) 2026 Craig
// SPDX-License-Identifier: GPL-3.0-or-later
// Additional permission under GPLv3 section 7: see LICENSE-EXCEPTION.

namespace FileTagger.Core;

public enum ChangeOp { None, Set, Remove }

/// <summary>
/// One pending change, built from the command line. A single edit can add and remove tags at once.
/// Tags in <see cref="Add"/> are skipped on files that already have them.
/// <see cref="Job"/>: Set changes the job number to <see cref="JobNumber"/>; Remove removes it.
/// <see cref="Date"/>: Set adds or updates the date from the file's last-modified time; Remove removes it.
/// </summary>
public sealed record TagEdit(
    IReadOnlyList<string> Add,
    IReadOnlyList<string> Remove,
    ChangeOp Job = ChangeOp.None,
    string? JobNumber = null,
    ChangeOp Date = ChangeOp.None)
{
    public static readonly TagEdit None = new([], []);

    public bool IsEmpty => Add.Count == 0 && Remove.Count == 0 && Job == ChangeOp.None && Date == ChangeOp.None;

    public ChangeOp OpFor(string tag) =>
        Add.Contains(tag, StringComparer.Ordinal) ? ChangeOp.Set
        : Remove.Contains(tag, StringComparer.Ordinal) ? ChangeOp.Remove
        : ChangeOp.None;

    /// <summary>A plain-English summary for the "Last operation" box.</summary>
    public string Describe()
    {
        var parts = new List<string>();
        if (Add.Count > 0) parts.Add($"added {string.Join(", ", Add)}");
        if (Remove.Count > 0) parts.Add($"removed {string.Join(", ", Remove)}");
        if (Job == ChangeOp.Set) parts.Add($"set job number {JobNumber}");
        if (Job == ChangeOp.Remove) parts.Add("removed job number");
        if (Date == ChangeOp.Set) parts.Add("added/updated date");
        if (Date == ChangeOp.Remove) parts.Add("removed date");
        if (parts.Count == 0) return "No change";
        var text = string.Join("; ", parts);
        return char.ToUpperInvariant(text[0]) + text[1..];
    }
}
