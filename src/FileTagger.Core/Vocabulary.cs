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

    public static int MaxEntries(ListKind kind) => kind == ListKind.Tags ? MaxTags : MaxJobs;
}

/// <summary>The approved tags and job numbers, as fetched from the two list URLs.</summary>
public sealed partial class Vocabulary
{
    public static readonly Vocabulary Empty = new([], []);

    public IReadOnlyList<string> Tags { get; }
    public IReadOnlyList<string> Jobs { get; }

    private readonly HashSet<string> tagSet;
    private readonly HashSet<string> jobSet;

    public Vocabulary(IEnumerable<string> tags, IEnumerable<string> jobs)
    {
        Tags = tags.ToList();
        Jobs = jobs.ToList();
        tagSet = new HashSet<string>(Tags, StringComparer.Ordinal);
        jobSet = new HashSet<string>(Jobs, StringComparer.Ordinal);
    }

    public bool IsTag(string token) => tagSet.Contains(token);
    public bool IsJob(string token) => jobSet.Contains(token);

    // Allow-lists, not block-lists: only these exact characters are accepted. This rules out look-alike
    // Unicode letters, invisible and text-direction characters, path separators, and anything
    // Windows forbids in file names, including cases nobody has thought of yet.
    [GeneratedRegex("^[a-z0-9_]+$", RegexOptions.CultureInvariant)]
    private static partial Regex TagPattern();

    [GeneratedRegex("^[0-9]{6}$", RegexOptions.CultureInvariant)]
    private static partial Regex JobPattern();

    public static bool IsValidTag(string s) =>
        s.Length <= Limits.MaxTagLength && TagPattern().IsMatch(s) && !JobPattern().IsMatch(s);

    public static bool IsValidJob(string s) => JobPattern().IsMatch(s);

    /// <summary>
    /// Parses a one-entry-per-line list. Blank lines and lines starting with '#' are ignored.
    /// Tags: lowercase a–z, 0–9 and _, at most 40 characters, and not six digits (that's a job number).
    /// Job numbers: exactly six digits 0–9.
    /// Entries that break the rules are returned as rejected. A list with too many entries is refused
    /// outright (<see cref="ListParseResult.Error"/>), because that suggests the wrong file or tampering.
    /// </summary>
    public static ListParseResult ParseList(string text, ListKind kind)
    {
        var valid = new List<string>();
        var rejected = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        Func<string, bool> isValid = kind == ListKind.Tags ? IsValidTag : IsValidJob;
        int max = Limits.MaxEntries(kind);

        // A common mistake is giving the address of a web page that shows the list rather than the
        // list itself (e.g. GitHub's normal file view). Say so instead of rejecting every line.
        if (LooksLikeHtml(text))
            return new ListParseResult([], [], "refused: the address returned a web page, not a plain-text list");

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;

            if (valid.Count + rejected.Count >= max)
                return new ListParseResult([], [], $"refused: more than {max} entries");

            if (!isValid(line))
                rejected.Add(line.Length > 60 ? line[..60] + "…" : line);
            else if (seen.Add(line))
                valid.Add(line);
        }
        return new ListParseResult(valid, rejected, null);
    }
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
public sealed record ListParseResult(IReadOnlyList<string> Valid, IReadOnlyList<string> Rejected, string? Error);
