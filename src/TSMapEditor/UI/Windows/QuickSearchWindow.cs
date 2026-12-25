using MapEditorLibrary;
using MapEditorLibrary.Configuration;
using MapEditorLibrary.Misc;
using MapEditorLibrary.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using System;
using System.Collections.Generic;
using System.Linq;
using TSMapEditor.UI.Controls;
using TSMapEditor.UI.Sidebar;
using TSMapEditor.UI.Windows.TerrainGenerator;

namespace TSMapEditor.UI.Windows;

public sealed record QuickSearchResult(string Name, string Type, Color TypeColor, Action Select, string ININame = null, TreeViewNode Preview = null)
{
    public string DisplayName { get; } = ININame == null || Name == ININame ? Name : $"{Name} ({ININame})";

    public bool Matches(string[] terms)
    {
        foreach (string term in terms)
        {
            if (!DisplayName.Contains(term, StringComparison.OrdinalIgnoreCase) && !Type.Contains(term, StringComparison.OrdinalIgnoreCase))
                return false;
        }

        return true;
    }

    public int GetMatchRank(string query)
    {
        if (string.Equals(ININame, query, StringComparison.OrdinalIgnoreCase) || Name.Equals(query, StringComparison.OrdinalIgnoreCase))
            return -2;

        if (Type.Equals(query, StringComparison.OrdinalIgnoreCase))
            return -1;

        // Prefer earlier phrase matches, followed by matches spanning multiple fields.
        int position = DisplayName.IndexOf(query, StringComparison.OrdinalIgnoreCase);

        return position < 0 ? int.MaxValue : position;
    }
}

/// <summary>
/// Searches placement tools and scripting elements on the current map.
/// </summary>
public sealed class QuickSearchWindow : INItializableWindow
{
    public QuickSearchWindow(WindowManager windowManager, Map map, EditorSidebar sidebar, TileSelector tileSelector,
        TerrainGeneratorConfigWindow terrainGeneratorConfigWindow, Action<object> navigateToReference) : base(windowManager)
    {
        this.map = map;
        this.sidebar = sidebar;
        this.tileSelector = tileSelector;
        this.terrainGeneratorConfigWindow = terrainGeneratorConfigWindow;
        this.navigateToReference = navigateToReference;
        HandledMouseInputs = MouseInputFlags.LeftMouseButton;
    }

    public event EventHandler<ConnectedTileType> ConnectedTileSelected;
    public event EventHandler<BridgeType> BridgeSelected;

    private readonly Map map;
    private readonly EditorSidebar sidebar;
    private readonly TileSelector tileSelector;
    private readonly TerrainGeneratorConfigWindow terrainGeneratorConfigWindow;
    private readonly Action<object> navigateToReference;

    private Color technoTypeColor;
    private Color terrainObjectColor;
    private Color overlayColor;
    private Color tileSetColor;
    private Color connectedTileColor;
    private Color smudgeColor;
    private Color terrainGeneratorPresetColor;
    private Color bridgeColor;
    private Color scriptingColor;

    private EditorTextBox tbSearch;
    private QuickSearchResultsPanel resultsPanel;
    private List<QuickSearchResult> entries;
    private Keys repeatKey;
    private double repeatDelay;

    public override void Initialize()
    {
        Name = nameof(QuickSearchWindow);
        base.Initialize();

        tbSearch = FindChild<EditorTextBox>(nameof(tbSearch));
        resultsPanel = FindChild<QuickSearchResultsPanel>(nameof(resultsPanel));

        var section = ConfigIni.GetSection(Name);
        technoTypeColor = section.GetColorValue("TechnoTypeColor", new Color(255, 240, 150));
        terrainObjectColor = section.GetColorValue("TerrainObjectColor", new Color(154, 240, 72));
        overlayColor = section.GetColorValue("OverlayColor", new Color(204, 128, 255));
        tileSetColor = section.GetColorValue("TileSetColor", new Color(218, 172, 130));
        connectedTileColor = section.GetColorValue("ConnectedTileColor", new Color(255, 158, 56));
        smudgeColor = section.GetColorValue("SmudgeColor", new Color(188, 188, 188));
        terrainGeneratorPresetColor = section.GetColorValue("TerrainGeneratorPresetColor", new Color(144, 238, 172));
        bridgeColor = section.GetColorValue("BridgeColor", new Color(230, 218, 206));
        scriptingColor = section.GetColorValue("ScriptingColor", new Color(72, 222, 255));
        resultsPanel.ColorTypeLabels = section.GetBooleanValue(nameof(resultsPanel.ColorTypeLabels), resultsPanel.ColorTypeLabels);

        if (btnClose != null)
            btnClose.LeftClick += (s, e) => ReleaseInput();

        tbSearch.TextChanged += (s, e) => FilterResults();
        tbSearch.EnterPressed += (s, e) => ConfirmSelection();
        resultsPanel.ResultDoubleClicked += (s, e) => ConfirmSelection();
    }

    public void Open()
    {
        // Scripting elements and user presets can change between searches.
        entries = null;
        tbSearch.Text = string.Empty;
        InputEnabled = true;
        Show();
        WindowManager.SelectedControl = tbSearch;
    }

    public void Close()
    {
        ReleaseInput();
        Hide();
    }

    private void ReleaseInput()
    {
        repeatKey = Keys.None;
        InputEnabled = false;
        WindowManager.SelectedControl = null;
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        // Restore typing and keyboard navigation after using the scrollbar or clicking a row.
        if (Enabled && !IsClosing && !Cursor.LeftDown && !WindowManager.IsInputExclusivelyCaptured && WindowManager.SelectedControl != tbSearch)
            WindowManager.SelectedControl = tbSearch;

        if (repeatKey == Keys.None)
            return;

        if (!Keyboard.IsKeyHeldDown(repeatKey) || WindowManager.SelectedControl != tbSearch || !WindowManager.HasFocus)
        {
            repeatKey = Keys.None;
            return;
        }

        repeatDelay -= gameTime.ElapsedGameTime.TotalSeconds;
        if (repeatDelay <= 0)
        {
            resultsPanel.MoveSelection(repeatKey == Keys.Up ? -1 : 1);
            repeatDelay = XNAUIConstants.KEYBOARD_SCROLL_REPEAT_TIME;
        }
    }

    public bool HandleKeyPress(Keys key)
    {
        if (WindowManager.SelectedControl != tbSearch)
            return false;

        if (WindowManager.IMEHandler?.GetDrawCompositionText(tbSearch, out _, out _) == true)
            return true;

        switch (key)
        {
            case Keys.Up:
            case Keys.Down:
                repeatKey = key;
                repeatDelay = XNAUIConstants.KEYBOARD_FAST_SCROLL_TRIGGER_TIME;
                resultsPanel.MoveSelection(key == Keys.Up ? -1 : 1);
                return true;
            case Keys.Escape:
                Close();
                return true;
            default:
                return false;
        }
    }

    private IEnumerable<QuickSearchResult> GetEntries()
    {
        foreach (var node in sidebar.GetObjectNodes())
        {
            (string type, Color color) = node.Tag switch
            {
                BuildingType => (Translate(this, "BuildingType", "Building Type"), technoTypeColor),
                AircraftType => (Translate(this, "AircraftType", "Aircraft Type"), technoTypeColor),
                InfantryType => (Translate(this, "InfantryType", "Infantry Type"), technoTypeColor),
                UnitType => (Translate(this, "VehicleType", "Vehicle Type"), technoTypeColor),
                TerrainType => (Translate(this, "TerrainObjectType", "Terrain Object Type"), terrainObjectColor),
                TerrainObjectCollection => (Translate(this, "TerrainObjectCollection", "Terrain Object Collection"), terrainObjectColor),
                OverlayType => (Translate(this, "OverlayType", "Overlay Type"), overlayColor),
                OverlayCollection => (Translate(this, "OverlayCollection", "Overlay Collection"), overlayColor),
                ConnectedOverlayType => (Translate(this, "ConnectedOverlay", "Connected Overlay"), overlayColor),
                SmudgeType => (Translate(this, "SmudgeType", "Smudge Type"), smudgeColor),
                SmudgeCollection => (Translate(this, "SmudgeCollection", "Smudge Collection"), smudgeColor),
                _ => throw new NotSupportedException($"Unknown sidebar object type: {node.Tag.GetType().Name}")
            };

            var objectType = node.Tag as GameObjectType;
            string iniName = objectType?.ININame ?? (node.Tag as ConnectedOverlayType)?.Name;

            yield return new QuickSearchResult(objectType?.GetEditorDisplayName() ?? node.Text, type, color, () => sidebar.SelectObject(node), iniName, node);
        }

        string tileSetLabel = Translate(this, "TileSet", "Tile Set");
        foreach (var tileSet in tileSelector.TileSets)
            yield return new QuickSearchResult(tileSet.TranslatedName, tileSetLabel, tileSetColor, () => tileSelector.SelectTileSet(tileSet));

        string tileTypeLabel = Translate(this, "ConnectedTileType", "Connected Tile Type");
        foreach (var type in map.EditorConfig.ConnectedTileTypes.Where(t => t.IsValidForTheater(map.TheaterName)))
            yield return new QuickSearchResult(type.Name, tileTypeLabel, connectedTileColor, () => ConnectedTileSelected?.Invoke(this, type), type.IniName);

        string bridgeLabel = Translate(this, "BridgeType", "Bridge Type");
        foreach (var bridge in map.EditorConfig.Bridges)
            yield return new QuickSearchResult(bridge.UIName, bridgeLabel, bridgeColor, () => BridgeSelected?.Invoke(this, bridge), bridge.Name);

        string presetLabel = Translate(this, "TerrainGeneratorPreset", "Terrain Generator Preset");
        foreach (var preset in terrainGeneratorConfigWindow.Presets)
            yield return new QuickSearchResult(preset.Name, presetLabel, terrainGeneratorPresetColor, () => terrainGeneratorConfigWindow.ApplyPreset(preset));

        string triggerLabel = Translate(this, "Trigger", "Trigger");
        foreach (var trigger in map.Triggers)
            yield return CreateScriptingResult(trigger, trigger.Name, trigger.ID, triggerLabel);

        string taskForceLabel = Translate(this, "TaskForce", "TaskForce");
        foreach (var taskForce in map.TaskForces)
            yield return CreateScriptingResult(taskForce, taskForce.Name, taskForce.ININame, taskForceLabel);

        string scriptLabel = Translate(this, "Script", "Script");
        foreach (var script in map.Scripts)
            yield return CreateScriptingResult(script, script.Name, script.ININame, scriptLabel);

        string teamTypeLabel = Translate(this, "TeamType", "TeamType");
        foreach (var teamType in map.TeamTypes)
            yield return CreateScriptingResult(teamType, teamType.Name, teamType.ININame, teamTypeLabel);

        string localVariableLabel = Translate(this, "LocalVariable", "Local Variable");
        foreach (var variable in map.LocalVariables)
            yield return CreateScriptingResult(variable, variable.Name, variable.Index.ToString(), localVariableLabel);

        string aiTriggerLabel = Translate(this, "AITrigger", "AITrigger");
        foreach (var aiTrigger in map.AITriggerTypes)
            yield return CreateScriptingResult(aiTrigger, aiTrigger.Name, aiTrigger.ININame, aiTriggerLabel);
    }

    private QuickSearchResult CreateScriptingResult(object target, string name, string id, string type)
    {
        if (string.IsNullOrWhiteSpace(name))
            name = id;

        return new QuickSearchResult(name, type, scriptingColor, () => navigateToReference(target), id);
    }

    private void FilterResults()
    {
        string query = tbSearch.Text.Trim();
        if (query.Length == 0)
        {
            resultsPanel.SetResults(Array.Empty<QuickSearchResult>(), Translate(this, "TypeToSearch", "Type to search"));
            return;
        }

        entries ??= GetEntries().OrderBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        string[] terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var matches = entries.Where(entry => entry.Matches(terms)).OrderBy(entry => entry.GetMatchRank(query));
        resultsPanel.SetResults(matches.ToList(), Translate(this, "NoResults", "No results found"));
    }

    private void ConfirmSelection()
    {
        var result = resultsPanel.SelectedResult;
        if (result == null || IsClosing)
            return;

        Close();
        result.Select();
    }
}
