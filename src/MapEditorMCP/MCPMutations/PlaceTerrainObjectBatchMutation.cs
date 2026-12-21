using MapEditorLibrary.GameMath;
using MapEditorLibrary.Models;
using MapEditorLibrary.Mutations;
using MapEditorLibrary.Mutations.Classes;

namespace MapEditorMCP.MCPMutations;

/// <summary>
/// Places multiple explicitly selected terrain objects as one mutation.
/// </summary>
public sealed class PlaceTerrainObjectBatchMutation : Mutation
{
    public PlaceTerrainObjectBatchMutation(
        IMutationTarget mutationTarget,
        List<(TerrainType TerrainType, Point2D CellCoords)> placements)
        : base(mutationTarget)
    {
        this.placements = placements ?? throw new ArgumentNullException(nameof(placements));

        if (placements.Count == 0)
            throw new ArgumentException("At least one terrain object placement must be provided.", nameof(placements));
    }

    private readonly List<(TerrainType TerrainType, Point2D CellCoords)> placements;
    private readonly TerrainObjectPlacement placement = new();

    public override string GetDisplayString()
    {
        return $"Place {placements.Count} terrain object(s)";
    }

    public override void Perform()
    {
        foreach ((TerrainType _, Point2D cellCoords) in placements)
        {
            var mapTile = Map.GetTile(cellCoords);
            if (mapTile == null)
                throw new InvalidOperationException($"Cell {cellCoords} does not exist.");
            if (mapTile.TerrainObject != null)
                throw new InvalidOperationException($"Cell {cellCoords} already contains a terrain object.");
        }

        foreach ((TerrainType terrainType, Point2D cellCoords) in placements)
            placement.Place(Map, terrainType, cellCoords);

        MutationTarget.InvalidateMap();
    }

    public override void Undo()
    {
        placement.Undo(Map);
        MutationTarget.InvalidateMap();
    }
}
