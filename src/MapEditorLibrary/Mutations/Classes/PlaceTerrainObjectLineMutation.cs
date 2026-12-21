using MapEditorLibrary.Configuration;
using MapEditorLibrary.GameMath;
using MapEditorLibrary.Models;

namespace MapEditorLibrary.Mutations.Classes;

/// <summary>
/// A mutation that allows placing terrain objects in a line on the map.
/// </summary>
public class PlaceTerrainObjectLineMutation : Mutation
{
    public PlaceTerrainObjectLineMutation(IMutationTarget mutationTarget, TerrainType terrainType, Point2D sourceCoords, Direction direction, int length) : base(mutationTarget)
    {
        this.terrainType = terrainType;
        this.sourceCoords = sourceCoords;
        this.direction = direction;
        this.length = length;
        brushSize = mutationTarget.BrushSize;
    }

    private readonly TerrainType terrainType;
    private readonly Point2D sourceCoords;
    private readonly Direction direction;
    private readonly int length;
    private readonly BrushSize brushSize;
    private readonly TerrainObjectPlacement placement = new TerrainObjectPlacement();

    public override string GetDisplayString()
    {
        string directionString = Translate("Direction." + direction, Helpers.DirectionToName(direction));
        return string.Format(Translate(this, "DisplayString",
            "Place terrain object '{0}' in a line from {1} towards {2} with length {3}"),
                terrainType.GetEditorDisplayName(), sourceCoords, directionString, length);
    }

    public override void Perform()
    {
        placement.Paint(Map, brushSize.GetCellsAlongLine(sourceCoords, direction, length), () => terrainType);
        MutationTarget.InvalidateMap();
    }

    public override void Undo()
    {
        placement.Undo(Map);
        MutationTarget.InvalidateMap();
    }
}
