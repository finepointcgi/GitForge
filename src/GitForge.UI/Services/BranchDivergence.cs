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

    /// <summary>
    /// The diverged branch the sidebar note is about: the current branch, else a trunk (main, master, develop, trunk).
    /// Other diverged branches are usually feature branches with work to push after someone else pushed, so they are
    /// left to their menus instead of nagging.
    /// </summary>
    public static BranchHead? FirstDiverged(IEnumerable<BranchHead> localBranches)
    {
        BranchHead? first = null;
        foreach (var b in localBranches)
        {
            if (!IsDiverged(b)) continue;
            if (b.IsCurrent) return b;
            if (first is null && BranchCleanup.Trunks.Contains(b.Name)) first = b;
        }

        return first;
    }

    /// <summary>
    /// Counts from <c>git cherry &lt;upstream&gt; &lt;branch&gt;</c>: "+" lines are commits only the branch has, "-" lines have an
    /// equivalent on the upstream (the same change, squash or rebase merged there).
    /// </summary>
    public static (int Unique, int InUpstream) ParseCherry(string output)
    {
        int unique = 0, inUpstream = 0;
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (line.StartsWith("+ ", StringComparison.Ordinal)) unique++;
            else if (line.StartsWith("- ", StringComparison.Ordinal)) inUpstream++;
        }

        return (unique, inUpstream);
    }

    /// <summary>
    /// Makes undoing a reset also remove its backup branch (the old commits are back on the branch, so the backup is clutter),
    /// and redoing it make the backup again before the reset takes the commits off the branch.
    /// </summary>
    internal static UndoEntry WithBackup(UndoEntry reset, string backup, string branch) => reset with
    {
        Undo = async (r, c) =>
        {
            await reset.Undo(r, c).ConfigureAwait(false);
            if (await BranchExistsAsync(r, backup, c).ConfigureAwait(false)) await r.Branches.DeleteAsync(backup, force: true, c).ConfigureAwait(false);
        },
        Redo = async (r, c) =>
        {
            // The reset takes the commits off the branch, so without a backup they would be left to the reflog.
            if (!await BranchExistsAsync(r, backup, c).ConfigureAwait(false)) await r.Branches.CreateAsync(backup, branch, checkout: false, c).ConfigureAwait(false);
            await reset.Redo(r, c).ConfigureAwait(false);
        },
    };

    private static async Task<bool> BranchExistsAsync(IGitRepository r, string name, CancellationToken c) =>
        (await r.QueryAsync(["rev-parse", "--verify", "--quiet", $"refs/heads/{name}"], c).ConfigureAwait(false)).Succeeded;

    private static async Task<(int Unique, int InUpstream)?> CompareAsync(RepoWorkspace w, BranchHead b, string upstream)
    {
        if (w.Repo is not { } repo) return null;
        try
        {
            var result = await repo.QueryAsync(["cherry", upstream, b.Name]);
            return result.Succeeded ? ParseCherry(result.StandardOutput) : null;
        }
        catch (GitCommandException)
        {
            return null;
        }
    }

    /// <summary>The name of the branch that keeps the local commits before a reset: "backup/master-20261211-142530".</summary>
    public static string BackupName(string branch, DateTime now) =>
        $"backup/{branch}-{now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}";

    /// <summary>
    /// Resolves a diverged branch. It first checks which local commits already exist upstream (git cherry) and says so. When
    /// some exist only locally, the current branch is offered a rebase onto the remote as well as the reset. A reset fetches,
    /// keeps the local commits on a backup branch, and makes the branch match its upstream: a hard reset (undoable) for the
    /// current branch, a branch move for another one.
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
        var commits = $"{b.Ahead} local commit{(b.Ahead == 1 ? string.Empty : "s")}";
        var reset = $"Resetting makes {b.Name} match {upstream}: your {commits} move to a new branch, {backup}, and you pick up its {b.Behind} new commit{(b.Behind == 1 ? string.Empty : "s")}.{dirty}";
        var compare = await CompareAsync(w, b, upstream);
        bool? choice;
        var rebase = false;
        if (compare is { Unique: 0 })
        {
            choice = await dialogs.ShowMessageBoxAsync("Reset to remote",
                $"All {commits} already exist on {upstream} (squash or rebase merged), so a reset loses no work. {reset}",
                yesText: "Reset to remote", cancelText: "Cancel");
        }
        else if (compare is { } found)
        {
            var also = found.InUpstream > 0 ? $" {found.InUpstream} more already exist on {upstream}." : string.Empty;
            var only = $"{found.Unique} of your {commits} exist only on {b.Name}.{also}";
            if (b.IsCurrent)
            {
                rebase = true;
                choice = await dialogs.ShowMessageBoxAsync("Diverged from remote",
                    $"{only} Rebasing puts them on top of {upstream}'s {b.Behind} new commit{(b.Behind == 1 ? string.Empty : "s")} and keeps your work. {reset}",
                    yesText: "Rebase onto remote", noText: "Reset, keep backup", cancelText: "Cancel");
            }
            else
            {
                choice = await dialogs.ShowMessageBoxAsync("Diverged from remote", $"{only} {reset}", yesText: "Reset, keep backup", cancelText: "Cancel");
            }
        }
        else
        {
            choice = await dialogs.ShowMessageBoxAsync("Reset to remote", $"Make {b.Name} match {upstream}? {reset}", yesText: "Reset to remote", cancelText: "Cancel");
        }

        if (choice is null) return;
        if (rebase && choice == true)
        {
            await w.RebaseBranchAsync(b, upstream);
            return;
        }

        if (!rebase && choice != true) return;

        var undoName = Keymap.UndoName(w.Settings);
        await w.RunUndoableAsync($"Resetting {b.Name} to {upstream}", async r =>
        {
            await r.Remotes.FetchAsync(new FetchRequest(), null).ConfigureAwait(false);
            await r.Branches.CreateAsync(backup, b.Name, checkout: false).ConfigureAwait(false);
            try
            {
                if (b.IsCurrent)
                {
                    var reset = await UndoableOperations.ResetAsync(r, upstream, ResetMode.Hard).ConfigureAwait(false);
                    return reset is null ? null : WithBackup(reset, backup, b.Name);
                }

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
