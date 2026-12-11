using System.Globalization;
using GitForge.Core.Abstractions;
using GitForge.Core.Models;

namespace GitForge.UI.Services;

/// <summary>
/// A stale branch chosen for deletion, as it was checked: it is deleted only if it still points at <see cref="TipSha"/>.
/// When another worktree has it checked out, that worktree is removed first.
/// </summary>
public sealed record BranchCleanupItem(string Branch, string TipSha, WorktreeCleanupItem? Worktree);

/// <summary>
/// What removing a linked worktree would lose, as Clean up found it: uncommitted changes, and commits that only its
/// detached HEAD holds. <see cref="CheckFailed"/>: git could not read it, so it is treated as having changes.
/// </summary>
public sealed record WorktreeCheck(bool HasChanges, bool CheckFailed, int LostCommits)
{
    public static readonly WorktreeCheck Clean = new(false, false, 0);

    /// <summary>Removing it needs git's --force, which discards anything uncommitted in it.</summary>
    public bool DiscardsChanges => HasChanges || CheckFailed;
}

/// <summary>
/// A worktree chosen for removal, as it was checked. It is removed only as far as was shown: uncommitted changes are
/// discarded only when the check found them (or could not tell), and it is unlocked only when it was locked then.
/// </summary>
public sealed record WorktreeCleanupItem(WorktreeInfo Worktree, WorktreeCheck Check)
{
    /// <summary>Removing it loses work for good or overrides a lock, so the user confirms it first.</summary>
    public bool NeedsConfirmation => Risks.Count > 0;

    /// <summary>What removing it loses or overrides, such as "uncommitted changes" or "locked: reason"; empty when nothing.</summary>
    public IReadOnlyList<string> Risks
    {
        get
        {
            var risks = new List<string>();
            if (Check.HasChanges) risks.Add("uncommitted changes");
            else if (Check.CheckFailed) risks.Add("could not be checked for changes");
            if (Check.LostCommits > 0) risks.Add($"{Check.LostCommits} {(Check.LostCommits == 1 ? "commit" : "commits")} on no branch");
            if (Worktree.IsLocked) risks.Add(string.IsNullOrWhiteSpace(Worktree.LockReason) ? "locked" : $"locked: {Worktree.LockReason}");
            return risks;
        }
    }
}

/// <summary>How <see cref="BranchCleanup.RemoveWorktreeAsync"/> ended.</summary>
public enum WorktreeRemoval
{
    /// <summary>Git no longer lists it.</summary>
    AlreadyGone,

    /// <summary>Its folder was already missing; git's record of it was dropped.</summary>
    Forgotten,

    /// <summary>Its folder was deleted and git's record of it dropped.</summary>
    Removed,
}

/// <summary>What the Clean up button offers: stale branches and stale worktrees (see <see cref="BranchCleanup.Suggest"/>).</summary>
public sealed record CleanupSuggestions(IReadOnlyList<BranchHead> Branches, IReadOnlyList<WorktreeInfo> Worktrees)
{
    public static readonly CleanupSuggestions None = new([], []);

    public int Count => Branches.Count + Worktrees.Count;

    /// <summary>"2 stale branches and 1 stale worktree", for hints and menus; null when there is nothing to clean up.</summary>
    public string? Summary => (Branches.Count, Worktrees.Count) switch
    {
        (0, 0) => null,
        (var b, 0) => Plural(b, "stale branch", "stale branches"),
        (0, var w) => Plural(w, "stale worktree", "stale worktrees"),
        var (b, w) => $"{Plural(b, "stale branch", "stale branches")} and {Plural(w, "stale worktree", "stale worktrees")}",
    };

    private static string Plural(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
}

public static class BranchCleanup
{
    internal static readonly string[] Trunks = ["main", "master", "develop", "trunk"];

    /// <summary>
    /// Branches to judge stale branches against, best first: the remote's default branch, the usual trunk names (remote
    /// copies before local ones), then the current branch. Pull requests usually merge into the first one.
    /// </summary>
    public static IReadOnlyList<string> BaseCandidates(RepositorySnapshot snapshot, string? remoteDefault, string? currentBranch)
    {
        var list = new List<string>();
        void Add(string? name)
        {
            if (!string.IsNullOrEmpty(name) && !list.Contains(name, StringComparer.Ordinal)) list.Add(name);
        }

        if (snapshot.RemoteBranches.Any(r => r.Name == remoteDefault)) Add(remoteDefault);
        foreach (var trunk in Trunks)
        {
            foreach (var r in snapshot.RemoteBranches.Where(r => r.RemoteName is { } remote && r.Name == $"{remote}/{trunk}").OrderBy(r => r.RemoteName == "origin" ? 0 : 1))
            {
                Add(r.Name);
            }

            if (snapshot.LocalBranches.Any(b => b.Name == trunk)) Add(trunk);
        }

        Add(currentBranch);
        return list;
    }

    /// <summary>
    /// Local branches with no copy on any remote, other than the current branch: ones whose upstream was deleted, and ones
    /// that never had an upstream and whose name no remote has (never pushed). A never-pushed trunk (main, master, develop,
    /// trunk) is left out, since the others are compared with it.
    /// </summary>
    public static IReadOnlyList<BranchHead> NotOnRemote(RepositorySnapshot snapshot)
    {
        var onRemote = snapshot.RemoteBranches
            .Where(r => r.RemoteName is { } remote && r.Name.StartsWith(remote + "/", StringComparison.Ordinal))
            .Select(r => r.Name[(r.RemoteName!.Length + 1)..])
            .ToHashSet(StringComparer.Ordinal);
        return snapshot.LocalBranches
            .Where(b => !b.IsCurrent && (b.IsUpstreamGone || (!b.HasUpstream && !onRemote.Contains(b.Name) && !Trunks.Contains(b.Name))))
            .ToList();
    }

    /// <summary>How long the backup branch a reset makes is kept before Clean up suggests deleting it.</summary>
    public static readonly TimeSpan BackupRetention = TimeSpan.FromDays(30);

    /// <summary>
    /// True for a backup branch made by Reset to remote ("backup/master-20261211-142530") whose time stamp is older than
    /// <see cref="BackupRetention"/> as of <paramref name="now"/>. Anything else under backup/ is never old.
    /// </summary>
    public static bool IsOldBackup(string name, DateTime now)
    {
        // "backup/" + a branch name + "-" + "yyyyMMdd-HHmmss"
        const string prefix = "backup/";
        const string format = "yyyyMMdd-HHmmss";
        if (!name.StartsWith(prefix, StringComparison.Ordinal) || name.Length < prefix.Length + 1 + 1 + format.Length) return false;
        return name[^(format.Length + 1)] == '-'
               && DateTime.TryParseExact(name[^format.Length..], format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var made)
               && now - made > BackupRetention;
    }

    /// <summary>
    /// Stale local branches: ones whose copy on the remote was deleted, and ones on no remote whose last commit is already in
    /// <paramref name="baseRef"/> (<paramref name="merged"/>, branch to last commit, from ListMergedAsync). Not counted as
    /// merged: a branch that moved since that check, and one still at the base's own commit (more likely new than finished).
    /// A branch a worktree holds counts like any other; cleanup removes that worktree first, and keeps both when it has
    /// uncommitted changes. A branch checked out in the main folder (when the tab is on a linked worktree) is left out, since
    /// it can't be cleaned up from here. Branches that track a branch still on the remote are left alone: long-lived ones such as
    /// release or staging often trail the default branch, and they become stale here once the remote deletes them. A backup
    /// that Reset to remote made is stale once it is older than <see cref="BackupRetention"/>, merged or not (an unmerged
    /// one is listed as not merged and left for the user to tick).
    /// </summary>
    public static IReadOnlyList<BranchHead> Stale(RepositorySnapshot snapshot, IReadOnlyList<WorktreeInfo> worktrees, IReadOnlyDictionary<string, string> merged, string? baseRef, DateTime? now = null)
    {
        var asOf = now ?? DateTime.Now;
        var baseTip = baseRef is null ? null : snapshot.RemoteBranches.Concat(snapshot.LocalBranches).FirstOrDefault(b => b.Name == baseRef)?.TipSha;
        // The main folder can't be removed, so a branch it holds can't be cleaned up from here; counting it would leave a
        // suggestion that never goes away.
        var inMainFolder = worktrees.Where(w => w.IsMain && !w.IsCurrent).Select(w => w.Branch).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return NotOnRemote(snapshot)
            .Where(b => !inMainFolder.Contains(b.Name))
            .Where(b => b.IsUpstreamGone || IsOldBackup(b.Name, asOf) || (merged.TryGetValue(b.Name, out var tip) && tip == b.TipSha && tip != baseTip))
            .ToList();
    }

    /// <summary>
    /// Linked worktrees worth removing: ones whose folder was deleted (git lists them as prunable) and ones on a detached HEAD,
    /// left from checking out a commit or by tools that work in their own worktrees. Locked ones are included; Clean up asks
    /// before unlocking them. Left out: the main worktree, the one open here, and ones holding one of
    /// <paramref name="staleBranches"/>, which are cleaned up with that branch.
    /// </summary>
    public static IReadOnlyList<WorktreeInfo> StaleWorktrees(IReadOnlyList<WorktreeInfo> worktrees, IEnumerable<string> staleBranches)
    {
        var held = staleBranches.ToHashSet(StringComparer.Ordinal);
        return worktrees
            .Where(w => !w.IsMain && !w.IsCurrent && !w.IsBare && (w.IsPrunable || w.Branch is null))
            .Where(w => w.Branch is null || !held.Contains(w.Branch))
            .ToList();
    }

    /// <summary>
    /// Checks what removing <paramref name="worktree"/> would lose: uncommitted changes when its folder exists, and for a
    /// detached one, commits on no branch, tag, or remote branch. If git cannot read it, it counts as having changes.
    /// </summary>
    public static async Task<WorktreeCheck> CheckWorktreeAsync(IWorktreeOperations worktrees, WorktreeInfo worktree, CancellationToken ct = default)
    {
        bool changes = false, failed = false;
        var lost = 0;
        try
        {
            if (!worktree.IsPrunable && Directory.Exists(worktree.Path)) changes = await worktrees.HasChangesAsync(worktree.Path, ct);
        }
        catch (GitCommandException)
        {
            failed = true;
        }

        try
        {
            if (worktree is { Branch: null, HeadSha: { } head }) lost = await worktrees.CountCommitsOnNoBranchAsync(head, ct);
        }
        catch (GitCommandException)
        {
            failed = true;
        }

        return new WorktreeCheck(changes, failed, lost);
    }

    /// <summary>
    /// Forgets the chosen worktrees whose folders are missing with one <c>git worktree prune</c>, when every worktree it would
    /// forget was chosen, unchanged since it was checked. Returns the paths it forgot; empty when it did not run. Unlike
    /// <c>git worktree remove</c>, prune also drops entries whose path git can no longer match, such as ones whose
    /// <c>.git</c> file was deleted.
    /// </summary>
    public static async Task<IReadOnlyList<string>> PruneChosenAsync(IWorktreeOperations worktrees, IReadOnlyCollection<WorktreeCleanupItem> chosen, CancellationToken ct = default)
    {
        var prunable = (await worktrees.ListAsync(ct)).Where(w => w.IsPrunable).ToList();
        if (prunable.Count == 0 || !prunable.All(w => chosen.Any(c => GitOutput.SamePath(c.Worktree.Path, w.Path) && c.Worktree.HeadSha == w.HeadSha && c.Worktree.Branch == w.Branch)))
        {
            return [];
        }

        await worktrees.PruneAsync(ct);
        var left = await worktrees.ListAsync(ct);
        return prunable.Where(p => !left.Any(w => GitOutput.SamePath(w.Path, p.Path))).Select(p => p.Path).ToList();
    }

    /// <summary>
    /// Removes a worktree chosen in Clean up, only as far as it was checked: uncommitted changes are discarded only when the
    /// check found them, and a lock it had then is lifted first (and put back if removing fails). Throws
    /// <see cref="InvalidOperationException"/> when it changed since: another commit checked out, locked since, or changes
    /// made in it since a check that found none.
    /// </summary>
    public static async Task<WorktreeRemoval> RemoveWorktreeAsync(IWorktreeOperations worktrees, WorktreeCleanupItem item, CancellationToken ct = default)
    {
        var seen = item.Worktree;
        var worktree = (await worktrees.ListAsync(ct)).FirstOrDefault(w => GitOutput.SamePath(w.Path, seen.Path));
        if (worktree is null) return WorktreeRemoval.AlreadyGone;
        if (worktree.IsMain) throw new InvalidOperationException("It is the main folder of this repository.");
        if (worktree.IsCurrent) throw new InvalidOperationException("It is open in GitForge.");
        if (worktree.HeadSha != seen.HeadSha || worktree.Branch != seen.Branch)
        {
            throw new InvalidOperationException("It has a different commit checked out than when it was checked. Review it again.");
        }

        if (worktree.IsLocked && !seen.IsLocked) throw new InvalidOperationException("It was locked after it was checked.");

        var missing = worktree.IsPrunable || !Directory.Exists(worktree.Path);
        var force = item.Check.DiscardsChanges;
        if (!missing && !force && await worktrees.HasChangesAsync(worktree.Path, ct))
        {
            throw new InvalidOperationException("It has uncommitted changes made since it was checked.");
        }

        if (worktree.IsLocked) await worktrees.UnlockAsync(worktree.Path, ct);
        try
        {
            if (missing)
            {
                // Forgets just this one; git worktree prune would forget every worktree whose folder is missing.
                await worktrees.RemoveAsync(worktree.Path, force: false, ct);
                return WorktreeRemoval.Forgotten;
            }

            try
            {
                await worktrees.RemoveAsync(worktree.Path, force, ct);
            }
            catch (GitCommandException ex) when (!force && ex.GitMessage.Contains("containing submodules", StringComparison.Ordinal))
            {
                // Checked clean just above, submodules included; git refuses only because of how it removes submodules.
                await worktrees.RemoveAsync(worktree.Path, force: true, ct);
            }

            return WorktreeRemoval.Removed;
        }
        catch (Exception) when (worktree.IsLocked)
        {
            await RelockAsync(worktrees, worktree);
            throw;
        }
    }

    /// <summary>A row's risks as one sentence: "Uncommitted changes, locked: reason."; empty when there are none.</summary>
    public static string Sentence(IReadOnlyList<string> risks)
    {
        var text = string.Join(", ", risks).TrimEnd('.');
        return text.Length == 0 ? text : $"{char.ToUpperInvariant(text[0])}{text[1..]}.";
    }

    /// <summary>What confirming the removal of <paramref name="risky"/> means, naming only what applies to them.</summary>
    public static string ConfirmationText(IReadOnlyCollection<WorktreeCleanupItem> risky)
    {
        var parts = new List<string>();
        if (risky.Any(w => w.Check.DiscardsChanges)) parts.Add("uncommitted changes are discarded");
        if (risky.Any(w => w.Check.LostCommits > 0)) parts.Add("commits on no branch are lost");
        if (risky.Any(w => w.Worktree.IsLocked)) parts.Add("locks are lifted");
        const string first = "Removed worktrees cannot be restored.";
        var what = parts.Count switch
        {
            0 => null,
            1 => parts[0],
            2 => $"{parts[0]} and {parts[1]}",
            _ => $"{parts[0]}, {parts[1]}, and {parts[2]}",
        };
        var keep = risky.Any(w => w.Check.LostCommits > 0) ? " To keep those commits, cancel and create a branch on them first." : null;
        return what is null ? first : $"{first} {char.ToUpperInvariant(what[0])}{what[1..]}.{keep}";
    }

    /// <summary>Puts back a lock lifted for a removal that failed, if git still lists the worktree.</summary>
    private static async Task RelockAsync(IWorktreeOperations worktrees, WorktreeInfo worktree)
    {
        try
        {
            if ((await worktrees.ListAsync()).Any(w => GitOutput.SamePath(w.Path, worktree.Path) && !w.IsLocked))
            {
                await worktrees.LockAsync(worktree.Path, worktree.LockReason);
            }
        }
        catch (GitCommandException)
        {
            // Best effort: the removal's own error is what the user needs to see.
        }
    }

    /// <summary>Everything the Clean up button suggests, from the snapshot, the worktree list, and the last merged check.</summary>
    public static CleanupSuggestions Suggest(RepositorySnapshot snapshot, IReadOnlyList<WorktreeInfo> worktrees, IReadOnlyDictionary<string, string> merged, string? baseRef)
    {
        var branches = Stale(snapshot, worktrees, merged, baseRef);
        var stale = StaleWorktrees(worktrees, branches.Select(b => b.Name));
        return branches.Count == 0 && stale.Count == 0 ? CleanupSuggestions.None : new CleanupSuggestions(branches, stale);
    }

    /// <summary>The branch a remote's HEAD points to ("origin/main"), from <c>git symbolic-ref refs/remotes/&lt;remote&gt;/HEAD</c> output.</summary>
    public static string? RemoteDefault(string symbolicRefOutput)
    {
        const string prefix = "refs/remotes/";
        var full = symbolicRefOutput.Trim();
        return full.StartsWith(prefix, StringComparison.Ordinal) && full.Length > prefix.Length ? full[prefix.Length..] : null;
    }
}
