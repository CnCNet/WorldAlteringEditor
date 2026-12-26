using MapEditorLibrary;
using MapEditorLibrary.GameMath;
using MapEditorLibrary.Misc;
using MapEditorLibrary.Models;
using MapEditorLibrary.Mutations;
using Microsoft.Xna.Framework;
using Rampastring.XNAUI;
using Rampastring.XNAUI.Input;
using System;
using System.Collections.Generic;
using TSMapEditor.UI.CursorActions;

namespace TSMapEditor.UI;

public abstract class CursorAction
{
    public CursorAction(ICursorActionTarget cursorActionTarget)
    {
        CursorActionTarget = cursorActionTarget;
    }

    /// <summary>
    /// Raised when the cursor action is exited. 
    /// Typically this happens through the user right-clicking or 
    /// through the activation of a different cursor action.
    /// </summary>
    public event EventHandler ActionExited;

    /// <summary>
    /// Raised when the action itself wants it to be disabled.
    /// </summary>
    public event EventHandler OnExitingAction;

    public void OnExit()
    {
        OnActionExit();
        ActionExited?.Invoke(this, EventArgs.Empty);
    }

    public void ExitAction() => OnExitingAction?.Invoke(this, EventArgs.Empty);

    /// <summary>
    /// The event ID to forward to mutations performed by the cursor action
    /// in case it is desirable for the Undo/Redo system to undo multiple mutations
    /// performed by the cursor action with one Undo pass. If not, the cursor
    /// action can ignore this.
    /// </summary>
    public int EventID { get; set; }

    /// <summary>
    /// Override in derived classes to enable this cursor action to receive
    /// keyboard events through <see cref="OnKeyPressed"/>.
    /// </summary>
    public virtual bool HandlesKeyboardInput => false;

    /// <summary>
    /// Override in derived classes to enable the cell cursor to be drawn
    /// while this cursor action is active.
    /// </summary>
    public virtual bool DrawCellCursor => false;

    /// <summary>
    /// Override in derived classes to disable "see-through" cell cursor behaviour.
    /// "See-through" behaviour allows the cursor action to reach cells behind "walls"
    /// in the game world, such as cliffs.
    /// </summary>
    public virtual bool SeeThrough => true;

    public virtual bool OnlyUniqueCellEvents => true;

    public virtual bool SupportsCircularBrush => false;

    public virtual bool UseOnBridge => false;

    public abstract string GetName();

    /// <summary>
    /// Override in derived classes to return hint lines relevant for this cursor action.
    /// </summary>
    public virtual IEnumerable<string> GetHintLines() => Array.Empty<string>();

    protected Map Map => CursorActionTarget.Map;

    protected ICursorActionTarget CursorActionTarget { get; }

    protected IMutationTarget MutationTarget => CursorActionTarget.MutationTarget;

    protected MutationManager MutationManager => CursorActionTarget.MutationManager;

    public virtual IEnumerable<(Point2D Cell, bool CanPlace)> GetMirroredPreview(Point2D cellCoords) => null;

    protected IEnumerable<(Point2D Cell, bool CanPlace)> GetMirroredTechnoPreview(Point2D cell, TechnoBase template)
    {
        if (CursorActionTarget.Mirroring == null || template == null)
            return null;

        return PlanMirroredTechno(cell, template).GetPreview();
    }

    protected bool TryPlaceMirroredTechno(Point2D cell, TechnoBase template)
    {
        if (CursorActionTarget.Mirroring == null)
            return false;

        PlanMirroredTechno(cell, template).Perform(CursorActionTarget, template);
        return true;
    }

    private MirroredTechnoPlacement PlanMirroredTechno(Point2D cell, TechnoBase template)
    {
        bool overlap = KeyboardCommands.Instance.OverlapObjects.AreKeysOrModifiersDown(Keyboard);
        return new MirroredTechnoPlacement(Map, CursorActionTarget.Mirroring, template, cell, overlap);
    }

    protected bool Is2DMode => CursorActionTarget.Is2DMode;

    protected RKeyboard Keyboard => CursorActionTarget.WindowManager.Keyboard;

    protected void PerformMutation(Mutation mutation) => CursorActionTarget.MutationManager.PerformMutation(mutation);

    /// <summary>
    /// Called when the action is activated (when it becomes the cursor action that the user is using).
    /// </summary>
    public virtual void OnActionEnter() { }

    public virtual void OnActionExit() { }

    /// <summary>
    /// Called when a keyboard key is pressed while the cursor action is active.
    /// </summary>
    /// <param name="e">The key press event from the XNAUI library.</param>
    /// <param name="cellCoords">Coordinates of the cell under the cursor.</param>
    public virtual void OnKeyPressed(Rampastring.XNAUI.Input.KeyPressEventArgs e, Point2D cellCoords) { }

    /// <summary>
    /// Called prior to drawing the map.
    /// </summary>
    /// <param name="cellCoords">The coords of the cell under the cursor.</param>
    public virtual void PreMapDraw(Point2D cellCoords) { }

    /// <summary>
    /// Called after drawing the map.
    /// Override in derived classes to clear preview data related to the action.
    /// </summary>
    /// <param name="cellCoords">The coords of the cell under the cursor.</param>
    public virtual void PostMapDraw(Point2D cellCoords) { }

    /// <summary>
    /// Called when the mouse is moved on the map with the left mouse button down while this action is active.
    /// </summary>
    /// <param name="cellCoords">The coords of the cell under the cursor.</param>
    public virtual void LeftDown(Point2D cellCoords) { }

    /// <summary>
    /// Called when the mouse is moved on the map while this action is active.
    /// </summary>
    /// <param name="cellCoords">The coords of the cell under the cursor.</param>
    public virtual void MouseMove(Point2D cellCoords) { }

    /// <summary>
    /// Called when the left mouse button is clicked (pressed and released) on the map with this action us active.
    /// </summary>
    /// <param name="cellCoords">The coords of the cell under the cursor.</param>
    public virtual void LeftClick(Point2D cellCoords) { }

    /// <summary>
    /// Called on each frame.
    /// </summary>
    /// <param name="cellCoords">The coords of the cell under the cursor, if any.</param>
    public virtual void Update(Point2D? cellCoords) { }

    /// <summary>
    /// Called each frame when the cursor is outside of the map view.
    /// Allows the cursor action to clean up state to prevent accidental painting.
    /// </summary>
    public virtual void InactiveUpdate() { }

    /// <summary>
    /// Called after drawing the map.
    /// Override in derived classes to draw on top of the map texture.
    /// </summary>
    /// <param name="cellCoords">The coords of the cell under the cursor.</param>
    /// <param name="cameraTopLeftPoint">The top-left point of the user's screen.</param>
    public virtual void DrawPreview(Point2D cellCoords, Point2D cameraTopLeftPoint) { }

    protected readonly record struct BorderCell(Point2D Cell, bool TopRight, bool BottomRight, bool BottomLeft, bool TopLeft);

    protected static IEnumerable<BorderCell> GetBorder(IReadOnlySet<Point2D> cells)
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

    protected void DrawOutline(IEnumerable<BorderCell> border, Point2D cameraTopLeftPoint, Color color)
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

    protected void DrawText(Point2D cellCoords, Point2D cameraTopLeftPoint, int xOffset, int yOffset, string text, Color textColor)
    {
        yOffset -= 10; // account for font size change

        Point2D cellTopLeftCoordInWorld = CursorActionTarget.Is2DMode ? CellMath.CellTopLeftPointFromCellCoords(cellCoords, CursorActionTarget.Map) : 
            CellMath.CellTopLeftPointFromCellCoords_3D(cellCoords, CursorActionTarget.Map);

        Point2D cellTopLeftPoint = cellTopLeftCoordInWorld - cameraTopLeftPoint;
        cellTopLeftPoint = cellTopLeftPoint.ScaleBy(CursorActionTarget.Camera.ZoomLevel);

        var textDimensions = Renderer.GetTextDimensions(text, Constants.UIBoldFont);
        int x = cellTopLeftPoint.X - (int)(textDimensions.X - Constants.CellSizeX) / 2;

        Vector2 textPosition = new Vector2(x + xOffset, cellTopLeftPoint.Y + yOffset);
        Rectangle textBackgroundRectangle = new Rectangle((int)textPosition.X - Constants.UIEmptySideSpace,
            (int)textPosition.Y - Constants.UIEmptyTopSpace,
            (int)textDimensions.X + Constants.UIEmptySideSpace * 2,
            (int)textDimensions.Y + Constants.UIEmptyBottomSpace + Constants.UIEmptyTopSpace);

        Renderer.FillRectangle(textBackgroundRectangle, UISettings.ActiveSettings.PanelBackgroundColor);
        Renderer.DrawRectangle(textBackgroundRectangle, UISettings.ActiveSettings.PanelBorderColor);

        Renderer.DrawStringWithShadow(text, Constants.UIBoldFont, textPosition, textColor);
    }

    /// <summary>
    /// Cursor action override of the translation function that automatically adds context to the translation call.
    /// </summary>
    protected string Translate(string identifier, string defaultString) => Translator.Translate(this, identifier, defaultString);
}
