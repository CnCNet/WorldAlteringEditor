using MapEditorLibrary.Configuration;
using MapEditorLibrary.GameMath;
using MapEditorLibrary.Models;

namespace MapEditorLibrary.Mutations.Classes;

/// <summary>
/// A mutation that allows placing regular, individual overlay.
/// </summary>
public class PlaceOverlayMutation : Mutation, ICheckableMutation
{
    public PlaceOverlayMutation(IMutationTarget mutationTarget, OverlayType overlayType, int? forcedFrameIndex, Point2D cellCoords, int eventID)
        : this(mutationTarget, overlayType, forcedFrameIndex, cellCoords, mutationTarget.BrushSize)
    {
        EventID = eventID;
    }

    public PlaceOverlayMutation(IMutationTarget mutationTarget, OverlayType overlayType, int? forcedFrameIndex,
        Point2D cellCoords, BrushSize brush) : base(mutationTarget)
    {
        this.overlayType = overlayType;
        this.forcedFrameIndex = forcedFrameIndex;
        this.cellCoords = cellCoords;
        this.brush = brush ?? throw new ArgumentNullException(nameof(brush));
    }

    private readonly OverlayType overlayType;
    private readonly int? forcedFrameIndex;
    private readonly BrushSize brush;
    private readonly Point2D cellCoords;

    private readonly OverlayPlacement placement = new OverlayPlacement();

    public override string GetDisplayString()
    {
        if (overlayType != null)
        {
            return string.Format(Translate(this, "DisplayStringPlace", 
                "Place overlay '{0}' at {1} with a brush size of {2}"),
                    overlayType.GetEditorDisplayName(), cellCoords, brush);
        }
        else
        {
            return string.Format(Translate(this, "DisplayStringErase", 
                "Erase overlay at {0} with a brush size of {1}"),
                    cellCoords, brush);
        }
    }

    public bool ShouldPerform()
    {
        return brush.CheckForAnyCellInBrushArea(offset =>
        {
            var tile = MutationTarget.Map.GetTile(cellCoords + offset);
            if (tile == null)
                return false;

            if (overlayType == null && tile.Overlay != null)
                return true;

            if (overlayType != null)
            {
                if (tile.Overlay == null)
                {
                    return true;
                }

                if (tile.Overlay.OverlayType == overlayType)
                {
                    if (forcedFrameIndex.HasValue)
                    {
                        if (tile.Overlay.FrameIndex != forcedFrameIndex.Value)
                            return true;
                    }
                    else if (tile.Overlay.FrameIndex != 0)
                    {
                        return true;
                    }

                    return false;
                }

                return true;
            }

            return false;
        });
    }

    public override void Perform()
    {
        placement.Paint(Map, brush, cellCoords, overlayType, forcedFrameIndex);
        MutationTarget.AddRefreshPoint(cellCoords, brush.Max + 1);
    }

    public override void Undo()
    {
        placement.Undo(Map);
        MutationTarget.AddRefreshPoint(cellCoords, brush.Max + 1);
    }
}
