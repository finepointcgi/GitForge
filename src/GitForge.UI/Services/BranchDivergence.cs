using System.Globalization;
using GitForge.Core.Abstractions;
using GitForge.Core.Models;
using GitForge.Git.Undo;
using MudBlazor;

namespace GitForge.UI.Services;

/// <summary>A local branch with commits to push and commits to pull: the situation where "just pull" makes a merge or rebase.</summary>
public static class BranchDivergence
{
    /// <summary>True for a local branch whose upstream still exists and that is both ahead of it and behind it.</summary>
    public static bool IsDiverged(BranchHead b) =>
        !b.IsRemote && b.HasUpstream && !b.IsUpstreamGone && b.Ahead > 0 && b.Behind > 0;

    /// <summary>The first diverged local branch, preferring the current one.</summary>
    public static BranchHead? FirstDiverged(IEnumerable<BranchHead> localBranches)
    {
        BranchHead? first = null;
        foreach (var b in localBranches)
        {
            if (!IsDiverged(b)) continue;
            if (b.IsCurrent) return b;
            first ??= b;
        }

        return first;
    }

    /// <summary>The name of the branch that keeps the local commits before a reset: "backup/master-20261211-142530".</summary>
    public static string BackupName(string branch, DateTime now) =>
        $"backup/{branch}-{now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}";

    /// <summary>
    /// Makes the local branch match its upstream after a fetch. The local commits stay on a backup branch, so nothing is lost.
    /// For the current branch this is a hard reset (undoable); for another branch it moves the branch pointer.
    /// </summary>
    public static async Task ResetToRemoteAsync(RepoWorkspace w, IDialogService dialogs, BranchHead b)
    {
        if (b.UpstreamName is not { } upstream) return;

        // Git can't move a branch another folder has checked out; say so before making a backup.
        if (!b.IsCurrent && await BranchCheckout.ExplainHeldAsync(w, dialogs, b.Name, "reset it")) return;

        var backup = BackupName(b.Name, DateTime.Now);
        var dirty = b.IsCurrent && !w.Status.IsClean
            ? " Uncommitted changes to tracked files will also be discarded."
            : string.Empty;
        var message = $"Make {b.Name} match {upstream}? Your {b.Ahead} local commit{(b.Ahead == 1 ? string.Empty : "s")} not on {upstream} move to a new branch, {backup}, and you pick up its {b.Behind} new commit{(b.Behind == 1 ? string.Empty : "s")}.{dirty}";
        if (await dialogs.ShowMessageBoxAsync("Reset to remote", message, yesText: "Reset to remote", cancelText: "Cancel") != true) return;

        var undoName = Keymap.UndoName(w.Settings);
        await w.RunUndoableAsync($"Resetting {b.Name} to {upstream}", async r =>
        {
            await r.Remotes.FetchAsync(new FetchRequest(), null).ConfigureAwait(false);
            await r.Branches.CreateAsync(backup, b.Name, checkout: false).ConfigureAwait(false);
            try
            {
                if (b.IsCurrent) return await UndoableOperations.ResetAsync(r, upstream, ResetMode.Hard).ConfigureAwait(false);

                (await r.QueryAsync(["branch", "-f", b.Name, upstream]).ConfigureAwait(false)).EnsureSuccess("git branch -f");
                return null;
            }
            catch
            {
                // Nothing moved, so the backup would only be clutter. It points at the branch's own tip, so nothing is lost.
                await r.Branches.DeleteAsync(backup, force: true).ConfigureAwait(false);
                throw;
            }
        }, $"{b.Name} now matches {upstream}. Old commits are on {backup}{(b.IsCurrent ? $" ({undoName} reverses it)" : string.Empty)}");
    }
}
