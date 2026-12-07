using GitForge.Core.Models;

namespace GitForge.UI.Services;

/// <summary>Which branch a double-click checks out, in the sidebar or the graph.</summary>
public static class BranchCheckout
{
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
