using MapEditorLibrary.Configuration;
using MapEditorLibrary.GameMath;
using MapEditorLibrary.Models;
using MapEditorLibrary.Mutations;
using Microsoft.Xna.Framework;
using System.Linq;

namespace TSMapEditor.UI.CursorActions.HeightActions;

internal abstract class ChangeCellHeightCursorAction : CursorAction
{
    protected ChangeCellHeightCursorAction(ICursorActionTarget cursorActionTarget) : base(cursorActionTarget)
    {
    }

    public override bool DrawCellCursor => true;

    protected abstract Color PreviewColor { get; }

    private bool IsFilling => KeyboardCommands.Instance.FillTerrain.AreKeysOrModifiersDown(Keyboard);

    public override void DrawPreview(Point2D cellCoords, Point2D cameraTopLeftPoint)
    {
        // Flood fill follows connected terrain instead of the brush.
        if (IsFilling)
            return;

        var cells = PaintedArea.GetBrushCells(Map, CursorActionTarget.BrushSize, cellCoords, mirroring: null);
        DrawOutline(GetBorder(cells.ToHashSet()), cameraTopLeftPoint, PreviewColor);
    }

    public override void LeftClick(Point2D cellCoords)
    {
        var brush = CursorActionTarget.BrushSize;
        PerformMutation(CreateMutation(brush.CenterWithinBrush(cellCoords), brush, IsFilling));
    }

    protected abstract Mutation CreateMutation(Point2D origin, BrushSize brush, bool applyOnArea);
}
