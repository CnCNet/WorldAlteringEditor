using MapEditorLibrary.GameMath;
using MapEditorLibrary.Models;
using MapEditorLibrary.Mutations;
using MapEditorLibrary.Mutations.Classes;
using System;
using System.Collections.Generic;
using System.Linq;

namespace TSMapEditor.UI.CursorActions;

/// <summary>
/// A cursor action that allows placing individual overlay.
/// </summary>
public class OverlayPlacementAction : LineAndRegularPaintingAction
{
    public OverlayPlacementAction(ICursorActionTarget cursorActionTarget) : base(cursorActionTarget)
    {
    }

    public override string GetName() => Translate("Name", "Place Overlay");

    protected override bool PreventInputEventsOnPreviousCell => false; // Not needed, PlaceOverlayMutation.ShouldPerform does the job already

    public event EventHandler OverlayTypeChanged;

    private OverlayType _overlayType;
    public OverlayType OverlayType 
    { 
        get => _overlayType; 
        set
        {
            if (_overlayType != value)
            {
                _overlayType = value;
                OverlayTypeChanged?.Invoke(this, EventArgs.Empty);
            }
        } 
    }

    public int? FrameIndex { get; set; }

    private readonly OverlayPlacement preview = new OverlayPlacement();

    public override void OnActionExit()
    {
        ClearLinePreview();
        base.OnActionExit();
    }

    public override void PreMapDraw(Point2D cellCoords)
    {
        if (LineSourceCell.HasValue)
        {
            ApplyLinePreview(cellCoords);
            return;
        }

        preview.Paint(Map, CursorActionTarget.BrushSize, cellCoords, OverlayType, FrameIndex);
        CursorActionTarget.AddRefreshPoint(cellCoords, CursorActionTarget.BrushSize.Max + 1);
    }

    public override void PostMapDraw(Point2D cellCoords)
    {
        if (LineSourceCell.HasValue)
        {
            ClearLinePreview();
            return;
        }

        preview.Undo(Map);
        CursorActionTarget.AddRefreshPoint(cellCoords, CursorActionTarget.BrushSize.Max + 1);
    }

    protected override bool CanDrawLinePreview() => OverlayType != null;

    protected override bool CanMirrorPaint => true;

    private protected override IEnumerable<IMutation> CreateMirroredPaintMutations(IEnumerable<MirroredPaintTarget> targets, bool line)
    {
        var placements = targets
            .Where(target =>
            {
                var overlay = Map.GetTileOrFail(target.Cell).Overlay;
                return OverlayType == null ? overlay != null
                    : overlay?.OverlayType != OverlayType || (FrameIndex.HasValue && overlay.FrameIndex != FrameIndex.Value);
            })
            .Select(target => (target.Cell, OverlayType, FrameIndex ?? 0))
            .ToArray();

        if (placements.Length > 0)
            yield return new PlaceMirroredOverlaysMutation(MutationTarget, placements, !FrameIndex.HasValue);
    }

    protected override ICheckableMutation CreateRegularPlacementMutation(Point2D cellCoords)
    {
        return new PlaceOverlayMutation(CursorActionTarget.MutationTarget, OverlayType, FrameIndex, cellCoords, EventID);
    }

    protected override Mutation CreateLinePlacementMutation(Direction direction, int length)
    {
        return new PlaceOverlayLineMutation(MutationTarget, OverlayType, FrameIndex, LineSourceCell.Value, direction, length);
    }

    protected override void ApplyLine(Point2D cellCoords)
    {
        if (OverlayType != null)
        {
            (Direction direction, int length) = GetLineInformation(cellCoords);
            var mutation = CreateLinePlacementMutation(direction, length);
            PerformMutation(mutation);
        }
    }
}
