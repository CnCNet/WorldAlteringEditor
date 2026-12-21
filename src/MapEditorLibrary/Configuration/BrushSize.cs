using MapEditorLibrary.GameMath;

namespace MapEditorLibrary.Configuration;

public class BrushSize
{
    public BrushSize(int width, int height) : this(width, height, false)
    {
    }

    private BrushSize(int width, int height, bool isCircular)
    {
        Width = width;
        Height = height;
        IsCircular = isCircular;
    }

    private BrushSize circularBrush;
    private Point2D[] offsets;
    private Point2D[] offsetsWithSurroundings;

    public int Width { get; }
    public int Height { get; }
    public int Max => Math.Max(Width, Height);
    public bool IsCircular { get; }
    public int CellCount => IsCircular ? Offsets.Length : Width * Height;

    private Point2D[] Offsets => offsets ??= CreateOffsets(0).ToArray();
    private Point2D[] OffsetsWithSurroundings => offsetsWithSurroundings ??= CreateOffsets(1).ToArray();

    /// <summary>
    /// Returns the same centered brush for each use of this preset. Mutations can
    /// retain either shape independently of later changes to the editor settings.
    /// </summary>
    public BrushSize GetCircularBrush()
    {
        if (IsCircular)
            return this;

        return circularBrush ??= new BrushSize(Width, Height, true);
    }

    public Point2D CenterWithinBrush(Point2D point) =>
        IsCircular ? point : new Point2D(point.X - (Width / 2), point.Y - (Height / 2));

    private IEnumerable<Point2D> CreateOffsets(int padding)
    {
        // Even dimensions include the cells on both ends of a diameter.
        int minX = IsCircular ? -Width / 2 : 0;
        int minY = IsCircular ? -Height / 2 : 0;
        int maxX = IsCircular ? Width / 2 : Width - 1;
        int maxY = IsCircular ? Height / 2 : Height - 1;

        // Multiply the ellipse equation by both squared radii to keep boundary cells exact.
        double radiusX = Width * 0.5;
        double radiusY = Height * 0.5;
        double radiusProduct = radiusX * radiusY;

        for (int y = minY - padding; y <= maxY + padding; y++)
        {
            for (int x = minX - padding; x <= maxX + padding; x++)
            {
                if (IsCircular)
                {
                    // Test the closest cell in the padding square against the ellipse.
                    // This includes diagonal neighbors even at the ends of a narrow brush.
                    double dx = Math.Max(0, Math.Abs(x) - padding) * radiusY;
                    double dy = Math.Max(0, Math.Abs(y) - padding) * radiusX;

                    if (dx * dx + dy * dy > radiusProduct * radiusProduct)
                        continue;
                }

                yield return new Point2D(x, y);
            }
        }
    }

    /// <summary>
    /// Enumerates cells relative to the cursor for circles or the top corner for rectangles.
    /// Optional padding includes surrounding cells for connection updates and undo.
    /// </summary>
    public IEnumerable<Point2D> GetCells(Point2D origin, int padding = 0)
    {
        IEnumerable<Point2D> cells = padding switch
        {
            0 => Offsets,
            1 => OffsetsWithSurroundings,
            _ => CreateOffsets(padding)
        };

        foreach (Point2D offset in cells)
            yield return origin + offset;
    }

    /// <summary>
    /// Sweeps the brush along an inclusive line, returning each covered cell only once.
    /// Optional padding includes surrounding cells for connection updates and undo.
    /// </summary>
    public IEnumerable<Point2D> GetCellsAlongLine(Point2D sourceCoords, Direction direction, int length, int padding = 0)
    {
        var visitedCells = new HashSet<Point2D>();
        Point2D step = Helpers.VisualDirectionToPoint(direction);

        for (int i = 0; i <= length; i++)
        {
            foreach (Point2D coords in GetCells(sourceCoords + step.ScaleBy(i), padding))
            {
                if (visitedCells.Add(coords))
                    yield return coords;
            }
        }
    }

    public void DoForBrushSize(Action<Point2D> action)
    {
        foreach (Point2D offset in Offsets)
            action(offset);
    }

    public bool CheckForAnyCellInBrushArea(Func<Point2D, bool> checker)
    {
        foreach (Point2D offset in Offsets)
        {
            if (checker(offset))
                return true;
        }

        return false;
    }

    public void DoForBrushSizeAndSurroundings(Action<Point2D> action)
    {
        foreach (Point2D offset in OffsetsWithSurroundings)
            action(offset);
    }

    public override string ToString()
    {
        return Width + "x" + Height;
    }
}
