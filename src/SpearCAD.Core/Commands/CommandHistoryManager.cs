namespace SpearCAD.Core.Commands;

/// <summary>
/// Manages Undo and Redo stacks for reversible CAD editing operations (Ctrl+Z / Ctrl+Y).
/// </summary>
public sealed class CommandHistoryManager
{
    public const int DefaultMaxHistoryDepth = 250;

    private readonly LinkedList<ICommandAction> _undoList = new();
    private readonly Stack<ICommandAction> _redoStack = new();
    private ICommandAction? _cleanAction;
    private bool _cleanMarkerLost;
    private int _maxHistoryDepth = DefaultMaxHistoryDepth;

    public int MaxHistoryDepth
    {
        get => _maxHistoryDepth;
        set => _maxHistoryDepth = Math.Max(1, value);
    }

    public bool CanUndo => _undoList.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;
    public int UndoCount => _undoList.Count;
    public int RedoCount => _redoStack.Count;
    public bool IsDirty => _cleanMarkerLost || (_undoList.Last is not null ? _undoList.Last.Value : null) != _cleanAction;

    public event EventHandler? HistoryChanged;

    public void Execute(ICommandAction action)
    {
        ArgumentNullException.ThrowIfNull(action);

        action.Execute();
        if (_cleanAction is not null && _redoStack.Contains(_cleanAction))
        {
            _cleanMarkerLost = true;
        }

        _undoList.AddLast(action);
        _redoStack.Clear();

        while (_undoList.Count > _maxHistoryDepth && _undoList.First is not null)
        {
            ICommandAction evicted = _undoList.First.Value;
            _undoList.RemoveFirst();
            if (ReferenceEquals(evicted, _cleanAction))
            {
                _cleanMarkerLost = true;
            }
        }

        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool Undo()
    {
        if (_undoList.Last is null)
        {
            return false;
        }

        ICommandAction action = _undoList.Last.Value;
        action.Undo();
        _undoList.RemoveLast();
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

        ICommandAction action = _redoStack.Peek();
        action.Execute();
        _redoStack.Pop();
        _undoList.AddLast(action);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public void MarkClean()
    {
        _cleanAction = _undoList.Last is not null ? _undoList.Last.Value : null;
        _cleanMarkerLost = false;
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Clear()
    {
        _undoList.Clear();
        _redoStack.Clear();
        _cleanAction = null;
        _cleanMarkerLost = false;
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }
}
