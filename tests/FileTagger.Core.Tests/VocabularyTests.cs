using FileTagger.Core;

namespace FileTagger.Core.Tests;

public class VocabularyTests
{
    [Fact]
    public void ParseList_OnePerLine_SkipsBlanksCommentsAndDuplicates()
    {
        var r = Vocabulary.ParseList("render\r\n\r\n# comment\n  atl  \nrender\n");
        Assert.Equal(["render", "atl"], r.Valid);
        Assert.Empty(r.Rejected);
    }

    [Fact]
    public void ParseList_RejectsEntriesThatCannotBeATag()
    {
        var r = Vocabulary.ParseList("load in\nbad/tag\nwhat?\na--b\n2026-01-01\nok_tag");
        Assert.Equal(["ok_tag"], r.Valid);
        Assert.Equal(["load in", "bad/tag", "what?", "a--b", "2026-01-01"], r.Rejected);
    }

    [Fact]
    public void Describe_IsReadable()
    {
        var e = new TagEdit(["render", "atl"], ["draft"], ChangeOp.Set, "24-117", ChangeOp.Set);
        Assert.Equal("Added render, atl; removed draft; set job number 24-117; added/updated date", e.Describe());
        Assert.Equal("Removed date", new TagEdit([], [], Date: ChangeOp.Remove).Describe());
    }
}
