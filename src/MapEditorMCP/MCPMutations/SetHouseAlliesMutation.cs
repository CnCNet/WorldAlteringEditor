using MapEditorLibrary.Models;
using MapEditorLibrary.Mutations;

namespace MapEditorMCP.MCPMutations;

public sealed class HouseAlliesChange
{
    public HouseAlliesChange(House house, List<House> oldAllies, List<House> newAllies)
    {
        House = house;
        OldAllies = oldAllies;
        NewAllies = newAllies;
    }

    public House House { get; }
    public List<House> OldAllies { get; }
    public List<House> NewAllies { get; }
}

/// <summary>
/// Replaces the ally lists of one or more houses as one undoable action.
/// </summary>
public sealed class SetHouseAlliesMutation : Mutation
{
    public SetHouseAlliesMutation(IMutationTarget mutationTarget, List<HouseAlliesChange> changes) : base(mutationTarget)
    {
        this.changes = changes ?? throw new ArgumentNullException(nameof(changes));
        if (changes.Count == 0)
            throw new ArgumentException("At least one house alliance change must be provided.", nameof(changes));
    }

    private readonly List<HouseAlliesChange> changes;

    public override string GetDisplayString()
    {
        return $"Set allies of {changes.Count} house(s)";
    }

    public override void Perform()
    {
        foreach (var change in changes)
            change.House.Allies = new List<House>(change.NewAllies);
    }

    public override void Undo()
    {
        for (int i = changes.Count - 1; i >= 0; i--)
            changes[i].House.Allies = new List<House>(changes[i].OldAllies);
    }
}
