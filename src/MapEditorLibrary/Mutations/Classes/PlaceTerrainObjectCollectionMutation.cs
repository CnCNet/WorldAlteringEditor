using MapEditorLibrary.Configuration;
using MapEditorLibrary.GameMath;

namespace MapEditorLibrary.Mutations.Classes;

/// <summary>
/// A mutation that allows placing terrain object collections.
/// </summary>
public class PlaceTerrainObjectCollectionMutation : Mutation, ICheckableMutation
{
    public PlaceTerrainObjectCollectionMutation(IMutationTarget mutationTarget, TerrainObjectCollection terrainObjectCollection, Point2D cellCoords, int eventID) : base(mutationTarget)
    {
        this.terrainObjectCollection = terrainObjectCollection;
        this.cellCoords = cellCoords;
        EventID = eventID;
        brushSize = mutationTarget.BrushSize;
    }

    private readonly TerrainObjectCollection terrainObjectCollection;
    private readonly Point2D cellCoords;
    private readonly BrushSize brushSize;
    private readonly TerrainObjectPlacement placement = new TerrainObjectPlacement();

    public bool ShouldPerform()
    {
        return brushSize.CheckForAnyCellInBrushArea(offset =>
        {
            var tile = Map.GetTile(cellCoords + offset);
            return tile != null && tile.TerrainObject == null;
        });
    }

    public override string GetDisplayString()
    {
        return string.Format(Translate(this, "DisplayString", 
            "Place terrain object collection '{0}' at {1}"),
                terrainObjectCollection.Name, cellCoords);
    }

    public override void Perform()
    {
        placement.Paint(Map, brushSize.GetCells(cellCoords), () =>
            terrainObjectCollection.Entries[MutationTarget.Randomizer.GetRandomNumber(0, terrainObjectCollection.Entries.Length - 1)].TerrainType);
        MutationTarget.InvalidateMap();
    }

    public override void Undo()
    {
        placement.Undo(Map);
        MutationTarget.InvalidateMap();
    }
}
