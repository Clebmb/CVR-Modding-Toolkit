using Cvr.Core.Model;

namespace Cvr.Core.Editing;

/// <summary>
/// Undo and redo for one open layout. Every change goes through <see cref="Apply"/>,
/// which keeps the project it replaced, so the caller never has to copy anything
/// and an undone change can be redone.
/// </summary>
public sealed class LayoutHistory
{
    private readonly List<(string Label, Project Project)> _past = new();
    private readonly List<(string Label, Project Project)> _future = new();

    public LayoutHistory(Project project, int limit = 100)
    {
        ArgumentNullException.ThrowIfNull(project);

        Current = project;
        Limit = Math.Max(1, limit);
    }

    /// <summary>The layout as it stands now.</summary>
    public Project Current { get; private set; }

    /// <summary>How many changes are kept. Older ones fall away, oldest first.</summary>
    public int Limit { get; }

    public bool CanUndo => _past.Count > 0;

    public bool CanRedo => _future.Count > 0;

    public int UndoCount => _past.Count;

    public int RedoCount => _future.Count;

    /// <summary>What the next undo would take back, for a button label.</summary>
    public string? UndoLabel => CanUndo ? _past[^1].Label : null;

    /// <summary>What the next redo would put back, for a button label.</summary>
    public string? RedoLabel => CanRedo ? _future[^1].Label : null;

    /// <summary>Start again from a layout read from disk, with no history.</summary>
    public void Reset(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);

        Current = project;
        _past.Clear();
        _future.Clear();
    }

    /// <summary>
    /// Change the layout and keep the one it replaces. A change that throws leaves
    /// the history alone, so a refused edit costs no undo step.
    /// </summary>
    public Project Apply(string label, Func<Project, Project> change)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentNullException.ThrowIfNull(change);

        Project edited = change(Current);

        _past.Add((label, Current));

        if (_past.Count > Limit) _past.RemoveAt(0);

        _future.Clear();
        Current = edited;

        return Current;
    }

    /// <summary>Take the last change back. Null when there is nothing to undo.</summary>
    public Project? Undo()
    {
        if (_past.Count == 0) return null;

        (string label, Project project) = _past[^1];
        _past.RemoveAt(_past.Count - 1);
        _future.Add((label, Current));
        Current = project;

        return Current;
    }

    /// <summary>Put the last undone change back. Null when there is nothing to redo.</summary>
    public Project? Redo()
    {
        if (_future.Count == 0) return null;

        (string label, Project project) = _future[^1];
        _future.RemoveAt(_future.Count - 1);
        _past.Add((label, Current));
        Current = project;

        return Current;
    }
}
