using MapEditorLibrary.CCEngine;
using MapEditorLibrary.CCEngine.TileData;
using MapEditorLibrary.GameMath;
using MapEditorLibrary.Misc;
using MapEditorLibrary.Models;

namespace MapEditorLibrary.Mutations.Classes;

/// <summary>
/// Applies an already validated connected-tile placement plan.
/// </summary>
public class DrawConnectedTilesMutation : Mutation
{
    public DrawConnectedTilesMutation(IMutationTarget mutationTarget, ConnectedTilePlan plan,
        int randomSeed, int extraHeight, int? baseLevel = null, bool autoFillInterior = false) : base(mutationTarget)
    {
        this.plan = plan ?? throw new ArgumentNullException(nameof(plan));
        this.randomSeed = randomSeed;
        this.autoFillInterior = autoFillInterior;

        var originTile = mutationTarget.Map.GetTile(plan.Origin);
        if (originTile == null)
            throw new ArgumentException("The connected tile plan origin is outside the map.", nameof(plan));

        // A mirrored path can start on lower ground than the original.
        originLevel = baseLevel ?? Math.Clamp(originTile.Level + extraHeight, 0, Constants.MaxMapHeightLevel);
        baseLowered = originLevel < originTile.Level;
    }

    private struct ConnectedTileUndoData
    {
        public Point2D CellCoords;
        public int TileIndex;
        public byte SubTileIndex;
        public byte Level;
    }

    private readonly record struct CellPlacement(Point2D Cell, int TileIndex, byte SubTileIndex, byte Height);

    private readonly List<ConnectedTileUndoData> undoData = new List<ConnectedTileUndoData>();
    private readonly HashSet<Point2D> affectedCellCoords = new HashSet<Point2D>();
    private readonly ConnectedTilePlan plan;
    private readonly int originLevel;
    private readonly bool baseLowered;
    private readonly int randomSeed;
    private readonly bool autoFillInterior;
    private IReadOnlyList<CellPlacement> cellPlacements;

    private IReadOnlyList<CellPlacement> CellPlacements => cellPlacements ??= ResolveCellPlacements();

    public IReadOnlyCollection<Point2D> AffectedCellCoords => affectedCellCoords;
    public ConnectedTilePlan Plan => plan;

    /// <summary>
    /// Enumerates the cells covered by the tile variants selected for this plan.
    /// </summary>
    public IEnumerable<Point2D> GetPlacementCells() => CellPlacements.Select(placement => placement.Cell);

    public override string GetDisplayString()
    {
        return string.Format(Translate(this, "DisplayString",
            "Draw Connected Tiles of type {0}"), plan.Type.Name);
    }

    public override void Perform()
    {
        foreach (var placement in CellPlacements)
        {
            var mapTile = Map.GetTile(placement.Cell);
            if (mapTile == null)
                continue;

            undoData.Add(new ConnectedTileUndoData
            {
                CellCoords = placement.Cell,
                TileIndex = mapTile.TileIndex,
                SubTileIndex = mapTile.SubTileIndex,
                Level = mapTile.Level
            });
            affectedCellCoords.Add(placement.Cell);

            SetTerrain(mapTile, placement.TileIndex, placement.SubTileIndex, GetLevel(placement.Height));
        }

        MutationTarget.InvalidateMap();
    }

    private byte GetLevel(byte height) => (byte)Math.Min(originLevel + height, Constants.MaxMapHeightLevel);

    private void SetTerrain(MapTile tile, int tileIndex, byte subTileIndex, byte level)
    {
        // Changing the tile index clears the cached artwork variant, even when only the level changed.
        if (tile.TileIndex != tileIndex || tile.SubTileIndex != subTileIndex)
            tile.ChangeTileIndex(tileIndex, subTileIndex);

        tile.Level = level;
        RefreshCellLighting(tile);
    }

    private List<CellPlacement> ResolveCellPlacements()
    {
        var placements = new List<CellPlacement>();
        var random = new Random(randomSeed);
        ConnectedTile lastPlacedTile = null;
        int lastPlacedTileIndex = -1;

        // Preserve legacy placement order. Besides retaining seeded visual variation, placing from end
        // to start keeps overlapping TMP subtile behavior identical to the former parent-chain walk.
        for (int placementIndex = plan.Placements.Count - 1; placementIndex >= 0; placementIndex--)
        {
            ConnectedTilePlacement placement = plan.Placements[placementIndex];
            ConnectedTile connectedTile = placement.Tile;
            var tileSet = Map.TheaterInstance.Theater.TileSets.Find(
                tileSet => tileSet.SetName == connectedTile.TileSetName && tileSet.AllowToPlace);

            if (tileSet == null)
                throw new INIConfigException($"Tile Set {connectedTile.TileSetName} not found when placing connected tiles!");

            int tileIndex;
            if (connectedTile.IndicesInTileSet.Count > 1 && lastPlacedTile == connectedTile)
            {
                tileIndex = connectedTile.IndicesInTileSet.GetRandomElementIndex(random, lastPlacedTileIndex);
            }
            else
            {
                tileIndex = connectedTile.IndicesInTileSet.GetRandomElementIndex(random, -1);
            }

            int tileIndexInSet = connectedTile.IndicesInTileSet[tileIndex];
            ITileImage tileImage = MutationTarget.TheaterGraphicsData.GetTile(tileSet.StartTileIndex + tileIndexInSet);

            lastPlacedTileIndex = tileIndex;
            lastPlacedTile = connectedTile;

            if (tileImage == null)
                continue;

            for (int i = 0; i < tileImage.SubTileCount; i++)
            {
                var subTile = tileImage.GetSubTile(i);
                if (subTile == null)
                    continue;

                Point2D cell = placement.Location + new Point2D(i % tileImage.Width, i / tileImage.Width);
                placements.Add(new CellPlacement(cell, tileImage.TileID, (byte)i, subTile.TmpImage.Height));
            }
        }

        bool canFill = plan.Type.FillInterior.Count > 0;
        bool canAdjustHeight = plan.Type.RaiseInterior && !Constants.IsFlatWorld;
        if (autoFillInterior && plan.IsClosed && placements.Count > 0 && (canFill || canAdjustHeight))
        {
            bool inward = plan.FacesInward();
            if (inward && canFill && TryFillInterior(placements, random))
                return placements;

            if (canAdjustHeight && (!inward || baseLowered))
                AdjustInteriorHeight(placements, lower: inward);
        }

        return placements;
    }

    private List<(int TileIndex, byte Height)> GetFillTiles()
    {
        var tiles = new List<(int TileIndex, byte Height)>();
        var theater = MutationTarget.TheaterGraphicsData;

        foreach (string name in plan.Type.FillInterior)
        {
            var tileSet = theater.Theater.TileSets.Find(set => set.SetName == name && set.AllowToPlace);
            if (tileSet == null)
                continue;

            for (int i = 0; i < tileSet.LoadedTileCount; i++)
            {
                var tile = theater.GetTile(tileSet.StartTileIndex + i);
                if (tile is not { Width: 1, Height: 1, SubTileCount: 1 } || tile.GetSubTile(0)?.TmpImage is not TmpImage image)
                    continue;

                if (plan.Type.FillInteriorPassableOnly && Helpers.IsLandTypeImpassable(image.TerrainType))
                    continue;

                tiles.Add((tile.TileID, image.Height));
            }

            if (tiles.Count > 0)
                break;
        }

        return tiles;
    }

    private bool TryFillInterior(List<CellPlacement> placements, Random random)
    {
        var tiles = GetFillTiles();
        if (tiles.Count == 0)
            return false;

        foreach (Point2D cell in GetInteriorCells(placements))
        {
            var tile = tiles[random.Next(tiles.Count)];
            placements.Add(new CellPlacement(cell, tile.TileIndex, 0, tile.Height));
        }

        return true;
    }

    private void AdjustInteriorHeight(List<CellPlacement> placements, bool lower)
    {
        // A single cliff piece can contain only the base or only the top.
        byte cliffHeight = placements.Max(placement => placement.Height);
        if (cliffHeight == 0)
            return;

        byte height = lower ? (byte)0 : cliffHeight;
        byte targetLevel = GetLevel(height);

        foreach (Point2D cell in GetInteriorCells(placements))
        {
            var tile = Map.GetTile(cell);
            if (tile != null && (lower ? tile.Level > targetLevel : tile.Level < targetLevel))
                placements.Add(new CellPlacement(cell, tile.TileIndex, tile.SubTileIndex, height));
        }
    }

    private IEnumerable<Point2D> GetInteriorCells(IReadOnlyList<CellPlacement> placements)
    {
        // Pad the actual subtile footprint by one cell so the outside is reachable from a single corner.
        int left = placements.Min(p => p.Cell.X) - 1;
        int top = placements.Min(p => p.Cell.Y) - 1;
        int width = placements.Max(p => p.Cell.X) - left + 2;
        int height = placements.Max(p => p.Cell.Y) - top + 2;
        var blocked = new bool[width, height];

        foreach (var placement in placements)
        {
            if (Map.GetTile(placement.Cell) != null)
                blocked[placement.Cell.X - left, placement.Cell.Y - top] = true;
        }

        var outside = new Queue<Point2D>();

        void Visit(int x, int y)
        {
            if (x < 0 || y < 0 || x >= width || y >= height || blocked[x, y])
                return;

            blocked[x, y] = true;
            outside.Enqueue(new Point2D(x, y));
        }

        // Use edge neighbors only, so diagonally connected pieces seal the formation.
        Visit(0, 0);
        while (outside.TryDequeue(out Point2D cell))
        {
            Visit(cell.X - 1, cell.Y);
            Visit(cell.X + 1, cell.Y);
            Visit(cell.X, cell.Y - 1);
            Visit(cell.X, cell.Y + 1);
        }

        for (int y = 1; y < height - 1; y++)
        {
            for (int x = 1; x < width - 1; x++)
            {
                if (!blocked[x, y])
                    yield return new Point2D(left + x, top + y);
            }
        }
    }

    public override void Undo()
    {
        for (int i = undoData.Count - 1; i >= 0; i--)
        {
            ConnectedTileUndoData data = undoData[i];
            var mapTile = MutationTarget.Map.GetTile(data.CellCoords);

            if (mapTile != null)
                SetTerrain(mapTile, data.TileIndex, data.SubTileIndex, data.Level);
        }

        undoData.Clear();
        affectedCellCoords.Clear();
        MutationTarget.InvalidateMap();
    }
}
