using System.ComponentModel;
using System.Net;
using GitForge.Core.Abstractions;
using GitForge.Git;
using GitForge.Git.Cli;
using GitForge.Platform.Settings;
using GitForge.UI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

// CA1848: these tests call ILogger the way any library does; LoggerMessage delegates would only hide what is tested.
#pragma warning disable CA1848

namespace GitForge.UI.Tests;

public class FriendlyErrorTests
{
    private static GitCommandException GitFailure(string stderr, string stdout = "", int exitCode = 1, string command = "git push --progress origin main:main") =>
        new GitResult(exitCode, stdout, stderr, Succeeded: false) { Command = command }.ToException("push");

    /// <summary>git's own words (git 2.52, mostly captured from real runs), what they mean, and what the snackbar says.</summary>
    public static TheoryData<string, string, string, FailureKind, string> GitFailures => new()
    {
        {
            "Pushing",
            "To https://github.com/org/repo.git\n ! [rejected]        main -> main (fetch first)\nerror: failed to push some refs to 'https://github.com/org/repo.git'\nhint: Updates were rejected because the remote contains work that you do not\nhint: have locally.",
            "", FailureKind.PushRejected, "Couldn't push: the remote has changes you don't have. Pull first."
        },
        {
            "Pushing",
            " ! [rejected]        main -> main (non-fast-forward)\nerror: failed to push some refs to 'https://github.com/org/repo.git'\nhint: Updates were rejected because the tip of your current branch is behind",
            "", FailureKind.PushRejected, "Couldn't push: the remote has changes you don't have. Pull first."
        },
        {
            "Pushing", " ! [rejected]        main -> main (stale info)\nerror: failed to push some refs to 'C:/repos/remote.git'",
            "", FailureKind.PushStale, "Couldn't push: the remote branch changed since you last fetched. Fetch and review it first."
        },
        {
            "Pushing",
            "remote: error: GH006: Protected branch update failed for refs/heads/main.\nTo https://github.com/org/repo.git\n ! [remote rejected] main -> main (protected branch hook declined)",
            "", FailureKind.PushRefused, "Couldn't push: the server refused the push. The branch may be protected."
        },
        {
            "Pulling", "From C:/repos/remote\n * branch            main       -> FETCH_HEAD\nhint: Diverging branches can't be fast-forwarded, you need to either:\nfatal: Not possible to fast-forward, aborting.",
            "", FailureKind.Diverged, "Couldn't pull: your branch and the remote branch have diverged. Pull with merge or rebase instead."
        },
        {
            // Progress on stderr, the conflict on stdout: both are read.
            "Pulling", "remote: Total 3 (delta 0), reused 0 (delta 0)\nFrom C:/repos/remote\n * branch            main       -> FETCH_HEAD",
            "Auto-merging f\nCONFLICT (content): Merge conflict in f\nAutomatic merge failed; fix conflicts and then commit the result.",
            FailureKind.Conflicts, "Couldn't pull: there are conflicts. Resolve them, then continue or abort."
        },
        {
            "Rebasing feature onto main", "error: could not apply 1b5eb88... three\nhint: Resolve all conflicts manually, mark them as resolved with",
            "Auto-merging f\nCONFLICT (content): Merge conflict in f", FailureKind.Conflicts, "Couldn't rebase feature onto main: there are conflicts. Resolve them, then continue or abort."
        },
        {
            "Pulling", "error: Pulling is not possible because you have unmerged files.\nhint: Fix them up in the work tree\nfatal: Exiting because of an unresolved conflict.",
            "", FailureKind.UnresolvedConflicts, "Couldn't pull: you have unresolved conflicts. Resolve them or abort first."
        },
        {
            "Checking out feature/x",
            "error: Your local changes to the following files would be overwritten by checkout:\n\tf\nPlease commit your changes or stash them before you switch branches.\nAborting",
            "", FailureKind.LocalChanges, "Couldn't check out feature/x: you have local changes that would be overwritten. Commit or stash them first."
        },
        {
            "Rebasing onto main", "error: cannot rebase: You have unstaged changes.\nerror: Please commit or stash them.",
            "", FailureKind.LocalChanges, "Couldn't rebase onto main: you have local changes that would be overwritten. Commit or stash them first."
        },
        {
            "Checking out other",
            "error: The following untracked working tree files would be overwritten by checkout:\n\tg.txt\nPlease move or remove them before you switch branches.\nAborting",
            "", FailureKind.UntrackedFiles, "Couldn't check out other: untracked files would be overwritten. Move or delete them first."
        },
        {
            "Committing", "fatal: Unable to create 'C:/repo/.git/index.lock': File exists.\n\nAnother git process seems to be running in this repository",
            "", FailureKind.IndexLocked, "Couldn't commit: another Git process is using this repository. Try again when it finishes."
        },
        {
            "Pulling", "There is no tracking information for the current branch.\nPlease specify which branch you want to merge with.",
            "", FailureKind.NoUpstream, "Couldn't pull: this branch doesn't track a remote branch. Push it to set one."
        },
        {
            "Pulling", "Your configuration specifies to merge with the ref 'refs/heads/lonely'\nfrom the remote, but no such ref was fetched.",
            "", FailureKind.UpstreamGone, "Couldn't pull: the branch it tracks no longer exists on the remote."
        },
        {
            "Fetching", "remote: Invalid username or password.\nfatal: Authentication failed for 'https://github.com/org/repo.git/'",
            "", FailureKind.Authentication, "Couldn't fetch: authentication failed. Check your credentials or SSH key."
        },
        {
            "Fetching", "fatal: could not read Username for 'https://github.com': terminal prompts disabled",
            "", FailureKind.Authentication, "Couldn't fetch: authentication failed. Check your credentials or SSH key."
        },
        {
            "Pushing", "git@github.com: Permission denied (publickey).\r\nfatal: Could not read from remote repository.\n\nPlease make sure you have the correct access rights\nand the repository exists.",
            "", FailureKind.Authentication, "Couldn't push: authentication failed. Check your credentials or SSH key."
        },
        {
            "Pushing", "remote: Permission to org/repo.git denied to someone.\nfatal: unable to access 'https://github.com/org/repo.git/': The requested URL returned error: 403",
            "", FailureKind.Authentication, "Couldn't push: authentication failed. Check your credentials or SSH key."
        },
        {
            "Fetching", "Host key verification failed.\r\nfatal: Could not read from remote repository.",
            "", FailureKind.HostKey, "Couldn't fetch: the server's SSH host key isn't trusted yet. Connect once with ssh to accept it."
        },
        {
            "Fetching", "fatal: unable to access 'https://git.example.com/x.git/': SSL certificate problem: unable to get local issuer certificate",
            "", FailureKind.Certificate, "Couldn't fetch: the server's certificate isn't trusted."
        },
        {
            "Fetching", "fatal: '../nothere.git' does not appear to be a git repository\nfatal: Could not read from remote repository.",
            "", FailureKind.RemoteNotFound, "Couldn't fetch: the remote repository wasn't found, or you don't have access. Check its URL."
        },
        {
            "Fetching", "remote: Repository not found.\nfatal: repository 'https://github.com/org/missing.git/' not found",
            "", FailureKind.RemoteNotFound, "Couldn't fetch: the remote repository wasn't found, or you don't have access. Check its URL."
        },
        {
            "Fetching", "fatal: unable to access 'https://nonexistent.invalid/x.git/': Could not resolve host: nonexistent.invalid",
            "", FailureKind.Network, "Couldn't fetch: couldn't reach the server. Check your network connection and try again."
        },
        {
            "Pushing", "ssh: connect to host github.com port 22: Connection timed out\r\nfatal: Could not read from remote repository.",
            "", FailureKind.Network, "Couldn't push: couldn't reach the server. Check your network connection and try again."
        },
        {
            "Pushing", "fatal: You are not currently on a branch.\nTo push the history leading to the current (detached HEAD)",
            "", FailureKind.DetachedHead, "Couldn't push: you aren't on a branch. Check out a branch first."
        },
        {
            "Checking out other", "fatal: 'other' is already used by worktree at 'C:/src/wt'",
            "", FailureKind.BranchInWorktree, "Couldn't check out other: the branch is checked out in another worktree."
        },
        {
            "Creating main", "fatal: a branch named 'main' already exists",
            "", FailureKind.BranchExists, "Couldn't create main: a branch with that name already exists."
        },
        {
            "Checking out nope", "fatal: invalid reference: nope",
            "", FailureKind.UnknownRevision, "Couldn't check out nope: that branch or commit doesn't exist."
        },
        {
            "Compare", "fatal: Invalid revision range ab4a06b2a6c4d07617057ba504d1ab3715ea89bf..HEAD",
            "", FailureKind.UnknownRevision, "Couldn't compare: that branch or commit doesn't exist."
        },
        {
            "Read the stash", "fatal: bad object 0123456789abcdef0123456789abcdef01234567",
            "", FailureKind.UnknownRevision, "Couldn't read the stash: that branch or commit doesn't exist."
        },
        {
            "Committing", "", "On branch main\nnothing to commit, working tree clean",
            FailureKind.NothingToCommit, "Couldn't commit: there's nothing to commit."
        },
        {
            "Checking out main", "error: unable to create file a/very/deep/path/file.txt: Filename too long",
            "", FailureKind.PathTooLong, "Couldn't check out main: a file path is too long for Windows. Turn on Git's core.longpaths setting."
        },
        {
            "Checking out main", "error: unable to unlink old 'bin/app.dll': Permission denied",
            "", FailureKind.FileInUse, "Couldn't check out main: a file is in use or read-only. Close programs using it and try again."
        },
        { "Pushing", "fatal: something git has never said before", "", FailureKind.Other, "Couldn't push." },
    };

    [Theory]
    [MemberData(nameof(GitFailures))]
    public void GitFailure_GetsOneShortPlainMessage(string operation, string stderr, string stdout, FailureKind kind, string message)
    {
        var report = ErrorReport.Create(operation, GitFailure(stderr, stdout));

        Assert.Equal(kind, report.Kind);
        Assert.Equal(message, report.Message);
        Assert.DoesNotContain("fatal:", report.Message, StringComparison.Ordinal);
        Assert.DoesNotContain('\n', report.Message);
    }

    [Theory]
    [InlineData("Pushing", "Couldn't push")]
    [InlineData("Fetching…", "Couldn't fetch")]
    [InlineData("Checking out feature/x", "Couldn't check out feature/x")]
    [InlineData("Merging feature into main", "Couldn't merge feature into main")]
    [InlineData("Cherry-picking 3 commits onto main", "Couldn't cherry-pick 3 commits onto main")]
    [InlineData("Cleaning up 2 branches", "Couldn't clean up 2 branches")]
    [InlineData("Load diff", "Couldn't load diff")]
    [InlineData("Open repository", "Couldn't open repository")]
    [InlineData("Compare", "Couldn't compare")]
    [InlineData("Compare branches", "Couldn't compare branches")]
    [InlineData("Read the stash", "Couldn't read the stash")]
    [InlineData("Check branches", "Couldn't check branches")]
    [InlineData("Blame", "Blame failed")]
    [InlineData("Waiting for merge tool", "Waiting for merge tool failed")]
    [InlineData("Stagingarea", "Stagingarea failed")]
    public void Headline_NamesWhatFailed(string operation, string headline) => Assert.Equal(headline, FriendlyErrors.Headline(operation));

    [Fact]
    public void Details_KeepCommandExitCodeBothStreamsAndStack()
    {
        GitCommandException thrown;
        try
        {
            throw GitFailure("To C:/repos/remote.git\n ! [rejected]        main -> main (fetch first)\nerror: failed to push some refs", "stdout line", exitCode: 1);
        }
        catch (GitCommandException ex)
        {
            thrown = ex;
        }

        var report = ErrorReport.Create("Pushing", thrown, @"C:\src\repo", time: new DateTimeOffset(2026, 12, 8, 14, 3, 12, TimeSpan.FromHours(-5)));

        Assert.StartsWith(report.Message + "\n\n", report.Details, StringComparison.Ordinal);
        Assert.Contains("Operation: Pushing", report.Details, StringComparison.Ordinal);
        Assert.Contains("Time: 2026-12-08 14:03:12 -05:00", report.Details, StringComparison.Ordinal);
        Assert.Contains(@"Repository: C:\src\repo", report.Details, StringComparison.Ordinal);
        Assert.Contains("Command: git push --progress origin main:main", report.Details, StringComparison.Ordinal);
        Assert.Contains("Exit code: 1", report.Details, StringComparison.Ordinal);
        Assert.Contains("Error output:\n  To C:/repos/remote.git\n   ! [rejected]        main -> main (fetch first)\n  error: failed to push some refs", report.Details, StringComparison.Ordinal);
        Assert.Contains("Output:\n  stdout line", report.Details, StringComparison.Ordinal);
        Assert.Contains("Exception: GitForge.Core.Abstractions.GitCommandException", report.Details, StringComparison.Ordinal);
        Assert.Contains(nameof(Details_KeepCommandExitCodeBothStreamsAndStack), report.Details, StringComparison.Ordinal); // the stack trace
    }

    [Fact]
    public void Details_ShowWhereProgressLinesEnded()
    {
        var report = ErrorReport.Create("Fetching", GitFailure("Receiving objects:  50% (1/2)\rReceiving objects: 100% (2/2), done.\r\nfatal: early EOF"));

        Assert.Contains("  Receiving objects: 100% (2/2), done.\n  fatal: early EOF", report.Details, StringComparison.Ordinal);
        Assert.DoesNotContain("50%", report.Details, StringComparison.Ordinal);
    }

    [Fact]
    public void Details_ShortenHugeOutputButKeepTheEnd()
    {
        var noise = string.Join('\n', Enumerable.Range(0, 5000).Select(i => $"warning: line {i} of noise"));
        var report = ErrorReport.Create("Pulling", GitFailure(noise + "\nfatal: the real error"));

        Assert.Contains("fatal: the real error", report.Details, StringComparison.Ordinal);
        Assert.Contains("warning: line 0 of noise", report.Details, StringComparison.Ordinal);
        Assert.Contains("characters left out", report.Details, StringComparison.Ordinal);
        Assert.True(report.Details.Length < ErrorReport.MaxOutputChars + 2000, $"Details are {report.Details.Length} characters");
    }

    [Fact]
    public void Details_FromAMessageOnlyException_KeepTheMessage()
    {
        var report = ErrorReport.Create("Diff tool", new GitCommandException("difftool", 2, "error: no such tool: nosuch"));

        Assert.Equal("Diff tool failed.", report.Message);
        Assert.Contains("Command: difftool", report.Details, StringComparison.Ordinal);
        Assert.Contains("  error: no such tool: nosuch", report.Details, StringComparison.Ordinal);
    }

    [Fact]
    public void CredentialsInUrlsAndCommands_NeverReachTheMessageOrDetails()
    {
        var ex = new GitResult(128, string.Empty, "fatal: unable to access 'https://alice:s3cr3t-pass@github.com/org/repo.git/': The requested URL returned error: 403", false)
        {
            Command = "git fetch https://ghp_abcdefghijklmnopqrstuvwxyz0123456789@github.com/org/repo.git",
        }.ToException("fetch");

        var report = ErrorReport.Create("Fetching", ex);

        foreach (var secret in new[] { "alice", "s3cr3t-pass", "ghp_abcdefghijklmnopqrstuvwxyz0123456789" })
        {
            Assert.DoesNotContain(secret, report.Details, StringComparison.Ordinal);
            Assert.DoesNotContain(secret, report.Message, StringComparison.Ordinal);
        }

        Assert.Contains("https://***@github.com/org/repo.git", report.Details, StringComparison.Ordinal);
    }

    [Fact]
    public void GitForgesOwnMessage_IsShownAfterTheHeadline()
    {
        var report = ErrorReport.Create("Stashing lines", Thrown(() => throw new InvalidOperationException("Commit at least once before stashing.")));

        Assert.Equal(FailureKind.AppMessage, report.Kind);
        Assert.Equal("Couldn't stash lines. Commit at least once before stashing.", report.Message);
    }

    [Fact]
    public void ArgumentMessage_LeavesOutTheParameterName()
    {
        var report = ErrorReport.Create("Committing", Thrown(() => throw new ArgumentException("Commit message is required.", "request")));

        Assert.Equal("Couldn't commit. Commit message is required.", report.Message);
    }

    [Fact]
    public void FrameworkMessage_IsNotShownButIsKeptInDetails()
    {
        var report = ErrorReport.Create("Committing", Thrown(() => _ = Enumerable.Empty<int>().First()));

        Assert.Equal(FailureKind.Other, report.Kind);
        Assert.Equal("Couldn't commit.", report.Message);
        Assert.Contains("Sequence contains no elements", report.Details, StringComparison.Ordinal);
    }

    [Fact]
    public void WrappedFailure_IsUnwrapped() =>
        Assert.Equal(FailureKind.IndexLocked, ErrorReport.Create("Committing", new AggregateException(GitFailure("fatal: Unable to create 'x/.git/index.lock': File exists."))).Kind);

    [Fact]
    public void ItemReason_IsASentenceToListAfterTheItemsName()
    {
        Assert.Equal(
            "Another Git process is using this repository. Try again when it finishes.",
            FriendlyErrors.ItemReason(GitFailure("fatal: Unable to create 'x/.git/refs/heads/feature.lock': File exists.")));
        Assert.Equal("It has uncommitted changes.", FriendlyErrors.ItemReason(Thrown(() => throw new InvalidOperationException("It has uncommitted changes"))));
        Assert.Null(FriendlyErrors.ItemReason(GitFailure("fatal: something unexpected")));
        Assert.Null(FriendlyErrors.ItemReason(Thrown(() => _ = Enumerable.Empty<int>().First())));
    }

    [Theory]
    [InlineData("error: failed to delete 'C:/repo-wt': Directory not empty")]
    [InlineData("error: failed to delete 'C:/repo-wt': Permission denied")]
    public void WorktreeFolderThatCannotBeDeleted_IsAFileInUse(string stderr) =>
        Assert.Equal(FailureKind.FileInUse, FriendlyErrors.Classify(stderr));

    [Fact]
    public void MissingGit_SaysHowToFixIt() =>
        Assert.Equal("Couldn't fetch: Git wasn't found. Install Git, or set its path in Settings.", ErrorReport.Create("Fetching", new Win32Exception(2)).Message);

    [Fact]
    public void Timeout_SaysItWasStopped() =>
        Assert.Equal(FailureKind.Timeout, ErrorReport.Create("Fetching", new TimeoutException("git fetch timed out after 00:02:00.")).Kind);

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, FailureKind.Authentication)]
    [InlineData(HttpStatusCode.Forbidden, FailureKind.Authentication)]
    [InlineData(HttpStatusCode.NotFound, FailureKind.RemoteNotFound)]
    [InlineData(null, FailureKind.Network)]
    public void HostingApiFailure_IsClassifiedByStatus(HttpStatusCode? status, FailureKind kind) =>
        Assert.Equal(kind, ErrorReport.Create("List pull requests", new HttpRequestException("Response status code does not indicate success.", null, status)).Kind);

    /// <summary>Runs <paramref name="action"/>, which throws, so the exception has a source and a stack trace as in the app.</summary>
    private static Exception Thrown(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            return ex;
        }

        throw new InvalidOperationException("Expected an exception.");
    }
}

public class LogRedactorTests
{
    [Theory]
    [InlineData("fatal: unable to access 'https://user:pass@host.example/x.git/'", "fatal: unable to access 'https://***@host.example/x.git/'")]
    [InlineData("https://ghp_abcdefghijklmnopqrstuvwxyz0123@github.com/org/repo", "https://***@github.com/org/repo")]
    [InlineData("ssh://bob:hunter2@host/x.git", "ssh://bob:***@host/x.git")]
    [InlineData("ssh://git@github.com/org/repo.git", "ssh://git@github.com/org/repo.git")]
    [InlineData("git@github.com:org/repo.git", "git@github.com:org/repo.git")]
    [InlineData("Authorization: Bearer abc.def.ghi", "Authorization: Bearer ***")]
    [InlineData("-c http.extraheader=AUTHORIZATION: basic dXNlcjpwYXNzd29yZA==", "-c http.extraheader=AUTHORIZATION: basic ***")]
    [InlineData("curl -H \"authorization: token 1234567890abcdef\"", "curl -H \"authorization: token ***\"")]
    [InlineData("pushed with glpat-abcdefghijklmnopqrst", "pushed with ***")]
    [InlineData("github_pat_11ABCDEFG0123456789_abcdefghijklmnop", "***")]
    [InlineData("https://host/api?private_token=abc123&page=2", "https://host/api?private_token=***&page=2")]
    [InlineData("password: hunter2", "password: ***")]
    [InlineData("Token not found in the keyring.", "Token not found in the keyring.")]
    [InlineData(@"C:\Users\me\source\repo", @"C:\Users\me\source\repo")]
    public void Scrub_RemovesCredentialsOnly(string input, string expected) => Assert.Equal(expected, LogRedactor.Scrub(input));
}

public sealed class FileLogTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 9, 30, 0, TimeSpan.Zero);
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"gitforge-logs-{Guid.NewGuid():N}");

    [Fact]
    public void Entry_IsWrittenWithLevelCategoryAndScrubbedDetails()
    {
        using var provider = new FileLoggerProvider(_folder, () => Now);
        var log = provider.CreateLogger("GitForge.UI.Services.RepoWorkspace");

        log.LogError("Pushing failed\n{Details}", "fatal: unable to access 'https://bob:hunter2@host/x.git/'");

        var file = Path.Combine(_folder, "gitforge-20261208.log");
        Assert.Equal(file, provider.CurrentFile);
        var text = File.ReadAllText(file);
        Assert.Contains($"GitForge {AppVersion.Of(typeof(FileLoggerProvider))} started", text, StringComparison.Ordinal);
        Assert.Contains("2026-12-08 09:30:00.000 +00:00 ERR GitForge.UI.Services.RepoWorkspace: Pushing failed", text, StringComparison.Ordinal);
        Assert.Contains("https://***@host/x.git/", text, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Exception_IsWrittenInFull()
    {
        using var provider = new FileLoggerProvider(_folder, () => Now);
        Exception thrown;
        try
        {
            throw new InvalidOperationException("outer", new IOException("inner cause"));
        }
        catch (Exception ex)
        {
            thrown = ex;
        }

        provider.CreateLogger("GitForge.Test").LogWarning(thrown, "Refresh failed");

        var text = File.ReadAllText(provider.CurrentFile);
        Assert.Contains("WRN GitForge.Test: Refresh failed", text, StringComparison.Ordinal);
        Assert.Contains("inner cause", text, StringComparison.Ordinal);
        Assert.Contains(nameof(Exception_IsWrittenInFull), text, StringComparison.Ordinal);
    }

    [Fact]
    public void OtherLibraries_LogWarningsAndUp()
    {
        using var provider = new FileLoggerProvider(_folder, () => Now);
        var log = provider.CreateLogger("Microsoft.AspNetCore.Hosting.Diagnostics");

        Assert.False(log.IsEnabled(LogLevel.Information));
        Assert.True(log.IsEnabled(LogLevel.Warning));
        Assert.True(provider.CreateLogger("GitForge.UI.Services.RepoWorkspace").IsEnabled(LogLevel.Information));
        log.LogInformation("Request starting");
        Assert.False(Directory.Exists(_folder) && Directory.EnumerateFiles(_folder).Any());
    }

    [Fact]
    public void FullFile_ContinuesInANumberedFile()
    {
        using var provider = new FileLoggerProvider(_folder, () => Now, maxFileBytes: 400);
        var log = provider.CreateLogger("GitForge.Test");

        for (var i = 0; i < 6; i++) log.LogError("Entry {Index} {Padding}", i, new string('x', 100));

        Assert.True(File.Exists(Path.Combine(_folder, "gitforge-20261208-1.log")));
        Assert.Contains("Entry 5", File.ReadAllText(provider.CurrentFile), StringComparison.Ordinal);
        Assert.All(Directory.GetFiles(_folder), f => Assert.True(new FileInfo(f).Length <= 400, $"{f} is {new FileInfo(f).Length} bytes"));
    }

    [Fact]
    public void OnlyTheNewestFilesAreKept()
    {
        Directory.CreateDirectory(_folder);
        for (var day = 1; day <= 12; day++)
        {
            var old = Path.Combine(_folder, $"gitforge-202611{day:00}.log");
            File.WriteAllText(old, "old");
            File.SetLastWriteTimeUtc(old, new DateTime(2026, 11, day, 12, 0, 0, DateTimeKind.Utc));
        }

        using var provider = new FileLoggerProvider(_folder, () => Now, keepFiles: 3);
        provider.CreateLogger("GitForge.Test").LogError("New entry");

        var names = Directory.GetFiles(_folder).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(["gitforge-20261111.log", "gitforge-20261112.log", "gitforge-20261208.log"], names);
    }

    [Fact]
    public void AddGitForge_LogsToTheFolderBesideTheSettingsFile()
    {
        var services = new ServiceCollection();
        services.AddGitForge();
        services.AddSingleton<ISettingsStore>(new JsonSettingsStore(Path.Combine(_folder, "settings.json")));
        using var provider = services.BuildServiceProvider();

        var fileLog = provider.GetRequiredService<FileLoggerProvider>();
        Assert.Equal(Path.Combine(_folder, "logs"), fileLog.Folder);
        Assert.Contains(provider.GetServices<ILoggerProvider>(), p => ReferenceEquals(p, fileLog));

        provider.GetRequiredService<ILogger<RepoWorkspace>>().LogError("Pushing failed");
        Assert.Contains("ERR GitForge.UI.Services.RepoWorkspace: Pushing failed", File.ReadAllText(fileLog.CurrentFile), StringComparison.Ordinal);
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }
}

public sealed class RealGitErrorTests : IAsyncDisposable
{
    private static readonly GitEngineOptions Options = new();
    private static readonly GitCli Cli = new(Options);
    private readonly string _dir = Directory.CreateTempSubdirectory("gitforge-errors-").FullName;

    private async Task GitAsync(params string[] args) =>
        (await Cli.RunAsync(new GitCommand(_dir, args) { Timeout = TimeSpan.FromMinutes(2) })).EnsureSuccess(string.Join(' ', args));

    [Fact]
    public async Task CheckoutBlockedByLocalChanges_GetsTheSpecificMessageAndFullDetails()
    {
        await GitAsync("init", "-q", "--initial-branch=main");
        await GitAsync("config", "user.name", "Test User");
        await GitAsync("config", "user.email", "test@example.com");
        await GitAsync("config", "commit.gpgsign", "false");
        await GitAsync("config", "core.autocrlf", "false");
        await GitAsync("config", "core.hooksPath", Path.Combine(_dir, ".no-hooks"));
        await File.WriteAllTextAsync(Path.Combine(_dir, "f.txt"), "one\n");
        await GitAsync("add", "f.txt");
        await GitAsync("commit", "-q", "-m", "one");
        await GitAsync("checkout", "-q", "-b", "feature/x");
        await File.WriteAllTextAsync(Path.Combine(_dir, "f.txt"), "two\n");
        await GitAsync("commit", "-q", "-am", "two");
        await GitAsync("checkout", "-q", "main");
        await File.WriteAllTextAsync(Path.Combine(_dir, "f.txt"), "uncommitted\n");

        await using var repo = await new GitRepositoryFactory(Cli, Options).OpenAsync(_dir);
        var ex = await Assert.ThrowsAsync<GitCommandException>(() => repo.Branches.CheckoutAsync("feature/x"));
        var report = ErrorReport.Create("Checking out feature/x", ex, _dir);

        Assert.Equal(FailureKind.LocalChanges, report.Kind);
        Assert.Equal("Couldn't check out feature/x: you have local changes that would be overwritten. Commit or stash them first.", report.Message);
        Assert.Contains("Command: git checkout --end-of-options feature/x --", report.Details, StringComparison.Ordinal);
        Assert.Contains("Exit code: 1", report.Details, StringComparison.Ordinal);
        Assert.Contains("would be overwritten by checkout", report.Details, StringComparison.Ordinal);
        Assert.Contains("f.txt", report.Details, StringComparison.Ordinal);
    }

    public ValueTask DisposeAsync()
    {
        try
        {
            foreach (var f in Directory.EnumerateFiles(_dir, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        return ValueTask.CompletedTask;
    }
}
