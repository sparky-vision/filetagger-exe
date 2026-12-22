// FileTagger: add and remove tags in file names.
// Copyright (C) 2026 Craig
// SPDX-License-Identifier: GPL-3.0-or-later
// Additional permission under GPLv3 section 7: see LICENSE-EXCEPTION.

using System.Text.RegularExpressions;

namespace FileTagger.Core;

public enum ListKind { Tags, Jobs }

/// <summary>Hard limits on what a downloaded list may contain. Anything outside them is refused.</summary>
public static class Limits
{
    public const int MaxDownloadBytes = 1_000_000;
    public const int MaxTags = 200;
    public const int MaxJobs = 20_000;
    public const int MaxTagLength = 40;
    public const int MaxCategoryLength = 30;
    public const int MaxShowNameLength = 80;
    /// <summary>At most this many shows are offered when completing a show name.</summary>
    public const int MaxNameMatches = 30;

    public static int MaxEntries(ListKind kind) => kind == ListKind.Tags ? MaxTags : MaxJobs;
}

/// <summary>
/// One entry from a list: a tag with its category, or a job number with its show name.
/// <paramref name="Label"/> is "" when the list gives none. It is only ever displayed, never put
/// into a file name.
/// </summary>
public sealed record ListEntry(string Value, string Label = "");

/// <summary>The approved tags and job numbers, as fetched from the two list URLs.</summary>
public sealed partial class Vocabulary
{
    public static readonly Vocabulary Empty = new(Array.Empty<ListEntry>(), Array.Empty<ListEntry>());

    /// <summary>Heading for tags without a category, used only when other tags have one.</summary>
    public const string OtherCategory = "Other";

    public IReadOnlyList<string> Tags { get; }
    public IReadOnlyList<string> Jobs { get; }

    /// <summary>
    /// The tags in display order: grouped by category, categories in the order they first appear
    /// in the list, tags in list order within each. One group with an empty name if no tag has a category.
    /// </summary>
    public IReadOnlyList<(string Category, IReadOnlyList<string> Tags)> TagGroups { get; }

    private readonly HashSet<string> tagSet;
    private readonly HashSet<string> jobSet;
    private readonly Dictionary<string, string> showNames;

    /// <summary>Plain lists, without categories or show names.</summary>
    public Vocabulary(IEnumerable<string> tags, IEnumerable<string> jobs)
        : this(tags.Select(t => new ListEntry(t)), jobs.Select(j => new ListEntry(j))) { }

    public Vocabulary(IEnumerable<ListEntry> tags, IEnumerable<ListEntry> jobs)
    {
        var tagList = tags.ToList();
        var jobList = jobs.ToList();
        Tags = tagList.Select(t => t.Value).ToList();
        Jobs = jobList.Select(j => j.Value).ToList();
        tagSet = new HashSet<string>(Tags, StringComparer.Ordinal);
        jobSet = new HashSet<string>(Jobs, StringComparer.Ordinal);
        showNames = jobList.Where(j => j.Label.Length > 0)
            .GroupBy(j => j.Value).ToDictionary(g => g.Key, g => g.First().Label, StringComparer.Ordinal);

        bool anyCategory = tagList.Any(t => t.Label.Length > 0);
        TagGroups = tagList
            .GroupBy(t => anyCategory ? (t.Label.Length > 0 ? t.Label : OtherCategory) : "")
            .OrderBy(g => g.Key == OtherCategory ? 1 : 0)   // "Other" last; otherwise first-appearance order
            .Select(g => (g.Key, (IReadOnlyList<string>)g.Select(t => t.Value).ToList()))
            .ToList();
    }

    public bool IsTag(string token) => tagSet.Contains(token);
    public bool IsJob(string token) => jobSet.Contains(token);

    /// <summary>The show name for a job number, or "" if the list gives none.</summary>
    public string ShowName(string job) => showNames.GetValueOrDefault(job, "");

    /// <summary>A job number with its show name, e.g. "900636 – Spring Gala", for display.</summary>
    public string JobDisplay(string job) =>
        ShowName(job) is { Length: > 0 } name ? $"{job} – {name}" : job;

    /// <summary>
    /// Job numbers whose show name matches what's being typed: the start of the name or of any word
    /// in it, ignoring case, with _ standing for a space (the command line can't contain spaces).
    /// "spring", "gala" and "spring_g" all match "Spring Gala". At most <see cref="Limits.MaxNameMatches"/>.
    /// </summary>
    public IReadOnlyList<string> FindJobsByName(string partial)
    {
        if (partial.Length == 0) return [];
        var wanted = partial.Replace('_', ' ');
        return showNames
            .Where(kv => kv.Value.StartsWith(wanted, StringComparison.OrdinalIgnoreCase)
                      || kv.Value.Contains(" " + wanted, StringComparison.OrdinalIgnoreCase))
            .Select(kv => kv.Key)
            .Order(StringComparer.Ordinal)
            .Take(Limits.MaxNameMatches)
            .ToList();
    }

    // Allow-lists, not block-lists: only these exact characters are accepted. This rules out look-alike
    // Unicode letters, invisible and text-direction characters, path separators, and anything
    // Windows forbids in file names, including cases nobody has thought of yet.
    [GeneratedRegex("^[a-z0-9_]+$", RegexOptions.CultureInvariant)]
    private static partial Regex TagPattern();

    [GeneratedRegex("^[0-9]{6}$", RegexOptions.CultureInvariant)]
    private static partial Regex JobPattern();

    // Categories and show names are only displayed, never written into file names, so they may use
    // letters from any language, digits, spaces and common punctuation. Control characters,
    // invisible and text-direction characters, symbols and emoji are still refused.
    [GeneratedRegex(@"^[\p{L}\p{N}][\p{L}\p{M}\p{N} &'"".,()/#+:!?-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex LabelPattern();

    public static bool IsValidTag(string s) =>
        s.Length <= Limits.MaxTagLength && TagPattern().IsMatch(s) && !JobPattern().IsMatch(s);

    public static bool IsValidJob(string s) => JobPattern().IsMatch(s);

    /// <summary>True if a category (tags list) or show name (jobs list) may be displayed.</summary>
    public static bool IsValidLabel(string s, ListKind kind) =>
        s.Length <= (kind == ListKind.Tags ? Limits.MaxCategoryLength : Limits.MaxShowNameLength)
        && LabelPattern().IsMatch(s);

    /// <summary>The two columns each list has: the value, and the optional label.</summary>
    public static (string Value, string Label) ColumnNames(ListKind kind) =>
        kind == ListKind.Tags ? ("tag", "category") : ("job", "name");

    /// <summary>
    /// Parses a list saved as CSV. The first row names the columns:
    ///   tags list:   tag, category   ("category" optional)
    ///   jobs list:   job, name       ("name" optional: the show name)
    /// Columns may be in any order, names are case-insensitive, and other columns are ignored, so a
    /// spreadsheet with extra columns works. Blank rows and rows starting with '#' are skipped.
    /// Tags: lowercase a–z, 0–9 and _, at most 40 characters, and not six digits (that's a job number).
    /// Job numbers: exactly six digits 0–9.
    /// A row whose tag or job number breaks the rules is rejected. A category or show name that breaks
    /// the rules is dropped (and reported) but its tag or job number is kept. A list with too many
    /// entries is refused outright (<see cref="ListParseResult.Error"/>), because that suggests the wrong
    /// file or tampering.
    /// </summary>
    public static ListParseResult ParseList(string text, ListKind kind)
    {
        var valid = new List<ListEntry>();
        var rejected = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        Func<string, bool> isValid = kind == ListKind.Tags ? IsValidTag : IsValidJob;
        int max = Limits.MaxEntries(kind);
        var (valueName, labelName) = ColumnNames(kind);

        // A common mistake is giving the address of a web page that shows the list rather than the
        // list itself (e.g. GitHub's normal file view). Say so instead of rejecting every line.
        if (LooksLikeHtml(text))
            return new ListParseResult([], [], "refused: the address returned a web page, not a CSV list");

        int valueCol = -1, labelCol = -1;
        foreach (var row in Csv.ReadRows(text))
        {
            var first = row[0].Trim();
            if (row.All(f => f.Trim().Length == 0) || first.StartsWith('#'))
                continue;

            // The first real row is the header.
            if (valueCol < 0)
            {
                var names = row.Select(f => f.Trim().ToLowerInvariant()).ToList();
                valueCol = names.IndexOf(valueName);
                labelCol = names.IndexOf(labelName);
                if (valueCol < 0)
                    return new ListParseResult([], [],
                        $"refused: the first row must name the columns, including \"{valueName}\"");
                continue;
            }

            if (valid.Count + rejected.Count >= max)
                return new ListParseResult([], [], $"refused: more than {max} entries");

            var value = valueCol < row.Count ? row[valueCol].Trim() : "";
            var label = labelCol >= 0 && labelCol < row.Count ? CollapseSpaces(row[labelCol]) : "";
            if (value.Length == 0 && label.Length == 0)
                continue;

            if (!isValid(value))
            {
                rejected.Add(Shorten(value));
                continue;
            }
            if (label.Length > 0 && !IsValidLabel(label, kind))
            {
                rejected.Add($"{labelName} for {value}: {Shorten(label)}");
                label = "";
            }
            if (seen.Add(value))
                valid.Add(new ListEntry(value, label));
        }

        if (valueCol < 0 && valid.Count == 0)
            return new ListParseResult([], [], "refused: the list is empty");
        return new ListParseResult(valid, rejected, null);
    }

    /// <summary>Trims, and turns any run of spaces or tabs into one space.</summary>
    private static string CollapseSpaces(string s) => string.Join(' ', s.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries));

    private static string Shorten(string s) => s.Length > 60 ? s[..60] + "…" : s;
}

public sealed partial class Vocabulary
{
    /// <summary>True if the text starts like an HTML document (after any blank space).</summary>
    public static bool LooksLikeHtml(string text)
    {
        var start = text.TrimStart();
        return start.StartsWith("<!doctype", StringComparison.OrdinalIgnoreCase)
            || start.StartsWith("<html", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Turns a GitHub "view file" link into the address of the file itself:
    ///   https://github.com/OWNER/REPO/blob/BRANCH/path/file.txt
    ///   → https://raw.githubusercontent.com/OWNER/REPO/BRANCH/path/file.txt
    /// Any other address is returned unchanged (trimmed).
    /// </summary>
    public static string NormalizeListUrl(string url)
    {
        url = url.Trim();
        var m = GitHubBlob().Match(url);
        return m.Success
            ? $"https://raw.githubusercontent.com/{m.Groups["owner"].Value}/{m.Groups["repo"].Value}/{m.Groups["rest"].Value}"
            : url;
    }

    [GeneratedRegex(@"^https://github\.com/(?<owner>[^/]+)/(?<repo>[^/]+)/blob/(?<rest>[^?#]+)", RegexOptions.CultureInvariant)]
    private static partial Regex GitHubBlob();
}

/// <param name="Error">Set when the whole list was refused; Valid and Rejected are then empty.</param>
public sealed record ListParseResult(IReadOnlyList<ListEntry> Valid, IReadOnlyList<string> Rejected, string? Error);
