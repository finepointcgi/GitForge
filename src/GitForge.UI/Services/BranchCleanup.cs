using GitForge.Core.Models;

namespace GitForge.UI.Services;

/// <summary>
/// A stale branch chosen for deletion, as it was checked: it is deleted only if it still points at <see cref="TipSha"/>.
/// When another worktree has it checked out, that worktree is removed first.
/// </summary>
public sealed record BranchCleanupItem(string Branch, string TipSha, WorktreeInfo? Worktree);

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
    private static readonly string[] Trunks = ["main", "master", "develop", "trunk"];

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

    /// <summary>
    /// Stale local branches: ones whose copy on the remote was deleted, and ones on no remote whose last commit is already in
    /// <paramref name="baseRef"/> (<paramref name="merged"/>, branch to last commit, from ListMergedAsync). Not counted as
    /// merged: a branch that moved since that check, one still at the base's own commit, and one checked out in a worktree
    /// whose folder exists; those are more likely new than finished. Branches that track a branch still on the remote are
    /// left alone: long-lived ones such as release or staging often trail the default branch, and they become stale here
    /// once the remote deletes them.
    /// </summary>
    public static IReadOnlyList<BranchHead> Stale(RepositorySnapshot snapshot, IReadOnlyList<WorktreeInfo> worktrees, IReadOnlyDictionary<string, string> merged, string? baseRef)
    {
        var baseTip = baseRef is null ? null : snapshot.RemoteBranches.Concat(snapshot.LocalBranches).FirstOrDefault(b => b.Name == baseRef)?.TipSha;
        var inUse = worktrees.Where(w => !w.IsPrunable).Select(w => w.Branch).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return NotOnRemote(snapshot)
            .Where(b => b.IsUpstreamGone || (merged.TryGetValue(b.Name, out var tip) && tip == b.TipSha && tip != baseTip && !inUse.Contains(b.Name)))
            .ToList();
    }

    /// <summary>
    /// Linked worktrees worth removing: ones whose folder was deleted (git lists them as prunable) and ones on a detached HEAD,
    /// usually left from checking out a commit. Left out: the main worktree, the one open here, locked ones (someone asked
    /// git to keep them), and ones holding one of <paramref name="staleBranches"/>, which are cleaned up with that branch.
    /// </summary>
    public static IReadOnlyList<WorktreeInfo> StaleWorktrees(IReadOnlyList<WorktreeInfo> worktrees, IEnumerable<string> staleBranches)
    {
        var held = staleBranches.ToHashSet(StringComparer.Ordinal);
        return worktrees
            .Where(w => !w.IsMain && !w.IsCurrent && !w.IsBare && !w.IsLocked && (w.IsPrunable || w.Branch is null))
            .Where(w => w.Branch is null || !held.Contains(w.Branch))
            .ToList();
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
