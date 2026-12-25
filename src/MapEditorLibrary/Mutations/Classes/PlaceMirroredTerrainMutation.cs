using MapEditorLibrary.CCEngine.TileData;
using MapEditorLibrary.GameMath;

namespace MapEditorLibrary.Mutations.Classes;

/// <summary>
/// Applies a set of one-cell tiles before recalculating terrain transitions.
/// </summary>
public class PlaceMirroredTerrainMutation : Mutation
{
    public PlaceMirroredTerrainMutation(IMutationTarget mutationTarget, IReadOnlyList<Point2D> cells, TileImage tile,
        int heightOffset, bool line, Func<Point2D, int> selectTile = null) : base(mutationTarget)
    {
        this.cells = cells;
        this.tile = tile;
        this.selectTile = selectTile;
        this.heightOffset = heightOffset;
        this.line = line;
        autoLAT = mutationTarget.AutoLATEnabled;
    }

    private readonly IReadOnlyList<Point2D> cells;
    private readonly TileImage tile;
    private readonly Func<Point2D, int> selectTile;
    private readonly int heightOffset;
    private readonly bool line;
    private readonly bool autoLAT;
    private readonly Dictionary<Point2D, OriginalCellTerrainData> original = new Dictionary<Point2D, OriginalCellTerrainData>();

    public override string GetDisplayString() => Translate("MirroredPlacementMutation.DisplayString", "Mirrored placement");

    public override void Perform()
    {
        original.Clear();
        var subTile = tile.GetSubTile(0);

        foreach (Point2D coords in cells)
        {
            var cell = Map.GetTileOrFail(coords);
            RecordOriginal(coords);

            int baseLevel = line ? cell.Level : Math.Max(0, PlaceTerrainTileMutation.GetBaseLevel(Map, cell, subTile) + heightOffset);
            cell.Level = (byte)Math.Min(baseLevel + subTile.TmpImage.Height, Constants.MaxMapHeightLevel);

            cell.ChangeTileIndex(selectTile?.Invoke(coords) ?? tile.TileID, 0);
            RefreshCellLighting(cell);
        }

        if (autoLAT)
            ApplyAutoLATForCells(tile.TileSetId, cells, RecordOriginal);

        MutationTarget.InvalidateMap();
    }

    private void RecordOriginal(Point2D coords)
    {
        var cell = Map.GetTileOrFail(coords);
        original.TryAdd(coords, new OriginalCellTerrainData(coords, cell.TileIndex, cell.SubTileIndex, cell.Level));
    }

    public override void Undo()
    {
        foreach (var entry in original.Values)
        {
            var cell = Map.GetTileOrFail(entry.CellCoords);
            cell.ChangeTileIndex(entry.TileIndex, entry.SubTileIndex);
            cell.Level = entry.HeightLevel;
            RefreshCellLighting(cell);
        }

        MutationTarget.InvalidateMap();
    }
}
