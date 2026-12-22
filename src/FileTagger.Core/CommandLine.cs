// FileTagger: add and remove tags in file names.
// Copyright (C) 2026 Craig
// SPDX-License-Identifier: GPL-3.0-or-later
// Additional permission under GPLv3 section 7: see LICENSE-EXCEPTION.

using System.Text.RegularExpressions;

namespace FileTagger.Core;

public sealed record CommandResult(TagEdit Edit, IReadOnlyList<string> Problems)
{
    public bool IsValid => Problems.Count == 0;
}

/// <summary>
/// The power-user line. Words separated by spaces:
///   render     add the tag (skipped on files that already have it)
///   -render    remove the tag
///   900636     set the job number (any word on the job list)
///   -@job      remove the job number (so does -900636)
///   @date      add or update the date
///   -@date     remove the date
/// If a word appears twice, the later one wins.
/// </summary>
public static partial class CommandLine
{
    public const string DateWord = "@date";
    public const string JobWord = "@job";

    [GeneratedRegex(@"\S+")]
    private static partial Regex WordRegex();

    public sealed record Word(string Text, int Start)
    {
        public int End => Start + Text.Length;
    }

    public static IReadOnlyList<Word> Words(string line) =>
        WordRegex().Matches(line).Select(m => new Word(m.Value, m.Index)).ToList();

    /// <summary>
    /// Parses the line. If <paramref name="caret"/> is at the end of a word that isn't recognised
    /// yet, that word is treated as still being typed: it is left out and not reported as a problem.
    /// </summary>
    public static CommandResult Parse(string line, Vocabulary vocab, int caret = -1)
    {
        var tagOps = new List<(string Tag, bool Add)>();
        ChangeOp job = ChangeOp.None, date = ChangeOp.None;
        string? jobNumber = null;
        var notApproved = new List<string>();
        var unknownCommands = new List<string>();
        var showNames = new List<string>();
        var jobs = new List<string>();

        foreach (var w in Words(line))
        {
            var t = w.Text;
            bool inProgress = caret >= 0 && caret == w.End;

            if (t == "-")
                continue;
            if (t == DateWord) { date = ChangeOp.Set; continue; }
            if (t == "-" + DateWord) { date = ChangeOp.Remove; continue; }
            if (t == "-" + JobWord) { job = ChangeOp.Remove; jobNumber = null; continue; }
            if (t.StartsWith('@') || t.StartsWith("-@", StringComparison.Ordinal))
            {
                if (!inProgress) unknownCommands.Add(t);
                continue;
            }
            if (t.StartsWith('-'))
            {
                var name = t[1..];
                if (vocab.IsJob(name)) { job = ChangeOp.Remove; jobNumber = null; }
                else tagOps.Add((name, false)); // removing needs no approval: it's how flagged tags get cleaned up
                continue;
            }
            if (vocab.IsJob(t))
            {
                if (!jobs.Contains(t)) jobs.Add(t);
                job = ChangeOp.Set;
                jobNumber = t;
                continue;
            }
            if (vocab.IsTag(t))
            {
                tagOps.Add((t, true));
                continue;
            }
            if (inProgress)
                continue;
            // A show name typed instead of its job number: Tab swaps it for the number.
            if (vocab.FindJobsByName(t).Count > 0)
                showNames.Add(t);
            else
                notApproved.Add(t);
        }

        // Later words win.
        var add = new List<string>();
        var remove = new List<string>();
        foreach (var (tag, isAdd) in tagOps)
        {
            add.Remove(tag);
            remove.Remove(tag);
            (isAdd ? add : remove).Add(tag);
        }

        var problems = new List<string>();
        if (showNames.Count > 0) problems.Add($"Show name: {string.Join(", ", showNames.Distinct())} (put the caret after it and press Tab for its job number)");
        if (notApproved.Count > 0) problems.Add("Not approved: " + string.Join(", ", notApproved.Distinct()));
        if (unknownCommands.Count > 0) problems.Add($"Unknown: {string.Join(", ", unknownCommands.Distinct())} (use {DateWord}, -{DateWord} or -{JobWord})");
        if (jobs.Count > 1) problems.Add("Only one job number per file: " + string.Join(", ", jobs));

        return new CommandResult(new TagEdit(add, remove, job, jobNumber, date), problems);
    }

    // ---- Editing the line from the buttons. Other words are left alone; the changed word goes at the end.

    public static string SetTag(string line, string tag, ChangeOp op) =>
        Rebuild(line, t => t == tag || t == "-" + tag, op switch
        {
            ChangeOp.Set => tag,
            ChangeOp.Remove => "-" + tag,
            _ => null,
        });

    public static string SetJob(string line, ChangeOp op, string? jobNumber, Vocabulary vocab) =>
        Rebuild(line,
            t => vocab.IsJob(t) || t == "-" + JobWord || (t.StartsWith('-') && vocab.IsJob(t[1..])),
            op switch
            {
                ChangeOp.Set => jobNumber,
                ChangeOp.Remove => "-" + JobWord,
                _ => null,
            });

    public static string SetDate(string line, ChangeOp op) =>
        Rebuild(line, t => t == DateWord || t == "-" + DateWord, op switch
        {
            ChangeOp.Set => DateWord,
            ChangeOp.Remove => "-" + DateWord,
            _ => null,
        });

    private static string Rebuild(string line, Func<string, bool> drop, string? append)
    {
        var words = Words(line).Select(w => w.Text).Where(t => !drop(t)).ToList();
        if (append is not null) words.Add(append);
        // Trailing space so the next word can be typed straight away.
        return words.Count == 0 ? "" : string.Join(' ', words) + " ";
    }

    // ---- Tab completion

    /// <summary>
    /// Words that complete <paramref name="partial"/>, best first. <paramref name="onFiles"/> are tags
    /// already on the files (including non-approved ones), offered first after a '-'.
    /// </summary>
    public static IReadOnlyList<string> Complete(string partial, Vocabulary vocab, IEnumerable<string> onFiles)
    {
        if (partial.Length == 0)
            return [];

        IEnumerable<string> pool;
        if (partial.StartsWith("-@", StringComparison.Ordinal))
            pool = ["-" + DateWord, "-" + JobWord];
        else if (partial.StartsWith('@'))
            pool = [DateWord];
        else if (partial.StartsWith('-'))
            pool = onFiles.Concat(vocab.Tags).Select(t => "-" + t).Concat(["-" + DateWord, "-" + JobWord]);
        else
            pool = vocab.Tags.Concat(vocab.Jobs).Append(DateWord);

        return pool
            .Where(c => c.StartsWith(partial, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    public static string CommonPrefix(IReadOnlyList<string> words)
    {
        if (words.Count == 0) return "";
        var prefix = words[0];
        foreach (var w in words.Skip(1))
        {
            int i = 0;
            while (i < prefix.Length && i < w.Length && char.ToLowerInvariant(prefix[i]) == char.ToLowerInvariant(w[i]))
                i++;
            prefix = prefix[..i];
        }
        return prefix;
    }
}
