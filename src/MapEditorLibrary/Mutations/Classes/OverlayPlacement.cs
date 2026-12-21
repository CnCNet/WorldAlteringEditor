using MapEditorLibrary.Configuration;
using MapEditorLibrary.GameMath;
using MapEditorLibrary.Models;

namespace MapEditorLibrary.Mutations.Classes;

/// <summary>
/// Helper for placing overlay for both cursor action previews and mutations.
/// </summary>
public sealed class OverlayPlacement
{
    private readonly List<(Point2D Cell, Overlay Overlay, int Frame)> undoList = new();

    public void Paint(Map map, BrushSize brush, Point2D origin, OverlayType type, int? forcedFrameIndex)
    {
        Paint(map, brush, origin, !forcedFrameIndex.HasValue, cell =>
        {
            cell.Overlay = type == null ? null : new Overlay
            {
                Position = cell.CoordsToPoint(),
                OverlayType = type,
                FrameIndex = forcedFrameIndex ?? 0
            };
        });
    }

    public void PaintCollection(Map map, BrushSize brush, Point2D origin, Func<OverlayCollection.OverlayCollectionEntry> nextEntry)
    {
        Paint(map, brush, origin, true, cell =>
        {
            var entry = nextEntry();

            // Resources on impassable terrain can cause harvesters to get stuck.
            if (entry.OverlayType.Tiberium)
            {
                var subTile = map.TheaterInstance.GetTile(cell.TileIndex).GetSubTile(cell.SubTileIndex);
                if (Helpers.IsLandTypeImpassable(subTile.TmpImage.TerrainType, true))
                    return;
            }

            cell.Overlay = new Overlay
            {
                Position = cell.CoordsToPoint(),
                OverlayType = entry.OverlayType,
                FrameIndex = entry.Frame
            };
        });
    }

    private void Paint(Map map, BrushSize brush, Point2D origin, bool updateResourceFrames, Action<MapTile> paintCell)
    {
        undoList.Clear();

        foreach (Point2D coords in brush.GetCells(origin, updateResourceFrames ? 1 : 0))
        {
            var cell = map.GetTile(coords);
            if (cell != null)
                undoList.Add((coords, cell.Overlay, cell.Overlay?.FrameIndex ?? 0));
        }

        foreach (Point2D coords in brush.GetCells(origin))
        {
            var cell = map.GetTile(coords);
            if (cell != null)
                paintCell(cell);
        }

        if (!updateResourceFrames)
            return;

        // Resource density depends on all eight neighbors, including those painted later in the stamp.
        foreach (var entry in undoList)
        {
            var cell = map.GetTileOrFail(entry.Cell);
            if (cell.HasTiberium())
                cell.Overlay.FrameIndex = map.GetOverlayFrameIndex(entry.Cell);
        }
    }

    public void Undo(Map map)
    {
        foreach (var entry in undoList)
        {
            var cell = map.GetTileOrFail(entry.Cell);
            cell.Overlay = entry.Overlay;
            if (cell.Overlay != null)
                cell.Overlay.FrameIndex = entry.Frame;
        }

        undoList.Clear();
    }
}
