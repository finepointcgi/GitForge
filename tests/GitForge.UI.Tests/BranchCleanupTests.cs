using GitForge.Core.Models;
using GitForge.UI.Services;

namespace GitForge.UI.Tests;

public class BranchCleanupTests
{
    private static BranchHead Local(string name, bool current = false) =>
        new(name, $"refs/heads/{name}", "a1", IsRemote: false, IsCurrent: current, RemoteName: null, UpstreamName: null, Ahead: null, Behind: null);

    private static BranchHead Remote(string remote, string name) =>
        new($"{remote}/{name}", $"refs/remotes/{remote}/{name}", "b2", IsRemote: true, IsCurrent: false, RemoteName: remote, UpstreamName: null, Ahead: null, Behind: null);

    private static RepositorySnapshot Snapshot(BranchHead[] locals, BranchHead[] remotes) =>
        new("C:\\src\\app", "app", null, null, false, false, RepositoryOperation.None, locals, remotes, [], [], [], []);

    [Fact]
    public void BaseCandidates_PutTheRemoteDefaultBranchFirstAndTheCurrentBranchLast()
    {
        var snapshot = Snapshot(
            [Local("main"), Local("develop"), Local("feature/ddil", current: true)],
            [Remote("upstream", "main"), Remote("origin", "main"), Remote("origin", "develop"), Remote("origin", "feature/main")]);

        Assert.Equal(["origin/develop", "origin/main", "upstream/main", "main", "develop", "feature/ddil"],
            BranchCleanup.BaseCandidates(snapshot, "origin/develop", "feature/ddil"));

        // No remote default (or one that no longer exists): trunk names in order, never a branch that merely ends in "main".
        Assert.Equal(["origin/main", "upstream/main", "main", "origin/develop", "develop", "feature/ddil"],
            BranchCleanup.BaseCandidates(snapshot, "origin/gone", "feature/ddil"));
    }

    [Fact]
    public void BaseCandidates_FallBackToTheCurrentBranch()
    {
        var snapshot = Snapshot([Local("work", current: true)], []);
        Assert.Equal(["work"], BranchCleanup.BaseCandidates(snapshot, null, "work"));
        Assert.Empty(BranchCleanup.BaseCandidates(snapshot, null, null));
    }

    [Fact]
    public void NotOnRemote_ListsBranchesDeletedOnTheRemoteAndNeverPushed()
    {
        static BranchHead Tracking(string name, bool gone) =>
            new(name, $"refs/heads/{name}", "a1", IsRemote: false, IsCurrent: false, RemoteName: "origin", UpstreamName: $"origin/{name}", Ahead: gone ? null : 0, Behind: gone ? null : 0);

        var snapshot = Snapshot(
            [Local("main"), Local("work", current: true), Tracking("feature/merged", gone: true), Tracking("feature/live", gone: false), Local("spike"), Local("release/1.0"), Local("develop")],
            [Remote("origin", "main"), Remote("origin", "feature/live"), Remote("upstream", "release/1.0")]);

        // main and release/1.0 are on a remote (tracked or not), work is current, and a never-pushed develop is a trunk.
        Assert.Equal(["feature/merged", "spike"], BranchCleanup.NotOnRemote(snapshot).Select(b => b.Name));
    }

    private static BranchHead At(string name, string tip, bool current = false) =>
        new(name, $"refs/heads/{name}", tip, IsRemote: false, IsCurrent: current, RemoteName: null, UpstreamName: null, Ahead: null, Behind: null);

    private static BranchHead Tracking(string name, string tip, bool gone) =>
        new(name, $"refs/heads/{name}", tip, IsRemote: false, IsCurrent: false, RemoteName: "origin", UpstreamName: $"origin/{name}", Ahead: gone ? null : 0, Behind: gone ? null : 0);

    private static BranchHead RemoteAt(string name, string tip) =>
        new($"origin/{name}", $"refs/remotes/origin/{name}", tip, IsRemote: true, IsCurrent: false, RemoteName: "origin", UpstreamName: null, Ahead: null, Behind: null);

    private static WorktreeInfo Worktree(string folder, string? branch, bool main = false, bool current = false, bool locked = false, bool prunable = false) =>
        new($"C:\\src\\{folder}", "c3", branch, main, current, IsBare: false, LockReason: null, IsLocked: locked, IsPrunable: prunable);

    [Fact]
    public void Stale_ListsGoneBranchesAndLocalOnlyBranchesAlreadyMerged()
    {
        var snapshot = Snapshot(
            [
                At("main", "m1"), At("work", "w1", current: true),
                Tracking("feature/gone", "g1", gone: true), Tracking("feature/live-merged", "l1", gone: false),
                At("done", "d1"), At("moved", "v2"), At("fresh", "b1"), At("wip", "u1"),
                At("in-worktree", "i1"), At("worktree-folder-deleted", "f1"),
            ],
            [RemoteAt("main", "b1"), RemoteAt("feature/live-merged", "l1")]);
        var worktrees = new[] { Worktree("app", "work", main: true, current: true), Worktree("wt-a", "in-worktree"), Worktree("wt-b", "worktree-folder-deleted", prunable: true) };

        // ListMergedAsync's answer: tips at check time. "moved" got a commit since; "fresh" sits at origin/main's own commit.
        var merged = new Dictionary<string, string>
        {
            ["main"] = "m1", ["feature/live-merged"] = "l1", ["done"] = "d1", ["moved"] = "v1", ["fresh"] = "b1",
            ["in-worktree"] = "i1", ["worktree-folder-deleted"] = "f1",
        };

        // A gone branch is stale merged or not; a tracked branch on the remote and the trunk never are.
        Assert.Equal(["feature/gone", "done", "worktree-folder-deleted"], BranchCleanup.Stale(snapshot, worktrees, merged, "origin/main").Select(b => b.Name));

        // With no merged check yet, only branches deleted on the remote are stale.
        Assert.Equal(["feature/gone"], BranchCleanup.Stale(snapshot, worktrees, new Dictionary<string, string>(), null).Select(b => b.Name));
    }

    [Fact]
    public void StaleWorktrees_ListsFolderDeletedAndDetachedLinkedWorktrees()
    {
        var worktrees = new[]
        {
            Worktree("app", null, main: true),                        // main worktree, even detached
            Worktree("here", null, current: true),                    // the one open in this tab
            Worktree("detached", null),
            Worktree("deleted", "topic", prunable: true),
            Worktree("deleted-detached", null, prunable: true),
            Worktree("locked", null, locked: true, prunable: true),   // git keeps locked worktrees
            Worktree("active", "feature/x"),
            Worktree("holds-stale", "feature/gone", prunable: true),  // cleaned up with its branch
        };

        Assert.Equal(["detached", "deleted", "deleted-detached"], BranchCleanup.StaleWorktrees(worktrees, ["feature/gone"]).Select(w => w.Name));
    }

    [Fact]
    public void Suggest_CountsStaleBranchesAndWorktreesOnlyWhenThereAreAny()
    {
        var clean = Snapshot([At("main", "m1", current: true), Tracking("feature/live", "l1", gone: false)], [RemoteAt("main", "m1"), RemoteAt("feature/live", "l1")]);
        var none = BranchCleanup.Suggest(clean, [Worktree("app", "main", main: true, current: true), Worktree("wt", "feature/live")], new Dictionary<string, string>(), "origin/main");
        Assert.Same(CleanupSuggestions.None, none);
        Assert.Equal(0, none.Count);
        Assert.Null(none.Summary);

        var stale = Snapshot([At("main", "m1", current: true), Tracking("a", "a1", gone: true), Tracking("b", "b1", gone: true)], [RemoteAt("main", "m1")]);
        var suggestions = BranchCleanup.Suggest(stale, [Worktree("app", "main", main: true, current: true), Worktree("old", null)], new Dictionary<string, string>(), "origin/main");
        Assert.Equal(3, suggestions.Count);
        Assert.Equal("2 stale branches and 1 stale worktree", suggestions.Summary);
        Assert.Equal("1 stale worktree", (suggestions with { Branches = [] }).Summary);
        Assert.Equal("1 stale branch", (suggestions with { Branches = suggestions.Branches.Take(1).ToList(), Worktrees = [] }).Summary);
    }

    [Theory]
    [InlineData("refs/remotes/origin/main\n", "origin/main")]
    [InlineData("refs/remotes/upstream/release/2.0", "upstream/release/2.0")]
    [InlineData("refs/remotes/", null)]
    [InlineData("", null)]
    public void RemoteDefault_ReadsSymbolicRefOutput(string output, string? expected) =>
        Assert.Equal(expected, BranchCleanup.RemoteDefault(output));
}
