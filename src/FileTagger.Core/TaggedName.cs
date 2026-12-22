// FileTagger: add and remove tags in file names.
// Copyright (C) 2026 Craig
// SPDX-License-Identifier: GPL-3.0-or-later
// Additional permission under GPLv3 section 7: see LICENSE-EXCEPTION.

using System.Globalization;
using System.Text.RegularExpressions;

namespace FileTagger.Core;

public enum TokenKind { Tag, Unknown }

/// <summary>A token after the delimiter other than the date and the job number.</summary>
/// <param name="Flag">Null for an approved tag; otherwise why the token is non-standard.</param>
public sealed record Token(string Text, TokenKind Kind, string? Flag = null);

/// <summary>
/// A file name in the Media Loft tag format:
/// <c>name -- [date] [job] tag1 tag2 tag3.ext</c>
/// The date, if present, comes first, then the job number, then the other tags in the order added.
/// </summary>
public sealed partial class TaggedName
{
    public const string Delimiter = " -- ";

    public const string FlagNotApproved = "not approved";
    public const string FlagExtraDate = "extra date";
    public const string FlagExtraJob = "extra job number";

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}(T\d{2}-\d{2})?$", RegexOptions.CultureInvariant)]
    private static partial Regex DateRegex();

    public static bool IsDateToken(string token) => DateRegex().IsMatch(token);

    /// <summary>Everything before the delimiter (or the whole name without extension if there is none).</summary>
    public string Stem { get; }
    /// <summary>The extension including its dot, or "".</summary>
    public string Extension { get; }
    public string? Date { get; private set; }
    public string? Job { get; private set; }
    public List<Token> Others { get; }

    private TaggedName(string stem, string extension, string? date, string? job, List<Token> others)
    {
        Stem = stem;
        Extension = extension;
        Date = date;
        Job = job;
        Others = others;
    }

    public TaggedName Clone() => new(Stem, Extension, Date, Job, [.. Others]);

    /// <summary>All tokens after the delimiter, in the order they would be written.</summary>
    public IEnumerable<string> Tokens
    {
        get
        {
            if (Date is not null) yield return Date;
            if (Job is not null) yield return Job;
            foreach (var t in Others) yield return t.Text;
        }
    }

    public IEnumerable<Token> Flagged => Others.Where(t => t.Flag is not null);

    public bool Has(string token) => Tokens.Contains(token, StringComparer.Ordinal);

    public static TaggedName Parse(string fileName, Vocabulary vocab)
    {
        var (stemPart, ext) = SplitExtension(fileName);

        string stem;
        string tagPart;
        int idx = stemPart.LastIndexOf(Delimiter, StringComparison.Ordinal);
        if (idx >= 0)
        {
            stem = stemPart[..idx];
            tagPart = stemPart[(idx + Delimiter.Length)..];
        }
        else if (stemPart.EndsWith(Delimiter.TrimEnd(), StringComparison.Ordinal))
        {
            // "name --.ext": delimiter present but no tags.
            stem = stemPart[..^Delimiter.TrimEnd().Length];
            tagPart = "";
        }
        else
        {
            return new TaggedName(stemPart, ext, null, null, []);
        }

        string? date = null, job = null;
        var others = new List<Token>();
        foreach (var tok in tagPart.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (IsDateToken(tok))
            {
                if (date is null) date = tok;
                else others.Add(new Token(tok, TokenKind.Unknown, FlagExtraDate));
            }
            else if (vocab.IsJob(tok))
            {
                if (job is null) job = tok;
                else others.Add(new Token(tok, TokenKind.Unknown, FlagExtraJob));
            }
            else if (vocab.IsTag(tok))
            {
                others.Add(new Token(tok, TokenKind.Tag));
            }
            else
            {
                others.Add(new Token(tok, TokenKind.Unknown, FlagNotApproved));
            }
        }
        return new TaggedName(stem, ext, date, job, others);
    }

    /// <summary>
    /// Splits off the extension at the last dot. A leading dot (".gitignore") or a "dot part"
    /// containing a space ("Report v1.2 -- final") is not treated as an extension.
    /// </summary>
    private static (string stem, string ext) SplitExtension(string fileName)
    {
        int dot = fileName.LastIndexOf('.');
        if (dot <= 0 || fileName.IndexOf(' ', dot) >= 0)
            return (fileName, "");
        return (fileName[..dot], fileName[dot..]);
    }

    public string Compose()
    {
        var tokens = Tokens.ToList();
        return tokens.Count == 0
            ? Stem + Extension
            : Stem + Delimiter + string.Join(' ', tokens) + Extension;
    }

    /// <summary>
    /// The date token for a file: YYYY-MM-DD, or YYYY-MM-DDTHH-MM when the file was last
    /// modified today. (Windows forbids ':' in file names, so the time uses '-'.)
    /// </summary>
    public static string FormatDate(DateTime lastModified, DateTime now) =>
        lastModified.Date == now.Date
            ? lastModified.ToString("yyyy-MM-dd'T'HH-mm", CultureInfo.InvariantCulture)
            : lastModified.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// Returns the new file name after applying <paramref name="edit"/>. If the edit does not
    /// change the tokens, the original name is returned untouched (no reordering or cleanup
    /// of files the edit doesn't affect).
    /// </summary>
    public static string Apply(string fileName, TagEdit edit, Vocabulary vocab, DateTime lastModified, DateTime now)
    {
        var before = Parse(fileName, vocab);
        var after = before.Clone();
        after.ApplyInPlace(edit, vocab, lastModified, now);
        return before.Tokens.SequenceEqual(after.Tokens, StringComparer.Ordinal)
            ? fileName
            : after.Compose();
    }

    private void ApplyInPlace(TagEdit edit, Vocabulary vocab, DateTime lastModified, DateTime now)
    {
        if (edit.Date == ChangeOp.Set)
            Date = FormatDate(lastModified, now);
        else if (edit.Date == ChangeOp.Remove)
            Date = null;

        if (edit.Job == ChangeOp.Set && !string.IsNullOrEmpty(edit.JobNumber))
        {
            Others.RemoveAll(t => t.Text == edit.JobNumber); // it may have been sitting there as an extra
            Job = edit.JobNumber;
        }
        else if (edit.Job == ChangeOp.Remove)
        {
            Job = null;
        }

        var remove = new HashSet<string>(edit.Remove, StringComparer.Ordinal);
        Others.RemoveAll(t => remove.Contains(t.Text));

        foreach (var tag in edit.Add)
        {
            if (!Has(tag))
                Others.Add(vocab.IsTag(tag)
                    ? new Token(tag, TokenKind.Tag)
                    : new Token(tag, TokenKind.Unknown, FlagNotApproved));
        }
    }
}
