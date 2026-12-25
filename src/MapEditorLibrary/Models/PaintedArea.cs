using MapEditorLibrary.Configuration;
using MapEditorLibrary.GameMath;

namespace MapEditorLibrary.Models;

/// <summary>
/// A selection built up from one or more brush strokes on the map.
/// </summary>
public sealed class PaintedArea
{
    private readonly HashSet<Point2D> cells = new();
    public IReadOnlySet<Point2D> Cells => cells;

    public void Clear() => cells.Clear();

    public static IEnumerable<Point2D> GetBrushCells(Map map, BrushSize brush, Point2D cursor, MapMirroring mirroring)
    {
        Point2D center = mirroring?.GetDoubledMirroringPoint(map.Size) ?? default;

        foreach (Point2D source in brush.GetCells(brush.CenterWithinBrush(cursor)))
        {
            if (mirroring == null)
            {
                if (map.GetTile(source) != null)
                    yield return source;
            }
            else
            {
                foreach (MirrorTransform transform in mirroring.Transforms)
                {
                    Point2D cell = MapMirroring.TransformCell(source, center, transform);
                    if (map.GetTile(cell) != null)
                        yield return cell;
                }
            }
        }
    }

    /// <summary>
    /// Sweeps a brush between consecutive pointer samples, including both endpoints.
    /// </summary>
    public bool Paint(Map map, BrushSize brush, Point2D from, Point2D to, MapMirroring mirroring, bool erase, bool onlyPaintOnClearGround)
    {
        int steps = from.DistanceTo(to);
        bool changed = false;

        for (int i = 0; i <= steps; i++)
        {
            // Round absolute coordinates so retracing a stroke in reverse visits the same cells.
            Point2D cursor = to;
            if (steps > 0)
            {
                Point2D weighted = from.ScaleBy(steps - i) + to.ScaleBy(i);
                cursor = new Point2D((int)Math.Round((double)weighted.X / steps), (int)Math.Round((double)weighted.Y / steps));
            }

            foreach (Point2D cell in GetBrushCells(map, brush, cursor, mirroring))
            {
                if (erase)
                    changed |= cells.Remove(cell);
                else if (!onlyPaintOnClearGround || map.GetTileOrFail(cell).IsClearGround())
                    changed |= cells.Add(cell);
            }
        }

        return changed;
    }
}
