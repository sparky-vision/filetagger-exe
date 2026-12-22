// FileTagger: add and remove tags in file names.
// Copyright (C) 2026 Craig
// SPDX-License-Identifier: GPL-3.0-or-later
// Additional permission under GPLv3 section 7: see LICENSE-EXCEPTION.

using System.Globalization;
using FileTagger.Core;

namespace FileTagger;

/// <summary>
/// Downloads the tag and job-number lists. THIS IS THE ONLY CODE IN FILETAGGER THAT USES THE NETWORK.
///
/// Safety rules, all enforced here or in <see cref="Vocabulary.ParseList"/>:
///   - https only; plain http is refused (and .NET won't follow a redirect from https to http);
///   - at most 1 MB per download and a 15-second timeout;
///   - every entry must pass the character allow-list, and an oversized list is refused outright;
///   - a list that fails is never cached, so the last good copy stays in use.
/// The downloaded text is only ever treated as data: it is never executed or interpreted.
/// </summary>
public static class ListSource
{
    // One shared client for the life of the program (the recommended .NET pattern).
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(15),
        // A response larger than this fails the request instead of filling memory.
        MaxResponseContentBufferSize = Limits.MaxDownloadBytes,
    };

    /// <summary>What a load produced: the usable entries, the ignored ones, and a status line for the UI.</summary>
    public sealed record Result(IReadOnlyList<ListEntry> Items, IReadOnlyList<string> Rejected, string Status);

    private static string Name(ListKind kind) => kind == ListKind.Tags ? "tags" : "jobs";
    private static string CachePath(ListKind kind) => Path.Combine(AppSettings.Dir, $"{Name(kind)}-cache.csv");

    /// <summary>Loads the last good downloaded copy, which lets the program work offline.</summary>
    public static Result LoadCached(ListKind kind)
    {
        try
        {
            var file = new FileInfo(CachePath(kind));
            if (!file.Exists || file.Length > Limits.MaxDownloadBytes)
                return new Result([], [], "not downloaded yet");

            // The cache is re-checked with the same rules as a fresh download.
            var parsed = Vocabulary.ParseList(File.ReadAllText(file.FullName), kind);
            if (parsed.Error is not null)
                return new Result([], [], "saved copy " + parsed.Error);
            return new Result(parsed.Valid, parsed.Rejected, $"saved copy from {Stamp(file.LastWriteTime)}");
        }
        catch (Exception)
        {
            return new Result([], [], "saved copy unreadable");
        }
    }

    /// <summary>
    /// Downloads a list. On any failure (no address, not https, network error, too big, too many
    /// entries) it falls back to the saved copy and says why in the status.
    /// </summary>
    public static async Task<Result> FetchAsync(ListKind kind, string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return LoadCached(kind) with { Status = "no address set" };

        url = Vocabulary.NormalizeListUrl(url);
        if (!IsHttps(url))
            return Fallback(kind, "refused: address must start with https://");

        string text;
        try
        {
            text = await Http.GetStringAsync(url).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            return Fallback(kind, "couldn't update");
        }

        var parsed = Vocabulary.ParseList(text, kind);
        if (parsed.Error is not null)
            return Fallback(kind, "download " + parsed.Error);

        try
        {
            Directory.CreateDirectory(AppSettings.Dir);
            await File.WriteAllTextAsync(CachePath(kind), text).ConfigureAwait(false);
        }
        catch (IOException)
        {
            // The cache is a convenience; failing to write it doesn't stop this session.
        }
        return new Result(parsed.Valid, parsed.Rejected, $"updated {Stamp(DateTime.Now)}");
    }

    /// <summary>True only for an absolute https:// address.</summary>
    public static bool IsHttps(string url) =>
        Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

    private static Result Fallback(ListKind kind, string why)
    {
        var cached = LoadCached(kind);
        return cached with { Status = $"{why}; using {cached.Status}" };
    }

    private static string Stamp(DateTime t) =>
        t.Date == DateTime.Today ? t.ToString("t", CultureInfo.CurrentCulture) : t.ToString("g", CultureInfo.CurrentCulture);
}
