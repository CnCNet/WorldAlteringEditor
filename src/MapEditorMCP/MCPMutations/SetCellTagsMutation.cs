using MapEditorLibrary.GameMath;
using MapEditorLibrary.Models;
using MapEditorLibrary.Mutations;

namespace MapEditorMCP.MCPMutations;

public sealed class CellTagChange
{
    public CellTagChange(Point2D coords, Tag oldTag, Tag newTag)
    {
        Coords = coords;
        OldTag = oldTag;
        NewTag = newTag;
    }

    public Point2D Coords { get; }
    public Tag OldTag { get; }
    public Tag NewTag { get; }
}

/// <summary>
/// Places, replaces or removes cell tags on many cells as one undoable action.
/// </summary>
public sealed class SetCellTagsMutation : Mutation
{
    public SetCellTagsMutation(IMutationTarget mutationTarget, List<CellTagChange> changes) : base(mutationTarget)
    {
        this.changes = changes ?? throw new ArgumentNullException(nameof(changes));
        if (changes.Count == 0)
            throw new ArgumentException("At least one cell tag change must be provided.", nameof(changes));
    }

    private readonly List<CellTagChange> changes;

    public override string GetDisplayString()
    {
        return $"Set cell tags on {changes.Count} cell(s)";
    }

    public override void Perform()
    {
        foreach (var change in changes)
            Apply(change.Coords, change.NewTag);
    }

    public override void Undo()
    {
        for (int i = changes.Count - 1; i >= 0; i--)
            Apply(changes[i].Coords, changes[i].OldTag);
    }

    private void Apply(Point2D coords, Tag tag)
    {
        Map.RemoveCellTagFrom(coords);
        if (tag != null)
            Map.AddCellTag(new CellTag(coords, tag));
        MutationTarget.AddRefreshPoint(coords, 1);
    }
}
