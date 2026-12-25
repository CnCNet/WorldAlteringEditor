using MapEditorLibrary.CCEngine;
using MapEditorLibrary.GameMath;
using MapEditorLibrary.Misc;
using System.Globalization;

namespace MapEditorLibrary.Configuration;

/// <summary>
/// A toolbar brush that paints interchangeable single-cell tiles without defining a LAT.
/// </summary>
public sealed class TerrainBrush
{
    private readonly int[] tileIndices;

    private TerrainBrush(TileSet tileSet, int[] tileIndices)
    {
        TileSet = tileSet;
        this.tileIndices = tileIndices;
    }

    public TileSet TileSet { get; }
    public int FirstTileIndex => tileIndices[0];

    public static TerrainBrush FromString(string value, ITheater theater)
    {
        string[] parts = value.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length < 2 || string.IsNullOrEmpty(parts[0]))
            throw new INIConfigException($"Expected a tile set and tile indices for terrain brush '{value}'.");

        var tileSet = theater.Theater.FindTileSet(parts[0]);
        if (tileSet == null)
            throw new INIConfigException($"Unknown tile set \"{parts[0]}\" for terrain brush in {theater.Theater.UIName}.");

        int[] tileIndices = new int[parts.Length - 1];
        for (int i = 0; i < tileIndices.Length; i++)
        {
            if (!int.TryParse(parts[i + 1], CultureInfo.InvariantCulture, out int index) || index < 0 || index >= tileSet.LoadedTileCount)
                throw new INIConfigException($"Invalid tile index \"{parts[i + 1]}\" for terrain brush '{tileSet.SetName}'.");

            int tileIndex = tileSet.StartTileIndex + index;
            var tile = theater.GetTile(tileIndex);
            if (tile.Width != 1 || tile.Height != 1 || tile.GetSubTile(0)?.TmpImage?.Height != 0)
                throw new INIConfigException($"Tile {index} of terrain brush '{tileSet.SetName}' must be a flat 1x1 tile.");

            tileIndices[i] = tileIndex;
        }

        return new TerrainBrush(tileSet, tileIndices);
    }

    public Func<Point2D, int> CreateTileSelector(int seed, MapMirroring mirroring, Point2D mapSize)
    {
        Point2D pivot = mirroring?.GetDoubledMirroringPoint(mapSize) ?? default;

        return cell =>
        {
            Point2D first = cell;
            if (mirroring != null)
            {
                foreach (var transform in mirroring.Transforms)
                {
                    Point2D other = MapMirroring.TransformCell(cell, pivot, transform);
                    if (other.X < first.X || (other.X == first.X && other.Y < first.Y))
                        first = other;
                }
            }

            return tileIndices[(uint)HashCode.Combine(seed, first.X, first.Y) % (uint)tileIndices.Length];
        };
    }
}
