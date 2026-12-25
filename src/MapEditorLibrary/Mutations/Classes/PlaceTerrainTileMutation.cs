using MapEditorLibrary.CCEngine.TileData;
using MapEditorLibrary.Configuration;
using MapEditorLibrary.GameMath;
using MapEditorLibrary.Models;

namespace MapEditorLibrary.Mutations.Classes;

/// <summary>
/// A mutation that places a terrain tile on the map.
/// </summary>
public class PlaceTerrainTileMutation : Mutation, ICheckableMutation
{
    public PlaceTerrainTileMutation(IMutationTarget mutationTarget, Point2D targetCellCoords, ITileImage tile, int heightOffset, int eventID,
        Func<Point2D, int> selectTile = null)
        : this(mutationTarget, targetCellCoords, tile, heightOffset, mutationTarget.BrushSize,
            mutationTarget.AutoLATEnabled, mutationTarget.OnlyPaintOnClearGround)
    {
        EventID = eventID;
        this.selectTile = selectTile;
    }

    public PlaceTerrainTileMutation(IMutationTarget mutationTarget, Point2D targetCellCoords, ITileImage tile, int heightOffset,
        BrushSize brushSize, bool autoLATEnabled, bool onlyPaintOnClearGround) : base(mutationTarget)
    {
        TargetCellCoords = targetCellCoords;
        Tile = tile;
        HeightOffset = heightOffset;
        BrushSize = brushSize;
        AutoLATEnabled = autoLATEnabled;
        OnlyPaintOnClearGround = onlyPaintOnClearGround;
    }

    public Point2D TargetCellCoords { get; }
    public ITileImage Tile { get; }
    public int HeightOffset { get; }
    public BrushSize BrushSize { get; }
    public bool AutoLATEnabled { get; }
    public bool OnlyPaintOnClearGround { get; }

    private readonly Func<Point2D, int> selectTile;
    private List<OriginalCellTerrainData> undoData;
    private HashSet<Point2D> undoDataCellCoords;

    public bool ShouldPerform() => true;

    public override string GetDisplayString()
    {
        var tileSet = MutationTarget.TheaterGraphicsData.Theater.TileSets[Tile.TileSetId];
        return string.Format(Translate(this, "DisplayString", 
            "Place terrain tile of TileSet {0} at {1} with a brush size of {2}"),
                tileSet.TranslatedName, TargetCellCoords, BrushSize);
    }

    private void AddCellToUndoData(Point2D cellCoords)
    {
        if (!undoDataCellCoords.Add(cellCoords))
            return;

        var mapTile = Map.GetTileOrFail(cellCoords);

        undoData.Add(new OriginalCellTerrainData(cellCoords, mapTile.TileIndex, mapTile.SubTileIndex, mapTile.Level));
    }

    public override void Perform()
    {
        undoData = new List<OriginalCellTerrainData>(Tile.SubTileCount * BrushSize.CellCount);
        undoDataCellCoords = new HashSet<Point2D>();

        MapTile originCell = MutationTarget.Map.GetTile(TargetCellCoords);
        int originLevel = -1;

        // First, look up the lowest point within the tile area for origin level
        // Only use a 1x1 brush size for this (meaning no brush at all)
        // so users can use larger brush sizes to "paint height"
        for (int i = 0; i < Tile.SubTileCount; i++)
        {
            Point2D? subTileOffset = Tile.GetSubTileCoordOffset(i);

            if (subTileOffset == null)
                continue;

            var mapTile = MutationTarget.Map.GetTile(TargetCellCoords + subTileOffset.Value);

            if (mapTile != null)
            {
                int cellLevel = GetBaseLevel(Map, mapTile, Tile.GetSubTile(i));

                if (originLevel < 0 || cellLevel < originLevel)
                    originLevel = cellLevel;
            }
        }

        originLevel += HeightOffset;
        if (originLevel < 0)
            originLevel = 0;

        // Place the terrain
        BrushSize.DoForBrushSize(offset =>
        {
            for (int i = 0; i < Tile.SubTileCount; i++)
            {
                Point2D? subTileOffset = Tile.GetSubTileCoordOffset(i);

                if (subTileOffset == null)
                    continue;

                Point2D coords = TargetCellCoords + new Point2D(offset.X * Tile.Width, offset.Y * Tile.Height) + subTileOffset.Value;
                var mapTile = Map.GetTile(coords);
                int tileIndex = selectTile?.Invoke(coords) ?? Tile.TileID;

                if (mapTile != null && Helpers.CanPaintTerrain(mapTile, tileIndex, OnlyPaintOnClearGround))
                {
                    AddCellToUndoData(coords);
                    mapTile.ChangeTileIndex(tileIndex, (byte)i);
                    mapTile.Level = (byte)Math.Min(originLevel + Tile.GetSubTile(i).TmpImage.Height, Constants.MaxMapHeightLevel);
                    RefreshCellLighting(mapTile);
                }
            }
        });

        // Apply autoLAT if necessary
        if (AutoLATEnabled)
        {
            // At this point the undo set contains exactly the cells that accepted the tile.
            if (BrushSize.IsCircular)
                ApplyAutoLATForCells(Tile.TileSetId, undoDataCellCoords, AddCellToUndoData);
            else
                ApplyAutoLATForTilePlacement(Tile, BrushSize, TargetCellCoords, AddCellToUndoData);
        }

        MutationTarget.AddRefreshPoint(TargetCellCoords, Math.Max(Tile.Width, Tile.Height) * Math.Max(BrushSize.Width, BrushSize.Height));
    }

    /// <summary>
    /// Gets the starting elevation for placing a subtile in the given map cell.
    /// When both subtiles have the same height offset, subtracts the existing offset
    /// so replacing a back cliff preserves its elevation.
    /// </summary>
    public static int GetBaseLevel(Map map, MapTile cell, ISubTileImage placement)
    {
        var existingTile = map.TheaterInstance.GetTile(cell.TileIndex).GetSubTile(cell.SubTileIndex);

        return existingTile.TmpImage.Height == placement.TmpImage.Height ? cell.Level - existingTile.TmpImage.Height : cell.Level;
    }

    public override void Undo()
    {
        for (int i = 0; i < undoData.Count; i++)
        {
            OriginalCellTerrainData originalTerrainData = undoData[i];

            var mapCell = MutationTarget.Map.GetTile(originalTerrainData.CellCoords);
            if (mapCell != null)
            {
                mapCell.ChangeTileIndex(originalTerrainData.TileIndex, originalTerrainData.SubTileIndex);
                mapCell.Level = originalTerrainData.HeightLevel;
                RefreshCellLighting(mapCell);
            }
        }

        MutationTarget.AddRefreshPoint(TargetCellCoords);
    }
}
