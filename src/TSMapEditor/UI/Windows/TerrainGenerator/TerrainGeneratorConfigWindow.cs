using MapEditorLibrary;
using MapEditorLibrary.Configuration;
using MapEditorLibrary.Models;
using MapEditorLibrary.Mutations.Classes;
using Microsoft.Xna.Framework;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using System;
using System.Collections.Generic;
using System.Linq;
using TSMapEditor.UI.Controls;
using TSMapEditor.UI.Sidebar;

namespace TSMapEditor.UI.Windows.TerrainGenerator;

/// <summary>
/// A window that allows the user to configure the terrain generator (see <see cref="TerrainGeneratorConfiguration"/>).
/// </summary>
public class TerrainGeneratorConfigWindow : EditorWindow
{
    public TerrainGeneratorConfigWindow(WindowManager windowManager, Map map, EditorSidebar sidebar) : base(windowManager)
    {
        this.map = map;
        selectTypesWindow = new SelectTerrainGeneratorTypesWindow(windowManager, sidebar);
    }

    public event EventHandler ConfigApplied;

    private readonly Map map;
    private readonly SelectTerrainGeneratorTypesWindow selectTypesWindow;

    public TerrainGeneratorConfiguration TerrainGeneratorConfig { get; private set; }

    private TerrainGeneratorTerrainTypeGroupsPanel terrainTypeGroupsPanel;
    private TerrainGeneratorTileGroupsPanel tileGroupsPanel;
    private TerrainGeneratorOverlayGroupsPanel overlayGroupsPanel;
    private TerrainGeneratorSmudgeGroupsPanel smudgeGroupsPanel;

    private TerrainGeneratorUserPresets terrainGeneratorUserPresets;
    private InputTerrainGeneratorPresetNameWindow inputTerrainGeneratorPresetNameWindow;
    private DeleteTerrainGeneratorPresetWindow deleteTerrainGeneratorPresetWindow;

    private XNADropDown ddPresets;

    private TerrainGeneratorGroupsPanel[] panels;

    public override void Initialize()
    {
        Width = 840;
        Name = nameof(TerrainGeneratorConfigWindow);

        var lblHeader = new XNALabel(WindowManager);
        lblHeader.Name = nameof(lblHeader);
        lblHeader.FontIndex = Constants.UIBoldFont;
        lblHeader.Text = Translate(this, "HeaderText", "TERRAIN GENERATOR CONFIGURATION");
        lblHeader.Y = Constants.UIEmptyTopSpace;
        AddChild(lblHeader);
        lblHeader.CenterOnParentHorizontally();

        var lblPresets = new XNALabel(WindowManager);
        lblPresets.Name = nameof(lblPresets);
        lblPresets.Y = lblHeader.Bottom + Constants.UIEmptyTopSpace;
        lblPresets.X = Constants.UIEmptySideSpace;
        lblPresets.Text = Translate(this, "LoadPresetConfig", "Load Preset Config:");
        AddChild(lblPresets);

        ddPresets = new XNADropDown(WindowManager);
        ddPresets.Name = nameof(ddPresets);
        ddPresets.Width = 250;
        ddPresets.Y = lblPresets.Y - 1;
        ddPresets.X = lblPresets.Right + Constants.UIHorizontalSpacing;
        AddChild(ddPresets);
        ddPresets.SelectedIndexChanged += DdPresets_SelectedIndexChanged;
        InitPresets();

        var btnSaveConfig = new EditorButton(WindowManager);
        btnSaveConfig.Name = nameof(btnSaveConfig);
        btnSaveConfig.Width = 160;
        btnSaveConfig.X = ddPresets.Right + Constants.UIHorizontalSpacing * 2;
        btnSaveConfig.Y = ddPresets.Y;
        btnSaveConfig.Text = Translate(this, "SaveCustomPreset", "Save Custom Preset...");
        AddChild(btnSaveConfig);
        btnSaveConfig.LeftClick += BtnSaveConfig_LeftClick;

        var btnDeleteConfig = new EditorButton(WindowManager);
        btnDeleteConfig.Name = nameof(btnSaveConfig);
        btnDeleteConfig.Width = 160;
        btnDeleteConfig.X = btnSaveConfig.Right + Constants.UIHorizontalSpacing;
        btnDeleteConfig.Y = btnSaveConfig.Y;
        btnDeleteConfig.Text = Translate(this, "DeleteCustomPreset", "Delete Custom Preset...");
        AddChild(btnDeleteConfig);
        btnDeleteConfig.LeftClick += BtnDeleteConfig_LeftClick;

        var customUISettings = UISettings.ActiveSettings as CustomUISettings;

        const int tabWidth = 150;
        const int tabHeight = 24;

        var idleTexture = EditorThemes.GetButtonTexture(tabWidth, tabHeight, customUISettings.ButtonMainBackgroundColor,
            customUISettings.ButtonSecondaryBackgroundColor, customUISettings.ButtonTertiaryBackgroundColor);

        var selectedTexture = EditorThemes.GetButtonTexture(tabWidth, tabHeight, new Color(128, 128, 128, 196),
            new Color(128, 128, 128, 255), Color.White);

        var tabControl = new XNATabControl(WindowManager);
        tabControl.Name = nameof(tabControl);
        tabControl.X = Constants.UIEmptySideSpace;
        tabControl.Y = ddPresets.Bottom + Constants.UIEmptyTopSpace;
        tabControl.Height = idleTexture.Height;
        tabControl.FontIndex = Constants.UIBoldFont;
        tabControl.AddTab(Translate(this, "Tabs.TerrainTypes", "Terrain Types"), idleTexture, selectedTexture);
        tabControl.AddTab(Translate(this, "Tabs.TerrainTiles", "Terrain Tiles"), idleTexture, selectedTexture);
        tabControl.AddTab(Translate(this, "Tabs.Overlays", "Overlays"), idleTexture, selectedTexture);
        tabControl.AddTab(Translate(this, "Tabs.Smudges", "Smudges"), idleTexture, selectedTexture);
        AddChild(tabControl);

        DarkeningPanel.InitializeAndAddToParentControlWithChild(WindowManager, Parent, selectTypesWindow);

        terrainTypeGroupsPanel = new TerrainGeneratorTerrainTypeGroupsPanel(WindowManager, selectTypesWindow) { Name = nameof(terrainTypeGroupsPanel) };
        tileGroupsPanel = new TerrainGeneratorTileGroupsPanel(WindowManager, map) { Name = nameof(tileGroupsPanel) };
        overlayGroupsPanel = new TerrainGeneratorOverlayGroupsPanel(WindowManager, map, selectTypesWindow) { Name = nameof(overlayGroupsPanel) };
        smudgeGroupsPanel = new TerrainGeneratorSmudgeGroupsPanel(WindowManager, selectTypesWindow) { Name = nameof(smudgeGroupsPanel) };

        panels = [terrainTypeGroupsPanel, tileGroupsPanel, overlayGroupsPanel, smudgeGroupsPanel];

        foreach (var panel in panels)
        {
            panel.X = Constants.UIEmptySideSpace;
            panel.Y = tabControl.Bottom + 1;
            panel.Width = Width - Constants.UIEmptySideSpace * 2;
            AddChild(panel);
        }

        tabControl.SelectedIndexChanged += (s, e) =>
        {
            foreach (var panel in panels)
                panel.Disable();

            panels[tabControl.SelectedTabIndex].Enable();
        };

        tabControl.SelectedTabIndex = 0;

        var btnApply = new EditorButton(WindowManager);
        btnApply.Name = nameof(btnApply);
        btnApply.Y = terrainTypeGroupsPanel.Bottom + Constants.UIEmptyTopSpace;
        btnApply.Width = 100;
        btnApply.Text = Translate(this, "Apply", "Apply");
        AddChild(btnApply);
        btnApply.CenterOnParentHorizontally();
        btnApply.LeftClick += BtnApply_LeftClick;

        Height = btnApply.Bottom + Constants.UIEmptyBottomSpace;

        var closeButton = new EditorButton(WindowManager);
        closeButton.Name = "btnCloseX";
        closeButton.Width = Constants.UIButtonHeight;
        closeButton.Height = Constants.UIButtonHeight;
        closeButton.Text = "X";
        closeButton.X = Width - closeButton.Width;
        closeButton.Y = 0;
        AddChild(closeButton);
        closeButton.LeftClick += (s, e) => Hide();

        terrainGeneratorUserPresets = new TerrainGeneratorUserPresets(map);
        terrainGeneratorUserPresets.Load();

        inputTerrainGeneratorPresetNameWindow = new InputTerrainGeneratorPresetNameWindow(WindowManager, terrainGeneratorUserPresets, map);
        var presetNameWindowDarkeningPanel = DarkeningPanel.InitializeAndAddToParentControlWithChild(WindowManager, Parent, inputTerrainGeneratorPresetNameWindow);
        inputTerrainGeneratorPresetNameWindow.SaveAccepted += InputTerrainGeneratorPresetNameWindow_SaveAccepted;

        InitUserPresets();

        deleteTerrainGeneratorPresetWindow = new DeleteTerrainGeneratorPresetWindow(WindowManager, terrainGeneratorUserPresets);
        var deletePresetWindowDarkeningPanel = DarkeningPanel.InitializeAndAddToParentControlWithChild(WindowManager, Parent, deleteTerrainGeneratorPresetWindow);
        deletePresetWindowDarkeningPanel.Hidden += DeletePresetWindowDarkeningPanel_Hidden;

        base.Initialize();
    }

    private void BtnDeleteConfig_LeftClick(object sender, EventArgs e) => deleteTerrainGeneratorPresetWindow.Open(null);

    private void BtnSaveConfig_LeftClick(object sender, EventArgs e) => inputTerrainGeneratorPresetNameWindow.Open();

    private void InputTerrainGeneratorPresetNameWindow_SaveAccepted(object sender, (string Name, Color? Color) preset)
    {
        var config = GatherConfiguration(preset.Name, preset.Color);
        if (config == null)
            return;

        terrainGeneratorUserPresets.AddConfig(config);
        InitUserPresets();

        bool success = terrainGeneratorUserPresets.SaveIfDirty();

        if (!success)
        {
            EditorMessageBox.Show(WindowManager, 
                Translate(this, "SavePresetFailure.Title", "Failed to save presets"), 
                Translate(this, "SavePresetFailure.Description", "Failed to save terrain generator presets. Please see the map editor logfile for details."),
                MessageBoxButtons.OK);
        }
    }

    private void DeletePresetWindowDarkeningPanel_Hidden(object sender, EventArgs e)
    {
        var configToDelete = deleteTerrainGeneratorPresetWindow.SelectedObject;

        if (configToDelete == null)
            return;

        terrainGeneratorUserPresets.DeleteConfig(configToDelete.Name);
        InitUserPresets();

        bool success = terrainGeneratorUserPresets.SaveIfDirty();

        if (!success)
        {
            EditorMessageBox.Show(WindowManager,
                Translate(this, "SavePresetFailure.Title", "Failed to save presets"),
                Translate(this, "SavePresetFailure.Description", "Failed to save terrain generator presets. Please see the map editor logfile for details."),
                MessageBoxButtons.OK);
        }
    }

    private void InitPresets()
    {
        ddPresets.Items.Clear();

        var presetsIni = Helpers.ReadConfigINI("TerrainGeneratorPresets.ini");
        foreach (string sectionName in presetsIni.GetSections())
        {
            string theater = presetsIni.GetStringValue(sectionName, "Theater", string.Empty);
            if (!string.IsNullOrWhiteSpace(theater) && !theater.Equals(map.TheaterName, StringComparison.InvariantCultureIgnoreCase))
                continue;

            var presetConfiguration = TerrainGeneratorConfiguration.FromConfigSection(
                presetsIni.GetSection(sectionName),
                false,
                map.Rules.TerrainTypes,
                map.TheaterInstance.Theater.TileSets,
                map.Rules.OverlayTypes,
                map.Rules.SmudgeTypes);

            if (presetConfiguration != null)
                AddPresetToDropDown(presetConfiguration);
        }
    }

    private void InitUserPresets()
    {
        // Remove all existing user presets from the dropdown
        var itemsCopy = new List<XNADropDownItem>(ddPresets.Items);

        foreach (var item in itemsCopy)
        {
            var config = (TerrainGeneratorConfiguration)item.Tag;
            if (config.IsUserConfiguration)
                ddPresets.Items.Remove(item);
        }

        terrainGeneratorUserPresets.GetConfigurationsForCurrentTheater().ForEach(AddPresetToDropDown);
    }

    private void AddPresetToDropDown(TerrainGeneratorConfiguration preset)
    {
        ddPresets.AddItem(new XNADropDownItem() { Text = preset.Name, Tag = preset, TextColor = preset.Color });
    }

    public IEnumerable<TerrainGeneratorConfiguration> Presets => ddPresets.Items.Select(item => (TerrainGeneratorConfiguration)item.Tag);

    public void ApplyPreset(TerrainGeneratorConfiguration preset)
    {
        LoadConfig(preset);
        TerrainGeneratorConfig = preset;
        ConfigApplied?.Invoke(this, EventArgs.Empty);
    }

    private void DdPresets_SelectedIndexChanged(object sender, EventArgs e)
    {
        if (ddPresets.SelectedIndex < 0)
            return;

        var config = ddPresets.SelectedItem.Tag as TerrainGeneratorConfiguration;
        LoadConfig(config);
        ddPresets.SelectedIndex = -1;
    }

    private void BtnApply_LeftClick(object sender, EventArgs e)
    {
        TerrainGeneratorConfig = GatherConfiguration("Customized Configuration");

        if (TerrainGeneratorConfig != null)
        {
            // Do not close the window if there's an error condition
            Hide();

            ConfigApplied?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Open()
    {
        Show();

        if (TerrainGeneratorConfig == null)
        {
            // Load first preset as default config if one exists

            if (ddPresets.Items.Count > 0)
            {
                var config = ddPresets.Items[0].Tag as TerrainGeneratorConfiguration;
                LoadConfig(config);
            }
            else
            {
                LoadConfig(new TerrainGeneratorConfiguration("Blank Config",
                    map.LoadedTheaterName,
                    true,
                    new List<TerrainGeneratorTerrainTypeGroup>(),
                    new List<TerrainGeneratorTileGroup>(),
                    new List<TerrainGeneratorOverlayGroup>(),
                    new List<TerrainGeneratorSmudgeGroup>()));
            }
        }
    }

    private void LoadConfig(TerrainGeneratorConfiguration configuration)
    {
        if (configuration == null)
            throw new ArgumentNullException(nameof(configuration));

        terrainTypeGroupsPanel.LoadConfig(configuration);
        tileGroupsPanel.LoadConfig(configuration);
        overlayGroupsPanel.LoadConfig(configuration);
        smudgeGroupsPanel.LoadConfig(configuration);

        foreach (var panel in panels)
            panel.ScrollToTop();
    }

    private TerrainGeneratorConfiguration GatherConfiguration(string name, Color? color = null)
    {
        var terrainTypeGroups = terrainTypeGroupsPanel.GetTerrainTypeGroups();
        var tileGroups = tileGroupsPanel.GetTileGroups();
        var overlayGroups = overlayGroupsPanel.GetOverlayGroups();
        var smudgeGroups = smudgeGroupsPanel.GetSmudgeGroups();

        // One of the panels returning null means there's an error condition
        if (tileGroups == null || overlayGroups == null)
            return null;

        return new TerrainGeneratorConfiguration(name, map.LoadedTheaterName, true, terrainTypeGroups, tileGroups, overlayGroups, smudgeGroups, color);
    }
}
