using MapEditorLibrary.GameMath;
using MapEditorLibrary.Graphics;
using MapEditorLibrary.Models;
using MapEditorLibrary.Mutations;
using MapEditorLibrary.Mutations.Classes;
using System.Collections.Generic;
using System.Linq;

namespace TSMapEditor.UI.CursorActions;

public sealed class PaintGeneratedTerrainCursorAction : PaintingCursorAction
{
    public PaintGeneratedTerrainCursorAction(ICursorActionTarget cursorActionTarget, TerrainGeneratorConfiguration preset) : base(cursorActionTarget)
    {
        this.preset = preset;
        seed = cursorActionTarget.Randomizer.GetRandomNumber();
    }

    private readonly TerrainGeneratorConfiguration preset;
    private int seed;
    private TerrainGenerationMutation mutation;
    private int previewRevision;
    private bool previewAutoLAT;
    private MapMirroring previewMirroring;
    private readonly List<PreviewCell> preview = new();

    public override string GetName() => string.Format(Translate("Name", "Paint {0}"), preset.Name);

    protected override void ClearPreview()
    {
        mutation = null;
        preview.Clear();
        CursorActionTarget.InvalidateMap();
    }

    protected override void Regenerate()
    {
        seed = CursorActionTarget.Randomizer.GetRandomNumber();
        ClearPreview();
    }

    protected override Mutation GetMutation()
    {
        PreparePreview();

        return preview.Count == 0 ? null : mutation;
    }

    private void PreparePreview()
    {
        if (mutation != null && previewRevision == MutationManager.Revision && previewAutoLAT == CursorActionTarget.AutoLATEnabled &&
            previewMirroring == CursorActionTarget.Mirroring)
        {
            return;
        }

        preview.Clear();
        previewRevision = MutationManager.Revision;
        previewAutoLAT = CursorActionTarget.AutoLATEnabled;
        previewMirroring = CursorActionTarget.Mirroring;
        mutation = new TerrainGenerationMutation(MutationTarget, Area, preset, seed, previewMirroring);

        // Generate only once per selection. Keep the result out of the map between
        // draws so saving, undoing or switching tools cannot pick up the preview.
        try
        {
            mutation.Perform();

            foreach (Point2D coords in Area.Cells.Union(mutation.AffectedTerrainCells))
                preview.Add(new PreviewCell(Map.GetTileOrFail(coords)));
        }
        finally
        {
            mutation.Undo();
        }

        preview.RemoveAll(cell => !cell.HasChanges);
    }

    public override void PreMapDraw(Point2D cellCoords)
    {
        if (Area.Cells.Count == 0 || CursorActionTarget.WindowManager.Cursor.LeftDown)
            return;

        PreparePreview();

        foreach (var cell in preview)
            cell.Swap();
    }

    public override void PostMapDraw(Point2D cellCoords)
    {
        if (preview.Count == 0 || CursorActionTarget.WindowManager.Cursor.LeftDown)
            return;

        foreach (var cell in preview)
            cell.Swap();

        CursorActionTarget.InvalidateMap();
    }

    private sealed class PreviewCell(MapTile cell)
    {
        private int tileIndex = cell.TileIndex;
        private byte subTileIndex = cell.SubTileIndex;
        private MGTileImage tileImage = cell.TileImage;
        private TerrainObject terrainObject = cell.TerrainObject;
        private Overlay overlay = cell.Overlay;
        private Smudge smudge = cell.Smudge;

        public bool HasChanges => tileIndex != cell.TileIndex || subTileIndex != cell.SubTileIndex ||
            terrainObject != cell.TerrainObject || overlay != cell.Overlay || smudge != cell.Smudge;

        public void Swap()
        {
            (tileIndex, cell.TileIndex) = (cell.TileIndex, tileIndex);
            (subTileIndex, cell.SubTileIndex) = (cell.SubTileIndex, subTileIndex);
            (tileImage, cell.TileImage) = (cell.TileImage, tileImage);
            (terrainObject, cell.TerrainObject) = (cell.TerrainObject, terrainObject);
            (overlay, cell.Overlay) = (cell.Overlay, overlay);
            (smudge, cell.Smudge) = (cell.Smudge, smudge);
        }
    }
}
