using MapEditorLibrary.Models;
using MapEditorLibrary.Mutations;

namespace MapEditorMCP.MCPMutations;

public sealed class BaseNodeDeletion
{
    public BaseNodeDeletion(House house, BaseNode node, int index)
    {
        House = house;
        Node = node;
        Index = index;
    }

    public House House { get; }
    public BaseNode Node { get; }
    public int Index { get; }
}

/// <summary>
/// Deletes base nodes from houses as one undoable action.
/// </summary>
public sealed class DeleteBaseNodesMutation : Mutation
{
    public DeleteBaseNodesMutation(IMutationTarget mutationTarget, List<BaseNodeDeletion> deletions) : base(mutationTarget)
    {
        this.deletions = deletions ?? throw new ArgumentNullException(nameof(deletions));
        if (deletions.Count == 0)
            throw new ArgumentException("At least one base node must be provided.", nameof(deletions));
    }

    private readonly List<BaseNodeDeletion> deletions;

    public override string GetDisplayString()
    {
        return $"Delete {deletions.Count} base node(s)";
    }

    public override void Perform()
    {
        foreach (var deletion in deletions)
        {
            deletion.House.BaseNodes.Remove(deletion.Node);
            Map.UnregisterBaseNode(deletion.Node);
            MutationTarget.AddRefreshPoint(deletion.Node.Position, 4);
        }
    }

    public override void Undo()
    {
        // Restore in ascending index order per house so the original ordering is rebuilt
        foreach (var deletion in deletions.OrderBy(d => d.Index))
        {
            int index = Math.Min(deletion.Index, deletion.House.BaseNodes.Count);
            deletion.House.BaseNodes.Insert(index, deletion.Node);
            Map.RegisterBaseNode(deletion.House, deletion.Node);
            MutationTarget.AddRefreshPoint(deletion.Node.Position, 4);
        }
    }
}
