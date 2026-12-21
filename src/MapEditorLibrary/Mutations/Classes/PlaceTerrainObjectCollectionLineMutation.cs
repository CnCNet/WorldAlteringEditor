using MapEditorLibrary.Configuration;
using MapEditorLibrary.GameMath;

namespace MapEditorLibrary.Mutations.Classes;

/// <summary>
/// A mutation that allows placing terrain object collections in a line on the map.
/// </summary>
public class PlaceTerrainObjectCollectionLineMutation : Mutation
{
    public PlaceTerrainObjectCollectionLineMutation(IMutationTarget mutationTarget, TerrainObjectCollection terrainObjectCollection, Point2D sourceCoords, Direction direction, int length) : base(mutationTarget)
    {
        this.terrainObjectCollection = terrainObjectCollection;
        this.sourceCoords = sourceCoords;
        this.direction = direction;
        this.length = length;
        brushSize = mutationTarget.BrushSize;
    }

    private readonly TerrainObjectCollection terrainObjectCollection;
    private readonly Point2D sourceCoords;
    private readonly Direction direction;
    private readonly int length;
    private readonly BrushSize brushSize;
    private readonly TerrainObjectPlacement placement = new TerrainObjectPlacement();

    public override string GetDisplayString()
    {
        string directionString = Translate("Direction." + direction, Helpers.DirectionToName(direction));
        return string.Format(Translate(this, "DisplayString",
            "Place terrain object collection '{0}' in a line from {1} towards {2} with length {3}"),
                terrainObjectCollection.Name, sourceCoords, directionString, length);
    }

    public override void Perform()
    {
        placement.Paint(Map, brushSize.GetCellsAlongLine(sourceCoords, direction, length), () =>
            terrainObjectCollection.Entries[MutationTarget.Randomizer.GetRandomNumber(0, terrainObjectCollection.Entries.Length - 1)].TerrainType);
        MutationTarget.InvalidateMap();
    }

    public override void Undo()
    {
        placement.Undo(Map);
        MutationTarget.InvalidateMap();
    }
}
