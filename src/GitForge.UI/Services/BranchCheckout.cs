using GitForge.Core.Models;
using MudBlazor;

namespace GitForge.UI.Services;

/// <summary>Checking out a branch from the sidebar, the graph, or a menu, and which branch a double-click checks out.</summary>
public static class BranchCheckout
{
    /// <summary>
    /// Checks out <paramref name="branch"/>. A remote branch checks out the local branch of the same name, created to track
    /// it when there is none. Git checks a branch out in only one worktree at a time, so for a branch another worktree has,
    /// this says so and offers to open that worktree rather than switching tabs without asking.
    /// </summary>
    public static async Task CheckoutAsync(RepoWorkspace w, IDialogService dialogs, BranchHead branch)
    {
        if (branch.IsRemote)
        {
            var name = LocalName(branch);
            if (w.Snapshot?.LocalBranches.FirstOrDefault(b => b.Name == name) is { } existing) await CheckoutAsync(w, dialogs, existing);
            else await w.RunAsync($"Checking out {name}", (r, _) => r.Branches.CheckoutRemoteBranchAsync(branch.Name, name), $"Created {name} tracking {branch.Name}");
            return;
        }

        if (branch.IsCurrent) return;
        if (await w.WorktreeHoldingAsync(branch.Name) is { } held)
        {
            var open = await dialogs.ShowMessageBoxAsync("Checked out in another worktree",
                $"{branch.Name} is checked out in the worktree {held.Path}. Git checks out a branch in only one folder at a time. To check it out here, switch that worktree to another branch or remove it first.",
                yesText: "Open that worktree", cancelText: "Cancel");
            if (open == true) await w.OpenAsync(held.Path);
            return;
        }

        await w.CheckoutAsync(branch.Name);
    }

    /// <summary>
    /// When another worktree (or the main folder) has <paramref name="branch"/> checked out, says git can't <paramref name="wanted"/>
    /// it there, offers to open that folder, and returns true. Returns false when nothing holds it.
    /// </summary>
    public static async Task<bool> ExplainHeldAsync(RepoWorkspace w, IDialogService dialogs, string branch, string wanted) =>
        await w.WorktreeHoldingAsync(branch) is { } held && await ExplainHeldAsync(w, dialogs, held, branch, wanted);

    /// <summary>Like <see cref="ExplainHeldAsync(RepoWorkspace, IDialogService, string, string)"/>, for a holder already found. Always returns true.</summary>
    public static async Task<bool> ExplainHeldAsync(RepoWorkspace w, IDialogService dialogs, WorktreeInfo held, string branch, string wanted)
    {
        var where = held.IsMain ? $"the main folder {held.Path}" : $"the worktree {held.Path}";
        var open = await dialogs.ShowMessageBoxAsync("Checked out in another folder",
            $"{branch} is checked out in {where}. To {wanted}, switch that folder to another branch first.",
            yesText: "Open that folder", cancelText: "Cancel");
        if (open == true) await w.OpenAsync(held.Path);
        return true;
    }

    /// <summary>The local branch a remote branch is checked out as: "origin/feature/x" → "feature/x".</summary>
    public static string LocalName(BranchHead remote) =>
        remote.RemoteName is { } name && remote.Name.StartsWith(name + "/", StringComparison.Ordinal) ? remote.Name[(name.Length + 1)..] : remote.Name;

    /// <summary>True when a double-click has nothing to check out: the branch, or a remote branch's local namesake, is the current branch.</summary>
    public static bool IsCheckedOut(BranchHead branch, string? headBranch) =>
        branch.IsCurrent || (branch.IsRemote && headBranch is not null && LocalName(branch) == headBranch);

    /// <summary>
    /// The branch to check out for a double-click on a commit row: a local branch at that commit other than the current
    /// one, else a remote branch there whose local branch is not the current one (checking it out creates or reuses that
    /// local branch). Null when the commit has only the current branch, tags, or no branch.
    /// </summary>
    public static BranchHead? AtCommit(IReadOnlyList<RefLabel>? labels, RepositorySnapshot snapshot)
    {
        if (labels is null) return null;
        foreach (var label in labels.Where(l => l.Kind == RefKind.LocalBranch && !l.IsCurrent))
        {
            if (snapshot.LocalBranches.FirstOrDefault(b => b.Name == label.Name) is { } local) return local;
        }

        foreach (var label in labels.Where(l => l.Kind == RefKind.RemoteBranch))
        {
            if (snapshot.RemoteBranches.FirstOrDefault(b => b.Name == label.Name) is { } remote && LocalName(remote) != "HEAD" && !IsCheckedOut(remote, snapshot.HeadBranch))
            {
                return remote;
            }
        }

        return null;
    }
}
