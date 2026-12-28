using MapEditorLibrary.CCEngine;
using MapEditorLibrary.CCEngine.TileData;
using MapEditorLibrary.GameMath;
using MapEditorLibrary.Misc;

namespace MapEditorLibrary.Models;

/// <summary>
/// Finds open connection points on terrain already on the map.
/// </summary>
public sealed class ConnectedTileConnectionFinder
{
    public readonly record struct TerrainCell(int TileIndex, byte SubTileIndex, byte Level);

    private readonly record struct Probe(ConnectedTile Tile, int PointIndex, ITileImage Image);

    private readonly Dictionary<(Point2D Offset, int TileIndex, byte SubTileIndex), List<Probe>> probes = new();
    private readonly Dictionary<int, (ConnectedTile Tile, ITileImage Image)> tiles = new();
    private readonly Dictionary<(ConnectedTile Tile, int PointIndex), bool> transitionAvailability = new();
    private readonly ConnectedTileType type;
    private readonly Point2D[] probeOffsets;
    private readonly Func<Point2D, TerrainCell?> getTerrain;

    public ConnectedTileConnectionFinder(ConnectedTileType type, Theater theater,
        Func<int, ITileImage> getTileImage, Func<Point2D, TerrainCell?> getTerrain)
    {
        this.type = type;
        this.getTerrain = getTerrain;

        foreach (ConnectedTile tile in type.AnchorTiles.Concat(type.OccupancyOnlyTiles))
        {
            var tileSet = theater.TileSets.Find(tileSet => tileSet.SetName == tile.TileSetName && tileSet.AllowToPlace)
                ?? throw new INIConfigException($"Tile Set {tile.TileSetName} not found for connected tiles.");

            foreach (int indexInSet in tile.IndicesInTileSet)
            {
                if (indexInSet >= tileSet.LoadedTileCount)
                    continue;

                int tileIndex = tileSet.StartTileIndex + indexInSet;
                ITileImage image = getTileImage(tileIndex);

                // Several terrain types may share one graphic. Match the first probe's
                // definition when resolving a click inside that graphic.
                if (!type.OccupancyOnlyTiles.Contains(tile))
                    tiles.TryAdd(tileIndex, (tile, image));

                foreach (TileConnectionPoint point in tile.ConnectionPoints)
                {
                    // A point may lie on an empty subtile, so use the closest visible
                    // subtile to identify its tile and reconstruct the tile's origin.
                    int bestIndex = -1;
                    int bestDistance = int.MaxValue;
                    Point2D bestOffset = Point2D.Zero;
                    for (int i = 0; i < image.SubTileCount; i++)
                    {
                        if (image.GetSubTileCoordOffset(i) is not Point2D offset)
                            continue;

                        Point2D delta = offset - point.CoordinateOffset;
                        int distance = delta.X * delta.X + delta.Y * delta.Y;
                        if (distance >= bestDistance)
                            continue;

                        bestIndex = i;
                        bestDistance = distance;
                        bestOffset = delta;
                        if (distance == 0)
                            break;
                    }

                    if (bestIndex < 0 || point.ConnectionMask == 0)
                        continue;

                    var key = (bestOffset, tileIndex, (byte)bestIndex);
                    if (!probes.TryGetValue(key, out var matches))
                    {
                        matches = new List<Probe>();
                        probes.Add(key, matches);
                    }

                    matches.Add(new Probe(tile, point.Index, image));
                }
            }
        }

        probeOffsets = probes.Keys.Select(key => key.Offset).Distinct()
            .OrderBy(offset => offset.X * offset.X + offset.Y * offset.Y).ToArray();
    }

    public bool ContainsTile(int tileIndex) => tiles.ContainsKey(tileIndex);

    /// <summary>
    /// Finds the cells that can be clicked to connect to a junction or manual piece under the cursor.
    /// </summary>
    public IEnumerable<Point2D> FindOpenJunctionCells(Point2D cell)
    {
        if (getTerrain(cell) is not TerrainCell terrain || !tiles.TryGetValue(terrain.TileIndex, out var junction) ||
            !junction.Tile.HasSelectableBranches)
            yield break;

        Point2D location = cell - junction.Image.GetSubTileCoordOffset(terrain.SubTileIndex).Value;
        foreach (TileConnectionPoint point in junction.Tile.ConnectionPoints)
        {
            // Use the same hit test as a click. This skips overwritten points and
            // shows just one marker when several branches share a cell.
            Point2D coordinates = location + point.CoordinateOffset;
            if (FindOpenConnection(coordinates) is ConnectedTileAnchor anchor &&
                anchor.Tile == junction.Tile && anchor.Location == location && anchor.ConnectionPointIndex == point.Index)
            {
                yield return coordinates;
            }
        }
    }

    /// <summary>
    /// Clicking inside a different type's tile selects its nearest compatible end.
    /// Junctions and manual pieces still require an explicit choice of branch.
    /// </summary>
    public ConnectedTileAnchor? FindTransitionConnection(Point2D cell)
    {
        if (getTerrain(cell) is not TerrainCell terrain || !tiles.TryGetValue(terrain.TileIndex, out var target) ||
            target.Tile.HasSelectableBranches || (target.Tile.TypeName == type.IniName && !target.Tile.IsTransition) ||
            target.Image.GetSubTileCoordOffset(terrain.SubTileIndex) is not Point2D offset)
            return null;

        Point2D location = cell - offset;
        ConnectedTileAnchor? closest = null;
        int bestDistance = int.MaxValue;
        foreach (TileConnectionPoint point in target.Tile.ConnectionPoints)
        {
            Point2D delta = point.CoordinateOffset - offset;
            int distance = delta.X * delta.X + delta.Y * delta.Y;
            if (distance <= bestDistance && FindOpenConnection(location + point.CoordinateOffset) is ConnectedTileAnchor anchor &&
                anchor.Tile == target.Tile && anchor.Location == location)
            {
                if (distance == bestDistance && anchor.ConnectionPoint.TypeName != type.IniName)
                    continue;

                closest = anchor;
                bestDistance = distance;
            }
        }

        return closest;
    }

    public ConnectedTileAnchor? FindOpenConnection(Point2D cell, byte directionMask = byte.MaxValue)
    {
        // Several branches can share a cell. Prefer continuing the selected type
        // directly, unless the requested direction picks a different branch.
        ConnectedTileAnchor? viaTransition = null;
        foreach (ConnectedTileAnchor anchor in FindConnections(cell))
        {
            if (type.OccupancyOnlyTiles.Contains(anchor.Tile) ||
                (anchor.ConnectionPoint.ConnectionMask & directionMask) == 0 || !IsOpen(anchor))
                continue;

            if (anchor.ConnectionPoint.TypeName == type.IniName)
                return anchor;

            if (!viaTransition.HasValue && CanTransition(anchor))
                viaTransition = anchor;
        }

        return viaTransition;
    }

    private bool CanTransition(ConnectedTileAnchor anchor)
    {
        // Hover checks depend only on the configured shapes. The planner checks
        // actual map bounds and obstacles again for each path.
        var key = (anchor.Tile, anchor.ConnectionPointIndex);
        if (!transitionAvailability.TryGetValue(key, out bool available))
        {
            available = ConnectedTilePlanner.CanAttach(type, anchor);
            transitionAvailability.Add(key, available);
        }

        return available;
    }

    private IEnumerable<ConnectedTileAnchor> FindConnections(Point2D cell)
    {
        foreach (Point2D offset in probeOffsets)
        {
            if (getTerrain(cell + offset) is not TerrainCell terrain ||
                !probes.TryGetValue((offset, terrain.TileIndex, terrain.SubTileIndex), out var matches))
            {
                continue;
            }

            foreach (Probe probe in matches)
            {
                TileConnectionPoint point = probe.Tile.ConnectionPoints[probe.PointIndex];
                Point2D location = cell - point.CoordinateOffset;
                int baseLevel = point.UseCellHeight ? terrain.Level : GetBaseLevel(probe.Image, terrain, location);
                int connectionLevel = Math.Clamp(baseLevel + point.HeightOffset, 0, Constants.MaxMapHeightLevel);

                yield return new ConnectedTileAnchor(probe.Tile, location, probe.PointIndex, connectionLevel);
            }
        }
    }

    private int GetBaseLevel(ITileImage image, TerrainCell terrain, Point2D location)
    {
        int subTileHeight = image.GetSubTile(terrain.SubTileIndex).TmpImage.Height;
        if (terrain.Level == Constants.MaxMapHeightLevel && subTileHeight > 0)
        {
            // A raised subtile can be clipped at the height limit. Prefer an
            // unclipped measurement from another surviving cell of the same tile.
            for (int i = 0; i < image.SubTileCount; i++)
            {
                if (image.GetSubTileCoordOffset(i) is Point2D offset &&
                    getTerrain(location + offset) is TerrainCell other && other.TileIndex == terrain.TileIndex &&
                    other.SubTileIndex == i && other.Level < Constants.MaxMapHeightLevel)
                {
                    int otherBaseLevel = other.Level - image.GetSubTile(i).TmpImage.Height;
                    if (otherBaseLevel + subTileHeight >= Constants.MaxMapHeightLevel)
                        return otherBaseLevel;
                }
            }
        }

        return Math.Max(0, terrain.Level - subTileHeight);
    }

    private bool IsOpen(ConnectedTileAnchor anchor)
    {
        Point2D cell = anchor.Coordinates;
        TileConnectionPoint point = anchor.ConnectionPoint;

        for (int i = 0; i < (int)Direction.Count; i++)
        {
            if ((point.ConnectionMask & (0b10000000 >> i)) == 0)
                continue;

            Point2D neighbor = cell + Helpers.VisualDirectionToPoint((Direction)i);
            foreach (ConnectedTileAnchor other in FindConnections(neighbor))
            {
                // Another piece can occupy the empty corner at a junction's origin.
                if (anchor.Tile == other.Tile && anchor.Location == other.Location)
                    continue;

                if (anchor.BaseLevel != other.BaseLevel)
                    continue;

                if (ConnectedTilePlanner.ConnectionPointsMeet(cell, point, neighbor, other.ConnectionPoint))
                    return false;

                if (!anchor.Tile.HasSelectableBranches)
                    continue;

                // A matching branch of another type occupies the same physical edge.
                foreach (TileConnectionPoint alternate in anchor.Tile.ConnectionPoints)
                {
                    if (point.SharesEdgeWith(alternate) &&
                        ConnectedTilePlanner.ConnectionPointsMeet(cell, alternate, neighbor, other.ConnectionPoint))
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    }
}
