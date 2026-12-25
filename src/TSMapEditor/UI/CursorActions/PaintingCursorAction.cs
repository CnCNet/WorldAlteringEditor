using MapEditorLibrary;
using MapEditorLibrary.Configuration;
using MapEditorLibrary.GameMath;
using MapEditorLibrary.Misc;
using MapEditorLibrary.Models;
using MapEditorLibrary.Mutations;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Rampastring.XNAUI;
using Rampastring.XNAUI.Input;
using System;
using System.Collections.Generic;
using System.Linq;

namespace TSMapEditor.UI.CursorActions;

/// <summary>
/// Collects an editable area over multiple brush strokes. A derived action decides
/// how to preview the selection and which mutation to commit.
/// </summary>
public abstract class PaintingCursorAction : CursorAction
{
    protected PaintingCursorAction(ICursorActionTarget cursorActionTarget) : base(cursorActionTarget)
    {
    }

    public override bool SupportsCircularBrush => true;
    public override bool OnlyUniqueCellEvents => false;
    public override bool HandlesKeyboardInput => true;

    protected PaintedArea Area { get; } = new();

    private (int Event, Point2D Cell, bool Erase, BrushSize Brush)? previousSample;
    private List<BorderCell> outline;
    private string helpText;

    public override void OnActionEnter()
    {
        if (CursorActionTarget.BrushSize is { Width: 1, Height: 1, IsCircular: false } brush)
            CursorActionTarget.BrushSize = Map.EditorConfig.BrushSizes.Find(bs => bs.Width == 3 && bs.Height == 3) ?? brush;

        base.OnActionEnter();
    }

    public override IEnumerable<string> GetHintLines()
    {
        yield return Translator.Translate("PaintingCursorAction.Paint", "Drag to paint, Shift + drag to erase.");
        yield return Translator.Translate("PaintingCursorAction.Preview", "Release to preview, R to regenerate.");
        yield return Translator.Translate("PaintingCursorAction.Apply", "Enter to apply, Esc to cancel.");
    }

    public override void LeftDown(Point2D cellCoords)
    {
        bool erase = Keyboard.IsShiftHeldDown();
        var brush = CursorActionTarget.BrushSize;
        var sample = (EventID, cellCoords, erase, brush);
        if (previousSample == sample)
            return;

        // Separate clicks must never paint a line between them.
        Point2D from = previousSample is { } previous && previous.Event == EventID && previous.Erase == erase ? previous.Cell : cellCoords;
        previousSample = sample;

        if (Area.Paint(Map, brush, from, cellCoords, CursorActionTarget.Mirroring, erase, CursorActionTarget.OnlyPaintOnClearGround))
        {
            outline = null;
            ClearPreview();
        }
    }

    public override void LeftClick(Point2D cellCoords)
    {
        LeftDown(cellCoords);
        previousSample = null;
    }

    public override void MouseMove(Point2D cellCoords)
    {
        if (cellCoords == Point2D.NegativeOne)
            previousSample = null;
    }

    public override void InactiveUpdate() => previousSample = null;

    public override void OnKeyPressed(KeyPressEventArgs e, Point2D cellCoords)
    {
        switch (e.PressedKey)
        {
            case Keys.Escape:
                ExitAction();
                break;
            case Keys.R:
                Regenerate();
                break;
            case Keys.Enter:
                if (Area.Cells.Count > 0 && !CursorActionTarget.WindowManager.Cursor.LeftDown)
                {
                    Mutation mutation = GetMutation();
                    if (mutation != null)
                        PerformMutation(mutation);

                    Area.Clear();
                    outline = null;
                    Regenerate();
                }

                break;
            default:
                return;
        }

        e.Handled = true;
    }

    protected abstract void ClearPreview();
    protected abstract void Regenerate();
    protected abstract Mutation GetMutation();

    public override void DrawPreview(Point2D cellCoords, Point2D cameraTopLeftPoint)
    {
        outline ??= GetBorder(Area.Cells).ToList();
        DrawOutline(outline, cameraTopLeftPoint, Color.Goldenrod);

        var brush = PaintedArea.GetBrushCells(Map, CursorActionTarget.BrushSize, cellCoords, CursorActionTarget.Mirroring);
        bool erase = Keyboard.IsShiftHeldDown();
        if (!erase && CursorActionTarget.OnlyPaintOnClearGround)
            brush = brush.Where(cell => Area.Cells.Contains(cell) || Map.GetTileOrFail(cell).IsClearGround());

        DrawOutline(GetBorder(brush.ToHashSet()), cameraTopLeftPoint, erase ? Color.OrangeRed : Color.Aquamarine);

        if (!CursorActionTarget.WindowManager.Cursor.LeftDown)
            DrawHelpText(cellCoords, cameraTopLeftPoint);
    }

    private void DrawHelpText(Point2D cellCoords, Point2D cameraTopLeftPoint)
    {
        helpText ??= string.Join(Environment.NewLine, GetHintLines());
        var textSize = Renderer.MeasureString(helpText, Constants.UIBoldFont);
        var windowManager = CursorActionTarget.WindowManager;
        var cursor = windowManager.Cursor.Location;

        // Leave room for the brush and move the help below it near the top of the map.
        int brushRadius = CursorActionTarget.Camera.ScaleIntWithZoom(CursorActionTarget.BrushSize.Max / 2 * Constants.CellSizeY);
        int distance = Math.Min(brushRadius + 50, windowManager.RenderResolutionY / 4);
        int yOffset = cursor.Y < distance + textSize.Y + 100 ? distance + Constants.CellSizeY : -distance - (int)textSize.Y;
        int xOffset = cursor.X > windowManager.RenderResolutionX - textSize.X ? -(int)textSize.X / 2 : 60;

        DrawText(cellCoords, cameraTopLeftPoint, xOffset, yOffset, helpText, Color.Yellow);
    }

    private readonly record struct BorderCell(Point2D Cell, bool TopRight, bool BottomRight, bool BottomLeft, bool TopLeft);

    private static IEnumerable<BorderCell> GetBorder(IReadOnlySet<Point2D> cells)
    {
        foreach (Point2D cell in cells)
        {
            bool topRight = !cells.Contains(cell + new Point2D(0, -1));
            bool bottomRight = !cells.Contains(cell + new Point2D(1, 0));
            bool bottomLeft = !cells.Contains(cell + new Point2D(0, 1));
            bool topLeft = !cells.Contains(cell + new Point2D(-1, 0));
            if (topRight || bottomRight || bottomLeft || topLeft)
                yield return new BorderCell(cell, topRight, bottomRight, bottomLeft, topLeft);
        }
    }

    private void DrawOutline(IEnumerable<BorderCell> border, Point2D cameraTopLeftPoint, Color color)
    {
        float zoom = (float)CursorActionTarget.Camera.ZoomLevel;
        var horizontal = new Vector2(Constants.CellSizeX * zoom / 2, 0);
        var vertical = new Vector2(0, Constants.CellSizeY * zoom / 2);

        foreach (var (cell, topRight, bottomRight, bottomLeft, topLeft) in border)
        {
            Point2D world = Is2DMode ? CellMath.CellCenterPointFromCellCoords(cell, Map) : CellMath.CellCenterPointFromCellCoords_3D(cell, Map);
            Vector2 center = (world - cameraTopLeftPoint).ToXNAVector() * zoom;

            if (topRight)
                Renderer.DrawLine(center - vertical, center + horizontal, color, 2);
            if (bottomRight)
                Renderer.DrawLine(center + horizontal, center + vertical, color, 2);
            if (bottomLeft)
                Renderer.DrawLine(center + vertical, center - horizontal, color, 2);
            if (topLeft)
                Renderer.DrawLine(center - horizontal, center - vertical, color, 2);
        }
    }
}
