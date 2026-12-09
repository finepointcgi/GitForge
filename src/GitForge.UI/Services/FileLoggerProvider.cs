using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using GitForge.Core.Abstractions;
using GitForge.Platform.Settings;
using Microsoft.Extensions.Logging;

namespace GitForge.UI.Services;

/// <summary>
/// Writes the app's <see cref="ILogger"/> output to daily files (gitforge-yyyyMMdd.log) in a "logs" folder beside the
/// settings file, where a user can find them and attach them to a bug report. A file that reaches the size limit
/// continues in gitforge-yyyyMMdd-1.log, and so on; only the newest files are kept. Every entry has credentials removed
/// (<see cref="LogRedactor"/>). GitForge's own categories are logged from Information up, everything else from Warning up.
/// </summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    public const long DefaultMaxFileBytes = 2 * 1024 * 1024;
    public const int DefaultKeepFiles = 10;

    private readonly Lock _sync = new();
    private readonly Func<DateTimeOffset> _clock;
    private readonly long _maxFileBytes;
    private readonly int _keepFiles;
    private string? _lastFile;
    private bool _started;

    public FileLoggerProvider(string folder, Func<DateTimeOffset>? clock = null, long maxFileBytes = DefaultMaxFileBytes, int keepFiles = DefaultKeepFiles)
    {
        Folder = Path.GetFullPath(folder);
        _clock = clock ?? (() => DateTimeOffset.Now);
        _maxFileBytes = maxFileBytes;
        _keepFiles = keepFiles;
    }

    /// <summary>The folder the log files are in.</summary>
    public string Folder { get; }

    /// <summary>The file written most recently (or today's, before anything was logged). It may not exist yet.</summary>
    public string CurrentFile
    {
        get
        {
            lock (_sync) return _lastFile ?? FileFor(_clock(), 0);
        }
    }

    /// <summary>The "logs" folder beside the settings file (%APPDATA%\GitForge\logs by default).</summary>
    public static string DefaultFolder(ISettingsStore settings)
    {
        var settingsFolder = settings is JsonSettingsStore json
            ? Path.GetDirectoryName(Path.GetFullPath(json.FilePath))
            : null;
        return Path.Combine(settingsFolder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GitForge"), "logs");
    }

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

    public static bool IsEnabled(string category, LogLevel level) =>
        level != LogLevel.None && level >= (category.StartsWith("GitForge", StringComparison.Ordinal) ? LogLevel.Information : LogLevel.Warning);

    /// <summary>Appends one entry. Never throws: a log that can't be written must not break the operation that logged.</summary>
    public void Write(string category, LogLevel level, string message, Exception? exception = null)
    {
        var now = _clock();
        var entry = new StringBuilder()
            .Append(now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture))
            .Append(' ').Append(Abbreviation(level)).Append(' ').Append(category).Append(": ").Append(message);
        if (exception is not null) entry.Append('\n').Append(exception);
        var text = LogRedactor.Scrub(entry.ToString()).Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", Environment.NewLine, StringComparison.Ordinal) + Environment.NewLine;

        lock (_sync)
        {
            try
            {
                if (!_started)
                {
                    _started = true;
                    Directory.CreateDirectory(Folder);
                    Prune();
                    var header = string.Create(CultureInfo.InvariantCulture,
                        $"{now:yyyy-MM-dd HH:mm:ss.fff zzz} INF GitForge: GitForge {AppVersion.Of(typeof(FileLoggerProvider))} started on {RuntimeInformation.OSDescription}, .NET {Environment.Version}{Environment.NewLine}");
                    Append(now, header);
                }

                Append(now, text);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private void Append(DateTimeOffset now, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var path = Target(now, bytes.Length);
        using (var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
        {
            stream.Write(bytes);
        }

        _lastFile = path;
    }

    /// <summary>Today's first file with room for <paramref name="length"/> more bytes (a single oversized entry still gets written).</summary>
    private string Target(DateTimeOffset now, int length)
    {
        for (var part = 0; ; part++)
        {
            var path = FileFor(now, part);
            var info = new FileInfo(path);
            if (!info.Exists || info.Length == 0 || info.Length + length <= _maxFileBytes || part >= 99) return path;
        }
    }

    private string FileFor(DateTimeOffset now, int part) =>
        Path.Combine(Folder, string.Create(CultureInfo.InvariantCulture, $"gitforge-{now:yyyyMMdd}{(part == 0 ? null : $"-{part}")}.log"));

    /// <summary>Deletes all but the newest log files.</summary>
    private void Prune()
    {
        var old = new DirectoryInfo(Folder).GetFiles("gitforge-*.log").OrderByDescending(f => f.LastWriteTimeUtc).Skip(Math.Max(1, _keepFiles - 1));
        foreach (var file in old)
        {
            try
            {
                file.Delete();
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private static string Abbreviation(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRC",
        LogLevel.Debug => "DBG",
        LogLevel.Information => "INF",
        LogLevel.Warning => "WRN",
        LogLevel.Error => "ERR",
        LogLevel.Critical => "CRT",
        _ => "---",
    };

    public void Dispose()
    {
    }

    private sealed class FileLogger(FileLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => FileLoggerProvider.IsEnabled(category, logLevel);

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel)) owner.Write(category, logLevel, formatter(state, exception), exception);
        }
    }
}
