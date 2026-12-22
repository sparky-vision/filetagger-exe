using System.Globalization;
using FileTagger.Core;

namespace FileTagger;

/// <summary>Loads a one-per-line list from its URL, falling back to the last downloaded copy.</summary>
internal static class ListSource
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    public sealed record Result(IReadOnlyList<string> Items, IReadOnlyList<string> Rejected, string Status);

    private static string CachePath(string name) => Path.Combine(AppSettings.Dir, $"{name}-cache.txt");

    public static Result LoadCached(string name)
    {
        var path = CachePath(name);
        if (!File.Exists(path))
            return new Result([], [], "not downloaded yet");
        var parsed = Vocabulary.ParseList(File.ReadAllText(path));
        return new Result(parsed.Valid, parsed.Rejected, $"saved copy from {Stamp(File.GetLastWriteTime(path))}");
    }

    public static async Task<Result> FetchAsync(string name, string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            var cached = LoadCached(name);
            return cached with { Status = "no URL set" };
        }
        try
        {
            var text = await Http.GetStringAsync(url);
            var parsed = Vocabulary.ParseList(text);
            try
            {
                Directory.CreateDirectory(AppSettings.Dir);
                await File.WriteAllTextAsync(CachePath(name), text);
            }
            catch (IOException) { /* cache is best-effort */ }
            return new Result(parsed.Valid, parsed.Rejected, $"updated {Stamp(DateTime.Now)}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            var cached = LoadCached(name);
            return cached with { Status = $"couldn't update, using {cached.Status}" };
        }
    }

    private static string Stamp(DateTime t) =>
        t.Date == DateTime.Today ? t.ToString("t", CultureInfo.CurrentCulture) : t.ToString("g", CultureInfo.CurrentCulture);
}
