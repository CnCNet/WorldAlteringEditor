using MapEditorLibrary;
using MapEditorLibrary.Configuration;
using MapEditorLibrary.GameMath;
using MapEditorLibrary.Graphics;
using MapEditorLibrary.Models;
using MapEditorLibrary.Mutations;
using MapEditorLibrary.Mutations.Classes;
using Rampastring.XNAUI.Input;
using System;
using System.Collections.Generic;
using System.Linq;

namespace TSMapEditor.UI.CursorActions;

public class PlaceTerrainCursorAction : LineAndRegularPaintingAction
{
    public PlaceTerrainCursorAction(ICursorActionTarget cursorActionTarget) : base(cursorActionTarget)
    {
    }

    public override string GetName() => Translate("Name", "Place Terrain Tiles");

    public override bool HandlesKeyboardInput => true;

    public override bool SupportsCircularBrush => Tile is { Width: 1, Height: 1 };

    public override IEnumerable<string> GetHintLines()
    {
        if (Tile == null)
            yield break;

        if (CursorActionTarget.Mirroring != null && !CanMirrorPaint)
            yield return Translate("MirroringHint", "Terrain mirroring applies only to 1x1 tiles.");

        foreach (string hint in base.GetHintLines())
            yield return hint;

        string key = KeyboardCommands.Instance.FillTerrain.GetKeyDisplayString();
        if (Tile.Width == 1 && Tile.Height == 1 && !string.IsNullOrEmpty(key))
            yield return string.Format(Translate("FillHint", "<{0}> to fill"), key);
    }

    private MGTileImage _tile;
    public MGTileImage Tile
    {
        get => _tile;
        set => SelectTile(value);
    }

    private TerrainBrush terrainBrush;
    private int brushSeed;
    private int heightOffset;

    public void SelectTile(MGTileImage tile, TerrainBrush brush = null)
    {
        _tile = tile;
        terrainBrush = brush;
        if (brush != null)
            brushSeed = CursorActionTarget.Randomizer.GetRandomNumber();

        heightOffset = 0;
        PreviousCellCoords = Point2D.NegativeOne;
    }

    private Func<Point2D, int> CreateTileSelector() => terrainBrush?.CreateTileSelector(brushSeed, CursorActionTarget.Mirroring, Map.Size);

    private HashSet<MapTile> previewTiles = new HashSet<MapTile>();

    /// <summary>
    /// Used to temporarily block input after the user has placed down a tile that modified terrain height.
    /// Input is handled again once the mouse has been moved.
    /// </summary>
    private bool placedDownNonFlatTile = false;

    public override void OnActionEnter()
    {
        heightOffset = 0;
        base.OnActionEnter();
    }

    public override void OnActionExit()
    {
        ClearPreview();
        base.OnActionExit();
    }

    public override void OnKeyPressed(KeyPressEventArgs e, Point2D cellCoords)
    {
        if (Constants.IsFlatWorld)
            return;

        if (KeyboardCommands.Instance.AdjustTileHeightDown.Key.Key == e.PressedKey)
        {
            if (heightOffset > -Constants.MaxMapHeight)
                heightOffset--;

            e.Handled = true;
        }
        else if (KeyboardCommands.Instance.AdjustTileHeightUp.Key.Key == e.PressedKey)
        {
            if (heightOffset < Constants.MaxMapHeight)
                heightOffset++;

            e.Handled = true;
        }
    }

    private Point2D GetAdjustedCellCoords(Point2D cellCoords)
    {
        if (CursorActionTarget.BrushSize.IsCircular && !IsFilling)
            return cellCoords;

        if (KeyboardCommands.Instance.PlaceTerrainBelow.AreKeysOrModifiersDown(CursorActionTarget.WindowManager.Keyboard))
            return cellCoords;

        // Don't place the tile where the user is pointing the cursor to,
        // but slightly above it - FinalSun also does this to not obstruct
        // the user's map view with the cursor
        int height = Tile.GetHeight();
        int cellHeight = (height / Constants.CellSizeY) - 1;

        Point2D newCellCoords = cellCoords - new Point2D(cellHeight, cellHeight);

        return newCellCoords;
    }

    public override void PreMapDraw(Point2D cellCoords)
    {
        // Assign preview data
        ApplyPreviewForCells(cellCoords);
    }

    public override void PostMapDraw(Point2D cellCoords)
    {
        ClearPreview();
    }

    private void ClearPreview()
    {
        // Clear preview data
        foreach (var cell in previewTiles)
        {
            cell.ClearPreview(Map.Lighting, CursorActionTarget.LightingPreviewState, MutationTarget.LightDisabledLightSources);
        }

        if (LinePreviewMutation != null)
        {
            LinePreviewMutation.Undo();
            LinePreviewMutation = null;
        }

        previewTiles.Clear();
        CursorActionTarget.InvalidateMap();
    }

    private void ApplyTerrainLinePreview(Point2D cellCoords)
    {
        Point2D adjustedCellCoords = GetAdjustedCellCoords(cellCoords);
        (Direction direction, int length) = GetLineInformation(adjustedCellCoords);

        LinePreviewMutation = CreateLinePlacementMutation(direction, length);
        LinePreviewMutation.Perform();
    }

    private void ApplyPreviewForCells(Point2D cellCoords)
    {
        if (Tile == null || Blocked || placedDownNonFlatTile)
            return;

        if (LineSourceCell.HasValue)
        {
            ApplyTerrainLinePreview(cellCoords);
            return;
        }

        Point2D adjustedCellCoords = GetAdjustedCellCoords(cellCoords);

        MapTile originTile = CursorActionTarget.Map.GetTile(adjustedCellCoords);
        int originLevel = -1;

        BrushSize brush = CursorActionTarget.BrushSize;

        // First, look up the lowest point within the tile area for origin level
        // Only use a 1x1 brush size for this (meaning no brush at all)
        // so users can use larger brush sizes to "paint height"

        for (int i = 0; i < Tile.SubTileCount; i++)
        {
            Point2D? subTileOffset = Tile.GetSubTileCoordOffset(i);

            if (subTileOffset == null)
                continue;

            var mapTile = MutationTarget.Map.GetTile(adjustedCellCoords + subTileOffset.Value);

            if (mapTile != null)
            {
                var existingTile = Map.TheaterInstance.GetTile(mapTile.TileIndex).GetSubTile(mapTile.SubTileIndex);

                int cellLevel = mapTile.Level;

                // Allow replacing back cliffs
                if (existingTile.TmpImage.Height == Tile.GetSubTile(i).TmpImage.Height)
                    cellLevel -= existingTile.TmpImage.Height;

                if (originLevel < 0 || cellLevel < originLevel)
                    originLevel = cellLevel;
            }
        }

        originLevel += heightOffset;
        if (originLevel < 0)
            originLevel = 0;

        // Then apply the preview data
        var selectTile = CreateTileSelector();
        brush.DoForBrushSize(offset =>
        {
            for (int i = 0; i < Tile.SubTileCount; i++)
            {
                Point2D? subTileOffset = Tile.GetSubTileCoordOffset(i);

                if (subTileOffset == null)
                    continue;

                Point2D coords = adjustedCellCoords + new Point2D(offset.X * Tile.Width, offset.Y * Tile.Height) + subTileOffset.Value;
                var mapTile = Map.GetTile(coords);
                int tileIndex = selectTile?.Invoke(coords) ?? Tile.TileID;

                if (mapTile != null && Helpers.CanPaintTerrain(mapTile, tileIndex, CursorActionTarget.OnlyPaintOnClearGround))
                {
                    var previewTile = selectTile == null ? Tile : CursorActionTarget.TheaterGraphics.GetTileGraphics(tileIndex, 0);
                    int previewLevel = Math.Min(originLevel + previewTile.GetSubTile(i).TmpImage.Height, Constants.MaxMapHeightLevel);
                    mapTile.ApplyPreview(previewTile, i, previewLevel, Map.Lighting, CursorActionTarget.LightingPreviewState, MutationTarget.LightDisabledLightSources);
                    previewTiles.Add(mapTile);
                }
            }
        });

        if (CursorActionTarget.AutoLATEnabled && brush.IsCircular)
        {
            var paintedCells = previewTiles.Select(cell => cell.CoordsToPoint());

            foreach (var transition in Mutation.GetAutoLATTransitions(Map, Tile.TileSetId, paintedCells, true))
                ApplyTransitionPreview(Map.GetTileOrFail(transition.Cell), transition.TileIndex);
        }
        else if (CursorActionTarget.AutoLATEnabled)
        {
            // Get potential base tilesets of the placed LAT (if we're placing LAT)
            // This allows placing certain LATs on top of other LATs (example: snowy dirt on snow, when snow is also placed on grass)
            (var baseTileSet, var altBaseTileSet) = Mutation.GetBaseTileSetsForTileSet(Map.TheaterInstance, Tile.TileSetId);

            // Calculate total area to apply Auto-LAT into
            int totalWidth = (Tile.Width * brush.Width) + 1;
            int totalHeight = (Tile.Height * brush.Height) + 1;

            for (int y = -1; y < totalHeight; y++)
            {
                for (int x = -1; x < totalWidth; x++)
                {
                    int cx = adjustedCellCoords.X + x;
                    int cy = adjustedCellCoords.Y + y;

                    var cell = Map.GetTile(cx, cy);
                    if (cell == null)
                        continue;

                    int autoLatTileIndex = Mutation.GetAutoLATTileIndexForCell(Map, cell.CoordsToPoint(), baseTileSet, altBaseTileSet, true);

                    if (autoLatTileIndex > -1)
                        ApplyTransitionPreview(cell, autoLatTileIndex);
                }
            }
        }

        CursorActionTarget.AddRefreshPoint(adjustedCellCoords, Math.Max(Tile.Width, Tile.Height) * Math.Max(brush.Width, brush.Height) + 1);
    }

    private void ApplyTransitionPreview(MapTile cell, int tileIndex)
    {
        var previewTileImage = CursorActionTarget.TheaterGraphics.GetTileGraphics(tileIndex, 0);
        cell.ApplyPreview(previewTileImage, 0, cell.GetLevelOrPreviewLevel(), Map.Lighting, CursorActionTarget.LightingPreviewState,
            MutationTarget.LightDisabledLightSources);
        previewTiles.Add(cell);
    }

    protected override bool CanDrawLinePreview() => Tile != null;

    protected override bool CanMirrorPaint => Tile?.Width == 1 && Tile.Height == 1 && Tile.GetSubTile(0) != null;

    protected override Point2D GetMirroredCursorCell(Point2D cellCoords) => GetAdjustedCellCoords(cellCoords);

    private bool IsFilling => LineSourceCell == null && KeyboardCommands.Instance.FillTerrain.AreKeysOrModifiersDown(Keyboard);

    public override IEnumerable<(Point2D Cell, bool CanPlace)> GetMirroredPreview(Point2D cellCoords)
    {
        var mirroring = CursorActionTarget.Mirroring;
        if (mirroring == null || !CanMirrorPaint || !IsFilling)
            return base.GetMirroredPreview(cellCoords);

        var target = Blocked ? null : Map.GetTile(GetAdjustedCellCoords(cellCoords));
        return target == null ? Array.Empty<(Point2D, bool)>() : FillTerrainAreaMutation.GetMirroredSeeds(Map, target, mirroring);
    }

    protected override bool CanPaintMirroredCell(MapTile cell, int variant) => Helpers.CanPaintTerrain(cell, Tile.TileID, MutationTarget.OnlyPaintOnClearGround);

    private protected override IEnumerable<IMutation> CreateMirroredPaintMutations(IEnumerable<MirroredPaintTarget> targets, bool line)
    {
        var cells = targets.Select(target => target.Cell).ToArray();
        if (cells.Length > 0)
            yield return new PlaceMirroredTerrainMutation(MutationTarget, cells, Tile, heightOffset, line, CreateTileSelector());
    }

    protected override ICheckableMutation CreateRegularPlacementMutation(Point2D cellCoords)
    {
        return new PlaceTerrainTileMutation(MutationTarget, cellCoords, Tile, heightOffset, EventID, CreateTileSelector());
    }

    protected override Mutation CreateLinePlacementMutation(Direction direction, int length)
    {
        return new PlaceTerrainLineMutation(MutationTarget, Map.GetTile(LineSourceCell.Value), direction, length, Tile, CreateTileSelector());
    }

    protected override void ApplyLine(Point2D cellCoords)
    {
        var adjustedCellCoords = GetAdjustedCellCoords(cellCoords);

        if (adjustedCellCoords == LineSourceCell.Value)
            return;

        (Direction direction, int length) = GetLineInformation(adjustedCellCoords);
        var mutation = CreateLinePlacementMutation(direction, length);
        PerformMutation(mutation);
    }

    /// <summary>
    /// Checks whether filling terrain in specific cell coords is allowed.
    /// It is not allowed if the latest mutation we have performed has achieved exactly the same effects.
    /// </summary>
    private bool FillTerrainPassesPreviousMutationCheck(Point2D cellCoords, MapTile target, MapMirroring mirroring)
    {
        return PreviousCellCoords != cellCoords ||
            MutationManager.GetLatestMutation() is not FillTerrainAreaMutation previousFill ||
            previousFill.TargetCell != target || previousFill.Tile != Tile || previousFill.Mirroring != mirroring ||
            (mirroring != null && previousFill.EventID != EventID);
    }

    private void TryFillTerrain(Point2D cellCoords)
    {
        Point2D adjustedCellCoords = GetAdjustedCellCoords(cellCoords);
        var targetCell = CursorActionTarget.Map.GetTile(adjustedCellCoords);
        if (targetCell == null)
            return;

        var mirroring = CanMirrorPaint ? CursorActionTarget.Mirroring : null;
        if (!FillTerrainPassesPreviousMutationCheck(cellCoords, targetCell, mirroring))
            return;

        var mutation = new FillTerrainAreaMutation(MutationTarget, targetCell, Tile, mirroring,
            mirroring == null ? Mutation.EventIdNone : EventID, CreateTileSelector());
        PerformMutation(mutation);
        PreviousCellCoords = cellCoords;
    }

    /// <summary>
    /// Checks whether placing terrain in specific cell coords is allowed.
    /// It is not allowed if the latest mutation we have performed has achieved exactly the same effects.
    /// </summary>
    private bool TerrainPlacementPassesPreviousMutationCheck(Point2D cellCoords)
    {
        if (PreviousCellCoords != cellCoords)
            return true;

        var previousMutation = MutationManager.GetLatestMutation();
        if (previousMutation is PlaceTerrainTileMutation placeTerrainTileMutation)
        {
            Point2D adjustedCellCoords = GetAdjustedCellCoords(cellCoords);

            if (placeTerrainTileMutation.TargetCellCoords == adjustedCellCoords &&
                placeTerrainTileMutation.Tile.TileID == Tile.TileID && // Compare TileID instead of Tile directly because tiles can be randomized if there's graphics variation
                placeTerrainTileMutation.HeightOffset == heightOffset &&
                placeTerrainTileMutation.BrushSize == MutationTarget.BrushSize &&
                placeTerrainTileMutation.OnlyPaintOnClearGround == MutationTarget.OnlyPaintOnClearGround)
            {
                return false;
            }
        }

        return true;
    }

    public override void MouseMove(Point2D cellCoords)
    {
        placedDownNonFlatTile = false;
        base.MouseMove(cellCoords);
    }

    private void TryPlaceTerrain(Point2D cellCoords)
    {
        if (!TerrainPlacementPassesPreviousMutationCheck(cellCoords))
            return;

        Point2D adjustedCellCoords = GetAdjustedCellCoords(cellCoords);
        int revision = MutationManager.Revision;
        if (!TryPerformMirroredPaint(CursorActionTarget.BrushSize.GetCells(adjustedCellCoords), stampOrigin: adjustedCellCoords))
        {
            CursorActionTarget.MutationManager.PerformMutation(CreateRegularPlacementMutation(adjustedCellCoords));
        }

        PreviousCellCoords = cellCoords;
        if (MutationManager.Revision == revision)
            return;

        // Changing cell height affects which cell the cursor points at on the next frame,
        // causing users to unintentionally place many tiles with one mouse-down event when a placed tile modifies cell height.
        // Block input for the rest of this mousedown event to prevent the issue.
        //
        // This prevents placing down height-modifying tiles on multiple cells by holding down and moving the mouse cursor,
        // but that's probably rarely, if ever, intentionally done by users anyway.
        if (!Tile.Flat || heightOffset != 0)
        {
            Blocked = true;
            placedDownNonFlatTile = true;
        }
    }

    public override void LeftDown(Point2D cellCoords)
    {
        if (Tile == null)
            return;

        if (Blocked)
            return;

        if (KeyboardCommands.Instance.PlaceTerrainLine.AreKeysOrModifiersDown(Keyboard))
        {
            Point2D adjustedCellCoords = GetAdjustedCellCoords(cellCoords);

            var targetCell = CursorActionTarget.Map.GetTile(adjustedCellCoords);

            if (LineSourceCell == null && targetCell != null)
            {
                LineSourceCell = adjustedCellCoords;
                PreviousCellCoords = cellCoords;
            }

            return;
        }

        if (KeyboardCommands.Instance.FillTerrain.AreKeysOrModifiersDown(Keyboard)
            && (Tile.Width == 1 && Tile.Height == 1))
        {
            TryFillTerrain(cellCoords);
        }
        else
        {
            TryPlaceTerrain(cellCoords);
        }
    }
}
