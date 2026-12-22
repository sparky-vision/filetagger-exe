namespace FileTagger.Core;

/// <summary>The approved tags and job numbers, as fetched from the two list URLs.</summary>
public sealed class Vocabulary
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

    // Windows forbids these in file names. Listed explicitly so tests behave the same on Linux.
    private static readonly char[] InvalidChars = ['\\', '/', ':', '*', '?', '"', '<', '>', '|'];

    /// <summary>
    /// Parses a one-entry-per-line list. Blank lines and lines starting with '#' are ignored.
    /// Entries that could not live in a file name as a single tag are returned as rejected.
    /// Matching is exact (case-sensitive): "Render" is not the approved tag "render".
    /// </summary>
    public static ListParseResult ParseList(string text)
    {
        var valid = new List<string>();
        var rejected = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;

            bool bad = line.Any(char.IsWhiteSpace)
                || line.IndexOfAny(InvalidChars) >= 0
                || line.Any(char.IsControl)
                || line.Contains("--")
                || TaggedName.IsDateToken(line);

            if (bad)
                rejected.Add(line);
            else if (seen.Add(line))
                valid.Add(line);
        }
        return new ListParseResult(valid, rejected);
    }
}

public sealed record ListParseResult(IReadOnlyList<string> Valid, IReadOnlyList<string> Rejected);
