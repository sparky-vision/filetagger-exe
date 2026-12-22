using FileTagger.Core;

namespace FileTagger.Core.Tests;

public class TaggedNameTests
{
    private static readonly Vocabulary Vocab = new(
        tags: ["render", "atl", "final", "load_in"],
        jobs: ["24-117", "24-200"]);

    private static readonly DateTime Now = new(2026, 12, 22, 14, 30, 0);
    private static readonly DateTime Earlier = new(2026, 11, 3, 9, 15, 0);
    private static readonly DateTime TodayModified = new(2026, 12, 22, 9, 5, 0);

    private static string Apply(string name, TagEdit edit, DateTime? modified = null) =>
        TaggedName.Apply(name, edit, Vocab, modified ?? Earlier, Now);

    private static TagEdit Add(params string[] tags) => new(tags, []);
    private static TagEdit Remove(params string[] tags) => new([], tags);

    // ---- Parsing ----

    [Fact]
    public void Parse_NoDelimiter_WholeStemIsName()
    {
        var n = TaggedName.Parse("Venue walkthrough.mp4", Vocab);
        Assert.Equal("Venue walkthrough", n.Stem);
        Assert.Equal(".mp4", n.Extension);
        Assert.Empty(n.Tokens);
    }

    [Fact]
    public void Parse_FullFormat()
    {
        var n = TaggedName.Parse("Walkthrough -- 2026-11-03 24-117 render atl.mp4", Vocab);
        Assert.Equal("Walkthrough", n.Stem);
        Assert.Equal("2026-11-03", n.Date);
        Assert.Equal("24-117", n.Job);
        Assert.Equal(["render", "atl"], n.Others.Select(t => t.Text));
        Assert.Empty(n.Flagged);
    }

    [Fact]
    public void Parse_DateWithTime()
    {
        var n = TaggedName.Parse("a -- 2026-12-22T09-05 render.txt", Vocab);
        Assert.Equal("2026-12-22T09-05", n.Date);
    }

    [Fact]
    public void Parse_FlagsNonApprovedAndExtras()
    {
        var n = TaggedName.Parse("a -- render Render 2026-01-01 2026-02-02 24-117 24-200 bogus.txt", Vocab);
        Assert.Equal("2026-01-01", n.Date);
        Assert.Equal("24-117", n.Job);
        var flags = n.Flagged.Select(t => (t.Text, t.Flag)).ToList();
        Assert.Equal(
            [("Render", TaggedName.FlagNotApproved), ("2026-02-02", TaggedName.FlagExtraDate),
             ("24-200", TaggedName.FlagExtraJob), ("bogus", TaggedName.FlagNotApproved)],
            flags);
    }

    [Fact]
    public void Parse_UsesLastDelimiter()
    {
        var n = TaggedName.Parse("Plan -- draft B -- render.pdf", Vocab);
        Assert.Equal("Plan -- draft B", n.Stem);
        Assert.Equal(["render"], n.Tokens);
    }

    [Fact]
    public void Parse_UnspacedDoubleHyphenIsNotDelimiter()
    {
        var n = TaggedName.Parse("before--after.txt", Vocab);
        Assert.Equal("before--after", n.Stem);
        Assert.Empty(n.Tokens);
    }

    [Theory]
    [InlineData("README", "README", "")]
    [InlineData(".gitignore", ".gitignore", "")]
    [InlineData("archive.tar.gz", "archive.tar", ".gz")]
    [InlineData("Report v1.2 -- render", "Report v1.2", "")]
    public void Parse_Extensions(string name, string stem, string ext)
    {
        var n = TaggedName.Parse(name, Vocab);
        Assert.Equal(stem, n.Stem);
        Assert.Equal(ext, n.Extension);
    }

    // ---- Adding ----

    [Fact]
    public void Add_ToUntaggedFile_AppendsDelimiter()
    {
        Assert.Equal("Walkthrough -- render atl.mp4", Apply("Walkthrough.mp4", Add("render", "atl")));
    }

    [Fact]
    public void Add_KeepsOrderAdded_AndSkipsDuplicates()
    {
        Assert.Equal("a -- atl render final.mp4", Apply("a -- atl render.mp4", Add("final", "atl")));
    }

    [Fact]
    public void Add_NothingNew_ReturnsOriginalUntouched()
    {
        // Even though the existing order isn't normalized, a no-op edit must not rename.
        const string name = "a -- render 24-117.mp4";
        Assert.Equal(name, Apply(name, Add("render")));
    }

    [Fact]
    public void Add_Job_GoesAfterDateBeforeTags()
    {
        var edit = new TagEdit([], [], Job: ChangeOp.Set, JobNumber: "24-117");
        Assert.Equal("a -- 2026-01-01 24-117 render.mp4", Apply("a -- 2026-01-01 render.mp4", edit));
    }

    [Fact]
    public void Add_Job_ReplacesExistingJob()
    {
        var edit = new TagEdit([], [], ChangeOp.Set, "24-200");
        Assert.Equal("a -- 24-200 render.mp4", Apply("a -- 24-117 render.mp4", edit));
    }

    [Fact]
    public void Add_Date_UsesDateOnlyWhenNotModifiedToday()
    {
        var edit = new TagEdit([], [], Date: ChangeOp.Set);
        Assert.Equal("a -- 2026-11-03 render.mp4", Apply("a -- render.mp4", edit, Earlier));
    }

    [Fact]
    public void Add_Date_IncludesTimeWhenModifiedToday()
    {
        var edit = new TagEdit([], [], Date: ChangeOp.Set);
        Assert.Equal("a -- 2026-12-22T09-05.mp4", Apply("a.mp4", edit, TodayModified));
    }

    [Fact]
    public void Add_Date_UpdatesExistingDate()
    {
        var edit = new TagEdit([], [], Date: ChangeOp.Set);
        Assert.Equal("a -- 2026-11-03 24-117 x.mp4", Apply("a -- 2025-01-01 24-117 x.mp4", edit, Earlier));
    }

    [Fact]
    public void Add_Everything_OrderIsDateJobTags()
    {
        var edit = new TagEdit(["final"], [], ChangeOp.Set, "24-117", ChangeOp.Set);
        Assert.Equal("a -- 2026-11-03 24-117 render final.mp4", Apply("a -- render.mp4", edit));
    }

    [Fact]
    public void Add_KeepsFlaggedTags()
    {
        Assert.Equal("a -- bogus render.mp4", Apply("a -- bogus.mp4", Add("render")));
    }

    // ---- Removing ----

    [Fact]
    public void Remove_Tags()
    {
        Assert.Equal("a -- 24-117 final.mp4", Apply("a -- 24-117 render final.mp4", Remove("render")));
    }

    [Fact]
    public void Remove_CanRemoveFlaggedTags()
    {
        Assert.Equal("a -- render.mp4", Apply("a -- bogus render.mp4", Remove("bogus")));
    }

    [Fact]
    public void Remove_LastTag_DropsDelimiter()
    {
        Assert.Equal("a.mp4", Apply("a -- render.mp4", Remove("render")));
    }

    [Fact]
    public void Remove_TagsLeavesDateAndJobAlone()
    {
        Assert.Equal("a -- 2026-01-01 24-117.mp4", Apply("a -- 2026-01-01 24-117 render.mp4", Remove("render")));
    }

    [Fact]
    public void Remove_DateOnlyWhenAsked()
    {
        var edit = new TagEdit([], [], Date: ChangeOp.Remove);
        Assert.Equal("a -- 24-117 render.mp4", Apply("a -- 2026-01-01 24-117 render.mp4", edit));
    }

    [Fact]
    public void Remove_Job()
    {
        var edit = new TagEdit([], [], Job: ChangeOp.Remove);
        Assert.Equal("a -- 2026-01-01 render.mp4", Apply("a -- 2026-01-01 24-117 render.mp4", edit));
    }

    [Fact]
    public void Remove_NotPresent_ReturnsOriginal()
    {
        Assert.Equal("a.mp4", Apply("a.mp4", Remove("render")));
    }

    [Fact]
    public void AddAndRemoveInOneEdit()
    {
        var edit = new TagEdit(["final"], ["draft"]);
        Assert.Equal("a -- render final.mp4", Apply("a -- draft render.mp4", edit));
    }

    // ---- Date formatting ----

    [Fact]
    public void FormatDate_UsesHyphenNotColonForTime()
    {
        Assert.Equal("2026-12-22T09-05", TaggedName.FormatDate(TodayModified, Now));
        Assert.Equal("2026-11-03", TaggedName.FormatDate(Earlier, Now));
    }
}
