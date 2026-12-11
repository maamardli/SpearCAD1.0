namespace SpearCAD.Core.Commands;

/// <summary>
/// Represents a single reversible mutation against a <see cref="Document.CadDocument"/>.
/// </summary>
public interface ICommandAction
{
    string Description { get; }
    void Execute();
    void Undo();
}
