using MapEditorLibrary.Models;
using Rampastring.XNAUI.Windowing;
using System;
using TSMapEditor.Rendering;
using TSMapEditor.UI.Controls;
using TSMapEditor.UI.CursorActions;
using TSMapEditor.UI.Notifications;
using TSMapEditor.UI.Sidebar;
using TSMapEditor.UI.Windows.MainMenuWindows;
using TSMapEditor.UI.Windows.TerrainGenerator;

namespace TSMapEditor.UI.Windows;

public class WindowController : XNAWindowController
{
    public event EventHandler Initialized;
    public event EventHandler RenderResolutionChanged;

    public BasicSectionConfigWindow BasicSectionConfigWindow { get; private set; }
    public TaskforcesWindow TaskForcesWindow { get; private set; }
    public ScriptsWindow ScriptsWindow { get; private set; }
    public TeamTypesWindow TeamTypesWindow { get; private set; }
    public TriggersWindow TriggersWindow { get; private set; }
    public TriggerGraphWindow TriggerGraphWindow { get; private set; }
    public TagsWindow TagsWindow { get; private set; }
    public AITriggersWindow AITriggersWindow { get; private set; }
    public PlaceWaypointWindow PlaceWaypointWindow { get; private set; }
    public LocalVariablesWindow LocalVariablesWindow { get; private set; }
    public StructureOptionsWindow StructureOptionsWindow { get; private set; }
    public VehicleOptionsWindow VehicleOptionsWindow { get; private set; }
    public InfantryOptionsWindow InfantryOptionsWindow { get; private set; }
    public AircraftOptionsWindow AircraftOptionsWindow { get; private set; }
    public HousesWindow HousesWindow { get; private set; }
    public SaveMapAsWindow SaveMapAsWindow { get; private set; }
    public CreateNewMapWindow CreateNewMapWindow { get; private set; }
    public OpenMapWindow OpenMapWindow { get; private set; }
    public AutoApplyImpassableOverlayWindow AutoApplyImpassableOverlayWindow { get; private set; }
    public TerrainGeneratorConfigWindow TerrainGeneratorConfigWindow { get; private set; }
    public MegamapWindow MinimapWindow { get; private set; }
    public CopiedEntryTypesWindow CopiedEntryTypesWindow { get; private set; }
    public LightingSettingsWindow LightingSettingsWindow { get; private set; }
    public ApplyINICodeWindow ApplyINICodeWindow { get; private set; }
    public RunScriptWindow RunScriptWindow { get; private set; }
    public HotkeyConfigurationWindow HotkeyConfigurationWindow { get; private set; }
    public MapSizeWindow MapSizeWindow { get; private set; }
    public ExpandMapWindow ExpandMapWindow { get; private set; }
    public ChangeHeightWindow ChangeHeightWindow { get; private set; }
    public FindWaypointWindow FindWaypointWindow { get; private set; }
    public ObjectListWindow ObjectListWindow { get; private set; }
    public DeletionModeConfigurationWindow DeletionModeConfigurationWindow { get; private set; }
    public MirroringWindow MirroringWindow { get; private set; }
    public RenderedObjectsConfigurationWindow RenderedObjectsConfigurationWindow { get; private set; }
    public ConfigureAlliesWindow ConfigureAlliesWindow { get; private set; }
    public MegamapGenerationOptionsWindow MegamapGenerationOptionsWindow { get; private set; }
    public HistoryWindow HistoryWindow { get; private set; }
    public AboutWindow AboutWindow { get; private set; }
    public SelectBridgeWindow SelectBridgeWindow { get; private set; }
    public SelectConnectedTileWindow SelectConnectedTileWindow { get; private set; }
    public PaintingWindow PaintingWindow { get; private set; }
    public QuickSearchWindow QuickSearchWindow { get; private set; }

    public WindowController(Rampastring.XNAUI.Windowing.IWindowParentControl windowParentControl) : base(windowParentControl)
    {
    }

    public void Initialize(Map map, EditorState editorState, NotificationManager notificationManager, ICursorActionTarget cursorActionTarget,
        EditorSidebar editorSidebar, TileSelector tileSelector)
    {
        BasicSectionConfigWindow = new BasicSectionConfigWindow(WindowParentControl.WindowManager, map);
        RegisterWindow(BasicSectionConfigWindow);

        Action<object> navigateToReference = target => NavigateToReference(target, map, cursorActionTarget, notificationManager);
        var referenceListWindow = new ReferenceListWindow(WindowParentControl.WindowManager, navigateToReference);
        RegisterWindow(referenceListWindow);

        TaskForcesWindow = new TaskforcesWindow(WindowParentControl.WindowManager, map, referenceListWindow);
        RegisterWindow(TaskForcesWindow);

        ScriptsWindow = new ScriptsWindow(WindowParentControl.WindowManager, map, editorState, notificationManager, cursorActionTarget, referenceListWindow);
        RegisterWindow(ScriptsWindow);

        TeamTypesWindow = new TeamTypesWindow(WindowParentControl.WindowManager, map, referenceListWindow);
        RegisterWindow(TeamTypesWindow);

        TriggersWindow = new TriggersWindow(WindowParentControl.WindowManager, map, editorState, cursorActionTarget, referenceListWindow, navigateToReference);
        RegisterWindow(TriggersWindow);

        TagsWindow = new TagsWindow(WindowParentControl.WindowManager, map);
        RegisterWindow(TagsWindow);

        AITriggersWindow = new AITriggersWindow(WindowParentControl.WindowManager, map, navigateToReference);
        RegisterWindow(AITriggersWindow);

        PlaceWaypointWindow = new PlaceWaypointWindow(WindowParentControl.WindowManager, map, cursorActionTarget.MutationManager, cursorActionTarget.MutationTarget);
        RegisterWindow(PlaceWaypointWindow);

        LocalVariablesWindow = new LocalVariablesWindow(WindowParentControl.WindowManager, map, referenceListWindow);
        RegisterWindow(LocalVariablesWindow);

        TriggerGraphWindow = new TriggerGraphWindow(WindowParentControl.WindowManager, map, referenceListWindow, navigateToReference);
        RegisterWindow(TriggerGraphWindow);

        StructureOptionsWindow = new StructureOptionsWindow(WindowParentControl.WindowManager, map, editorState);
        RegisterWindow(StructureOptionsWindow);

        VehicleOptionsWindow = new VehicleOptionsWindow(WindowParentControl.WindowManager, map, editorState, cursorActionTarget);
        RegisterWindow(VehicleOptionsWindow);

        InfantryOptionsWindow = new InfantryOptionsWindow(WindowParentControl.WindowManager, map, cursorActionTarget);
        RegisterWindow(InfantryOptionsWindow);

        AircraftOptionsWindow = new AircraftOptionsWindow(WindowParentControl.WindowManager, map, cursorActionTarget);
        RegisterWindow(AircraftOptionsWindow);

        HousesWindow = new HousesWindow(WindowParentControl.WindowManager, map);
        RegisterWindow(HousesWindow);

        SaveMapAsWindow = new SaveMapAsWindow(WindowParentControl.WindowManager, map);
        RegisterWindow(SaveMapAsWindow);

        CreateNewMapWindow = new CreateNewMapWindow(WindowParentControl.WindowManager);
        RegisterWindow(CreateNewMapWindow);

        OpenMapWindow = new OpenMapWindow(WindowParentControl.WindowManager);
        RegisterWindow(OpenMapWindow);

        AutoApplyImpassableOverlayWindow = new AutoApplyImpassableOverlayWindow(WindowParentControl.WindowManager, map, cursorActionTarget.MutationTarget);
        RegisterWindow(AutoApplyImpassableOverlayWindow);

        TerrainGeneratorConfigWindow = new TerrainGeneratorConfigWindow(WindowParentControl.WindowManager, map, editorSidebar);
        RegisterWindow(TerrainGeneratorConfigWindow);

        MinimapWindow = new MegamapWindow(WindowParentControl.WindowManager, cursorActionTarget, true);
        RegisterWindow(MinimapWindow);

        CopiedEntryTypesWindow = new CopiedEntryTypesWindow(WindowParentControl.WindowManager);
        RegisterWindow(CopiedEntryTypesWindow);

        LightingSettingsWindow = new LightingSettingsWindow(WindowParentControl.WindowManager, map, editorState);
        RegisterWindow(LightingSettingsWindow);

        ApplyINICodeWindow = new ApplyINICodeWindow(WindowParentControl.WindowManager, map);
        RegisterWindow(ApplyINICodeWindow);

        RunScriptWindow = new RunScriptWindow(WindowParentControl.WindowManager, new Scripts.ScriptDependencies(map, cursorActionTarget, editorState, WindowParentControl.WindowManager, this, map.FileManager));
        RegisterWindow(RunScriptWindow);

        HotkeyConfigurationWindow = new HotkeyConfigurationWindow(WindowParentControl.WindowManager);
        RegisterWindow(HotkeyConfigurationWindow);

        MapSizeWindow = new MapSizeWindow(WindowParentControl.WindowManager, map);
        RegisterWindow(MapSizeWindow);
        MapSizeWindow.OnResizeMapButtonClicked += MapSizeWindow_OnResizeMapButtonClicked;

        ExpandMapWindow = new ExpandMapWindow(WindowParentControl.WindowManager, map);
        RegisterWindow(ExpandMapWindow);

        ChangeHeightWindow = new ChangeHeightWindow(WindowParentControl.WindowManager, map);
        RegisterWindow(ChangeHeightWindow);

        FindWaypointWindow = new FindWaypointWindow(WindowParentControl.WindowManager, map, cursorActionTarget);
        RegisterWindow(FindWaypointWindow);

        ObjectListWindow = new ObjectListWindow(WindowParentControl.WindowManager, map, cursorActionTarget, navigateToReference);
        RegisterWindow(ObjectListWindow);

        DeletionModeConfigurationWindow = new DeletionModeConfigurationWindow(WindowParentControl.WindowManager, editorState);
        RegisterWindow(DeletionModeConfigurationWindow);

        MirroringWindow = new MirroringWindow(WindowParentControl.WindowManager, editorState, cursorActionTarget, notificationManager);
        RegisterWindow(MirroringWindow);

        RenderedObjectsConfigurationWindow = new RenderedObjectsConfigurationWindow(WindowParentControl.WindowManager, editorState);
        RegisterWindow(RenderedObjectsConfigurationWindow);

        ConfigureAlliesWindow = new ConfigureAlliesWindow(WindowParentControl.WindowManager, map);
        RegisterWindow(ConfigureAlliesWindow);

        MegamapGenerationOptionsWindow = new MegamapGenerationOptionsWindow(WindowParentControl.WindowManager);
        RegisterWindow(MegamapGenerationOptionsWindow);

        HistoryWindow = new HistoryWindow(WindowParentControl.WindowManager, cursorActionTarget.MutationManager);
        RegisterWindow(HistoryWindow);

        AboutWindow = new AboutWindow(WindowParentControl.WindowManager);
        RegisterWindow(AboutWindow);

        void PlaceBridge(BridgeType bridge) => editorState.CursorAction = new PlaceBridgeCursorAction(cursorActionTarget, bridge);

        SelectBridgeWindow = new SelectBridgeWindow(WindowParentControl.WindowManager, map);
        RegisterModalWindow(SelectBridgeWindow).Hidden += (s, e) =>
        {
            if (SelectBridgeWindow.SelectedObject != null)
                PlaceBridge(SelectBridgeWindow.SelectedObject);
        };

        SelectConnectedTileWindow = new SelectConnectedTileWindow(WindowParentControl.WindowManager, map);
        RegisterModalWindow(SelectConnectedTileWindow);

        PaintingWindow = new PaintingWindow(WindowParentControl.WindowManager, TerrainGeneratorConfigWindow);
        RegisterModalWindow(PaintingWindow);
        PaintingWindow.ObjectSelected += (s, e) =>
            editorState.CursorAction = new PaintGeneratedTerrainCursorAction(cursorActionTarget, PaintingWindow.SelectedObject);

        // Register Quick Search last so its panel appears above the other selectors.
        QuickSearchWindow = new QuickSearchWindow(WindowParentControl.WindowManager, map, editorSidebar, tileSelector, TerrainGeneratorConfigWindow,
            navigateToReference);
        QuickSearchWindow.BridgeSelected += (s, bridge) => PlaceBridge(bridge);
        RegisterModalWindow(QuickSearchWindow).LeftClick += (s, e) => QuickSearchWindow.Close();

        TeamTypesWindow.TaskForceOpened += TeamTypesWindow_TaskForceOpened;
        TeamTypesWindow.ScriptOpened += TeamTypesWindow_ScriptOpened;
        TeamTypesWindow.TagOpened += Window_TagOpened;
        StructureOptionsWindow.TagOpened += Window_TagOpened;
        VehicleOptionsWindow.TagOpened += Window_TagOpened;
        InfantryOptionsWindow.TagOpened += Window_TagOpened;
        AircraftOptionsWindow.TagOpened += Window_TagOpened;

        Initialized?.Invoke(this, EventArgs.Empty);

        WindowParentControl.RenderResolutionChanged += (s, e) => RenderResolutionChanged?.Invoke(this, EventArgs.Empty);
    }

    private DarkeningPanel RegisterModalWindow(EditorWindow window)
    {
        // RegisterWindow would attach the window directly to the editor. A modal window
        // belongs to its darkening panel, which stays above the regular windows.
        return DarkeningPanel.InitializeAndAddToParentControlWithChild(WindowParentControl.WindowManager, WindowParentControl.AddChild, window);
    }

    private void NavigateToReference(object target, Map map, IMapView mapView, NotificationManager notificationManager)
    {
        switch (target)
        {
            case Trigger trigger when map.Triggers.Contains(trigger):
                TriggersWindow.Open();
                TriggersWindow.SelectTrigger(trigger, reveal: true);
                break;

            case House house when map.Houses.Contains(house):
                HousesWindow.Open();
                HousesWindow.SelectHouse(house);
                break;

            case LocalVariable localVariable when map.LocalVariables.Contains(localVariable):
                LocalVariablesWindow.Open();
                LocalVariablesWindow.SelectLocalVariable(localVariable);
                break;

            case TeamType teamType when map.TeamTypes.Contains(teamType):
                TeamTypesWindow.Open();
                TeamTypesWindow.SelectTeamType(teamType, reveal: true);
                break;

            case TaskForce taskForce when map.TaskForces.Contains(taskForce):
                TaskForcesWindow.Open();
                TaskForcesWindow.SelectTaskForce(taskForce, reveal: true);
                break;

            case Script script when map.Scripts.Contains(script):
                ScriptsWindow.Open();
                ScriptsWindow.SelectScript(script, reveal: true);
                break;

            case AITriggerType aiTrigger when map.AITriggerTypes.Contains(aiTrigger):
                AITriggersWindow.Open();
                AITriggersWindow.SelectAITrigger(aiTrigger, reveal: true);
                break;

            case TechnoBase techno when map.GetTile(techno.Position)?.ContainsObject(techno) == true:
                mapView.Camera.CenterOnCell(techno.Position);
                break;

            case CellTag cellTag when map.GetTile(cellTag.Position)?.CellTag == cellTag:
                mapView.Camera.CenterOnCell(cellTag.Position);
                break;

            default:
                notificationManager.AddNotification(Translate(this, "ReferenceTargetMissing", "The referenced object no longer exists."));
                break;
        }
    }

    private void Window_TagOpened(object sender, TagEventArgs e)
    {
        if (e.Tag.Trigger == null)
        {
            EditorMessageBox.Show(WindowParentControl.WindowManager,
                Translate(this, "NoTriggerAttached.Title", "No trigger attached"),
                Translate(this, "NoTriggerAttached.Description", "The specified Tag has no attached Trigger!"),
                MessageBoxButtons.OK);

            return;
        }

        TriggersWindow.Open();
        TriggersWindow.SelectTrigger(e.Tag.Trigger, reveal: true);
    }

    private void MapSizeWindow_OnResizeMapButtonClicked(object sender, EventArgs e)
    {
        ExpandMapWindow.Open();
    }

    private void TeamTypesWindow_TaskForceOpened(object sender, TaskForceEventArgs e)
    {
        TaskForcesWindow.Open();
        TaskForcesWindow.SelectTaskForce(e.TaskForce, reveal: true);
    }

    private void TeamTypesWindow_ScriptOpened(object sender, ScriptEventArgs e)
    {
        ScriptsWindow.Open();
        ScriptsWindow.SelectScript(e.Script, reveal: true);
    }

    public override void Clear()
    {
        // The modals aren't cleared by this, but UIManager.Kill() recursively kills all child controls,
        // including the darkening panels and their modals, so we don't need to explicitly clear them.

        TeamTypesWindow.TaskForceOpened -= TeamTypesWindow_TaskForceOpened;
        TeamTypesWindow.ScriptOpened -= TeamTypesWindow_ScriptOpened;
        TeamTypesWindow.TagOpened -= Window_TagOpened;
        StructureOptionsWindow.TagOpened -= Window_TagOpened;
        VehicleOptionsWindow.TagOpened -= Window_TagOpened;
        InfantryOptionsWindow.TagOpened -= Window_TagOpened;
        MapSizeWindow.OnResizeMapButtonClicked -= MapSizeWindow_OnResizeMapButtonClicked;

        base.Clear();
    }
}
