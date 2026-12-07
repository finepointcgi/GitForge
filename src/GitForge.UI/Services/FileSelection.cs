using GitForge.Core.Models;

namespace GitForge.UI.Services;

/// <summary>
/// The files picked in one working-copy list (unstaged or staged), as in a file manager: a click picks one file, Ctrl+click
/// adds or removes one, Shift+click picks the files from the anchor to the clicked one, and Ctrl+Shift+click adds those.
/// Picking in the other list starts over there. Files are kept by path, so a refresh that keeps a file keeps it picked.
/// </summary>
public sealed class FileSelection
{
    private readonly HashSet<string> _paths = new(StringComparer.Ordinal);
    private string? _anchor;

    /// <summary>The list holding the picked files, or null when none are picked.</summary>
    public StagingArea? Area { get; private set; }

    public int Count => _paths.Count;

    public bool Contains(StagingArea area, string path) => Area == area && _paths.Contains(path);

    /// <summary>Picks only <paramref name="path"/>: a plain click, or moving through the list with the keyboard.</summary>
    public void Set(StagingArea area, string path)
    {
        Reset(area);
        _paths.Add(path);
        _anchor = path;
    }

    /// <summary>
    /// Applies a click on <paramref name="path"/> in <paramref name="area"/>, whose files are <paramref name="rows"/> in list
    /// order, and returns whether that file is picked afterwards. <paramref name="current"/> is the file whose diff is open:
    /// a Ctrl+ or Shift+click that starts picking in this list extends from it.
    /// </summary>
    public bool Click(StagingArea area, IReadOnlyList<string> rows, string path, bool ctrl, bool shift, string? current = null)
    {
        if (Area != area)
        {
            Reset(area);
            if ((ctrl || shift) && current is not null && current != path && Find(rows, current) >= 0)
            {
                _paths.Add(current);
                _anchor = current;
            }
        }

        if (shift && _anchor is { } anchor && Find(rows, anchor) is >= 0 and var from && Find(rows, path) is >= 0 and var to)
        {
            if (!ctrl) _paths.Clear();
            for (var i = Math.Min(from, to); i <= Math.Max(from, to); i++) _paths.Add(rows[i]);
            return true; // the anchor stays, so the next Shift+click resizes the range
        }

        if (ctrl)
        {
            _anchor = path;
            if (_paths.Remove(path)) return false;
            _paths.Add(path);
            return true;
        }

        Set(area, path);
        return true;
    }

    /// <summary>The picked files among <paramref name="files"/>, in list order.</summary>
    public IReadOnlyList<FileStatusEntry> In(IReadOnlyList<FileStatusEntry> files) =>
        _paths.Count == 0 ? [] : files.Where(f => f.Area == Area && _paths.Contains(f.Path)).ToList();

    /// <summary>Forgets picked files that left their list (staged, unstaged, committed, or discarded since).</summary>
    public void Prune(IReadOnlyList<FileStatusEntry> files)
    {
        if (_paths.Count == 0) return;
        var present = files.Where(f => f.Area == Area).Select(f => f.Path).ToHashSet(StringComparer.Ordinal);
        _paths.RemoveWhere(p => !present.Contains(p));
        if (_anchor is not null && !present.Contains(_anchor)) _anchor = null;
    }

    public void Clear()
    {
        _paths.Clear();
        _anchor = null;
        Area = null;
    }

    private void Reset(StagingArea area)
    {
        Clear();
        Area = area;
    }

    private static int Find(IReadOnlyList<string> rows, string path)
    {
        for (var i = 0; i < rows.Count; i++)
        {
            if (string.Equals(rows[i], path, StringComparison.Ordinal)) return i;
        }

        return -1;
    }
}
