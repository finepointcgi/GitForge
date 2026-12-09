using System.ComponentModel;
using System.Globalization;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using GitForge.Core.Abstractions;

namespace GitForge.UI.Services;

/// <summary>Why an operation failed, as far as GitForge can tell from git's output or the exception.</summary>
public enum FailureKind
{
    /// <summary>Not recognized: the message names the operation only.</summary>
    Other,

    /// <summary>GitForge's own explanation (an exception GitForge threw with a message written for users).</summary>
    AppMessage,
    IndexLocked,
    UnresolvedConflicts,
    LocalChanges,
    UntrackedFiles,
    Conflicts,
    PushRejected,
    PushStale,
    PushRefused,
    Diverged,
    NoUpstream,
    UpstreamGone,
    Authentication,
    HostKey,
    Certificate,
    RemoteNotFound,
    Network,
    DetachedHead,
    BranchInWorktree,
    BranchExists,
    UnknownRevision,
    NothingToCommit,
    PathTooLong,
    DiskFull,
    FileInUse,
    NotARepository,
    GitNotFound,
    Timeout,
    FolderMissing,
}

/// <summary>
/// A failed operation. <see cref="Message"/> is one short sentence for the snackbar: what failed and, where it is clear,
/// what to do. <see cref="Details"/> has what is needed to diagnose it (command, exit code, git's output, the exception
/// and its stack), with credentials removed; it is logged and shown by the snackbar's Details action.
/// </summary>
public sealed record ErrorReport(string Operation, string Message, FailureKind Kind, string Details)
{
    /// <summary>Above this, git's output is shortened in the details to its start and its end (where the error is).</summary>
    public const int MaxOutputChars = 12_000;

    /// <param name="operation">The busy label or name of what failed, such as "Checking out main" or "Load diff".</param>
    /// <param name="repository">The repository's folder, when there is one.</param>
    /// <param name="message">Replaces the generated message.</param>
    public static ErrorReport Create(string operation, Exception exception, string? repository = null, string? message = null, DateTimeOffset? time = null)
    {
        var ex = Unwrap(exception);
        var (kind, appMessage) = FriendlyErrors.Classify(ex);
        var text = LogRedactor.Scrub(message ?? FriendlyErrors.Message(operation, kind, appMessage));
        return new ErrorReport(operation, text, kind, BuildDetails(operation, text, ex, repository, time ?? DateTimeOffset.Now));
    }

    private static Exception Unwrap(Exception ex)
    {
        while (true)
        {
            switch (ex)
            {
                case AggregateException { InnerExceptions.Count: 1 } a:
                    ex = a.InnerExceptions[0];
                    continue;
                case TargetInvocationException { InnerException: { } inner }:
                    ex = inner;
                    continue;
                default:
                    return ex;
            }
        }
    }

    private static string BuildDetails(string operation, string message, Exception ex, string? repository, DateTimeOffset time)
    {
        var b = new StringBuilder();
        b.Append(message).Append("\n\n");
        b.Append("Operation: ").Append(operation).Append('\n');
        b.Append("Time: ").Append(time.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)).Append('\n');
        b.Append("GitForge: ").Append(AppVersion.Of(typeof(ErrorReport))).Append(" on ").Append(RuntimeInformation.OSDescription).Append('\n');
        if (!string.IsNullOrEmpty(repository)) b.Append("Repository: ").Append(repository).Append('\n');
        if (ex is GitCommandException g)
        {
            b.Append("Command: ").Append(g.Command ?? g.Operation).Append('\n');
            b.Append("Exit code: ").Append(g.ExitCode.ToString(CultureInfo.InvariantCulture)).Append('\n');

            // An exception made from a message alone has no separate streams.
            var hasStreams = g.StandardError.Length > 0 || g.StandardOutput.Length > 0;
            Section(b, "Error output", hasStreams ? g.StandardError : g.GitMessage);
            Section(b, "Output", g.StandardOutput);
            b.Append("Exception: ").Append(g.GetType().FullName).Append('\n');
            if (g.StackTrace is { } stack) b.Append(stack).Append('\n');
        }
        else
        {
            b.Append("Exception: ").Append(ex).Append('\n');
        }

        return LogRedactor.Scrub(b.ToString().TrimEnd());
    }

    /// <summary>Adds git output, indented, showing only where each progress line ended ("Receiving objects: 100%").</summary>
    private static void Section(StringBuilder b, string title, string text)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')
            .Select(l => (l.LastIndexOf('\r') is var cr and >= 0 ? l[(cr + 1)..] : l).TrimEnd())
            .ToList();
        while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        while (lines.Count > 0 && lines[0].Length == 0) lines.RemoveAt(0);
        if (lines.Count == 0) return;

        var body = string.Join('\n', lines.Select(l => "  " + l));
        if (body.Length > MaxOutputChars)
        {
            var head = MaxOutputChars / 3;
            var tail = MaxOutputChars - head;
            body = $"{body[..head]}\n  … ({body.Length - head - tail:N0} characters left out) …\n{body[^tail..]}";
        }

        b.Append(title).Append(":\n").Append(body).Append('\n');
    }
}

/// <summary>Turns failures into one plain-language sentence. <see cref="ErrorReport"/> pairs it with the full details.</summary>
public static class FriendlyErrors
{
    // Windows error codes as IOException.HResult values.
    private const int SharingViolation = unchecked((int)0x80070020);
    private const int LockViolation = unchecked((int)0x80070021);
    private const int HandleDiskFull = unchecked((int)0x80070027);
    private const int DiskFull = unchecked((int)0x80070070);

    /// <summary>Busy labels start with one of these; the headline uses the plain verb ("Pushing" → "Couldn't push").</summary>
    private static readonly (string Gerund, string Verb)[] Verbs =
    [
        ("Checking out", "check out"), ("Cleaning up", "clean up"), ("Adding", "add"), ("Amending", "amend"), ("Applying", "apply"),
        ("Aborting", "abort"), ("Breaking", "break"), ("Cherry-picking", "cherry-pick"), ("Cloning", "clone"), ("Committing", "commit"),
        ("Continuing", "continue"), ("Creating", "create"), ("Deleting", "delete"), ("Discarding", "discard"), ("Dropping", "drop"),
        ("Ending", "end"), ("Fetching", "fetch"), ("Ignoring", "ignore"), ("Initializing", "initialize"), ("Locking", "lock"),
        ("Marking", "mark"), ("Merging", "merge"), ("Moving", "move"), ("Opening", "open"), ("Popping", "pop"), ("Pruning", "prune"),
        ("Pulling", "pull"), ("Pushing", "push"), ("Rebasing", "rebase"), ("Redoing", "redo"), ("Refreshing", "refresh"),
        ("Removing", "remove"), ("Renaming", "rename"), ("Resetting", "reset"), ("Resolving", "resolve"), ("Restoring", "restore"),
        ("Reverting", "revert"), ("Rewording", "reword"), ("Running", "run"), ("Saving", "save"), ("Skipping", "skip"),
        ("Squashing", "squash"), ("Staging", "stage"), ("Starting", "start"), ("Stashing", "stash"), ("Switching", "switch"),
        ("Tagging", "tag"), ("Tracking", "track"), ("Undoing", "undo"), ("Unlinking", "unlink"), ("Unlocking", "unlock"),
        ("Unstaging", "unstage"), ("Untracking", "untrack"), ("Updating", "update"),
    ];

    /// <summary>Names of operations that start with a plain verb ("Load diff" → "Couldn't load diff").</summary>
    private static readonly HashSet<string> PlainVerbs = new(StringComparer.Ordinal)
    {
        "Add", "Apply", "Build", "Check", "Clone", "Commit", "Compare", "Create", "Delete", "Fetch", "Find", "Initialize", "List", "Load",
        "Merge", "Open", "Pull", "Push", "Read", "Rebase", "Remove", "Rename", "Save", "Scan", "Stage", "Stash", "Update",
    };

    /// <summary>What failed, without a period: "Couldn't check out main", "Couldn't load diff", or "Blame failed".</summary>
    public static string Headline(string operation)
    {
        var label = operation.Trim().TrimEnd('…', '.', ' ');
        if (label.Length == 0) return "The operation failed";
        foreach (var (gerund, verb) in Verbs)
        {
            if (label.StartsWith(gerund, StringComparison.Ordinal) && (label.Length == gerund.Length || label[gerund.Length] == ' '))
            {
                return $"Couldn't {verb}{label[gerund.Length..]}";
            }
        }

        var first = label.Split(' ', 2)[0];
        return PlainVerbs.Contains(first) ? $"Couldn't {char.ToLowerInvariant(label[0])}{label[1..]}" : $"{label} failed";
    }

    /// <summary>The snackbar sentence for a failure of <paramref name="kind"/>.</summary>
    public static string Message(string operation, FailureKind kind, string? appMessage = null)
    {
        var headline = Headline(operation);
        if (kind == FailureKind.AppMessage && !string.IsNullOrWhiteSpace(appMessage))
        {
            var text = appMessage.Trim();
            return $"{headline}. {text}{(text[^1] is '.' or '!' or '?' ? null : ".")}";
        }

        return Reason(kind) is { } reason ? $"{headline}: {reason}" : $"{headline}.";
    }

    /// <summary>What went wrong and what to do, starting in lowercase to follow a headline and a colon; null when unknown.</summary>
    public static string? Reason(FailureKind kind) => kind switch
    {
        FailureKind.IndexLocked => "another Git process is using this repository. Try again when it finishes.",
        FailureKind.UnresolvedConflicts => "you have unresolved conflicts. Resolve them or abort first.",
        FailureKind.LocalChanges => "you have local changes that would be overwritten. Commit or stash them first.",
        FailureKind.UntrackedFiles => "untracked files would be overwritten. Move or delete them first.",
        FailureKind.Conflicts => "there are conflicts. Resolve them, then continue or abort.",
        FailureKind.PushRejected => "the remote has changes you don't have. Pull first.",
        FailureKind.PushStale => "the remote branch changed since you last fetched. Fetch and review it first.",
        FailureKind.PushRefused => "the server refused the push. The branch may be protected.",
        FailureKind.Diverged => "your branch and the remote branch have diverged. Pull with merge or rebase instead.",
        FailureKind.NoUpstream => "this branch doesn't track a remote branch. Push it to set one.",
        FailureKind.UpstreamGone => "the branch it tracks no longer exists on the remote.",
        FailureKind.Authentication => "authentication failed. Check your credentials or SSH key.",
        FailureKind.HostKey => "the server's SSH host key isn't trusted yet. Connect once with ssh to accept it.",
        FailureKind.Certificate => "the server's certificate isn't trusted.",
        FailureKind.RemoteNotFound => "the remote repository wasn't found, or you don't have access. Check its URL.",
        FailureKind.Network => "couldn't reach the server. Check your network connection and try again.",
        FailureKind.DetachedHead => "you aren't on a branch. Check out a branch first.",
        FailureKind.BranchInWorktree => "the branch is checked out in another worktree.",
        FailureKind.BranchExists => "a branch with that name already exists.",
        FailureKind.UnknownRevision => "that branch or commit doesn't exist.",
        FailureKind.NothingToCommit => "there's nothing to commit.",
        FailureKind.PathTooLong => "a file path is too long for Windows. Turn on Git's core.longpaths setting.",
        FailureKind.DiskFull => "the disk is full.",
        FailureKind.FileInUse => "a file is in use or read-only. Close programs using it and try again.",
        FailureKind.NotARepository => "the folder isn't a Git repository.",
        FailureKind.GitNotFound => "Git wasn't found. Install Git, or set its path in Settings.",
        FailureKind.Timeout => "it took too long and was stopped. Try again.",
        FailureKind.FolderMissing => "the folder no longer exists.",
        _ => null,
    };

    /// <summary>
    /// Why one item of a larger operation failed, as a sentence to list after its name ("feature/x: Another Git process is
    /// using this repository. Try again when it finishes."), or null when the failure isn't recognized.
    /// </summary>
    public static string? ItemReason(Exception ex)
    {
        var (kind, appMessage) = Classify(ex);
        var text = (kind == FailureKind.AppMessage ? appMessage : Reason(kind))?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        return $"{char.ToUpperInvariant(text[0])}{text[1..]}{(text[^1] is '.' or '!' or '?' ? null : ".")}";
    }

    /// <summary>Classifies an exception; for <see cref="FailureKind.AppMessage"/> also returns the message to show.</summary>
    public static (FailureKind Kind, string? AppMessage) Classify(Exception ex)
    {
        switch (ex)
        {
            case GitCommandException g:
                return (Classify($"{g.GitMessage}\n{g.StandardError}\n{g.StandardOutput}"), null);
            case Win32Exception { NativeErrorCode: 2 or 3 }: // starting git: file or path not found
                return (FailureKind.GitNotFound, null);
            case TimeoutException or TaskCanceledException { InnerException: TimeoutException }:
                return (FailureKind.Timeout, null);
            case HttpRequestException h:
                return (h.StatusCode switch
                {
                    HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => FailureKind.Authentication,
                    HttpStatusCode.NotFound => FailureKind.RemoteNotFound,
                    null => FailureKind.Network,
                    _ => FailureKind.Other,
                }, null);
            case DirectoryNotFoundException:
                return (FailureKind.FolderMissing, null);
            case IOException { HResult: DiskFull or HandleDiskFull }:
                return (FailureKind.DiskFull, null);
            case IOException { HResult: SharingViolation or LockViolation }:
            case UnauthorizedAccessException:
                return (FailureKind.FileInUse, null);
            case InvalidOperationException or ArgumentException or NotSupportedException when AppMessage(ex) is { } text:
                return (FailureKind.AppMessage, text);
            default:
                return (FailureKind.Other, null);
        }
    }

    /// <summary>
    /// The message of an exception GitForge threw itself, which is written for users ("Commit message is required."),
    /// or null for one from .NET or a library, whose message isn't.
    /// </summary>
    private static string? AppMessage(Exception ex)
    {
        if (ex.Source?.StartsWith("GitForge", StringComparison.Ordinal) != true) return null;
        var text = ex.Message;
        if (ex is ArgumentException { ParamName: { } name }) text = text.Replace($" (Parameter '{name}')", null, StringComparison.Ordinal);
        text = text.Trim();
        return text.Length is > 0 and <= 300 && !text.Contains('\n', StringComparison.Ordinal) ? text : null;
    }

    /// <summary>Classifies git's output (error output and standard output together). The first matching rule wins.</summary>
    public static FailureKind Classify(string gitOutput)
    {
        bool Has(params string[] any) => any.Any(a => gitOutput.Contains(a, StringComparison.OrdinalIgnoreCase));

        // Something already in the way of every operation comes first, then what this operation ran into.
        if (Has(".lock': File exists", "Another git process seems to be running", "could not lock config file")) return FailureKind.IndexLocked;
        if (Has("you need to resolve your current index first", "because you have unmerged files", "Exiting because of an unresolved conflict",
                "You have not concluded your", "is unmerged")) return FailureKind.UnresolvedConflicts;
        if (Has("Your local changes to the following files would be overwritten", "Please commit your changes or stash them",
                "You have unstaged changes", "Your index contains uncommitted changes", "cannot pull with rebase")) return FailureKind.LocalChanges;
        if (Has("untracked working tree files would be overwritten", "untracked working tree file")) return FailureKind.UntrackedFiles;
        if (Has("CONFLICT (", "Automatic merge failed", "could not apply", "Resolve all conflicts manually")) return FailureKind.Conflicts;
        if (Has("(stale info)")) return FailureKind.PushStale;
        if (Has("(fetch first)", "(non-fast-forward)", "Updates were rejected because")) return FailureKind.PushRejected;
        if (Has("[remote rejected]", "protected branch", "pre-receive hook declined", "GH006")) return FailureKind.PushRefused;
        if (Has("Not possible to fast-forward", "Diverging branches can't be fast-forwarded", "reconcile divergent branches")) return FailureKind.Diverged;
        if (Has("There is no tracking information for the current branch", "has no upstream branch", "no upstream configured")) return FailureKind.NoUpstream;
        if (Has("but no such ref was fetched", "couldn't find remote ref")) return FailureKind.UpstreamGone;
        if (Has("Host key verification failed")) return FailureKind.HostKey;
        if (Has("SSL certificate problem", "server certificate verification failed", "certificate verify failed")) return FailureKind.Certificate;
        if (Has("Authentication failed", "could not read Username", "could not read Password", "terminal prompts disabled",
                "Permission denied (publickey", "HTTP Basic: Access denied", "Invalid username or password",
                "returned error: 401", "returned error: 403", "denied to ")) return FailureKind.Authentication;
        if (Has("Repository not found", "does not appear to be a git repository", "returned error: 404")
            || (Has("fatal: repository '") && Has("' not found"))) return FailureKind.RemoteNotFound;
        if (Has("Could not resolve host", "Could not resolve hostname", "Failed to connect to", "Couldn't connect to server",
                "Connection timed out", "Connection refused", "Connection reset", "Network is unreachable", "Operation timed out",
                "remote end hung up unexpectedly", "early EOF", "RPC failed", "ssh: connect to host", "unable to access '")) return FailureKind.Network;
        if (Has("Could not read from remote repository")) return FailureKind.RemoteNotFound;
        if (Has("You are not currently on a branch")) return FailureKind.DetachedHead;
        if (Has("is already used by worktree at", "is already checked out at")) return FailureKind.BranchInWorktree;
        if (Has("a branch named '") && Has("already exists")) return FailureKind.BranchExists;
        if (Has("invalid reference:", "not a valid object name", "unknown revision or path", "did not match any file(s) known to git",
                "bad revision", "Needed a single revision", "Invalid revision range", "bad object")) return FailureKind.UnknownRevision;
        if (Has("nothing to commit", "nothing added to commit", "no changes added to commit")) return FailureKind.NothingToCommit;
        if (Has("Filename too long")) return FailureKind.PathTooLong;
        if (Has("No space left on device", "not enough space on the disk")) return FailureKind.DiskFull;
        if (Has("Permission denied", "unable to unlink", "Device or resource busy", "being used by another process", "Deletion of directory",
                "failed to delete", "Directory not empty")) return FailureKind.FileInUse;
        if (Has("not a git repository")) return FailureKind.NotARepository;
        return FailureKind.Other;
    }
}
