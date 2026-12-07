using GitForge.Core.Models;
using GitForge.UI.Services;

namespace GitForge.UI.Tests;

public class FileSelectionTests
{
    private static readonly string[] Rows = ["a.txt", "b.txt", "c.txt", "d.txt", "e.txt"];

    private static FileStatusEntry Unstaged(string path) => new(path, null, FileChangeKind.Modified, StagingArea.Unstaged);

    private static FileStatusEntry Staged(string path) => new(path, null, FileChangeKind.Modified, StagingArea.Staged);

    private static string[] Picked(FileSelection s) => s.In(Rows.Select(Unstaged).ToList()).Select(f => f.Path).ToArray();

    [Fact]
    public void Click_PicksOnlyTheClickedFile()
    {
        var s = new FileSelection();
        s.Click(StagingArea.Unstaged, Rows, "b.txt", ctrl: false, shift: false);
        Assert.True(s.Click(StagingArea.Unstaged, Rows, "d.txt", ctrl: false, shift: false));

        Assert.Equal(["d.txt"], Picked(s));
    }

    [Fact]
    public void CtrlClick_AddsAndRemovesFiles()
    {
        var s = new FileSelection();
        s.Click(StagingArea.Unstaged, Rows, "a.txt", ctrl: false, shift: false);
        Assert.True(s.Click(StagingArea.Unstaged, Rows, "c.txt", ctrl: true, shift: false));
        Assert.True(s.Click(StagingArea.Unstaged, Rows, "e.txt", ctrl: true, shift: false));
        Assert.Equal(["a.txt", "c.txt", "e.txt"], Picked(s));

        Assert.False(s.Click(StagingArea.Unstaged, Rows, "c.txt", ctrl: true, shift: false));
        Assert.Equal(["a.txt", "e.txt"], Picked(s));
    }

    [Fact]
    public void ShiftClick_PicksTheRangeFromTheAnchorInEitherDirection()
    {
        var s = new FileSelection();
        s.Click(StagingArea.Unstaged, Rows, "b.txt", ctrl: false, shift: false);
        s.Click(StagingArea.Unstaged, Rows, "d.txt", ctrl: false, shift: true);
        Assert.Equal(["b.txt", "c.txt", "d.txt"], Picked(s));

        // The anchor stays on b.txt, so the next Shift+click resizes the range.
        s.Click(StagingArea.Unstaged, Rows, "a.txt", ctrl: false, shift: true);
        Assert.Equal(["a.txt", "b.txt"], Picked(s));
    }

    [Fact]
    public void CtrlShiftClick_AddsARangeToThePickedFiles()
    {
        var s = new FileSelection();
        s.Click(StagingArea.Unstaged, Rows, "a.txt", ctrl: false, shift: false);
        s.Click(StagingArea.Unstaged, Rows, "c.txt", ctrl: true, shift: false);
        s.Click(StagingArea.Unstaged, Rows, "e.txt", ctrl: true, shift: true);

        Assert.Equal(["a.txt", "c.txt", "d.txt", "e.txt"], Picked(s));
    }

    [Fact]
    public void ShiftClick_ExtendsFromTheOpenFile_WhenNothingIsPickedInThatList()
    {
        var s = new FileSelection();
        s.Click(StagingArea.Unstaged, Rows, "d.txt", ctrl: false, shift: true, current: "b.txt");

        Assert.Equal(["b.txt", "c.txt", "d.txt"], Picked(s));
    }

    [Fact]
    public void PickingInTheOtherList_StartsOver()
    {
        var s = new FileSelection();
        s.Click(StagingArea.Unstaged, Rows, "a.txt", ctrl: false, shift: false);
        s.Click(StagingArea.Unstaged, Rows, "b.txt", ctrl: true, shift: false);

        s.Click(StagingArea.Staged, ["x.txt", "y.txt"], "y.txt", ctrl: true, shift: false);

        Assert.Equal(StagingArea.Staged, s.Area);
        Assert.Equal(1, s.Count);
        Assert.True(s.Contains(StagingArea.Staged, "y.txt"));
        Assert.False(s.Contains(StagingArea.Unstaged, "a.txt"));
        Assert.Equal(["y.txt"], s.In([Staged("x.txt"), Staged("y.txt"), Unstaged("y.txt")]).Select(f => f.Path));
    }

    [Fact]
    public void Prune_ForgetsFilesThatLeftTheList()
    {
        var s = new FileSelection();
        s.Click(StagingArea.Unstaged, Rows, "a.txt", ctrl: false, shift: false);
        s.Click(StagingArea.Unstaged, Rows, "c.txt", ctrl: false, shift: true);

        s.Prune([Unstaged("b.txt"), Unstaged("d.txt"), Staged("a.txt")]);

        Assert.Equal(["b.txt"], Picked(s));
    }
}
