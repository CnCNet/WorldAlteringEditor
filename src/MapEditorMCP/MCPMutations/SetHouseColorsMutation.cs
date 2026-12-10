using MapEditorLibrary.Models;
using MapEditorLibrary.Mutations;
using Microsoft.Xna.Framework;

namespace MapEditorMCP.MCPMutations;

public sealed class HouseColorChange
{
    public HouseColorChange(House house, string oldColor, Color oldXNAColor, string newColor, Color newXNAColor)
    {
        House = house;
        OldColor = oldColor;
        OldXNAColor = oldXNAColor;
        NewColor = newColor;
        NewXNAColor = newXNAColor;
    }

    public House House { get; }
    public string OldColor { get; }
    public Color OldXNAColor { get; }
    public string NewColor { get; }
    public Color NewXNAColor { get; }
}

public sealed class SetHouseColorsMutation : Mutation
{
    public SetHouseColorsMutation(IMutationTarget mutationTarget, List<HouseColorChange> changes) : base(mutationTarget)
    {
        this.changes = changes ?? throw new ArgumentNullException(nameof(changes));
        if (changes.Count == 0)
            throw new ArgumentException("At least one house color change must be provided.", nameof(changes));
    }

    private readonly List<HouseColorChange> changes;

    public override string GetDisplayString()
    {
        return $"Set colors of {changes.Count} house(s)";
    }

    public override void Perform()
    {
        foreach (var change in changes)
            ApplyColor(change.House, change.NewColor, change.NewXNAColor);
    }

    public override void Undo()
    {
        for (int i = changes.Count - 1; i >= 0; i--)
            ApplyColor(changes[i].House, changes[i].OldColor, changes[i].OldXNAColor);
    }

    private void ApplyColor(House house, string color, Color xnaColor)
    {
        house.Color = color;
        house.XNAColor = xnaColor;
        Map.HouseColorUpdated(house);
    }
}
