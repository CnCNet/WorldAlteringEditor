using MapEditorLibrary;
using MapEditorLibrary.Configuration;
using MapEditorLibrary.Misc;
using MapEditorLibrary.Models;
using Rampastring.Tools;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using System;
using System.Linq;
using TSMapEditor.Rendering;
using TSMapEditor.UI.Controls;
using TSMapEditor.UI.CursorActions;
using TSMapEditor.UI.CursorActions.HeightActions;
using TSMapEditor.UI.Windows;

namespace TSMapEditor.UI.TopBar;

public class EditorControlsPanel : INItializableWindow
{
    public EditorControlsPanel(WindowManager windowManager, Map map, TheaterGraphics theaterGraphics,
        EditorConfig editorConfig, EditorState editorState, WindowController windowController,
        PlaceTerrainCursorAction terrainPlacementAction,
        PlaceWaypointCursorAction placeWaypointCursorAction,
        ICursorActionTarget cursorActionTarget) : base(windowManager)
    {
        CenterByDefault = false;

        this.map = map;
        this.theaterGraphics = theaterGraphics;
        this.editorConfig = editorConfig;
        this.editorState = editorState;
        this.windowController = windowController;
        this.terrainPlacementAction = terrainPlacementAction;
        this.placeWaypointCursorAction = placeWaypointCursorAction;
        this.cursorActionTarget = cursorActionTarget;

        deletionModeCursorAction = new DeletionModeCursorAction(cursorActionTarget);
        fsRaiseGroundCursorAction = new FSRaiseGroundCursorAction(cursorActionTarget);
        fsLowerGroundCursorAction = new FSLowerGroundCursorAction(cursorActionTarget);
        raiseGroundCursorAction = new RaiseGroundCursorAction(cursorActionTarget);
        lowerGroundCursorAction = new LowerGroundCursorAction(cursorActionTarget);
        raiseCellsCursorAction = new RaiseCellsCursorAction(cursorActionTarget);
        lowerCellsCursorAction = new LowerCellsCursorAction(cursorActionTarget);
        flattenGroundCursorAction = new FlattenGroundCursorAction(cursorActionTarget);
    }

    private readonly Map map;
    private readonly TheaterGraphics theaterGraphics;
    private readonly EditorConfig editorConfig;
    private readonly EditorState editorState;
    private readonly WindowController windowController;
    private readonly ICursorActionTarget cursorActionTarget;
    private readonly PlaceTerrainCursorAction terrainPlacementAction;
    private readonly PlaceWaypointCursorAction placeWaypointCursorAction;
    private readonly DeletionModeCursorAction deletionModeCursorAction;
    private readonly FSRaiseGroundCursorAction fsRaiseGroundCursorAction;
    private readonly FSLowerGroundCursorAction fsLowerGroundCursorAction;
    private readonly RaiseGroundCursorAction raiseGroundCursorAction;
    private readonly LowerGroundCursorAction lowerGroundCursorAction;
    private readonly RaiseCellsCursorAction raiseCellsCursorAction;
    private readonly LowerCellsCursorAction lowerCellsCursorAction;
    private readonly FlattenGroundCursorAction flattenGroundCursorAction;

    private XNADropDown ddBrushSize;
    private XNACheckBox chkCircularBrush;
    private XNACheckBox chkAutoLAT;
    private XNACheckBox chkOnlyPaintOnClearGround;
    private XNACheckBox chkDrawMapWideOverlay;

    public override void Initialize()
    {
        SubDirectory = string.Empty;
        Name = nameof(EditorControlsPanel);
        base.Initialize();

        ddBrushSize = FindChild<XNADropDown>(nameof(ddBrushSize));
        foreach (var brushSize in editorConfig.BrushSizes)
        {
            ddBrushSize.AddItem(brushSize.Width + "x" + brushSize.Height);
        }
        ddBrushSize.SelectedIndexChanged += DdBrushSize_SelectedIndexChanged;
        ddBrushSize.SelectedIndex = 0;

        chkCircularBrush = FindChild<XNACheckBox>(nameof(chkCircularBrush));
        chkCircularBrush.Checked = editorState.CircularBrush;
        chkCircularBrush.CheckedChanged += (s, e) => editorState.CircularBrush = chkCircularBrush.Checked;

        chkAutoLAT = FindChild<XNACheckBox>(nameof(chkAutoLAT));
        chkAutoLAT.Checked = editorState.AutoLATEnabled;
        chkAutoLAT.CheckedChanged += ChkAutoLat_CheckedChanged;

        chkOnlyPaintOnClearGround = FindChild<XNACheckBox>(nameof(chkOnlyPaintOnClearGround));
        chkOnlyPaintOnClearGround.Checked = editorState.OnlyPaintOnClearGround;
        chkOnlyPaintOnClearGround.CheckedChanged += ChkOnlyPaintOnClearGround_CheckedChanged;

        chkDrawMapWideOverlay = FindChild<XNACheckBox>(nameof(chkDrawMapWideOverlay));
        chkDrawMapWideOverlay.Checked = editorState.DrawMapWideOverlay;
        chkDrawMapWideOverlay.CheckedChanged += ChkDrawMapWideOverlay_CheckedChanged;
        CheckForMapWideOverlay();
        editorState.MapWideOverlayExistsChanged += (s, e) => CheckForMapWideOverlay();

        FindChild<EditorButton>("btnPlaceWaypoint").LeftClick += (s, e) => editorState.CursorAction = placeWaypointCursorAction;
        FindChild<EditorButton>("btnDeletionMode").LeftClick += (s, e) => editorState.CursorAction = deletionModeCursorAction;

        var btnRaiseGround = FindChild<EditorButton>("btnRaiseGround", true);
        if (btnRaiseGround != null)
            btnRaiseGround.LeftClick += (s, e) => { editorState.CursorAction = fsRaiseGroundCursorAction; editorState.BrushSize = map.EditorConfig.BrushSizes.Find(bs => bs.Width == 3 && bs.Height == 3); };

        var btnLowerGround = FindChild<EditorButton>("btnLowerGround", true);
        if (btnLowerGround != null)
            btnLowerGround.LeftClick += (s, e) => { editorState.CursorAction = fsLowerGroundCursorAction; editorState.BrushSize = map.EditorConfig.BrushSizes.Find(bs => bs.Width == 2 && bs.Height == 2); };

        var btnRaiseGroundSteep = FindChild<EditorButton>("btnRaiseGroundSteep", true);
        if (btnRaiseGroundSteep != null)
            btnRaiseGroundSteep.LeftClick += (s, e) => { editorState.CursorAction = raiseGroundCursorAction; editorState.BrushSize = map.EditorConfig.BrushSizes.Find(bs => bs.Width == 3 && bs.Height == 3); };

        var btnLowerGroundSteep = FindChild<EditorButton>("btnLowerGroundSteep", true);
        if (btnLowerGroundSteep != null)
            btnLowerGroundSteep.LeftClick += (s, e) => { editorState.CursorAction = lowerGroundCursorAction; editorState.BrushSize = map.EditorConfig.BrushSizes.Find(bs => bs.Width == 2 && bs.Height == 2); };

        var btnRaiseCells = FindChild<EditorButton>("btnRaiseCells", true);
        if (btnRaiseCells != null)
            btnRaiseCells.LeftClick += (s, e) => editorState.CursorAction = raiseCellsCursorAction;

        var btnLowerCells = FindChild<EditorButton>("btnLowerCells", true);
        if (btnLowerCells != null)
            btnLowerCells.LeftClick += (s, e) => editorState.CursorAction = lowerCellsCursorAction;

        var btnFlattenGround = FindChild<EditorButton>("btnFlattenGround", true);
        if (btnFlattenGround != null)
            btnFlattenGround.LeftClick += (s, e) => editorState.CursorAction = flattenGroundCursorAction;

        var btnFrameworkMode = FindChild<EditorButton>("btnFrameworkMode", true);
        if (btnFrameworkMode != null)
            btnFrameworkMode.LeftClick += (s, e) => editorState.IsMarbleMadness = !editorState.IsMarbleMadness;

        var btn2DMode = FindChild<EditorButton>("btn2DMode", true);
        if (btn2DMode != null)
            btn2DMode.LeftClick += (s, e) => editorState.Is2DMode = !editorState.Is2DMode;

        var btnGenerateTerrain = FindChild<EditorButton>("btnGenerateTerrain", true);
        if (btnGenerateTerrain != null)
            btnGenerateTerrain.LeftClick += (s, e) => EnterTerrainGenerator();

        var btnTerrainGeneratorOptions = FindChild<EditorButton>("btnTerrainGeneratorOptions", true);
        if (btnTerrainGeneratorOptions != null)
            btnTerrainGeneratorOptions.LeftClick += (s, e) => windowController.TerrainGeneratorConfigWindow.Open();

        var btnDrawConnectedTiles = FindChild<EditorButton>("btnDrawConnectedTiles", true);
        if (btnDrawConnectedTiles != null)
            btnDrawConnectedTiles.LeftClick += (s, e) => windowController.SelectConnectedTileWindow.Open();

        var btnPaint = FindChild<EditorButton>("btnPaint", true);
        if (btnPaint != null)
            btnPaint.LeftClick += (s, e) => KeyboardCommands.Instance.Paint.DoTrigger();

        KeyboardCommands.Instance.NextBrushSize.Triggered += NextBrushSize_Triggered;
        KeyboardCommands.Instance.PreviousBrushSize.Triggered += PreviousBrushSize_Triggered;
        KeyboardCommands.Instance.ToggleAutoLAT.Triggered += ToggleAutoLAT_Triggered;
        KeyboardCommands.Instance.ToggleOnlyPaintOnClear.Triggered += ToggleOnlyPaintOnClear_Triggered;
        KeyboardCommands.Instance.ToggleMapWideOverlay.Triggered += (s, e) => { if (editorState.MapWideOverlayExists) chkDrawMapWideOverlay.Checked = !chkDrawMapWideOverlay.Checked; };

        editorState.CircularBrushChanged += (s, e) => chkCircularBrush.Checked = editorState.CircularBrush;
        editorState.AutoLATEnabledChanged += (s, e) => chkAutoLAT.Checked = editorState.AutoLATEnabled;
        editorState.OnlyPaintOnClearGroundChanged += (s, e) => chkOnlyPaintOnClearGround.Checked = editorState.OnlyPaintOnClearGround;
        editorState.DrawMapWideOverlayChanged += (s, e) => chkDrawMapWideOverlay.Checked = editorState.DrawMapWideOverlay;
        editorState.BrushSizeChanged += (s, e) => ddBrushSize.SelectedIndex = map.EditorConfig.BrushSizes.FindIndex(bs => bs == editorState.BrushSize);

        InitLATPanel();
    }

    private void EnterTerrainGenerator()
    {
        if (windowController.TerrainGeneratorConfigWindow.TerrainGeneratorConfig == null)
        {
            windowController.TerrainGeneratorConfigWindow.Open();
            return;
        }

        var generateTerrainCursorAction = new GenerateTerrainCursorAction(cursorActionTarget);
        generateTerrainCursorAction.TerrainGeneratorConfiguration = windowController.TerrainGeneratorConfigWindow.TerrainGeneratorConfig;
        editorState.CursorAction = generateTerrainCursorAction;
    }

    private void CheckForMapWideOverlay()
    {
        chkDrawMapWideOverlay.AllowChecking = editorState.MapWideOverlayExists;
    }

    private void InitLATPanel()
    {
        var latPanel = FindChild<XNAPanel>("LATPanel");
        var theater = map.TheaterInstance.Theater;
        int buttonWidth = Constants.CellSizeX + Constants.UIHorizontalSpacing * 2;
        int buttonHeight = Constants.CellSizeY + 2;
        int x = 0;
        int y = 0;

        void AddButton(string name, int tileIndex, string toolTipText, TerrainBrush terrainBrush = null)
        {
            if (x + buttonWidth > latPanel.Width)
            {
                x = 0;
                y += buttonHeight + Constants.UIVerticalSpacing;
            }

            var btn = new EditorButton(WindowManager);
            btn.Name = name;
            btn.X = x;
            btn.Y = y;
            btn.Width = buttonWidth;
            btn.Height = buttonHeight;

            var tile = theaterGraphics.GetTileGraphics(tileIndex);
            btn.ExtraTexture = tile != null && tile.SubTileCount > 0 ? tile.TMPImages[0].TextureFromTmpImage_RGBA(GraphicsDevice) : null;
            btn.LeftClick += (s, e) =>
            {
                terrainPlacementAction.SelectTile(theaterGraphics.GetTileGraphics(tileIndex), terrainBrush);
                editorState.CursorAction = terrainPlacementAction;
            };

            latPanel.AddChild(btn);
            var toolTip = new ToolTip(WindowManager, btn);
            toolTip.Text = toolTipText;
            toolTip.ToolTipDelay = 0;

            x = btn.Right + Constants.UIHorizontalSpacing;
        }

        string clear = Translate(this, "Clear", "Clear");
        AddButton("btnClearTerrain", 0, clear);

        // A ground can have transitions to several bases but only needs one button.
        foreach (var group in theater.LATGrounds.GroupBy(ground => ground.GroundTileSet))
        {
            var tileSet = group.Key;
            if (tileSet.NonMarbleMadness > -1 || !tileSet.AllowToPlace)
                continue;

            var bases = group.Select(ground => ground.BaseTileSet?.TranslatedName ?? clear);
            string toolTip = string.Format(Translate(this, "PlacedOnTopOf", "{0} (placed on top of {1})"),
                tileSet.TranslatedName, string.Join(Translate(this, "Or", " or "), bases));

            AddButton("btn" + tileSet.SetName, tileSet.StartTileIndex, toolTip);
        }

        foreach (string config in theater.TerrainBrushConfigs)
        {
            TerrainBrush brush;

            try
            {
                brush = TerrainBrush.FromString(config, theaterGraphics);
            }
            catch (INIConfigException ex)
            {
                Logger.Log("Failed to create TerrainBrush from config: " + config + ". Error message: " + ex.Message);
                continue;
            }

            if (brush.TileSet.NonMarbleMadness > -1 || !brush.TileSet.AllowToPlace)
                continue;

            AddButton("btn" + brush.TileSet.SetName, brush.FirstTileIndex, brush.TileSet.TranslatedName, brush);
        }
    }

    private void DdBrushSize_SelectedIndexChanged(object sender, EventArgs e)
    {
        editorState.BrushSize = editorConfig.BrushSizes[ddBrushSize.SelectedIndex];
    }

    private void ChkAutoLat_CheckedChanged(object sender, EventArgs e)
    {
        editorState.AutoLATEnabled = chkAutoLAT.Checked;
    }

    private void ChkOnlyPaintOnClearGround_CheckedChanged(object sender, EventArgs e)
    {
        editorState.OnlyPaintOnClearGround = chkOnlyPaintOnClearGround.Checked;
    }

    private void ChkDrawMapWideOverlay_CheckedChanged(object sender, EventArgs e)
    {
        editorState.DrawMapWideOverlay = chkDrawMapWideOverlay.Checked;
    }

    private void PreviousBrushSize_Triggered(object sender, EventArgs e)
    {
        if (ddBrushSize.SelectedIndex < 1)
            return;

        ddBrushSize.SelectedIndex--;
    }

    private void NextBrushSize_Triggered(object sender, EventArgs e)
    {
        if (ddBrushSize.SelectedIndex >= ddBrushSize.Items.Count - 1)
            return;

        ddBrushSize.SelectedIndex++;
    }

    private void ToggleAutoLAT_Triggered(object sender, EventArgs e)
    {
        chkAutoLAT.Checked = !chkAutoLAT.Checked;
    }

    private void ToggleOnlyPaintOnClear_Triggered(object sender, EventArgs e)
    {
        chkOnlyPaintOnClearGround.Checked = !chkOnlyPaintOnClearGround.Checked;
    }
}
