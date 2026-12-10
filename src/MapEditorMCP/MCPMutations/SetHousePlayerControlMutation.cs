using MapEditorLibrary.Models;
using MapEditorLibrary.Mutations;

namespace MapEditorMCP.MCPMutations;

public sealed class HousePlayerControlChange
{
    public HousePlayerControlChange(House house, bool oldValue, bool newValue)
    {
        House = house;
        OldValue = oldValue;
        NewValue = newValue;
    }

    public House House { get; }
    public bool OldValue { get; }
    public bool NewValue { get; }
}

/// <summary>
/// Sets the PlayerControl flag of one or more houses as one undoable action.
/// </summary>
public sealed class SetHousePlayerControlMutation : Mutation
{
    public SetHousePlayerControlMutation(IMutationTarget mutationTarget, List<HousePlayerControlChange> changes) : base(mutationTarget)
    {
        this.changes = changes ?? throw new ArgumentNullException(nameof(changes));
        if (changes.Count == 0)
            throw new ArgumentException("At least one PlayerControl change must be provided.", nameof(changes));
    }

    private readonly List<HousePlayerControlChange> changes;

    public override string GetDisplayString()
    {
        return $"Set PlayerControl of {changes.Count} house(s)";
    }

    public override void Perform()
    {
        foreach (var change in changes)
            change.House.PlayerControl = change.NewValue;
    }

    public override void Undo()
    {
        for (int i = changes.Count - 1; i >= 0; i--)
            changes[i].House.PlayerControl = changes[i].OldValue;
    }
}
