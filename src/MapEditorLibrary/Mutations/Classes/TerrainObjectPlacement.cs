using MapEditorLibrary.GameMath;
using MapEditorLibrary.Models;

namespace MapEditorLibrary.Mutations.Classes;

/// <summary>
/// Tracks terrain objects and the resources displaced by their placement for undo.
/// </summary>
public sealed class TerrainObjectPlacement
{
    private readonly List<(Point2D Cell, Overlay RemovedOverlay)> undoList = new();

    public int Count => undoList.Count;

    public void Paint(Map map, IEnumerable<Point2D> cells, Func<TerrainType> nextType)
    {
        foreach (Point2D coords in cells)
        {
            var cell = map.GetTile(coords);
            if (cell == null || cell.TerrainObject != null)
                continue;

            Place(map, nextType(), coords);
        }
    }

    public void Place(Map map, TerrainType terrainType, Point2D coords)
    {
        var terrainObject = new TerrainObject(terrainType, coords);
        map.AddTerrainObject(terrainObject);
        undoList.Add((coords, RemoveResourceUnderSpawner(map, terrainObject)));
    }

    internal static Overlay RemoveResourceUnderSpawner(Map map, TerrainObject terrainObject)
    {
        if (!terrainObject.TerrainType.SpawnsTiberium)
            return null;

        var cell = map.GetTileOrFail(terrainObject.Position);
        if (!cell.HasTiberium())
            return null;

        var removedOverlay = cell.Overlay;
        cell.Overlay = null;

        return removedOverlay;
    }

    public void Undo(Map map)
    {
        for (int i = undoList.Count - 1; i >= 0; i--)
        {
            var entry = undoList[i];
            map.RemoveTerrainObject(entry.Cell);

            if (entry.RemovedOverlay != null)
                map.GetTileOrFail(entry.Cell).Overlay = entry.RemovedOverlay;
        }

        undoList.Clear();
    }
}
