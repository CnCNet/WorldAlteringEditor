using MapEditorLibrary;
using MapEditorLibrary.Misc;
using MapEditorLibrary.Models;
using MapEditorLibrary.Mutations;
using MapEditorMCP;
using Microsoft.Xna.Framework;
using Rampastring.Tools;
using Rampastring.XNAUI;
using Rampastring.XNAUI.Windowing;
using Rampastring.XNAUI.XNAControls;
using System;
using System.IO;
using System.Linq;
using TSMapEditor.Misc;
using TSMapEditor.Rendering;
using TSMapEditor.Settings;
using TSMapEditor.UI.Controls;
using TSMapEditor.UI.CursorActions;
using TSMapEditor.UI.Notifications;
using TSMapEditor.UI.Sidebar;
using TSMapEditor.UI.TopBar;
using TSMapEditor.UI.Windows;
using TSMapEditor.UI.Windows.MainMenuWindows;

namespace TSMapEditor.UI;

public class CustomUISettings : UISettings
{
    public CustomUISettings()
    {
        CheckBoxCheckedTexture = AssetLoader.LoadUITexture("checkBoxChecked.png");
        CheckBoxClearTexture = AssetLoader.LoadUITexture("checkBoxClear.png");
        CheckBoxDisabledCheckedTexture = AssetLoader.LoadUITexture("checkBoxCheckedD.png");
        CheckBoxDisabledClearTexture = AssetLoader.LoadUITexture("checkBoxClearD.png");
        PanelBackgroundColor = new Color(128, 128, 128, 255);
        PanelBorderColor = new Color(128, 128, 128, 255);
        DefaultAlphaRate = 1.0f; // ScrollBar textures need instant animations
        ListBoxDefaultItemHeight = 18;
    }

    public Color ListBoxBackgroundColor { get; set; } = new Color(0, 0, 0, 128);
    public Color ButtonMainBackgroundColor { get; set; } = new Color(0, 0, 0, 196);
    public Color ButtonSecondaryBackgroundColor { get; set; } = new Color(0, 0, 0, 255);
    public Color ButtonTertiaryBackgroundColor { get; set; } = Color.White;
    public Color ButtonHoverMainBackgroundColor { get; set; } = new Color(128, 128, 128, 196);
    public Color ButtonHoverSecondaryBackgroundColor { get; set; } = new Color(128, 128, 128, 255);
    public Color ButtonHoverTertiaryBackgroundColor { get; set; } = Color.White;
    public Color WindowGlassTint { get; set; } = new Color(8, 12, 18, 180);
    public float WindowBlurRadius { get; set; } = 8.0f;
    public float WindowGlassBackdropSaturation { get; set; } = 0.85f;
    public float WindowGlassNoiseStrength { get; set; } = 0.010f;
    public Color WindowGlassReflectionColor { get; set; } = new Color(205, 225, 255);
    public float WindowGlassReflectionIntensity { get; set; } = 0.18f;
    public Color WindowShadowColor { get; set; } = new Color(0, 0, 0, 170);
    public float WindowShadowBlurRadius { get; set; } = 18.0f;
    public float WindowShadowSpread { get; set; } = 1.0f;
    public float WindowShadowOffsetX { get; set; } = 0.0f;
    public float WindowShadowOffsetY { get; set; } = 5.0f;
    public float WindowInactiveShadowStrength { get; set; } = 0.25f;
}

class UIManager : XNAControl, IWindowParentControl, IMapSaveHandler
{
    public UIManager(WindowManager windowManager, Map map, TheaterGraphics theaterGraphics,
        EditorGraphics editorGraphics) : base(windowManager)
    {
        DrawMode = ControlDrawMode.UNIQUE_RENDER_TARGET;
        this.map = map;
        this.theaterGraphics = theaterGraphics;
        this.editorGraphics = editorGraphics;
        InputPassthrough = true;
    }

    public event EventHandler RenderResolutionChanged;

    private static bool InitialDisplayModeSet = false;

    private Map map;
    private TheaterGraphics theaterGraphics;
    private EditorGraphics editorGraphics;

    private MapUI mapUI;
    private TileSelector tileSelector;
    private OverlayFrameSelector overlayFrameSelector;
    private EditorSidebar editorSidebar;
    private TopBarMenu topBarMenu;

    private EditorState editorState;
    private TileInfoDisplay tileInfoDisplay;

    private PlaceTerrainCursorAction placeTerrainCursorAction;
    private ChangeTechnoOwnerAction changeTechnoOwnerAction;
    private PlaceWaypointCursorAction placeWaypointCursorAction;
    private OverlayPlacementAction overlayPlacementAction;
    private CopyRectangularTerrainCursorAction copyRectangularTerrainCursorAction;
    private CopyCustomShapedTerrainCursorAction copyCustomShapedTerrainCursorAction;
    private PasteTerrainCursorAction pasteTerrainCursorAction;

    private WindowController windowController;

    private MutationManager mutationManager;
    private MCPServer mcpServer;
    private bool isSavingForMcp;

    private NotificationManager notificationManager;

    private bool mapLoadDialogDrawn;
    private string loadMapFilePath;
    private CreateNewMapEventArgs newMapInfo;
    private DarkeningPanel mapLoadDarkeningPanel;

    private AutosaveTimer autosaveTimer;
    private MapFileWatcher mapFileWatcher;

    public void SetAutoUpdateChildOrder(bool value) => AutoUpdateChildOrder = value;

    public INotificationManager NotificationManager => notificationManager;

    public override void Initialize()
    {
        Name = nameof(UIManager);

        // We should be the first control to subscribe to this event
        WindowManager.WindowSizeChangedByUser += WindowManager_WindowSizeChangedByUser;
        WindowManager.RenderResolutionChanged += WindowManager_RenderResolutionChanged;

        InitTheme();

        // Keyboard must be initialized before any other controls so it's properly usable
        InitKeyboard();

        windowController = new WindowController(this);
        editorState = new EditorState();
        editorState.BrushSize = map.EditorConfig.BrushSizes[0];
        mutationManager = new MutationManager();

        InitMapUI();

        placeTerrainCursorAction = new PlaceTerrainCursorAction(mapUI);
        placeWaypointCursorAction = new PlaceWaypointCursorAction(mapUI);
        changeTechnoOwnerAction = new ChangeTechnoOwnerAction(mapUI);
        editorState.ObjectOwnerChanged += (s, e) => editorState.CursorAction = changeTechnoOwnerAction;

        overlayPlacementAction = new OverlayPlacementAction(mapUI);

        editorSidebar = new EditorSidebar(WindowManager, editorState, map, theaterGraphics, mapUI, overlayPlacementAction);
        editorSidebar.Width = UserSettings.Instance.SidebarWidth.GetValue();
        editorSidebar.Y = Constants.UITopBarMenuHeight;
        editorSidebar.Height = WindowManager.RenderResolutionY - editorSidebar.Y;
        AddChild(editorSidebar);

        tileInfoDisplay = new TileInfoDisplay(WindowManager, map, theaterGraphics, editorState);
        AddChild(tileInfoDisplay);
        tileInfoDisplay.X = Width - tileInfoDisplay.Width;
        mapUI.TileInfoDisplay = tileInfoDisplay;

        InitNotificationManager();
        windowController.Initialize(map, editorState, notificationManager, mapUI, RestartMCPServer, ApplyDisplaySettings);

        topBarMenu = new TopBarMenu(WindowManager, mutationManager, mapUI, map, windowController);
        topBarMenu.Width = editorSidebar.Width;
        topBarMenu.OnFileSelected += OpenMapWindow_OnFileSelected;
        topBarMenu.MapWideOverlayLoadRequested += TopBarMenu_MapWideOverlayLoadRequested;
        AddChild(topBarMenu);
        if (topBarMenu.Width != editorSidebar.Width)
        {
            editorSidebar.Width = topBarMenu.Width;
        }

        tileSelector = new TileSelector(WindowManager, map, theaterGraphics, placeTerrainCursorAction, editorState);
        tileSelector.X = editorSidebar.Right;
        tileSelector.Width = WindowManager.RenderResolutionX - tileSelector.X;
        tileSelector.Height = 300;
        tileSelector.Y = WindowManager.RenderResolutionY - tileSelector.Height;
        AddChild(tileSelector);
        tileSelector.TileDisplay.SelectedTileChanged += TileDisplay_SelectedTileChanged;
        tileSelector.ClientRectangleUpdated += UpdateTileAndOverlaySelectorArea;

        overlayFrameSelector = new OverlayFrameSelector(WindowManager, theaterGraphics, editorState);
        overlayFrameSelector.X = editorSidebar.Right;
        overlayFrameSelector.Width = tileSelector.Width;
        overlayFrameSelector.Height = tileSelector.Height;
        overlayFrameSelector.Y = tileSelector.Y;
        AddChild(overlayFrameSelector);
        overlayFrameSelector.SelectedFrameChanged += OverlayFrameSelector_SelectedFrameChanged;
        overlayFrameSelector.ClientRectangleUpdated += UpdateTileAndOverlaySelectorArea;
        overlayFrameSelector.Disable();

        var editorControlsPanel = new EditorControlsPanel(WindowManager, map, theaterGraphics,
            map.EditorConfig, editorState, windowController, placeTerrainCursorAction, placeWaypointCursorAction, mapUI);
        editorControlsPanel.X = topBarMenu.Right;
        AddChild(editorControlsPanel);

        AddChild(notificationManager);

        base.Initialize();

        placeWaypointCursorAction.PlaceWaypointWindow = windowController.PlaceWaypointWindow;

        editorState.CursorActionChanged += EditorState_CursorActionChanged;
        overlayPlacementAction.OverlayTypeChanged += OverlayPlacementAction_OverlayTypeChanged;

        copyRectangularTerrainCursorAction = new CopyRectangularTerrainCursorAction(mapUI);
        copyCustomShapedTerrainCursorAction = new CopyCustomShapedTerrainCursorAction(mapUI);
        pasteTerrainCursorAction = new PasteTerrainCursorAction(mapUI, Keyboard);

        InitAutoSaveAndSaveNotifications();

        mapFileWatcher = new MapFileWatcher(map);

        windowController.OpenMapWindow.OnFileSelected += OpenMapWindow_OnFileSelected;
        windowController.CreateNewMapWindow.OnCreateNewMap += CreateNewMapWindow_OnCreateNewMap;
        topBarMenu.InputFileReloadRequested += TopBarMenu_InputFileReloadRequested;

        // Try to select "Neutral" as default house
        editorState.ObjectOwner = map.GetHouses().Find(h => h.ININame == "Neutral");
        if (editorState.ObjectOwner == null && map.GetHouses().Count > 0)
            editorState.ObjectOwner = map.GetHouses()[0];
        editorState.CursorAction = null;

        Alpha = 0f;

        RefreshWindowTitle();

        // This makes the exit process technically faster, but the editor stays longer on the
        // screen so practically increases exit time from the user's perspective
        // WindowManager.GameClosing += (s, e) => ClearResources();
        WindowManager.SetMaximizeBox(true);
        WindowManager.GameClosing += WindowManager_GameClosing;
        KeyboardCommands.Instance.ToggleFullscreen.Triggered += ToggleFullscreen_Triggered;

        SetInitialDisplayMode();
        StartMCPServer();
    }

    private void StartMCPServer()
    {
        if (!UserSettings.Instance.EnableMCP)
        {
            Logger.Log("Skipping starting of MCP server because the MCP server is disabled by user preference.");
            return;
        }

        try
        {
            mcpServer = new MCPServer(WindowManager, map, mutationManager, mapUI.MutationTarget, mapUI, mapUI, this, UserSettings.Instance.MCPServerPort);
            mcpServer.StartAsync().GetAwaiter().GetResult();
            Logger.Log($"MCP server listening at {mcpServer.ServerURL}{MCPServer.MCPPath}");
        }
        catch (Exception ex)
        {
            Logger.Log("Failed to start the MCP server. Returned error: " + ex.Message);
            AddCallback(() => EditorMessageBox.Show(WindowManager, Translate(this, "FailedToLaunchMCPServer.Header", "Failed to launch MCP server"), 
                string.Format(Translate(this, "FailedToLaunchMCPServer.Description", "Failed to launch MCP server. Returned error was: \"{0}\"." + Environment.NewLine + Environment.NewLine + "MCP server functionality will be unavailable in this session."), ex.Message),
                MessageBoxButtons.OK));
            StopMCPServer();
        }
    }

    private void StopMCPServer()
    {
        if (mcpServer == null)
            return;

        try
        {
            mcpServer.Dispose();
        }
        catch (Exception ex)
        {
            Logger.Log("Failed to stop the MCP server cleanly. Returned error: " + ex.Message);
        }

        mcpServer = null;
    }

    private bool displayModeChangePending;

    private void PerformPendingDisplayModeChange()
    {
        displayModeChangePending = false;

        bool wantBorderless = UserSettings.Instance.FullscreenWindowed;
        if (wantBorderless == Game.Window.IsBorderless)
            return;

        ToggleFullscreen_Triggered(this, EventArgs.Empty);

        // The native cursor is lost when the window mode and graphics device change, so restore it.
        string cursorPath = System.IO.Path.Combine(Environment.CurrentDirectory, "Content", "cursor.cur");
        if (System.IO.File.Exists(cursorPath))
            WindowManager.Cursor.LoadNativeCursor(cursorPath);
        Game.IsMouseVisible = true;
    }

    private void ApplyDisplaySettings()
    {
        // Switching the window mode from inside a button click handler is unreliable,
        // so only request it here and perform the switch on the next update.
        bool wantBorderless = UserSettings.Instance.FullscreenWindowed;
        if (wantBorderless != Game.Window.IsBorderless)
            displayModeChangePending = true;
    }

    private void RestartMCPServer()
    {
        StopMCPServer();
        StartMCPServer();
    }

    private void SetInitialDisplayMode()
    {
        if (InitialDisplayModeSet)
            return;

        InitialDisplayModeSet = true;

        Game.Window.AllowUserResizing = true;
        var form = (System.Windows.Forms.Form)System.Windows.Forms.Form.FromHandle(Game.Window.Handle);

        var screen = System.Windows.Forms.Screen.FromHandle(Game.Window.Handle);
        int width = screen.Bounds.Width - 300;
        int height = screen.Bounds.Height - 200;
        bool borderless = UserSettings.Instance.FullscreenWindowed;
        if (borderless)
        {
            width = screen.Bounds.Width;
            height = screen.Bounds.Height;
        }

        WindowManager.InitGraphicsMode(width, height, borderless);
        RefreshRenderResolution();
        WindowManager.CenterOnScreen();
        WindowManager.SetBorderlessMode(borderless);

        if (borderless)
        {
            // Make sure the borderless window sits exactly on the screen it was created on.
            form.WindowState = System.Windows.Forms.FormWindowState.Normal;
            form.Location = screen.Bounds.Location;
        }

        foreach (var child in Children)
        {
            ProcessChildrenForInitialDisplayMode(child);
        }
    }

    private void ProcessChildrenForInitialDisplayMode(XNAControl control)
    {
        if (control is DarkeningPanel darkeningPanel)
        {
            darkeningPanel.SetPositionAndSize();
        }

        if (control is INItializableWindow initializableWindow)
        {
            initializableWindow.RefreshLayout();

            if (initializableWindow.CenterByDefault)
                initializableWindow.CenterOnParent();
        }

        foreach (var child in control.Children)
            ProcessChildrenForInitialDisplayMode(child);
    }

    private void ToggleFullscreen_Triggered(object sender, EventArgs e)
    {
        if (Game.Window.IsBorderless)
        {
            const int MarginX = 100;
            const int MarginY = 200;
            WindowManager.SetBorderlessMode(false);
            Game.Window.AllowUserResizing = true;
            WindowManager.InitGraphicsMode(WindowManager.WindowWidth - MarginX, WindowManager.WindowHeight - MarginY, false);
            WindowManager_WindowSizeChangedByUser(this, EventArgs.Empty);
            WindowManager.CenterOnScreen();
        }
        else
        {
#if WINDOWS
            // Hack to prevent Windows or MG from weirdly assigning our window off-screen
            // upon switching to fullscreen mode if our window happens to be maximized
            System.Windows.Forms.Form form = (System.Windows.Forms.Form)System.Windows.Forms.Control.FromHandle(Game.Window.Handle);
            form.WindowState = System.Windows.Forms.FormWindowState.Normal;

            WindowManager.SetBorderlessMode(true);
            Game.Window.AllowUserResizing = false;
            var screen = System.Windows.Forms.Screen.FromHandle(Game.Window.Handle);
            WindowManager.InitGraphicsMode(screen.Bounds.Width, screen.Bounds.Height, true);
            WindowManager_WindowSizeChangedByUser(this, EventArgs.Empty);
            WindowManager.CenterOnScreen();
            form.Location = screen.Bounds.Location;
#endif
        }
    }

    private void WindowManager_RenderResolutionChanged(object sender, EventArgs e)
    {
        Width = WindowManager.RenderResolutionX;
        Height = WindowManager.RenderResolutionY;
    }

    private void RefreshRenderResolution()
    {
        if (Game.Window.ClientBounds.Width == 0 || Game.Window.ClientBounds.Height == 0)
            return;

        int newRenderWidth = (int)(Game.Window.ClientBounds.Width / UserSettings.Instance.RenderScale);
        int newRenderHeight = (int)(Game.Window.ClientBounds.Height / UserSettings.Instance.RenderScale);

        if (newRenderWidth != WindowManager.RenderResolutionX || newRenderHeight != WindowManager.RenderResolutionY)
        {
            WindowManager.SetRenderResolution(newRenderWidth, newRenderHeight);
            // Done by event-handling code in WindowManager_RenderResolutionChanged
            // Width = WindowManager.RenderResolutionX;
            // Height = WindowManager.RenderResolutionY;
            RenderResolutionChanged?.Invoke(this, EventArgs.Empty);

            Parser.Instance.RefreshResolutionConstants(WindowManager);
            SetNotificationManagerSizeAndPosition();
        }
    }

    private void WindowManager_WindowSizeChangedByUser(object sender, EventArgs e)
    {
        RefreshRenderResolution();
    }

    private void WindowManager_GameClosing(object sender, EventArgs e)
    {
        StopMCPServer();
        mapFileWatcher.StopWatching();
        TranslatorSetup.DumpMissingValues();
    }

    private void InitTheme()
    {
        bool boldFont = UserSettings.Instance.UseBoldFont;
        if (boldFont)
        {
            Renderer.GetFontList()[0] = Renderer.GetFontList()[1];
        }

        UISettings.ActiveSettings = EditorThemes.Themes[UserSettings.Instance.Theme];

        Width = WindowManager.RenderResolutionX;
        Height = WindowManager.RenderResolutionY;
    }

    private void InitKeyboard()
    {
        Keyboard.OnKeyDown += Keyboard_OnKeyDown;

        KeyboardCommands.Instance = new KeyboardCommands();
        KeyboardCommands.Instance.Undo.Triggered += UndoAction;
        KeyboardCommands.Instance.Redo.Triggered += RedoAction;
        KeyboardCommands.Instance.Copy.Triggered += CopyRectanglularAreaAction;
        KeyboardCommands.Instance.CopyCustomShape.Triggered += CopyCustomShapedAreaAction;
        KeyboardCommands.Instance.Paste.Triggered += PasteAction;

        KeyboardCommands.Instance.ReadFromSettings();
    }

    private void ClearKeyboard()
    {
        Keyboard.OnKeyDown -= Keyboard_OnKeyDown;
        KeyboardCommands.Instance.ClearCommandSubscriptions();
    }

    private void InitMapUI()
    {
        mapUI = new MapUI(WindowManager, map, theaterGraphics, editorGraphics, editorState, mutationManager, windowController);
        AddChild(mapUI);
    }

    private void InitNotificationManager()
    {
        notificationManager = new NotificationManager(WindowManager);
        SetNotificationManagerSizeAndPosition();
    }

    private void SetNotificationManagerSizeAndPosition()
    {
        if (notificationManager == null)
            return;

        notificationManager.X = editorSidebar.X + Constants.UIEmptySideSpace;
        notificationManager.Width = WindowManager.RenderResolutionX - (notificationManager.X * 2);
        notificationManager.Y = 100;
    }

    private void InitAutoSaveAndSaveNotifications()
    {
        autosaveTimer = new AutosaveTimer(map);

        map.MapManuallySaved += (s, e) =>
        {
            RefreshWindowTitle();

            if (isSavingForMcp)
            {
                // The agent receives the issue list in the tool result. Never block the user with a dialog
                // for a save they did not perform themselves.
                notificationManager.AddNotification(Translate(this, "MapSavedByMCP", "Map saved by an MCP agent."));
                return;
            }

            notificationManager.AddNotification(Translate(this, "MapSaved", "Map saved."));
            CheckForIssuesAfterManualSave(s, e);
        };

        mutationManager.MutationDiscarded += (s, e) =>
        {
            Logger.Log($"Discarded history entry \"{e.Mutation.GetDisplayString()}\" while {(e.IsUndo ? "undoing" : "redoing")}: {e.Reason}");
            notificationManager.AddNotification(string.Format(
                e.IsUndo ? Translate(this, "MutationDiscardedOnUndo", "Could not undo \"{0}\" safely, so it was removed from the undo history. {1}")
                         : Translate(this, "MutationDiscardedOnRedo", "Could not redo \"{0}\" safely, so it was removed from the redo history. {1}"),
                e.Mutation.GetDisplayString(), e.Reason));
        };

        map.MapAutoSaved += (s, e) => notificationManager.AddNotification(Translate(this, "MapAutoSaved", "Map auto-saved."));
        map.MapSaveFailed += (s, e) => notificationManager.AddNotification(Translate(this, "MapSaveFailed", "Saving map failed! Please see the log file for details."));
    }

    private void RefreshWindowTitle()
    {
        string baseTitle = "C&C World-Altering Editor (WAE) - {0}";
        string mapPath = string.IsNullOrWhiteSpace(map.LoadedINI.FilePath) ? Translate(this, "NewMap", "New map") : map.LoadedINI.FilePath;

        Game.Window.Title = string.Format(baseTitle, mapPath);
    }

    public EditorMapSaveResult SaveMap(string filePath, bool overwrite)
    {
        string currentPath = map.LoadedINI.FilePath;
        string targetPath;

        try
        {
            targetPath = filePath == null ? currentPath : Path.GetFullPath(filePath);
        }
        catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
        {
            return new EditorMapSaveResult { Saved = false, Error = "Invalid file path: " + ex.Message };
        }

        if (string.IsNullOrWhiteSpace(targetPath))
        {
            return new EditorMapSaveResult
            {
                Saved = false,
                Error = "This map has never been saved, so it has no file yet. Ask the user where to save it and pass filePath."
            };
        }

        bool isNewPath = string.IsNullOrWhiteSpace(currentPath) ||
            !string.Equals(Path.GetFullPath(currentPath), targetPath, StringComparison.OrdinalIgnoreCase);

        if (isNewPath && File.Exists(targetPath) && !overwrite)
        {
            return new EditorMapSaveResult
            {
                Saved = false,
                FilePath = targetPath,
                Error = $"A different file already exists at {targetPath}. Ask the user before replacing it, then pass overwrite: true."
            };
        }

        string directory = Path.GetDirectoryName(targetPath);
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
        {
            return new EditorMapSaveResult { Saved = false, FilePath = targetPath, Error = $"The directory {directory} does not exist." };
        }

        Exception saveFailure = null;
        void OnSaveFailed(object sender, EventArgs e) => saveFailure = sender as Exception ?? new IOException("Saving the map failed.");

        map.MapSaveFailed += OnSaveFailed;
        isSavingForMcp = true;
        map.LoadedINI.FilePath = targetPath;

        try
        {
            map.Save();
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            saveFailure = ex;
        }
        finally
        {
            isSavingForMcp = false;
            map.MapSaveFailed -= OnSaveFailed;
        }

        if (saveFailure != null)
        {
            map.LoadedINI.FilePath = currentPath;
            RefreshWindowTitle();
            Logger.Log("MCP map save failed: " + saveFailure.Message);
            return new EditorMapSaveResult
            {
                Saved = false,
                FilePath = targetPath,
                Error = "Failed to write the map file. Make sure WAE has write access to the path. Returned error: " + saveFailure.Message
            };
        }

        if (isNewPath && UserSettings.Instance.LastScenarioPath.GetValue() != targetPath)
        {
            UserSettings.Instance.RecentFiles.PutEntry(targetPath);
            UserSettings.Instance.LastScenarioPath.UserDefinedValue = targetPath;
            _ = UserSettings.Instance.SaveSettingsAsync();
        }

        return new EditorMapSaveResult
        {
            Saved = true,
            FilePath = targetPath,
            SavedToNewPath = isNewPath,
            Issues = map.CheckForIssues()
        };
    }

    private void CheckForIssuesAfterManualSave(object sender, EventArgs e)
    {
        var issues = map.CheckForIssues();

        if (issues.Count > 0)
        {
            Logger.Log("List of map issues:" + Environment.NewLine + string.Join(Environment.NewLine, issues));

            if (issues.Count > 10)
                issues = issues.Take(10).ToList();

            var newline = Environment.NewLine;

            string issuesString = string.Join(newline + newline, issues);

            EditorMessageBox.Show(WindowManager, 
                Translate(this, "IssuesFound.Title", "Issues Found"),
                string.Format(Translate(this, "IssuesFound.Description", 
                    "The map has been saved, but one or more issues have been found in the map. Please consider resolving them." +
                    newline + newline +
                    "{0}"), issuesString),
                MessageBoxButtons.OK);
        }
    }

    private void CreateNewMapWindow_OnCreateNewMap(object sender, CreateNewMapEventArgs e)
    {
        StartLoadingMap(null, e);
    }

    private void OpenMapWindow_OnFileSelected(object sender, FileSelectedEventArgs e)
    {
        StartLoadingMap(e.FilePath);
    }

    private void TopBarMenu_MapWideOverlayLoadRequested(object sender, EventArgs e)
    {
        mapUI.MapWideOverlay.LoadMapWideOverlay(GraphicsDevice);
        editorState.MapWideOverlayExists = mapUI.MapWideOverlay.HasTexture;
        if (editorState.MapWideOverlayExists)
            editorState.DrawMapWideOverlay = true;
    }

    private void TopBarMenu_InputFileReloadRequested(object sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(map.LoadedINI.FilePath))
            return;

        StartLoadingMap(map.LoadedINI.FilePath);
    }

    private void StartLoadingMap(string filePath, CreateNewMapEventArgs newMapInfo = null)
    {
        if (mapLoadDarkeningPanel != null)
            return;

        loadMapFilePath = filePath;
        this.newMapInfo = newMapInfo;
        mapLoadDialogDrawn = false;

        var messageBox = new EditorMessageBox(WindowManager, 
            Translate(this, "Loading.Title", "Loading"),
            Translate(this, "Loading.Description", "Please wait, loading map..."),
            MessageBoxButtons.None);
        mapLoadDarkeningPanel = new DarkeningPanel(WindowManager);
        mapLoadDarkeningPanel.DrawOrder = int.MaxValue;
        mapLoadDarkeningPanel.UpdateOrder = int.MaxValue;
        AddChild(mapLoadDarkeningPanel);
        mapLoadDarkeningPanel.AddChild(messageBox);

        WindowManager.RequestRedraw();
    }

    private void LoadMap()
    {
        mapFileWatcher.StopWatching();

        bool createNew = loadMapFilePath == null;
        var mapSetup = new MapSetup();

        string error = mapSetup.InitializeMap(UserSettings.Instance.GameDirectory, createNew,
            loadMapFilePath,
            createNew ? newMapInfo : null,
            WindowManager);

        if (error != null)
        {
            EditorMessageBox.Show(WindowManager, 
               Translate(this, "LoadMapFailure.Title", "Failed to open map"),
               error,
               MessageBoxButtons.OK);

            RemoveChild(mapLoadDarkeningPanel);
            mapLoadDarkeningPanel.Kill();
            mapLoadDarkeningPanel = null;
            WindowManager.RequestRedraw();
            return;
        }

        if (!createNew)
        {
            UserSettings.Instance.LastScenarioPath.UserDefinedValue = loadMapFilePath;
            UserSettings.Instance.RecentFiles.PutEntry(loadMapFilePath);
            _ = UserSettings.Instance.SaveSettingsAsync();
        }

        ClearResources();
        WindowManager.RemoveControl(this);
        WindowManager.SelectedControl = null;
        GC.Collect();

        mapSetup.LoadTheaterGraphics(WindowManager);
    }

    private void ClearResources()
    {
        // We need to free memory of everything that we've ever created

        StopMCPServer();

        map.Rules.TutorialLines.ShutdownFSW();
        windowController.OpenMapWindow.OnFileSelected -= OpenMapWindow_OnFileSelected;
        windowController.CreateNewMapWindow.OnCreateNewMap -= CreateNewMapWindow_OnCreateNewMap;
        topBarMenu.InputFileReloadRequested -= TopBarMenu_InputFileReloadRequested;

        editorState.CursorActionChanged -= EditorState_CursorActionChanged;
        overlayPlacementAction.OverlayTypeChanged -= OverlayPlacementAction_OverlayTypeChanged;

        WindowManager.GameClosing -= WindowManager_GameClosing;
        WindowManager.WindowSizeChangedByUser -= WindowManager_WindowSizeChangedByUser;
        WindowManager.RenderResolutionChanged -= WindowManager_RenderResolutionChanged;
        KeyboardCommands.Instance.ToggleFullscreen.Triggered -= ToggleFullscreen_Triggered;

        Disable();

        Kill();

        ClearKeyboard();

        // TODO free up memory of textures created for controls - they should be mostly 
        // insignificant compared to the map textures though, so it shouldn't be too bad like this

        tileSelector = null;
        overlayFrameSelector = null;
        editorSidebar = null;

        map.Clear();
        map = null;

        windowController.Clear();
        windowController = null;

        theaterGraphics.DisposeAll();
        theaterGraphics = null;

        editorGraphics.DisposeAll();
        editorGraphics = null;

        mapUI.Clear();
    }

    private void OverlayPlacementAction_OverlayTypeChanged(object sender, EventArgs e)
    {
        if (overlayPlacementAction.OverlayType == null)
        {
            ShowTileSelector();
            return;
        }

        ShowOverlayFrameSelector();
        overlayFrameSelector.SetOverlayType(overlayPlacementAction.OverlayType);
        return;
    }

    private void EditorState_CursorActionChanged(object sender, EventArgs e)
    {
        if (editorState.CursorAction == null)
        {
            ShowTileSelector();
            return;
        }

        var overlayPlacementAction = editorState.CursorAction as OverlayPlacementAction;
        if (overlayPlacementAction == null || overlayPlacementAction.OverlayType == null)
        {
            ShowTileSelector();
            return;
        }

        ShowOverlayFrameSelector();
    }

    private void ShowTileSelector()
    {
        tileSelector.Enable();
        overlayFrameSelector.Disable();
    }

    private void ShowOverlayFrameSelector()
    {
        tileSelector.Disable();
        overlayFrameSelector.Enable();
    }

    private void UpdateTileAndOverlaySelectorArea(object sender, EventArgs e)
    {
        tileSelector.ClientRectangleUpdated -= UpdateTileAndOverlaySelectorArea;
        overlayFrameSelector.ClientRectangleUpdated -= UpdateTileAndOverlaySelectorArea;

        if (sender == tileSelector)
            overlayFrameSelector.ClientRectangle = tileSelector.ClientRectangle;
        else
            tileSelector.ClientRectangle = overlayFrameSelector.ClientRectangle;

        tileSelector.ClientRectangleUpdated += UpdateTileAndOverlaySelectorArea;
        overlayFrameSelector.ClientRectangleUpdated += UpdateTileAndOverlaySelectorArea;
    }

    private void Keyboard_OnKeyDown(object sender, Rampastring.XNAUI.Input.KeyPressEventArgs e)
    {
        if (!WindowManager.HasFocus)
            return;

        if (!IsActive)
            return;

        var selectedControl = WindowManager.SelectedControl;
        if (selectedControl != null)
        {
            if (selectedControl is XNATextBox || selectedControl is XNAListBox)
                return;
        }

        // Send the key for the map UI. If there is a cursor action active, this allows
        // the cursor action to handle input first.
        mapUI.HandleKeyDown(sender, e);
        if (e.Handled)
            return;

        // First, check for commands that match when all modifiers are fully considered
        // - for example, if there's two commands, one that is activated by pressing A,
        // and another that is activated by pressing Alt + A, DON'T match on the first
        // one if Alt is down
        foreach (var keyboardCommand in KeyboardCommands.Instance.Commands)
        {
            if (keyboardCommand.ForActionsOnly)
                continue;

            if (e.PressedKey == keyboardCommand.Key.Key)
            {
                // Key matches, check modifiers

                if (((keyboardCommand.Key.Modifiers & KeyboardModifiers.Alt) == KeyboardModifiers.Alt) != Keyboard.IsAltHeldDown())
                    continue;

                if (((keyboardCommand.Key.Modifiers & KeyboardModifiers.Ctrl) == KeyboardModifiers.Ctrl) != Keyboard.IsCtrlHeldDown())
                    continue;

                if (((keyboardCommand.Key.Modifiers & KeyboardModifiers.Shift)) == KeyboardModifiers.Shift != Keyboard.IsShiftHeldDown())
                    continue;

                // All keys match, perform the command!
                e.Handled = true;

                keyboardCommand.Action?.Invoke();
                keyboardCommand.DoTrigger();
                break;
            }
        }

        // If the key wasn't handled, check for modifierless keys and allow pressing
        // them even if a modifier key is down
        if (!e.Handled)
        {
            foreach (var keyboardCommand in KeyboardCommands.Instance.Commands)
            {
                if (keyboardCommand.ForActionsOnly)
                    continue;

                if (e.PressedKey == keyboardCommand.Key.Key)
                {
                    // Key matches, check modifiers

                    if (((keyboardCommand.Key.Modifiers & KeyboardModifiers.Alt) == KeyboardModifiers.Alt) && !Keyboard.IsAltHeldDown())
                        continue;

                    if (((keyboardCommand.Key.Modifiers & KeyboardModifiers.Ctrl) == KeyboardModifiers.Ctrl) && !Keyboard.IsCtrlHeldDown())
                        continue;

                    if (((keyboardCommand.Key.Modifiers & KeyboardModifiers.Shift)) == KeyboardModifiers.Shift && !Keyboard.IsShiftHeldDown())
                        continue;

                    // All keys match, perform the command!
                    e.Handled = true;

                    keyboardCommand.Action?.Invoke();
                    keyboardCommand.DoTrigger();
                    break;
                }
            }
        }
    }

    private void TileDisplay_SelectedTileChanged(object sender, EventArgs e)
    {
        mapUI.CursorAction = placeTerrainCursorAction;
        placeTerrainCursorAction.Tile = tileSelector.TileDisplay.SelectedTile;
        if (placeTerrainCursorAction.Tile != null)
        {
            // Check if this is a tile that is not benefical to place as larger than 1x1
            if (theaterGraphics.Theater.TileSets[placeTerrainCursorAction.Tile.TileSetId].Only1x1)
                editorState.BrushSize = map.EditorConfig.BrushSizes.Find(bs => bs.Height == 1 && bs.Width == 1);
        }
    }

    private void OverlayFrameSelector_SelectedFrameChanged(object sender, EventArgs e)
    {
        if (overlayFrameSelector.SelectedFrameIndex < 0)
            overlayPlacementAction.FrameIndex = null;
        else
            overlayPlacementAction.FrameIndex = overlayFrameSelector.SelectedFrameIndex;
    }

    private void UndoAction(object sender, EventArgs e) => mutationManager.Undo();

    private void RedoAction(object sender, EventArgs e) => mutationManager.Redo();

    private void CopyRectanglularAreaAction(object sender, EventArgs e)
    {
        copyRectangularTerrainCursorAction.StartCellCoords = null;
        ApplyCopyAction(copyRectangularTerrainCursorAction);
    }

    private void CopyCustomShapedAreaAction(object sender, EventArgs e)
    {
        ApplyCopyAction(copyCustomShapedTerrainCursorAction);
    }

    private void ApplyCopyAction(CopyTerrainCursorActionBase copyAction)
    {
        copyAction.EntryTypes = windowController.CopiedEntryTypesWindow.GetEnabledEntryTypes();
        mapUI.CursorAction = copyAction;
    }

    private void PasteAction(object sender, EventArgs e) => mapUI.CursorAction = pasteTerrainCursorAction;

    private void UpdateMapFileWatcher()
    {
        // We update the map file watcher here so we're not checking its status
        // "too often"; the file system watcher might give out multiple events
        // in case some application writes the file in multiple passes.

        // By checking the map file watcher here, we only check it once per frame.

        if (mapFileWatcher.ModifyEventDetected)
        {
            if (mapFileWatcher.HandleModifyEvent())
            {
                notificationManager.AddNotification(
                    Translate(this, "MapModifiedNotification", "The map file has been modified outside of the editor. The map's INI data has been reloaded." + Environment.NewLine + Environment.NewLine +
                    "If you made edits to visible map data (terrain, objects, overlay etc.) outside of the editor, you can" + Environment.NewLine +
                    "re-load the map to apply the effects. If you only made changes to other INI data, you can ignore this message."));
            }
        }
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        if (displayModeChangePending)
            PerformPendingDisplayModeChange();

        if (mapLoadDarkeningPanel != null)
        {
            if (mapLoadDialogDrawn)
            {
                mapLoadDialogDrawn = false;
                LoadMap();
            }
        }
        else
        {
            string error = autosaveTimer.Update(gameTime.ElapsedGameTime);
            if (error != null)
            {
                NotificationManager.AddNotification(string.Format(Translate(this, "MapAutoSaveFailure", 
                    "Failed to auto-save the map." + Environment.NewLine + Environment.NewLine + 
                        "Please make sure that you are not running the editor from a write-protected directory (such as Program Files)." + Environment.NewLine + Environment.NewLine + 
                        "Returned OS error: {0}"), error));
            }

            UpdateMapFileWatcher();
        }

        if (Alpha < 1.0f)
        {
            float previousAlpha = Alpha;
            Alpha += (float)gameTime.ElapsedGameTime.TotalSeconds;

            if (Alpha != previousAlpha)
                WindowManager.RequestRedraw();
        }
    }

    public override void Draw(GameTime gameTime)
    {
        base.Draw(gameTime);

        if (mapLoadDarkeningPanel is { Visible: true })
            mapLoadDialogDrawn = true;
    }
}
