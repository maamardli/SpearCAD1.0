namespace SpearCAD.Core.Commands;

/// <summary>
/// Manages Undo and Redo stacks for reversible CAD editing operations (Ctrl+Z / Ctrl+Y).
/// </summary>
public sealed class CommandHistoryManager
{
    private readonly Stack<ICommandAction> _undoStack = new();
    private readonly Stack<ICommandAction> _redoStack = new();
    private ICommandAction? _cleanAction;
    private bool _cleanMarkerLost;

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;
    public int UndoCount => _undoStack.Count;
    public int RedoCount => _redoStack.Count;
    public bool IsDirty => _cleanMarkerLost || (_undoStack.Count > 0 ? _undoStack.Peek() : null) != _cleanAction;

    public event EventHandler? HistoryChanged;

    public void Execute(ICommandAction action)
    {
        ArgumentNullException.ThrowIfNull(action);

        action.Execute();
        if (_cleanAction is not null && _redoStack.Contains(_cleanAction))
        {
            _cleanMarkerLost = true;
        }

        _undoStack.Push(action);
        _redoStack.Clear();
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool Undo()
    {
        if (_undoStack.Count == 0)
        {
            return false;
        }

        ICommandAction action = _undoStack.Pop();
        action.Undo();
        _redoStack.Push(action);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool Redo()
    {
        if (_redoStack.Count == 0)
        {
            return false;
        }

        ICommandAction action = _redoStack.Pop();
        action.Execute();
        _undoStack.Push(action);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public void MarkClean()
    {
        _cleanAction = _undoStack.Count > 0 ? _undoStack.Peek() : null;
        _cleanMarkerLost = false;
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Clear()
    {
        _undoStack.Clear();
        _redoStack.Clear();
        _cleanAction = null;
        _cleanMarkerLost = false;
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }
}
