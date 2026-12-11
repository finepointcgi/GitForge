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
    public void First_diverged_is_the_current_branch_or_a_trunk_never_a_feature_branch()
    {
        var feature = Branch(1, 1) with { Name = "feature/x" };
        var trunk = Branch(1, 1) with { Name = "develop" };
        var current = Branch(2, 2, current: true) with { Name = "work" };
        Assert.Equal(current, BranchDivergence.FirstDiverged([trunk, current]));
        Assert.Equal(trunk, BranchDivergence.FirstDiverged([feature, trunk]));
        Assert.Null(BranchDivergence.FirstDiverged([feature, Branch(0, 3)]));
        Assert.Null(BranchDivergence.FirstDiverged([]));
    }

    [Fact]
    public void ParseCherry_counts_commits_only_here_and_ones_already_upstream()
    {
        var output = "+ 1111111111111111111111111111111111111111\n- 2222222222222222222222222222222222222222\n- 3333333333333333333333333333333333333333\r\n\n";
        Assert.Equal((1, 2), BranchDivergence.ParseCherry(output));
        Assert.Equal((0, 0), BranchDivergence.ParseCherry(string.Empty));
    }

    [Fact]
    public void Backup_name_is_stable_and_sortable() =>
        Assert.Equal("backup/feature/x-20261211-142530", BranchDivergence.BackupName("feature/x", new DateTime(2026, 12, 11, 14, 25, 30)));
}
