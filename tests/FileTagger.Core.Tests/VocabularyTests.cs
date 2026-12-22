// FileTagger: add and remove tags in file names.
// Copyright (C) 2026 Craig
// SPDX-License-Identifier: GPL-3.0-or-later
// Additional permission under GPLv3 section 7: see LICENSE-EXCEPTION.

using FileTagger.Core;

namespace FileTagger.Core.Tests;

public class VocabularyTests
{
    [Fact]
    public void ParseList_OnePerLine_SkipsBlanksCommentsAndDuplicates()
    {
        var r = Vocabulary.ParseList("render\r\n\r\n# comment\n  load_in  \nrender\n", ListKind.Tags);
        Assert.Null(r.Error);
        Assert.Equal(["render", "load_in"], r.Valid);
        Assert.Empty(r.Rejected);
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
        var r = Vocabulary.ParseList(entry, ListKind.Tags);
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
        var r = Vocabulary.ParseList(entry, ListKind.Tags);
        Assert.Equal([entry], r.Valid);
    }

    [Fact]
    public void ParseList_Tags_LengthLimit()
    {
        var ok = new string('a', Limits.MaxTagLength);
        var tooLong = new string('a', Limits.MaxTagLength + 1);
        var r = Vocabulary.ParseList(ok + "\n" + tooLong, ListKind.Tags);
        Assert.Equal([ok], r.Valid);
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
        var r = Vocabulary.ParseList("900636\n" + entry, ListKind.Jobs);
        Assert.Equal(["900636"], r.Valid);
        Assert.Single(r.Rejected);
    }

    [Fact]
    public void ParseList_TooManyEntries_RefusesWholeList()
    {
        var text = string.Join("\n", Enumerable.Range(0, Limits.MaxTags + 1).Select(i => $"tag{i}"));
        var r = Vocabulary.ParseList(text, ListKind.Tags);
        Assert.NotNull(r.Error);
        Assert.Empty(r.Valid);

        var exactlyMax = string.Join("\n", Enumerable.Range(0, Limits.MaxTags).Select(i => $"tag{i}"));
        Assert.Null(Vocabulary.ParseList(exactlyMax, ListKind.Tags).Error);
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
