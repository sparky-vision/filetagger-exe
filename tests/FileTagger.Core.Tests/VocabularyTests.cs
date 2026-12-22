// FileTagger: add and remove tags in file names.
// Copyright (C) 2026 Craig
// SPDX-License-Identifier: GPL-3.0-or-later
// Additional permission under GPLv3 section 7: see LICENSE-EXCEPTION.

using FileTagger.Core;

namespace FileTagger.Core.Tests;

public class VocabularyTests
{
    // Lists are CSV with a header row; these add the header to a one-column body.
    private static ListParseResult Tags(string body) => Vocabulary.ParseList("tag\n" + body, ListKind.Tags);
    private static ListParseResult Jobs(string body) => Vocabulary.ParseList("job\n" + body, ListKind.Jobs);
    private static IEnumerable<string> Values(ListParseResult r) => r.Valid.Select(e => e.Value);

    [Fact]
    public void ParseList_OnePerLine_SkipsBlanksCommentsAndDuplicates()
    {
        var r = Tags("render\r\n\r\n# comment\n  load_in  \nrender\n");
        Assert.Null(r.Error);
        Assert.Equal(["render", "load_in"], Values(r));
        Assert.Empty(r.Rejected);
    }

    [Fact]
    public void ParseList_CategoriesAndShowNames_ComeFromTheirColumns()
    {
        // Columns in any order, header case-insensitive, extra columns ignored, Excel's byte-order mark skipped.
        var tags = Vocabulary.ParseList("\uFEFFNotes,Category,Tag\nx,ops,load_in\ny,,render\n", ListKind.Tags);
        Assert.Equal([new ListEntry("load_in", "ops"), new ListEntry("render", "")], tags.Valid);

        var jobs = Vocabulary.ParseList("job,name\r\n900636,\"Gala, \"\"Spring\"\" 2027\"\r\n900641,\r\n", ListKind.Jobs);
        Assert.Equal([new ListEntry("900636", "Gala, \"Spring\" 2027"), new ListEntry("900641", "")], jobs.Valid);
        Assert.Empty(jobs.Rejected);
    }

    [Fact]
    public void ParseList_WithoutHeader_IsRefused()
    {
        var r = Vocabulary.ParseList("render\nload_in\n", ListKind.Tags);
        Assert.Contains("\"tag\"", r.Error);
        Assert.Empty(r.Valid);
    }

    [Theory]
    [InlineData("Ops\u202Etxt")]                 // right-to-left override
    [InlineData("op\u200Bs")]                    // zero-width space
    [InlineData("ops\u0007")]                    // control character
    [InlineData("<b>ops</b>")]                   // markup characters
    [InlineData("🎉 party")]                     // emoji
    [InlineData("-ops")]                         // must start with a letter or digit
    public void ParseList_BadLabel_IsDroppedButTheEntryIsKept(string category)
    {
        var r = Vocabulary.ParseList($"tag,category\nrender,\"{category}\"\n", ListKind.Tags);
        Assert.Equal([new ListEntry("render", "")], r.Valid);
        Assert.Single(r.Rejected);
    }

    [Theory]
    [InlineData("Client Status")]
    [InlineData("Sales & Marketing")]
    [InlineData("Résumé, Q3 (draft) #2")]
    public void ParseList_OrdinaryLabels_AreAccepted(string category)
    {
        var r = Vocabulary.ParseList($"tag,category\nrender,\"{category}\"\n", ListKind.Tags);
        Assert.Equal([new ListEntry("render", category)], r.Valid);
    }

    [Fact]
    public void ParseList_LabelLengthLimits()
    {
        var r = Vocabulary.ParseList($"tag,category\nrender,{new string('a', Limits.MaxCategoryLength + 1)}\n", ListKind.Tags);
        Assert.Equal("", r.Valid.Single().Label);
        var j = Vocabulary.ParseList($"job,name\n900636,{new string('a', Limits.MaxShowNameLength)}\n", ListKind.Jobs);
        Assert.Equal(Limits.MaxShowNameLength, j.Valid.Single().Label.Length);
    }

    [Fact]
    public void TagGroups_FollowFirstAppearance_WithOtherLast()
    {
        var v = new Vocabulary(
            [new("render", "graphics"), new("misc"), new("load_in", "ops"), new("photo", "graphics")],
            Array.Empty<ListEntry>());
        Assert.Equal(["graphics", "ops", Vocabulary.OtherCategory], v.TagGroups.Select(g => g.Category));
        Assert.Equal(["render", "photo"], v.TagGroups[0].Tags);

        // No categories at all: one unnamed group, so no headings are shown.
        var plain = new Vocabulary(["render", "photo"], []);
        Assert.Equal([""], plain.TagGroups.Select(g => g.Category));
    }

    [Theory]
    [InlineData("spring", new[] { "900636" })]
    [InlineData("GALA", new[] { "900636", "900641" })]   // any word, any case
    [InlineData("spring_g", new[] { "900636" })]          // _ stands for a space
    [InlineData("ring", new string[0])]                   // not the start of a word
    public void FindJobsByName_MatchesStartsOfWords(string partial, string[] expected)
    {
        var v = new Vocabulary(Array.Empty<ListEntry>(),
            [new("900636", "Spring Gala"), new("900641", "Winter Gala"), new("900702", "")]);
        Assert.Equal(expected, v.FindJobsByName(partial));
        Assert.Equal("900636 – Spring Gala", v.JobDisplay("900636"));
        Assert.Equal("900702", v.JobDisplay("900702"));
    }

    [Theory]
    [InlineData("load in")]          // space
    [InlineData("Render")]           // uppercase
    [InlineData("bad/tag")]          // path separator
    [InlineData("..")]               // dots
    [InlineData("what?")]            // Windows-forbidden
    [InlineData("a--b")]             // hyphens
    [InlineData("2026-01-01")]       // date
    [InlineData("rеnder")]           // Cyrillic 'е' look-alike
    [InlineData("ren\u200Bder")]     // zero-width space
    [InlineData("gpj\u202Eexe")]     // right-to-left override
    [InlineData("café")]             // non-ASCII letter
    [InlineData("900636")]           // six digits = a job number, not a tag
    public void ParseList_Tags_RejectsAnythingOutsideTheAllowList(string entry)
    {
        var r = Tags(entry);
        Assert.Empty(r.Valid);
        Assert.Single(r.Rejected);
    }

    [Theory]
    [InlineData("motion")]           // six letters: fine
    [InlineData("stage1")]           // six characters with a digit: fine
    [InlineData("90063")]            // five digits: fine
    [InlineData("9006361")]          // seven digits: fine
    public void ParseList_Tags_OnlySixDigitsExactlyIsReservedForJobs(string entry)
    {
        var r = Tags(entry);
        Assert.Equal([entry], Values(r));
    }

    [Fact]
    public void ParseList_Tags_LengthLimit()
    {
        var ok = new string('a', Limits.MaxTagLength);
        var tooLong = new string('a', Limits.MaxTagLength + 1);
        var r = Tags(ok + "\n" + tooLong);
        Assert.Equal([ok], Values(r));
        Assert.Single(r.Rejected);
    }

    [Theory]
    [InlineData("90063")]
    [InlineData("9006361")]
    [InlineData("90a636")]
    [InlineData("900-636")]
    [InlineData("９００６３６")]      // full-width digits
    [InlineData("٩٠٠٦٣٦")]           // Arabic-Indic digits
    public void ParseList_Jobs_ExactlySixAsciiDigits(string entry)
    {
        var r = Jobs("900636\n" + entry);
        Assert.Equal(["900636"], Values(r));
        Assert.Single(r.Rejected);
    }

    [Fact]
    public void ParseList_TooManyEntries_RefusesWholeList()
    {
        var text = string.Join("\n", Enumerable.Range(0, Limits.MaxTags + 1).Select(i => $"tag{i}"));
        var r = Tags(text);
        Assert.NotNull(r.Error);
        Assert.Empty(r.Valid);

        var exactlyMax = string.Join("\n", Enumerable.Range(0, Limits.MaxTags).Select(i => $"tag{i}"));
        Assert.Null(Tags(exactlyMax).Error);
    }

    [Theory]
    [InlineData("<!DOCTYPE html>\n<html lang=\"en\">")]
    [InlineData("  \n<html><body>render</body></html>")]
    public void ParseList_WebPage_IsRefusedWithAClearReason(string text)
    {
        var r = Vocabulary.ParseList(text, ListKind.Tags);
        Assert.Contains("web page", r.Error);
        Assert.Empty(r.Valid);
    }

    [Theory]
    [InlineData("https://github.com/sparky-vision/filetagger-exe/blob/main/samples/jobs.txt",
                "https://raw.githubusercontent.com/sparky-vision/filetagger-exe/main/samples/jobs.txt")]
    [InlineData("  https://github.com/a/b/blob/v1.0/lists/tags.txt?plain=1  ",
                "https://raw.githubusercontent.com/a/b/v1.0/lists/tags.txt")]
    [InlineData("https://raw.githubusercontent.com/a/b/main/tags.txt",
                "https://raw.githubusercontent.com/a/b/main/tags.txt")]
    [InlineData("https://example.com/blob/tags.txt", "https://example.com/blob/tags.txt")]
    public void NormalizeListUrl_ConvertsGitHubFileViewLinks(string input, string expected) =>
        Assert.Equal(expected, Vocabulary.NormalizeListUrl(input));

    [Fact]
    public void Describe_IsReadable()
    {
        var e = new TagEdit(["render", "atl"], ["draft"], ChangeOp.Set, "900636", ChangeOp.Set);
        Assert.Equal("Added render, atl; removed draft; set job number 900636; added/updated date", e.Describe());
        Assert.Equal("Removed date", new TagEdit([], [], Date: ChangeOp.Remove).Describe());
    }
}
