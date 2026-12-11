using GitForge.Core.Models;
using GitForge.UI.Services;
using Xunit;

namespace GitForge.UI.Tests;

public sealed class BranchDivergenceTests
{
    private static BranchHead Branch(int? ahead, int? behind, bool current = false, string? upstream = "origin/master", bool remote = false) =>
        new("master", "refs/heads/master", "abc", remote, current, "origin", upstream, ahead, behind);

    [Theory]
    [InlineData(57, 145, true)]
    [InlineData(0, 145, false)]
    [InlineData(57, 0, false)]
    [InlineData(null, null, false)] // upstream deleted on the remote
    public void Diverged_needs_commits_in_both_directions(int? ahead, int? behind, bool expected) =>
        Assert.Equal(expected, BranchDivergence.IsDiverged(Branch(ahead, behind)));

    [Fact]
    public void No_upstream_or_remote_branch_is_never_diverged()
    {
        Assert.False(BranchDivergence.IsDiverged(Branch(1, 1, upstream: null)));
        Assert.False(BranchDivergence.IsDiverged(Branch(1, 1, remote: true)));
    }

    [Fact]
    public void First_diverged_prefers_the_current_branch()
    {
        var other = Branch(1, 1) with { Name = "dev" };
        var current = Branch(2, 2, current: true);
        Assert.Equal(current, BranchDivergence.FirstDiverged([other, current]));
        Assert.Equal(other, BranchDivergence.FirstDiverged([other, Branch(0, 3)]));
        Assert.Null(BranchDivergence.FirstDiverged([Branch(0, 3)]));
    }

    [Fact]
    public void Backup_name_is_stable_and_sortable() =>
        Assert.Equal("backup/feature/x-20261211-142530", BranchDivergence.BackupName("feature/x", new DateTime(2026, 12, 11, 14, 25, 30)));
}
