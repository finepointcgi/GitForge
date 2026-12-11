using GitForge.Core.Abstractions;
using GitForge.Core.Models;
using GitForge.Git;
using GitForge.Git.Cli;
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
        // A merged branch is stale even while a worktree holds it; cleanup removes the worktree with it.
        Assert.Equal(["feature/gone", "done", "in-worktree", "worktree-folder-deleted"], BranchCleanup.Stale(snapshot, worktrees, merged, "origin/main").Select(b => b.Name));

        // With no merged check yet, only branches deleted on the remote are stale.
        Assert.Equal(["feature/gone"], BranchCleanup.Stale(snapshot, worktrees, new Dictionary<string, string>(), null).Select(b => b.Name));
    }

    [Fact]
    public void Stale_LeavesOutBranchesTheMainFolderHolds()
    {
        // The tab is on a linked worktree; the main folder holds a merged branch or one deleted on the remote.
        static BranchHead Gone(string name) =>
            new(name, $"refs/heads/{name}", "g1", IsRemote: false, IsCurrent: false, RemoteName: "origin", UpstreamName: $"origin/{name}", Ahead: null, Behind: null);

        var snapshot = Snapshot([At("main", "m1"), At("here", "h1", current: true), At("done", "d1"), At("other", "o1"), Gone("gone-held")], [RemoteAt("main", "b1")]);
        var merged = new Dictionary<string, string> { ["done"] = "d1", ["other"] = "o1" };
        var linked = Worktree("wt", "here", current: true);

        // The main folder can't be removed, so these would never be cleaned up from this tab.
        Assert.Equal(["other", "gone-held"], BranchCleanup.Stale(snapshot, [Worktree("app", "done", main: true), linked], merged, "origin/main").Select(b => b.Name));
        Assert.Equal(["done", "other"], BranchCleanup.Stale(snapshot, [Worktree("app", "gone-held", main: true), linked], merged, "origin/main").Select(b => b.Name));
    }
    [Theory]
    [InlineData("backup/master-20261001-120000", true)]
    [InlineData("backup/feature/x-20260101-000000", true)]
    [InlineData("backup/master-20261201-120000", false)] // 10 days old
    [InlineData("backup/master", false)]
    [InlineData("backup/-20260101-000000", false)] // no branch name
    [InlineData("mybackup/master-20260101-000000", false)]
    [InlineData("backup/master-20269999-000000", false)] // not a date
    public void IsOldBackup_MatchesOnlyResetBackupsPastTheirRetention(string name, bool expected) =>
        Assert.Equal(expected, BranchCleanup.IsOldBackup(name, new DateTime(2026, 12, 11, 12, 0, 0)));

    [Fact]
    public void Stale_IncludesOldResetBackupsEvenWhenNotMerged()
    {
        var snapshot = Snapshot(
            [At("main", "m1"), At("work", "w1", current: true), At("backup/master-20261001-120000", "k1"), At("backup/master-20261205-120000", "k2")],
            [RemoteAt("main", "b1")]);

        // Neither backup is merged; only the one past the retention is stale.
        Assert.Equal(["backup/master-20261001-120000"],
            BranchCleanup.Stale(snapshot, [], new Dictionary<string, string>(), "origin/main", new DateTime(2026, 12, 11, 12, 0, 0)).Select(b => b.Name));
    }
    [Fact]
    public void StaleWorktrees_ListsFolderDeletedDetachedAndLockedLinkedWorktrees()
    {
        var worktrees = new[]
        {
            Worktree("app", null, main: true),                        // main worktree, even detached
            Worktree("here", null, current: true),                    // the one open in this tab
            Worktree("detached", null),
            Worktree("deleted", "topic", prunable: true),
            Worktree("deleted-detached", null, prunable: true),
            Worktree("locked", null, locked: true),                   // offered; Clean up asks before unlocking it
            Worktree("locked-branch", "feature/y", locked: true),     // a live branch, not stale
            Worktree("active", "feature/x"),
            Worktree("holds-stale", "feature/gone", prunable: true),  // cleaned up with its branch
        };

        Assert.Equal(["detached", "deleted", "deleted-detached", "locked"], BranchCleanup.StaleWorktrees(worktrees, ["feature/gone"]).Select(w => w.Name));
    }

    [Fact]
    public void WorktreeCleanupItem_NamesWhatRemovingLosesAndAsksOnlyThen()
    {
        var detached = Worktree("wt", null);
        var clean = new WorktreeCleanupItem(detached, WorktreeCheck.Clean);
        Assert.Empty(clean.Risks);
        Assert.False(clean.NeedsConfirmation);
        Assert.Equal(string.Empty, BranchCleanup.Sentence(clean.Risks));

        var dirty = new WorktreeCleanupItem(detached, new WorktreeCheck(HasChanges: true, CheckFailed: false, LostCommits: 2));
        Assert.Equal(["uncommitted changes", "2 commits on no branch"], dirty.Risks);
        Assert.True(dirty.NeedsConfirmation);
        Assert.True(dirty.Check.DiscardsChanges);
        Assert.Equal("Uncommitted changes, 2 commits on no branch.", BranchCleanup.Sentence(dirty.Risks));

        var unreadable = new WorktreeCleanupItem(detached, new WorktreeCheck(HasChanges: false, CheckFailed: true, LostCommits: 0));
        Assert.Equal(["could not be checked for changes"], unreadable.Risks);
        Assert.True(unreadable.Check.DiscardsChanges);

        var locked = new WorktreeCleanupItem(detached with { IsLocked = true, LockReason = "codex task." }, WorktreeCheck.Clean);
        Assert.Equal(["locked: codex task."], locked.Risks);
        Assert.True(locked.NeedsConfirmation);
        Assert.False(locked.Check.DiscardsChanges);
        Assert.Equal("Locked: codex task.", BranchCleanup.Sentence(locked.Risks));
        Assert.Equal(["locked"], new WorktreeCleanupItem(detached with { IsLocked = true }, WorktreeCheck.Clean).Risks);

        Assert.Equal("Removed worktrees cannot be restored. Locks are lifted.", BranchCleanup.ConfirmationText([locked]));
        Assert.Equal(
            "Removed worktrees cannot be restored. Uncommitted changes are discarded, commits on no branch are lost, and locks are lifted. To keep those commits, cancel and create a branch on them first.",
            BranchCleanup.ConfirmationText([dirty, locked]));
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

    // ---------- Removing worktrees, against real git ----------

    [Fact]
    public async Task RemoveWorktree_RemovesACleanDetachedWorktreeButNeverTheMainOne()
    {
        await using var s = await Scratch.CreateAsync();
        var wt = await s.AddDetachedAsync("agent-1");
        var listed = await s.Worktrees.ListAsync();
        Assert.Equal([wt], BranchCleanup.StaleWorktrees(listed, []));
        var check = await BranchCleanup.CheckWorktreeAsync(s.Worktrees, wt);
        Assert.Equal(WorktreeCheck.Clean, check);
        Assert.False(new WorktreeCleanupItem(wt, check).NeedsConfirmation);

        var main = listed.Single(w => w.IsMain);
        await Assert.ThrowsAsync<InvalidOperationException>(() => BranchCleanup.RemoveWorktreeAsync(s.Worktrees, new(main, WorktreeCheck.Clean)));

        Assert.Equal(WorktreeRemoval.Removed, await BranchCleanup.RemoveWorktreeAsync(s.Worktrees, new(wt, check)));
        Assert.Null(await s.FindAsync("agent-1"));
        Assert.False(Directory.Exists(wt.Path));
        Assert.Equal(WorktreeRemoval.AlreadyGone, await BranchCleanup.RemoveWorktreeAsync(s.Worktrees, new(wt, check)));
    }

    [Fact]
    public async Task RemoveWorktree_DiscardsUncommittedChangesOnlyWhenTheCheckFoundThem()
    {
        await using var s = await Scratch.CreateAsync();
        var wt = await s.AddDetachedAsync("dirty");
        var checkedClean = await BranchCleanup.CheckWorktreeAsync(s.Worktrees, wt);
        await File.WriteAllTextAsync(Path.Combine(wt.Path, "a.txt"), "edited\n");
        await File.WriteAllTextAsync(Path.Combine(wt.Path, "new.txt"), "untracked\n");

        // Checked clean, changed since: kept, changes and all.
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => BranchCleanup.RemoveWorktreeAsync(s.Worktrees, new(wt, checkedClean)));
        Assert.Contains("uncommitted changes", ex.Message, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(wt.Path, "new.txt")));

        var check = await BranchCleanup.CheckWorktreeAsync(s.Worktrees, wt);
        Assert.Equal(new WorktreeCheck(HasChanges: true, CheckFailed: false, LostCommits: 0), check);
        var item = new WorktreeCleanupItem(wt, check);
        Assert.True(item.NeedsConfirmation);
        Assert.Equal(WorktreeRemoval.Removed, await BranchCleanup.RemoveWorktreeAsync(s.Worktrees, item));
        Assert.False(Directory.Exists(wt.Path));
    }

    [Fact]
    public async Task RemoveWorktree_KeepsADetachedWorktreeWhoseHeadMovedAndCountsCommitsOnNoBranch()
    {
        await using var s = await Scratch.CreateAsync();
        var wt = await s.AddDetachedAsync("moved");
        Assert.Equal(WorktreeCheck.Clean, await BranchCleanup.CheckWorktreeAsync(s.Worktrees, wt));
        await Scratch.RunAsync(wt.Path, "commit", "-q", "--allow-empty", "-m", "only here");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => BranchCleanup.RemoveWorktreeAsync(s.Worktrees, new(wt, WorktreeCheck.Clean)));
        Assert.Contains("different commit", ex.Message, StringComparison.Ordinal);
        Assert.True(Directory.Exists(wt.Path));

        var now = (await s.FindAsync("moved"))!;
        var check = await BranchCleanup.CheckWorktreeAsync(s.Worktrees, now);
        Assert.Equal(new WorktreeCheck(HasChanges: false, CheckFailed: false, LostCommits: 1), check);
        Assert.Equal(["1 commit on no branch"], new WorktreeCleanupItem(now, check).Risks);
        Assert.Equal(WorktreeRemoval.Removed, await BranchCleanup.RemoveWorktreeAsync(s.Worktrees, new(now, check)));
    }

    [Fact]
    public async Task RemoveWorktree_UnlocksOnlyWhatWasLockedWhenChecked()
    {
        await using var s = await Scratch.CreateAsync();
        var wt = await s.AddDetachedAsync("locked");
        await s.Worktrees.LockAsync(wt.Path, "agent task");
        var locked = (await s.FindAsync("locked"))!;
        Assert.Equal((true, "agent task"), (locked.IsLocked, locked.LockReason));
        Assert.Equal([locked], BranchCleanup.StaleWorktrees(await s.Worktrees.ListAsync(), []));

        // Locked after it was checked: kept, still locked.
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => BranchCleanup.RemoveWorktreeAsync(s.Worktrees, new(wt, WorktreeCheck.Clean)));
        Assert.Contains("locked", ex.Message, StringComparison.Ordinal);
        Assert.True((await s.FindAsync("locked"))!.IsLocked);

        var item = new WorktreeCleanupItem(locked, await BranchCleanup.CheckWorktreeAsync(s.Worktrees, locked));
        Assert.Equal(["locked: agent task"], item.Risks);
        Assert.Equal(WorktreeRemoval.Removed, await BranchCleanup.RemoveWorktreeAsync(s.Worktrees, item));
        Assert.Null(await s.FindAsync("locked"));

        // Locked with its folder gone: git does not list it as prunable, but it can still be unlocked and forgotten.
        var far = await s.AddDetachedAsync("far");
        await s.Worktrees.LockAsync(far.Path, null);
        Directory.Delete(far.Path, recursive: true);
        far = (await s.FindAsync("far"))!;
        Assert.Equal((true, false), (far.IsLocked, far.IsPrunable));
        Assert.Equal(WorktreeRemoval.Forgotten, await BranchCleanup.RemoveWorktreeAsync(s.Worktrees, new(far, WorktreeCheck.Clean)));
        Assert.Single(await s.Worktrees.ListAsync());
    }

    [Fact]
    public async Task RemoveWorktree_PutsTheLockBackWhenRemovingFails()
    {
        await using var s = await Scratch.CreateAsync();
        var wt = await s.AddDetachedAsync("busy");
        await s.Worktrees.LockAsync(wt.Path, "in use");
        var locked = (await s.FindAsync("busy"))!;

        await Assert.ThrowsAsync<IOException>(() => BranchCleanup.RemoveWorktreeAsync(new RemoveFails(s.Worktrees), new(locked, WorktreeCheck.Clean)));
        var after = (await s.FindAsync("busy"))!;
        Assert.Equal((true, "in use"), (after.IsLocked, after.LockReason));
        Assert.True(Directory.Exists(wt.Path));
    }

    [Fact]
    public async Task PruneChosen_ForgetsMissingWorktreesOnlyWhenEveryOneWasChosen()
    {
        await using var s = await Scratch.CreateAsync();
        var gone = await s.AddDetachedAsync("gone");
        var other = await s.AddDetachedAsync("other");
        var broken = await s.AddDetachedAsync("broken");
        Directory.Delete(gone.Path, recursive: true);
        Directory.Delete(other.Path, recursive: true);
        File.Delete(Path.Combine(broken.Path, ".git")); // the folder stays, but git can no longer reach it

        var missing = (await s.Worktrees.ListAsync()).Where(w => w.IsPrunable).ToList();
        Assert.Equal(["broken", "gone", "other"], missing.Select(w => w.Name).Order(StringComparer.Ordinal));
        Assert.Equal(missing, BranchCleanup.StaleWorktrees(await s.Worktrees.ListAsync(), []).OrderBy(w => w.Name, StringComparer.Ordinal));
        foreach (var w in missing) Assert.Equal(WorktreeCheck.Clean, await BranchCleanup.CheckWorktreeAsync(s.Worktrees, w));

        // "other" was not chosen, and prune would forget it too: it does not run.
        var chosen = missing.Where(w => w.Name != "other").Select(w => new WorktreeCleanupItem(w, WorktreeCheck.Clean)).ToList();
        Assert.Empty(await BranchCleanup.PruneChosenAsync(s.Worktrees, chosen));
        Assert.Equal(3, (await s.Worktrees.ListAsync()).Count(w => w.IsPrunable));

        // One at a time instead. git worktree remove cannot match the one whose .git file is gone.
        Assert.Equal(WorktreeRemoval.Forgotten, await BranchCleanup.RemoveWorktreeAsync(s.Worktrees, chosen.Single(c => c.Worktree.Name == "gone")));
        Assert.Null(await s.FindAsync("gone"));
        await Assert.ThrowsAsync<GitCommandException>(() => BranchCleanup.RemoveWorktreeAsync(s.Worktrees, chosen.Single(c => c.Worktree.Name == "broken")));

        // Every missing one chosen: a single prune forgets them all and leaves the folder that still exists.
        var rest = (await s.Worktrees.ListAsync()).Where(w => w.IsPrunable).Select(w => new WorktreeCleanupItem(w, WorktreeCheck.Clean)).ToList();
        var pruned = await BranchCleanup.PruneChosenAsync(s.Worktrees, rest);
        Assert.Equal(["broken", "other"], pruned.Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Single(await s.Worktrees.ListAsync());
        Assert.True(Directory.Exists(broken.Path));
    }

    [Fact]
    public async Task ResetBackup_IsRemovedOnUndoAndMadeAgainOnRedo()
    {
        // Reset to remote's undo entry, against a real repository (uses this file's scratch repo).
        await using var s = await Scratch.CreateAsync();
        var initial = (await Scratch.RunAsync(s.RepoPath, "rev-parse", "main")).Trim();
        await Scratch.RunAsync(s.RepoPath, "branch", "upstream");
        await File.WriteAllTextAsync(Path.Combine(s.RepoPath, "b.txt"), "b\n");
        await Scratch.RunAsync(s.RepoPath, "add", "-A");
        await Scratch.RunAsync(s.RepoPath, "commit", "-q", "-m", "local work");
        var work = (await Scratch.RunAsync(s.RepoPath, "rev-parse", "main")).Trim();

        const string backup = "backup/main-20261211-120000";
        await s.Repo.Branches.CreateAsync(backup, "main", checkout: false);
        var reset = await GitForge.Git.Undo.UndoableOperations.ResetAsync(s.Repo, "upstream", ResetMode.Hard);
        var entry = BranchDivergence.WithBackup(reset!, backup, "main");
        Assert.Equal(initial, (await Scratch.RunAsync(s.RepoPath, "rev-parse", "main")).Trim());
        Assert.Equal(work, (await Scratch.RunAsync(s.RepoPath, "rev-parse", backup)).Trim());

        // Undo puts the commits back on main, so the backup is clutter.
        await entry.Undo(s.Repo, CancellationToken.None);
        Assert.Equal(work, (await Scratch.RunAsync(s.RepoPath, "rev-parse", "main")).Trim());
        Assert.Equal(string.Empty, (await Scratch.RunAsync(s.RepoPath, "branch", "--list", backup)).Trim());

        // Redo takes them off again, so it makes the backup first.
        await entry.Redo(s.Repo, CancellationToken.None);
        Assert.Equal(initial, (await Scratch.RunAsync(s.RepoPath, "rev-parse", "main")).Trim());
        Assert.Equal(work, (await Scratch.RunAsync(s.RepoPath, "rev-parse", backup)).Trim());
    }
    /// <summary>A scratch repository with one commit on main, opened through the git engine, with linked worktrees beside it.</summary>
    private sealed class Scratch : IAsyncDisposable
    {
        private static readonly GitEngineOptions Options = new() { WatcherDebounce = TimeSpan.FromMilliseconds(50) };
        private static readonly GitCli Cli = new(Options);

        private Scratch(string root) => Root = root;

        /// <summary>Holds the repository (repo) and its worktrees.</summary>
        public string Root { get; }

        public string RepoPath => Path.Combine(Root, "repo");

        public IGitRepository Repo { get; private set; } = null!;

        public IWorktreeOperations Worktrees => Repo.Worktrees;

        public static async Task<Scratch> CreateAsync()
        {
            var s = new Scratch(Directory.CreateTempSubdirectory("gitforge-cleanup-").FullName);
            Directory.CreateDirectory(s.RepoPath);
            await RunAsync(s.RepoPath, "init", "--initial-branch=main", "-q");
            foreach (var (key, value) in new[] { ("user.name", "Test User"), ("user.email", "test@example.com"), ("commit.gpgsign", "false"), ("core.autocrlf", "false"), ("core.hooksPath", Path.Combine(s.Root, "no-hooks")) })
            {
                await RunAsync(s.RepoPath, "config", key, value);
            }

            await File.WriteAllTextAsync(Path.Combine(s.RepoPath, "a.txt"), "a\n");
            await RunAsync(s.RepoPath, "add", "-A");
            await RunAsync(s.RepoPath, "commit", "-q", "-m", "init");
            s.Repo = await new GitRepositoryFactory(Cli, Options).OpenAsync(s.RepoPath);
            return s;
        }

        public static async Task<string> RunAsync(string dir, params string[] args)
        {
            var r = await Cli.RunAsync(new GitCommand(dir, args) { Timeout = TimeSpan.FromMinutes(2) });
            return r.EnsureSuccess(string.Join(' ', args)).StandardOutput;
        }

        /// <summary>Adds a worktree detached at main in a folder named <paramref name="name"/>, as git lists it.</summary>
        public async Task<WorktreeInfo> AddDetachedAsync(string name)
        {
            await RunAsync(RepoPath, "worktree", "add", "-q", "--detach", Path.Combine(Root, name), "main");
            return await FindAsync(name) ?? throw new InvalidOperationException($"git did not list the worktree {name}.");
        }

        public async Task<WorktreeInfo?> FindAsync(string name) => (await Worktrees.ListAsync()).FirstOrDefault(w => !w.IsMain && w.Name == name);

        public async ValueTask DisposeAsync()
        {
            await Repo.DisposeAsync();
            try
            {
                foreach (var f in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
                Directory.Delete(Root, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Best effort cleanup of the temp folder.
            }
        }
    }

    /// <summary>Real worktree operations, except that removing fails the way a folder in use does on Windows.</summary>
    private sealed class RemoveFails(IWorktreeOperations inner) : IWorktreeOperations
    {
        public Task<IReadOnlyList<WorktreeInfo>> ListAsync(CancellationToken cancellationToken = default) => inner.ListAsync(cancellationToken);

        public Task AddAsync(string path, string branch, string? newBranch, CancellationToken cancellationToken = default) => inner.AddAsync(path, branch, newBranch, cancellationToken);

        public Task RemoveAsync(string path, bool force, CancellationToken cancellationToken = default) => throw new IOException("The folder is in use by another process.");

        public Task PruneAsync(CancellationToken cancellationToken = default) => inner.PruneAsync(cancellationToken);

        public Task LockAsync(string path, string? reason, CancellationToken cancellationToken = default) => inner.LockAsync(path, reason, cancellationToken);

        public Task UnlockAsync(string path, CancellationToken cancellationToken = default) => inner.UnlockAsync(path, cancellationToken);

        public Task<bool> HasChangesAsync(string path, CancellationToken cancellationToken = default) => inner.HasChangesAsync(path, cancellationToken);

        public Task<int> CountCommitsOnNoBranchAsync(string commit, CancellationToken cancellationToken = default) => inner.CountCommitsOnNoBranchAsync(commit, cancellationToken);
    }
}
