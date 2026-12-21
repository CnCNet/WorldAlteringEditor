using MapEditorLibrary;
using MapEditorLibrary.Configuration;
using MapEditorLibrary.GameMath;
using MapEditorLibrary.Models;
using MapEditorLibrary.Mutations;
using MapEditorLibrary.Mutations.Classes;
using System;
using System.Collections.Generic;
using System.Linq;

namespace TSMapEditor.UI.CursorActions;

public class OverlayCollectionPlacementAction : LineAndRegularPaintingAction
{
    public OverlayCollectionPlacementAction(ICursorActionTarget cursorActionTarget) : base(cursorActionTarget)
    {
    }

    public override string GetName() => Translate("Name", "Place Overlay Collection");

    protected override bool ClearPreviousCellOnMouseUp => true;

    private OverlayCollection _overlayCollection;
    public OverlayCollection OverlayCollection
    {
        get => _overlayCollection;
        set
        {
            if (value.Entries.Length == 0)
            {
                throw new InvalidOperationException($"Overlay collection {value.Name} has no overlay entries!");
            }

            _overlayCollection = value;
        }
    }

    private readonly OverlayPlacement preview = new OverlayPlacement();
    private int[] randomizedOverlayCollectionEntryIndexes;
    private OverlayCollection lastRandomizedCollection = null;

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

        int brushSize = CursorActionTarget.BrushSize.CellCount;
        if (lastRandomizedCollection != OverlayCollection || randomizedOverlayCollectionEntryIndexes.Length < brushSize)
        {
            randomizedOverlayCollectionEntryIndexes = new int[brushSize];
            for (int i = 0; i < randomizedOverlayCollectionEntryIndexes.Length; i++)
                randomizedOverlayCollectionEntryIndexes[i] = CursorActionTarget.Randomizer.GetRandomNumber(0, OverlayCollection.Entries.Length - 1);

            lastRandomizedCollection = OverlayCollection;
        }

        int tileIndex = 0;
        preview.PaintCollection(Map, CursorActionTarget.BrushSize, cellCoords,
            () => OverlayCollection.Entries[randomizedOverlayCollectionEntryIndexes[tileIndex++]]);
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

    protected override bool CanDrawLinePreview() => _overlayCollection != null;

    protected override bool CanMirrorPaint => OverlayCollection != null;
    protected override int MirroredVariantCount => OverlayCollection.Entries.Length;

    protected override bool CanPaintMirroredCell(MapTile tile, int variant)
    {
        if (!OverlayCollection.Entries[variant].OverlayType.Tiberium)
            return true;

        var image = Map.TheaterInstance.GetTile(tile.TileIndex).GetSubTile(tile.SubTileIndex);
        return !Helpers.IsLandTypeImpassable(image.TmpImage.TerrainType, true);
    }

    private protected override IEnumerable<IMutation> CreateMirroredPaintMutations(IEnumerable<MirroredPaintTarget> targets, bool line)
    {
        var placements = targets.Select(target =>
        {
            var entry = OverlayCollection.Entries[target.Variant];
            return (target.Cell, entry.OverlayType, entry.Frame);
        }).ToArray();

        if (placements.Length > 0)
            yield return new PlaceMirroredOverlaysMutation(MutationTarget, placements, true);
    }

    protected override ICheckableMutation CreateRegularPlacementMutation(Point2D cellCoords)
    {
        return new PlaceOverlayCollectionMutation(CursorActionTarget.MutationTarget, OverlayCollection, cellCoords, EventID);
    }

    protected override Mutation CreateLinePlacementMutation(Direction direction, int length)
    {
        return new PlaceOverlayCollectionLineMutation(MutationTarget, OverlayCollection, LineSourceCell.Value, direction, length);
    }

    protected override void ApplyLine(Point2D cellCoords)
    {
        if (_overlayCollection != null)
        {
            (Direction direction, int length) = GetLineInformation(cellCoords);
            var mutation = CreateLinePlacementMutation(direction, length);
            PerformMutation(mutation);
        }
    }
}
