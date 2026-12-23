using MapEditorLibrary;
using MapEditorLibrary.CCEngine;
using MapEditorLibrary.Models;
using Microsoft.Xna.Framework;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using System;
using System.Collections.Generic;
using System.Linq;
using TSMapEditor.Rendering;
using TSMapEditor.Settings;
using TSMapEditor.UI.Controls;
using TSMapEditor.UI.CursorActions;

namespace TSMapEditor.UI;

enum TileSetSortMode
{
    ID,
    Name
}

public class TileSelector : EditorWindow
{
    private const int ResizeDragThreshold = 30;

    public TileSelector(WindowManager windowManager, Map map, TheaterGraphics theaterGraphics,
        PlaceTerrainCursorAction placeTerrainCursorAction, EditorState editorState) : base(windowManager)
    {
        this.map = map;
        this.theaterGraphics = theaterGraphics;
        this.placeTerrainCursorAction = placeTerrainCursorAction;
        this.editorState = editorState;
        EnableDropShadow = false;
        AllowDragging = false;
        CenterByDefault = false;
        HandleResolutionChanges = false;
    }

    protected override void OnClientRectangleUpdated()
    {
        if (Initialized)
        {
            lbTileSetList.Height = Height - tbSearch.Bottom;
            lbTileSetList.Width = Constants.TileSetListWidth;
            TileDisplay.Height = Height;
            TileDisplay.Width = Width - Constants.TileSetListWidth;
        }

        base.OnClientRectangleUpdated();
    }

    private readonly Map map;
    private readonly TheaterGraphics theaterGraphics;
    private readonly PlaceTerrainCursorAction placeTerrainCursorAction;
    private readonly EditorState editorState;

    public TileDisplay TileDisplay { get; private set; }

    private SortButton btnSort;
    private EditorListBoxSearchTextBox tbSearch;
    private TileSetListBox lbTileSetList;
    private XNAContextMenu tileSetContextMenu;

    private TileSetSortMode _tileSetSortMode;
    private TileSetSortMode TileSetSortMode
    {
        get => _tileSetSortMode;
        set
        {
            _tileSetSortMode = value;
            RefreshTileSets();
        }
    }

    private bool isBeingDragged = false;
    private int previousMouseY;

    public override void Initialize()
    {
        Name = nameof(TileSelector);

        btnSort = new SortButton(WindowManager);
        btnSort.Name = nameof(btnSort);
        btnSort.X = Constants.TileSetListWidth - btnSort.Width;
        AddChild(btnSort);

        tbSearch = new EditorListBoxSearchTextBox(WindowManager);
        tbSearch.Name = nameof(tbSearch);
        tbSearch.Width = Constants.TileSetListWidth - btnSort.Width;
        tbSearch.Suggestion = Translate(this, "SearchTileSets", "Search TileSet...");
        AddChild(tbSearch);
        UIHelpers.AddSearchTipsBoxToControl(tbSearch);

        lbTileSetList = new TileSetListBox(WindowManager, theaterGraphics.Theater.TileSets.Count);
        lbTileSetList.Name = nameof(lbTileSetList);
        lbTileSetList.Y = tbSearch.Bottom;
        lbTileSetList.Height = Height - tbSearch.Bottom;
        lbTileSetList.Width = Constants.TileSetListWidth;
        lbTileSetList.AllowRightClickUnselect = false;
        lbTileSetList.SelectedIndexChanged += LbTileSetList_SelectedIndexChanged;
        AddChild(lbTileSetList);
        tbSearch.ListBox = lbTileSetList;

        TileDisplay = new TileDisplay(WindowManager, map, theaterGraphics, placeTerrainCursorAction, editorState);
        TileDisplay.Name = nameof(TileDisplay);
        TileDisplay.Height = Height;
        TileDisplay.Width = Width - Constants.TileSetListWidth;
        TileDisplay.X = Constants.TileSetListWidth;
        AddChild(TileDisplay);

        lbTileSetList.BackgroundTexture = TileDisplay.BackgroundTexture;
        lbTileSetList.PanelBackgroundDrawMode = TileDisplay.PanelBackgroundDrawMode;

        var sortContextMenu = new EditorContextMenu(WindowManager);
        sortContextMenu.Name = nameof(sortContextMenu);
        sortContextMenu.Width = 200;
        sortContextMenu.AddItem(Translate(this, "SortById", "Sort by ID"), () => TileSetSortMode = TileSetSortMode.ID);
        sortContextMenu.AddItem(Translate(this, "SortByName", "Sort by Name"), () => TileSetSortMode = TileSetSortMode.Name);
        AddChild(sortContextMenu);

        btnSort.LeftClick += (s, e) => sortContextMenu.Open(GetCursorPoint());

        tileSetContextMenu = new EditorContextMenu(WindowManager);
        tileSetContextMenu.Name = nameof(tileSetContextMenu);
        tileSetContextMenu.Width = 200;
        tileSetContextMenu.AddItem(Translate(this, "Pin", "Pin"),
            () => { lbTileSetList.SetTileSetAsFavourite((TileSet)lbTileSetList.SelectedItem.Tag); RefreshTileSets(); },
            null,
            () => lbTileSetList.SelectedItem != null && !lbTileSetList.IsTileSetFavourite((TileSet)lbTileSetList.SelectedItem.Tag));

        tileSetContextMenu.AddItem(Translate(this, "Unpin", "Unpin"),
            () => { lbTileSetList.ClearFavouriteStatus((TileSet)lbTileSetList.SelectedItem.Tag); RefreshTileSets(); },
            null,
            () => lbTileSetList.SelectedItem != null && lbTileSetList.IsTileSetFavourite((TileSet)lbTileSetList.SelectedItem.Tag));

        tileSetContextMenu.AddItem(Translate(this, "UnpinAll", "Unpin All"),
            () => { lbTileSetList.ClearAllFavourites(); RefreshTileSets(); });

        tileSetContextMenu.AddItem(Translate(this, "Unselect", "Unselect"), () => lbTileSetList.SelectedIndex = -1);
        AddChild(tileSetContextMenu);

        lbTileSetList.RightClick += LbTileSetList_RightClick;

        base.Initialize();

        LoadPinnedTileSets();
        RefreshTileSets();

        KeyboardCommands.Instance.NextTileSet.Action = NextTileSet;
        KeyboardCommands.Instance.PreviousTileSet.Action = PreviousTileSet;
        WindowManager.RenderResolutionChanged += WindowManager_RenderResolutionChanged;
    }

    private void LoadPinnedTileSets()
    {
        UserSettings.Instance.PinnedTileSets.DoForAllEntries(pinnedTileSetName =>
        {
            var tileSet = theaterGraphics.Theater.TileSets.Find(ts => ts.AllowToPlace && ts.SetName == pinnedTileSetName);
            if (tileSet != null)
            {
                lbTileSetList.SetTileSetAsFavourite(tileSet);
            }
        });
    }

    private void LbTileSetList_RightClick(object sender, EventArgs e)
    {
        lbTileSetList.SelectedIndex = lbTileSetList.HoveredIndex;

        if (lbTileSetList.SelectedItem != null)
            tileSetContextMenu.Open(GetCursorPoint());
    }

    private void WindowManager_RenderResolutionChanged(object sender, EventArgs e)
    {
        Width = WindowManager.RenderResolutionX - X;
        Y = WindowManager.RenderResolutionY - Height;
    }

    public override void Kill()
    {
        WindowManager.RenderResolutionChanged -= WindowManager_RenderResolutionChanged;
        base.Kill();
    }

    public IEnumerable<TileSet> TileSets => lbTileSetList.Items.Select(item => (TileSet)item.Tag);

    public void SelectTileSet(TileSet tileSet)
    {
        editorState.CursorAction = null;
        tbSearch.Text = tbSearch.Suggestion;
        lbTileSetList.SelectedIndex = lbTileSetList.Items.FindIndex(item => item.Tag == tileSet);
        lbTileSetList.TopIndex = lbTileSetList.SelectedIndex;

        if (lbTileSetList.IsScrolledToBottom())
            lbTileSetList.ScrollToBottom();
    }

    private void NextTileSet()
    {
        if (lbTileSetList.Items.Count == 0)
            return;

        if (lbTileSetList.SelectedItem == null)
            lbTileSetList.SelectedIndex = 0;

        if (lbTileSetList.SelectedIndex == lbTileSetList.Items.Count - 1)
            return;

        lbTileSetList.SelectedIndex++;
    }

    private void PreviousTileSet()
    {
        if (lbTileSetList.Items.Count == 0)
            return;

        if (lbTileSetList.SelectedItem == null)
            lbTileSetList.SelectedIndex = lbTileSetList.Items.Count - 1;

        if (lbTileSetList.SelectedIndex == 0)
            return;

        lbTileSetList.SelectedIndex--;
    }

    public override void OnMouseLeftDown(InputEventArgs inputEventArgs)
    {
        inputEventArgs.Handled = true;
        var cursorPoint = GetCursorPoint();

        if (!isBeingDragged && cursorPoint.Y > 0 && cursorPoint.Y < ResizeDragThreshold && Cursor.LeftDown)
        {
            isBeingDragged = true;
            previousMouseY = GetCursorPoint().Y;
        }

        base.OnMouseLeftDown(inputEventArgs);
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        if (isBeingDragged)
        {
            var cursorPoint = GetCursorPoint();

            if (cursorPoint.Y < previousMouseY)
            {
                int difference = previousMouseY - cursorPoint.Y;
                Y -= difference;
                Height += difference;

                if (Height > WindowManager.RenderResolutionY)
                {
                    Height = WindowManager.RenderResolutionY;
                    Y = 0;
                }
            }
            else if (cursorPoint.Y > previousMouseY)
            {
                int difference = cursorPoint.Y - previousMouseY;
                Y += difference;
                Height -= difference;

                if (Height <= 10)
                {
                    Height = 10;
                    Y = WindowManager.RenderResolutionY - ScaledHeight;
                }
            }

            previousMouseY = GetCursorPoint().Y;

            if (!Cursor.LeftDown)
            {
                isBeingDragged = false;
            }
        }
    }

    private void LbTileSetList_SelectedIndexChanged(object sender, EventArgs e)
    {
        TileSet tileSet = null;
        if (lbTileSetList.SelectedItem != null)
            tileSet = lbTileSetList.SelectedItem.Tag as TileSet;

        TileDisplay.SetTileSet(tileSet);

        // Unselect the listbox
        if (WindowManager.SelectedControl == lbTileSetList)
            WindowManager.SelectedControl = null;
    }

    private void RefreshTileSets()
    {
        lbTileSetList.Clear();
        IOrderedEnumerable<TileSet> sortedTileSets = theaterGraphics.Theater.TileSets.OrderBy(ts => !lbTileSetList.IsTileSetFavourite(ts));

        switch (TileSetSortMode)
        {
            case TileSetSortMode.ID:
                sortedTileSets = sortedTileSets.ThenBy(ts => ts.Index);
                break;
            case TileSetSortMode.Name:
                sortedTileSets = sortedTileSets.ThenBy(ts => ts.TranslatedName);
                break;
        }

        foreach (TileSet tileSet in sortedTileSets)
        {
            if (tileSet.NonMarbleMadness > -1)
                continue;

            if (tileSet.AllowToPlace && tileSet.LoadedTileCount > 0)
            {
                lbTileSetList.AddItem(new XNAListBoxItem()
                {
                    Text = tileSet.TranslatedName,
                    Tag = tileSet,
                    TextColor = tileSet.Color.HasValue ? tileSet.Color.Value : UISettings.ActiveSettings.AltColor
                });

                if (tileSet == TileDisplay.TileSet)
                {
                    lbTileSetList.SelectedIndexChanged -= LbTileSetList_SelectedIndexChanged;
                    lbTileSetList.SelectedIndex = lbTileSetList.Items.Count - 1;
                    lbTileSetList.SelectedIndexChanged += LbTileSetList_SelectedIndexChanged;
                }
            }
        }
    }

    public override void Draw(GameTime gameTime)
    {
        FillRectangle(new Rectangle(btnSort.Right, 0, Width, ResizeDragThreshold), new Color(0, 0, 0, 64));
        base.Draw(gameTime);
    }
}
