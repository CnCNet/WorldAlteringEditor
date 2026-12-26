using MapEditorLibrary;
using MapEditorLibrary.Models;
using Microsoft.Xna.Framework.Input;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using TSMapEditor.Rendering;
using TSMapEditor.UI.Controls;
using TSMapEditor.UI.CursorActions;

namespace TSMapEditor.UI.Sidebar;

public class EditorSidebar : EditorWindow
{
    public EditorSidebar(WindowManager windowManager, EditorState editorState, Map map,
        TheaterGraphics theaterGraphics, ICursorActionTarget cursorActionTarget,
        OverlayPlacementAction overlayPlacementAction) : base(windowManager)
    {
        this.editorState = editorState;
        this.map = map;
        this.theaterGraphics = theaterGraphics;
        this.cursorActionTarget = cursorActionTarget;
        this.overlayPlacementAction = overlayPlacementAction;
        EnableDropShadow = false;
        AllowDragging = false;
        CenterByDefault = false;
        HandleResolutionChanges = false;
    }

    private EditorState editorState;
    private Map map;
    private TheaterGraphics theaterGraphics;
    private OverlayPlacementAction overlayPlacementAction;

    private XNAListBox lbSelection;

    private XNAPanel[] modePanels;
    private XNAPanel activePanel;

    private ICursorActionTarget cursorActionTarget;

    static List<string> sidebarModeNames = new List<string>
    {
        Translate("EditorSidebar.SidebarModeNames.Buildings", "Buildings"),
        Translate("EditorSidebar.SidebarModeNames.Infantry", "Infantry"),
        Translate("EditorSidebar.SidebarModeNames.Vehicles", "Vehicles"),
        Translate("EditorSidebar.SidebarModeNames.Aircraft", "Aircraft"),
        Translate("EditorSidebar.SidebarModeNames.Naval", "Naval"),
        Translate("EditorSidebar.SidebarModeNames.TerrainObjects", "Terrain Objects"),
        Translate("EditorSidebar.SidebarModeNames.Overlays", "Overlays"),
        Translate("EditorSidebar.SidebarModeNames.Smudges", "Smudges")
    };

    public override void Initialize()
    {
        Name = nameof(EditorSidebar);

        lbSelection = new XNAListBox(WindowManager);
        lbSelection.Name = nameof(lbSelection);
        lbSelection.X = 0;
        lbSelection.Y = 0;
        lbSelection.Width = Width;
        lbSelection.FontIndex = Constants.UIBoldFont;

        Debug.Assert(sidebarModeNames.Count == (int)SidebarMode.SidebarModeCount);

        for (int i = 0; i < (int)SidebarMode.SidebarModeCount; i++)
        {
            SidebarMode sidebarMode = (SidebarMode)i;
            lbSelection.AddItem(new XNAListBoxItem() { Text = sidebarModeNames[i], Tag = sidebarMode });
        }

        lbSelection.Height = lbSelection.Items.Count * lbSelection.LineHeight + 5;
        AddChild(lbSelection);
        lbSelection.EnableScrollbar = false;

        var buildingListPanel = new BuildingListPanel(WindowManager, editorState, map, theaterGraphics, cursorActionTarget);
        buildingListPanel.Name = nameof(buildingListPanel);
        InitPanel(buildingListPanel);

        var infantryListPanel = new InfantryListPanel(WindowManager, editorState, map, theaterGraphics, cursorActionTarget);
        infantryListPanel.Name = nameof(infantryListPanel);
        InitPanel(infantryListPanel);

        var unitListPanel = new UnitListPanel(WindowManager, editorState, map, theaterGraphics, cursorActionTarget, false);
        unitListPanel.Name = nameof(unitListPanel);
        InitPanel(unitListPanel);

        var aircraftListPanel = new AircraftListPanel(WindowManager, editorState, map, theaterGraphics, cursorActionTarget);
        aircraftListPanel.Name = nameof(aircraftListPanel);
        InitPanel(aircraftListPanel);

        var navalUnitListPanel = new UnitListPanel(WindowManager, editorState, map, theaterGraphics, cursorActionTarget, true);
        navalUnitListPanel.Name = nameof(navalUnitListPanel);
        InitPanel(navalUnitListPanel);

        var terrainObjectListPanel = new TerrainObjectListPanel(WindowManager, editorState, map, theaterGraphics, cursorActionTarget);
        terrainObjectListPanel.Name = nameof(terrainObjectListPanel);
        InitPanel(terrainObjectListPanel);

        var overlayListPanel = new OverlayListPanel(WindowManager, editorState, map, theaterGraphics, cursorActionTarget, overlayPlacementAction);
        overlayListPanel.Name = nameof(overlayListPanel);
        InitPanel(overlayListPanel);

        var smudgeListPanel = new SmudgeListPanel(WindowManager, editorState, map, theaterGraphics, cursorActionTarget);
        smudgeListPanel.Name = nameof(smudgeListPanel);
        InitPanel(smudgeListPanel);

        modePanels = new XNAPanel[]
        {
            buildingListPanel,
            infantryListPanel,
            unitListPanel,
            aircraftListPanel,
            navalUnitListPanel,
            terrainObjectListPanel,
            overlayListPanel,
            smudgeListPanel
        };
        lbSelection.SelectedIndexChanged += LbSelection_SelectedIndexChanged;
        lbSelection.SelectedIndex = 0;

        base.Initialize();

        // This is less extensible than using events, but with events we'd have to store
        // the delegates to be able to unsubscribe from them later on.
        // Thus, this results in neater code.
        KeyboardCommands.Instance.BuildingMenu.Action = () => lbSelection.SelectedIndex = (int)SidebarMode.Buildings;
        KeyboardCommands.Instance.InfantryMenu.Action = () => lbSelection.SelectedIndex = (int)SidebarMode.Infantry;
        KeyboardCommands.Instance.VehicleMenu.Action = () => lbSelection.SelectedIndex = (int)SidebarMode.Vehicles;
        KeyboardCommands.Instance.AircraftMenu.Action = () => lbSelection.SelectedIndex = (int)SidebarMode.Aircraft;
        KeyboardCommands.Instance.NavalMenu.Action = () => lbSelection.SelectedIndex = (int)SidebarMode.Naval;
        KeyboardCommands.Instance.TerrainObjectMenu.Action = () => lbSelection.SelectedIndex = (int)SidebarMode.TerrainObjects;
        KeyboardCommands.Instance.OverlayMenu.Action = () => lbSelection.SelectedIndex = (int)SidebarMode.Overlay;
        KeyboardCommands.Instance.SmudgeMenu.Action = () => lbSelection.SelectedIndex = (int)SidebarMode.Smudges;

        Keyboard.OnKeyPressed += Keyboard_OnKeyPressed;
        WindowManager.RenderResolutionChanged += WindowManager_RenderResolutionChanged;
    }

    protected override void OnClientRectangleUpdated()
    {
        if (lbSelection != null)
        {
            lbSelection.Width = Width;
        }

        if (modePanels != null)
        {
            foreach (var panel in modePanels)
            {
                panel.Height = Height - panel.Y;
                panel.Width = Width;
            }
        }

        base.OnClientRectangleUpdated();
    }

    private void WindowManager_RenderResolutionChanged(object sender, EventArgs e)
    {
        Height = WindowManager.RenderResolutionY - Y;
        RefreshSize();
    }

    private void Keyboard_OnKeyPressed(object sender, Rampastring.XNAUI.Input.KeyPressEventArgs e)
    {
        if (!WindowManager.HasFocus)
            return;

        if (e.PressedKey == Keys.F && Keyboard.IsCtrlHeldDown())
        {
            if (activePanel != null)
            {
                if (activePanel is ISidebarObjectPanel objectPanel)
                    WindowManager.SelectedControl = objectPanel.SearchBox;
            }
        }
    }

    public IReadOnlyList<TreeViewCategory> GetObjectCategories(SidebarMode mode) =>
        ((ISidebarObjectPanel)modePanels[(int)mode]).ObjectTreeView.AllCategories;

    public IEnumerable<TreeViewNode> GetObjectNodes()
    {
        // A type can appear under multiple owners, or in both the vehicle and naval lists.
        return modePanels.Cast<ISidebarObjectPanel>()
            .SelectMany(panel => panel.ObjectTreeView.AllCategories)
            .SelectMany(category => category.Nodes)
            .Where(node => editorState.ObjectOwner != null || node.Tag is not TechnoType)
            .DistinctBy(node => node.Tag);
    }

    public void SelectObject(TreeViewNode node)
    {
        // Exiting the old action clears its tree selection, possibly in the same panel.
        editorState.CursorAction = null;

        for (int i = 0; i < modePanels.Length; i++)
        {
            var panel = (ISidebarObjectPanel)modePanels[i];
            var tree = panel.ObjectTreeView;
            if (!tree.SelectNode(node))
            {
                // Quick Search can find an object hidden by this panel's filter.
                if (!tree.IsFiltered || !tree.AllCategories.Any(category => category.Nodes.Contains(node)))
                    continue;

                panel.SearchBox.Text = panel.SearchBox.Suggestion;
                tree.SelectNode(node);
            }

            lbSelection.SelectedIndex = i;
            return;
        }
    }

    private void LbSelection_SelectedIndexChanged(object sender, EventArgs e)
    {
        foreach (var panel in modePanels)
        {
            if (panel != null)
                panel.Disable();
        }

        activePanel = null;
        int selectedIndex = lbSelection.SelectedIndex;

        if (selectedIndex > -1)
        {
            if (modePanels[selectedIndex] != null)
                modePanels[selectedIndex].Enable();

            activePanel = modePanels[selectedIndex];
        }
    }

    private void InitPanel<T>(T panel) where T : XNAPanel, ISidebarObjectPanel
    {
        panel.Y = lbSelection.Bottom;
        panel.Height = Height - panel.Y;
        panel.Width = Width;
        AddChild(panel);

        var searchBox = panel.SearchBox;
        var tree = panel.ObjectTreeView;
        searchBox.TextChanged += (s, e) =>
        {
            tree.Filter(searchBox.Text == searchBox.Suggestion ? string.Empty : searchBox.Text);
            SelectFirstMatch(tree);
        };
        searchBox.EnterPressed += (s, e) => SelectFirstMatch(tree);
    }

    private void SelectFirstMatch(TreeView tree)
    {
        if (!tree.IsFiltered)
            return;

        var category = tree.Categories.FirstOrDefault();
        var firstMatch = category?.Nodes.FirstOrDefault() ?? category;

        if (firstMatch != null)
        {
            tree.SelectNode(firstMatch);
        }
        else if (tree.SelectedNode != null)
        {
            editorState.CursorAction = null;
            tree.SelectedNode = null;
        }
    }

    /// <summary>
    /// Switching between a collection and an individual object changes the placement action
    /// within the same tree. Clear the selection only when leaving the tree's set of actions.
    /// </summary>
    internal static void TrackPlacementActions(TreeView tree, EditorState editorState, params CursorAction[] actions)
    {
        void CursorActionChanged(object sender, EventArgs e)
        {
            if (!actions.Contains(editorState.CursorAction))
                tree.SelectedNode = null;
        }

        editorState.CursorActionChanged += CursorActionChanged;
        tree.OnKilled += (s, e) => editorState.CursorActionChanged -= CursorActionChanged;
    }

    public override void Kill()
    {
        KeyboardCommands.Instance.AircraftMenu.Action = null;
        KeyboardCommands.Instance.BuildingMenu.Action = null;
        KeyboardCommands.Instance.VehicleMenu.Action = null;
        KeyboardCommands.Instance.NavalMenu.Action = null;
        KeyboardCommands.Instance.InfantryMenu.Action = null;
        KeyboardCommands.Instance.TerrainObjectMenu.Action = null;
        KeyboardCommands.Instance.OverlayMenu.Action = null;
        KeyboardCommands.Instance.SmudgeMenu.Action = null;

        Keyboard.OnKeyPressed -= Keyboard_OnKeyPressed;

        lbSelection.SelectedIndexChanged -= LbSelection_SelectedIndexChanged;
        lbSelection.Kill();
        lbSelection = null;

        editorState = null;
        map = null;
        theaterGraphics = null;
        overlayPlacementAction = null;

        Array.ForEach(modePanels, panel => panel.Kill());
        modePanels = null;
        activePanel = null;

        cursorActionTarget = null;

        WindowManager.RenderResolutionChanged -= WindowManager_RenderResolutionChanged;

        base.Kill();
    }
}
