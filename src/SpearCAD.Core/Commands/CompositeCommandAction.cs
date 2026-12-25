namespace SpearCAD.Core.Commands;

/// <summary>
/// Groups multiple <see cref="ICommandAction"/> instances into a single atomic Undo/Redo step.
/// </summary>
public sealed class CompositeCommandAction : ICommandAction
{
    private readonly List<ICommandAction> _actions;

    public CompositeCommandAction(IReadOnlyList<ICommandAction> actions, string description)
    {
        ArgumentNullException.ThrowIfNull(actions);
        _actions = [.. actions];
        Description = description;
    }

    public string Description { get; }

    public void Execute()
    {
        int executedCount = 0;
        try
        {
            foreach (ICommandAction action in _actions)
            {
                action.Execute();
                executedCount++;
            }
        }
        catch
        {
            for (int i = executedCount - 1; i >= 0; i--)
            {
                _actions[i].Undo();
            }

            throw;
        }
    }

    public void Undo()
    {
        for (int i = _actions.Count - 1; i >= 0; i--)
        {
            _actions[i].Undo();
        }
    }
}
