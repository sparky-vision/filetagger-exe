// FileTagger: add and remove tags in file names.
// Copyright (C) 2026 Craig
// SPDX-License-Identifier: GPL-3.0-or-later
// Additional permission under GPLv3 section 7: see LICENSE-EXCEPTION.

using FileTagger.Core;

namespace FileTagger.Core.Tests;

public class CommandLineTests
{
    private static readonly Vocabulary Vocab = new(
        tags: ["render", "final", "film", "draft", "stage"],
        jobs: ["900636", "900641"]);

    [Fact]
    public void ShowNameTypedInsteadOfNumber_SaysToPressTab()
    {
        var v = new Vocabulary([new ListEntry("render")], [new ListEntry("900636", "Spring Gala")]);
        var r = CommandLine.Parse("render spring", v);
        Assert.False(r.IsValid);
        Assert.Contains(r.Problems, p => p.StartsWith("Show name: spring") && p.Contains("Tab"));
        Assert.DoesNotContain(r.Problems, p => p.StartsWith("Not approved"));
    }

    [Fact]
    public void BareWordAdds_DashRemoves()
    {
        var r = CommandLine.Parse("render final -draft", Vocab);
        Assert.True(r.IsValid);
        Assert.Equal(["render", "final"], r.Edit.Add);
        Assert.Equal(["draft"], r.Edit.Remove);
    }

    [Fact]
    public void JobAndDateWords()
    {
        var r = CommandLine.Parse("900636 @date", Vocab);
        Assert.Equal(ChangeOp.Set, r.Edit.Job);
        Assert.Equal("900636", r.Edit.JobNumber);
        Assert.Equal(ChangeOp.Set, r.Edit.Date);

        r = CommandLine.Parse("-@job -@date", Vocab);
        Assert.Equal(ChangeOp.Remove, r.Edit.Job);
        Assert.Equal(ChangeOp.Remove, r.Edit.Date);

        Assert.Equal(ChangeOp.Remove, CommandLine.Parse("-900636", Vocab).Edit.Job);
    }

    [Fact]
    public void LaterWordWins()
    {
        var r = CommandLine.Parse("render -render", Vocab);
        Assert.Empty(r.Edit.Add);
        Assert.Equal(["render"], r.Edit.Remove);
    }

    [Fact]
    public void Problems_AreReported()
    {
        var r = CommandLine.Parse("rendr @dat 900636 900641", Vocab);
        Assert.False(r.IsValid);
        Assert.Contains(r.Problems, p => p.Contains("rendr"));
        Assert.Contains(r.Problems, p => p.Contains("@dat"));
        Assert.Contains(r.Problems, p => p.Contains("Only one job number"));
    }

    [Fact]
    public void RemovingANonApprovedTagIsAllowed()
    {
        var r = CommandLine.Parse("-oldtag", Vocab);
        Assert.True(r.IsValid);
        Assert.Equal(["oldtag"], r.Edit.Remove);
    }

    [Fact]
    public void WordBeingTyped_IsNotAProblemYet_ButCompleteWordsStillCount()
    {
        const string line = "render fin";
        var r = CommandLine.Parse(line, Vocab, caret: line.Length);
        Assert.True(r.IsValid);
        Assert.Equal(["render"], r.Edit.Add);

        // A finished word at the caret is used, so preview and commit agree.
        const string line2 = "final";
        Assert.Equal(["final"], CommandLine.Parse(line2, Vocab, caret: line2.Length).Edit.Add);

        // Without a caret the unfinished word is a problem.
        Assert.False(CommandLine.Parse(line, Vocab).IsValid);
    }

    [Fact]
    public void SetTag_EditsLineInPlace()
    {
        Assert.Equal("final render ", CommandLine.SetTag("render final", "render", ChangeOp.Set));
        Assert.Equal("final -render ", CommandLine.SetTag("render final", "render", ChangeOp.Remove));
        Assert.Equal("final ", CommandLine.SetTag("-render final", "render", ChangeOp.None));
        Assert.Equal("", CommandLine.SetTag("render", "render", ChangeOp.None));
    }

    [Fact]
    public void SetJobAndDate_ReplaceOldWords()
    {
        Assert.Equal("render 900641 ", CommandLine.SetJob("900636 render", ChangeOp.Set, "900641", Vocab));
        Assert.Equal("render -@job ", CommandLine.SetJob("render -900636", ChangeOp.Remove, null, Vocab));
        Assert.Equal("render ", CommandLine.SetDate("@date render", ChangeOp.None));
        Assert.Equal("render -@date ", CommandLine.SetDate("render @date", ChangeOp.Remove));
    }

    [Fact]
    public void Complete_TagsJobsAndCommands()
    {
        Assert.Equal(["final", "film"], CommandLine.Complete("f", Vocab, []));
        Assert.Equal(["900636", "900641"], CommandLine.Complete("9006", Vocab, []));
        Assert.Equal(["@date"], CommandLine.Complete("@", Vocab, []));
        Assert.Equal(["-@date", "-@job"], CommandLine.Complete("-@", Vocab, []));
        // Tags on the files come first after '-', including non-approved ones.
        Assert.Equal(["-oldtag"], CommandLine.Complete("-o", Vocab, ["oldtag"]));
        Assert.Equal(["-stage"], CommandLine.Complete("-st", Vocab, ["stage"]));
        Assert.Empty(CommandLine.Complete("", Vocab, []));
    }

    [Fact]
    public void CommonPrefix_Works()
    {
        Assert.Equal("fi", CommandLine.CommonPrefix(["final", "film"]));
        Assert.Equal("fin", CommandLine.CommonPrefix(["final", "finish"]));
        Assert.Equal("9006", CommandLine.CommonPrefix(["900636", "900641"]));
    }
}
