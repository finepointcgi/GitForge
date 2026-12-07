using GitForge.Core.Models;
using GitForge.UI.Services;

namespace GitForge.UI.Tests;

public class BranchCheckoutTests
{
    private static BranchHead Local(string name, bool current = false) =>
        new(name, $"refs/heads/{name}", "a1", IsRemote: false, IsCurrent: current, RemoteName: null, UpstreamName: null, Ahead: null, Behind: null);

    private static BranchHead Remote(string remote, string name) =>
        new($"{remote}/{name}", $"refs/remotes/{remote}/{name}", "a1", IsRemote: true, IsCurrent: false, RemoteName: remote, UpstreamName: null, Ahead: null, Behind: null);

    private static RepositorySnapshot Snapshot(string? head, BranchHead[] locals, BranchHead[] remotes) =>
        new("C:\\src\\app", "app", head, "a1", false, false, RepositoryOperation.None, locals, remotes, [], [], [], []);

    [Fact]
    public void LocalName_DropsOnlyTheRemotePrefix()
    {
        Assert.Equal("feature/login", BranchCheckout.LocalName(Remote("origin", "feature/login")));
        Assert.Equal("main", BranchCheckout.LocalName(Remote("upstream", "main")));
    }

    [Fact]
    public void IsCheckedOut_CoversTheCurrentBranchAndItsRemoteNamesake()
    {
        Assert.True(BranchCheckout.IsCheckedOut(Local("main", current: true), "main"));
        Assert.True(BranchCheckout.IsCheckedOut(Remote("origin", "main"), "main"));
        Assert.False(BranchCheckout.IsCheckedOut(Local("fix/crash"), "main"));
        Assert.False(BranchCheckout.IsCheckedOut(Remote("origin", "fix/crash"), "main"));
        Assert.False(BranchCheckout.IsCheckedOut(Remote("origin", "main"), null)); // detached HEAD
    }

    [Fact]
    public void AtCommit_PrefersALocalBranchThatIsNotCheckedOut()
    {
        var snapshot = Snapshot("main", [Local("main", current: true), Local("fix/crash")], [Remote("origin", "main")]);
        RefLabel[] labels = [new("main", RefKind.LocalBranch, IsCurrent: true), new("fix/crash", RefKind.LocalBranch), new("origin/main", RefKind.RemoteBranch)];

        Assert.Equal("fix/crash", BranchCheckout.AtCommit(labels, snapshot)?.Name);
    }

    [Fact]
    public void AtCommit_FallsBackToARemoteOnlyBranch()
    {
        var snapshot = Snapshot("main", [Local("main", current: true)], [Remote("origin", "main"), Remote("origin", "feature/remote-only")]);
        RefLabel[] labels = [new("origin/feature/remote-only", RefKind.RemoteBranch)];

        var branch = BranchCheckout.AtCommit(labels, snapshot);

        Assert.NotNull(branch);
        Assert.True(branch.IsRemote);
        Assert.Equal("origin/feature/remote-only", branch.Name);
    }

    [Fact]
    public void AtCommit_IsNull_ForTheCurrentBranchOrItsRemote_TagsAndPlainCommits()
    {
        var snapshot = Snapshot("main", [Local("main", current: true)], [Remote("origin", "main")]);

        Assert.Null(BranchCheckout.AtCommit([new("main", RefKind.LocalBranch, IsCurrent: true), new("origin/main", RefKind.RemoteBranch)], snapshot));
        Assert.Null(BranchCheckout.AtCommit([new("v1.0", RefKind.Tag)], snapshot));
        Assert.Null(BranchCheckout.AtCommit(null, snapshot));
    }
}
