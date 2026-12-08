using GitForge.Core.Abstractions;
using GitForge.Core.Models;

namespace GitForge.Git.Tests;

/// <summary>Deciding which stale branches are safe to delete, and deleting them without losing work.</summary>
public class BranchCleanupTests
{
    [Fact]
    public async Task CheckMerged_RecognizesMergedSquashedAndRebasedBranches()
    {
        await using var t = await TempRepo.CreateAsync();
        t.Write("a.txt", "a\n");
        await t.CommitAllAsync("init");

        async Task BranchAsync(string name, params (string File, string Text)[] commits)
        {
            await t.GitAsync("checkout", "-q", "-b", name, "main");
            foreach (var (file, text) in commits)
            {
                t.Write(file, text);
                await t.CommitAllAsync($"{name}: {file}");
            }

            await t.GitAsync("checkout", "-q", "main");
        }

        await BranchAsync("merged", ("m.txt", "m\n"));
        await t.GitAsync("merge", "-q", "--no-ff", "-m", "merge merged", "merged");

        await BranchAsync("squashed", ("s.txt", "s1\n"), ("s.txt", "s2\n"), ("s2.txt", "x\n"));
        await t.GitAsync("merge", "-q", "--squash", "squashed");
        await t.GitAsync("commit", "-q", "-m", "squashed (#1)");

        await BranchAsync("rebased", ("r.txt", "r1\n"), ("r2.txt", "r2\n"));
        t.Write("a.txt", "a changed on main\n");
        await t.CommitAllAsync("main moves on");
        await t.GitAsync("cherry-pick", "main..rebased");

        await BranchAsync("more-after-squash", ("p.txt", "p\n"));
        await t.GitAsync("merge", "-q", "--squash", "more-after-squash");
        await t.GitAsync("commit", "-q", "-m", "more-after-squash (#2)");
        await t.GitAsync("checkout", "-q", "more-after-squash");
        t.Write("p.txt", "p, more\n");
        await t.CommitAllAsync("work after the merge");
        await t.GitAsync("checkout", "-q", "main");

        await BranchAsync("unmerged", ("u.txt", "u1\n"), ("u.txt", "u2\n"));

        // Merged into the checked-out branch but not into main: deleting it loses nothing either.
        await t.GitAsync("checkout", "-q", "-b", "feature/current", "main");
        await BranchAsync("into-head", ("h.txt", "h\n"));
        await t.GitAsync("checkout", "-q", "feature/current");
        await t.GitAsync("merge", "-q", "--ff-only", "into-head");

        // Commit signing must not be attempted (it would fail here, or prompt for a passphrase on a real machine).
        await t.GitAsync("config", "commit.gpgsign", "true");
        await t.GitAsync("config", "gpg.program", "gitforge-no-such-gpg");
        var refsBefore = await t.GitAsync("for-each-ref");

        var repo = await t.OpenAsync();
        var checks = await repo.Branches.CheckMergedAsync(["merged", "squashed", "rebased", "more-after-squash", "unmerged", "into-head", "no-such-branch"], "main");

        Assert.Equal(["merged", "squashed", "rebased", "more-after-squash", "unmerged", "into-head"], checks.Select(c => c.Branch));
        var state = checks.ToDictionary(c => c.Branch);
        Assert.Equal(BranchMergeState.Merged, state["merged"].State);
        Assert.Equal(BranchMergeState.ChangesInBase, state["squashed"].State);
        Assert.Equal(BranchMergeState.ChangesInBase, state["rebased"].State);
        Assert.Equal(BranchMergeState.Unmerged, state["more-after-squash"].State);
        Assert.Equal(1, state["more-after-squash"].UnmergedCommits);
        Assert.Equal(BranchMergeState.Unmerged, state["unmerged"].State);
        Assert.Equal(2, state["unmerged"].UnmergedCommits);
        Assert.Equal(BranchMergeState.Merged, state["into-head"].State);
        Assert.Equal((await t.GitAsync("rev-parse", "squashed")).Trim(), state["squashed"].TipSha);

        // Checking changes nothing.
        Assert.Equal(refsBefore, await t.GitAsync("for-each-ref"));
        Assert.Equal(string.Empty, (await t.GitAsync("status", "--porcelain")).Trim());

        // Against a base without the merges, only the branch merged into HEAD stays merged.
        var root = (await t.GitAsync("rev-list", "--max-parents=0", "HEAD")).Trim();
        await t.GitAsync("branch", "old-main", root);
        var old = (await repo.Branches.CheckMergedAsync(["squashed", "into-head"], "old-main")).ToDictionary(c => c.Branch);
        Assert.Equal(BranchMergeState.Unmerged, old["squashed"].State);
        Assert.Equal(4, old["squashed"].UnmergedCommits); // its three commits and the one from "merged", which it was started after
        Assert.Equal(BranchMergeState.Merged, old["into-head"].State);

        await Assert.ThrowsAsync<InvalidOperationException>(() => repo.Branches.CheckMergedAsync(["merged"], "origin/no-such-branch"));
    }

    [Fact]
    public async Task DeleteIfUnchanged_KeepsABranchThatMovedSinceItWasChecked()
    {
        await using var t = await TempRepo.CreateAsync();
        t.Write("a.txt", "a\n");
        await t.CommitAllAsync("init");
        await t.GitAsync("branch", "topic");
        var checkedTip = (await t.GitAsync("rev-parse", "topic")).Trim();
        await t.GitAsync("checkout", "-q", "topic");
        t.Write("a.txt", "new work\n");
        await t.CommitAllAsync("new work");
        await t.GitAsync("checkout", "-q", "main");
        var repo = await t.OpenAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => repo.Branches.DeleteIfUnchangedAsync("topic", checkedTip));
        Assert.Contains("new commits", ex.Message, StringComparison.Ordinal);
        Assert.Contains("topic", await t.GitAsync("branch", "--list", "topic"));

        await repo.Branches.DeleteIfUnchangedAsync("topic", (await t.GitAsync("rev-parse", "topic")).Trim());
        Assert.Equal(string.Empty, (await t.GitAsync("branch", "--list", "topic")).Trim());
        await Assert.ThrowsAsync<InvalidOperationException>(() => repo.Branches.DeleteIfUnchangedAsync("topic", checkedTip));
    }

    [Fact]
    public async Task ListMerged_ReturnsBranchesWhoseLastCommitIsInTheBase()
    {
        await using var t = await TempRepo.CreateAsync();
        t.Write("a.txt", "a\n");
        await t.CommitAllAsync("init");
        await t.GitAsync("checkout", "-q", "-b", "done");
        t.Write("d.txt", "d\n");
        await t.CommitAllAsync("done");
        await t.GitAsync("checkout", "-q", "main");
        await t.GitAsync("merge", "-q", "--no-ff", "-m", "merge done", "done");
        await t.GitAsync("checkout", "-q", "-b", "wip");
        t.Write("w.txt", "w\n");
        await t.CommitAllAsync("wip");
        await t.GitAsync("checkout", "-q", "main");
        var repo = await t.OpenAsync();

        var merged = await repo.Branches.ListMergedAsync("main");

        Assert.Equal(["done", "main"], merged.Keys.Order(StringComparer.Ordinal));
        Assert.Equal((await t.GitAsync("rev-parse", "done")).Trim(), merged["done"]);
        Assert.Empty(await repo.Branches.ListMergedAsync("origin/no-such-branch"));
    }

    [Fact]
    public async Task Worktree_CountCommitsOnNoBranch_CountsWhatOnlyADetachedHeadHolds()
    {
        await using var t = await TempRepo.CreateAsync();
        t.Write("a.txt", "a\n");
        await t.CommitAllAsync("init");
        var repo = await t.OpenAsync();
        var folder = Path.Combine(Path.GetTempPath(), $"gitforge-wt-{Guid.NewGuid():N}");
        try
        {
            await t.GitAsync("worktree", "add", "-q", "--detach", folder, "main");
            var detached = (await repo.Worktrees.ListAsync()).Single(w => !w.IsMain);
            Assert.Null(detached.Branch);
            Assert.Equal(0, await repo.Worktrees.CountCommitsOnNoBranchAsync(detached.HeadSha!));

            await File.WriteAllTextAsync(Path.Combine(folder, "b.txt"), "b\n");
            (await TempRepo.Cli.RunAsync(new GitCommand(folder, ["add", "-A"]))).EnsureSuccess("add");
            (await TempRepo.Cli.RunAsync(new GitCommand(folder, ["commit", "-q", "-m", "one"]))).EnsureSuccess("commit");
            (await TempRepo.Cli.RunAsync(new GitCommand(folder, ["commit", "-q", "--allow-empty", "-m", "two"]))).EnsureSuccess("commit");
            var head = (await repo.Worktrees.ListAsync()).Single(w => !w.IsMain).HeadSha!;
            Assert.Equal(2, await repo.Worktrees.CountCommitsOnNoBranchAsync(head));

            // A tag (or any branch) keeps them reachable.
            await t.GitAsync("tag", "kept", head);
            Assert.Equal(0, await repo.Worktrees.CountCommitsOnNoBranchAsync(head));
            Assert.Equal(0, await repo.Worktrees.CountCommitsOnNoBranchAsync(new string('0', 40)));
        }
        finally
        {
            if (Directory.Exists(folder)) await repo.Worktrees.RemoveAsync(folder, force: true);
        }
    }

    [Fact]
    public async Task Worktree_RemoveForgetsOnlyThatWorktreeWhenItsFolderIsGone()
    {
        await using var t = await TempRepo.CreateAsync();
        t.Write("a.txt", "a\n");
        await t.CommitAllAsync("init");
        var repo = await t.OpenAsync();
        var first = Path.Combine(Path.GetTempPath(), $"gitforge-wt-{Guid.NewGuid():N}");
        var second = Path.Combine(Path.GetTempPath(), $"gitforge-wt-{Guid.NewGuid():N}");
        await repo.Worktrees.AddAsync(first, "main", "topic");
        await t.GitAsync("worktree", "add", "-q", "--detach", second, "main");
        Directory.Delete(first, recursive: true);
        Directory.Delete(second, recursive: true);

        var listed = await repo.Worktrees.ListAsync();
        Assert.Equal(3, listed.Count);
        Assert.All(listed.Where(w => !w.IsMain), w => Assert.True(w.IsPrunable));

        // Unlike git worktree prune, which forgets every missing worktree at once.
        await repo.Worktrees.RemoveAsync(first, force: false);
        var left = Assert.Single(await repo.Worktrees.ListAsync(), w => !w.IsMain);
        Assert.True(GitOutput.SamePath(second, left.Path));
        Assert.Contains("topic", await t.GitAsync("branch", "--list", "topic")); // its branch stays

        await repo.Worktrees.RemoveAsync(second, force: false);
        Assert.Single(await repo.Worktrees.ListAsync());
    }

    [Fact]
    public async Task Worktree_LockKeepsItUntilUnlocked()
    {
        await using var t = await TempRepo.CreateAsync();
        t.Write("a.txt", "a\n");
        await t.CommitAllAsync("init");
        var repo = await t.OpenAsync();
        var folder = Path.Combine(Path.GetTempPath(), $"gitforge-wt-{Guid.NewGuid():N}");
        try
        {
            await t.GitAsync("worktree", "add", "-q", "--detach", folder, "main");

            // A reason that looks like an option is still just the reason.
            await repo.Worktrees.LockAsync(folder, "--agent task");
            var locked = (await repo.Worktrees.ListAsync()).Single(w => !w.IsMain);
            Assert.True(locked.IsLocked);
            Assert.Equal("--agent task", locked.LockReason);

            // One --force does not override a lock.
            await Assert.ThrowsAsync<GitCommandException>(() => repo.Worktrees.RemoveAsync(folder, force: true));
            Assert.True(Directory.Exists(folder));

            await repo.Worktrees.UnlockAsync(folder);
            Assert.False((await repo.Worktrees.ListAsync()).Single(w => !w.IsMain).IsLocked);

            await repo.Worktrees.LockAsync(folder, null);
            var noReason = (await repo.Worktrees.ListAsync()).Single(w => !w.IsMain);
            Assert.True(noReason.IsLocked);
            Assert.Null(noReason.LockReason);

            await repo.Worktrees.UnlockAsync(folder);
            await repo.Worktrees.RemoveAsync(folder, force: false);
            Assert.Single(await repo.Worktrees.ListAsync());
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                await t.GitAsync("worktree", "remove", "-f", "-f", folder);
            }
        }
    }

    [Fact]
    public async Task Worktree_HasChangesSeesEditsAndUntrackedFiles()
    {
        await using var t = await TempRepo.CreateAsync();
        t.Write("a.txt", "a\n");
        await t.CommitAllAsync("init");
        var repo = await t.OpenAsync();
        var folder = Path.Combine(Path.GetTempPath(), $"gitforge-wt-{Guid.NewGuid():N}");
        try
        {
            await repo.Worktrees.AddAsync(folder, "main", "topic");
            Assert.False(await repo.Worktrees.HasChangesAsync(folder));

            await File.WriteAllTextAsync(Path.Combine(folder, "new.txt"), "untracked\n");
            Assert.True(await repo.Worktrees.HasChangesAsync(folder));
            File.Delete(Path.Combine(folder, "new.txt"));

            await File.WriteAllTextAsync(Path.Combine(folder, "a.txt"), "edited\n");
            Assert.True(await repo.Worktrees.HasChangesAsync(folder));
            Assert.False(await repo.Worktrees.HasChangesAsync(t.Path));
        }
        finally
        {
            if (Directory.Exists(folder)) await repo.Worktrees.RemoveAsync(folder, force: true);
        }
    }
}
