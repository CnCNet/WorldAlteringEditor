using MapEditorLibrary;
using MapEditorLibrary.Models;
using MapEditorLibrary.Mutations.Classes;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using System;
using System.Collections.Generic;
using System.Linq;
using TSMapEditor.UI.Controls;

namespace TSMapEditor.UI.Windows.TerrainGenerator;

/// <summary>
/// A panel that allows the user to customize how the terrain 
/// generator places terrain types on the map.
/// </summary>
public class TerrainGeneratorTerrainTypeGroupsPanel : TerrainGeneratorGroupsPanel
{
    public TerrainGeneratorTerrainTypeGroupsPanel(WindowManager windowManager, Map map) : base(windowManager)
    {
        this.map = map;
    }

    private readonly Map map;

    private readonly EditorTextBox[] terrainTypeTextBoxes = new EditorTextBox[MaxGroupCount];

    protected override EditorTextBox AddGroupInputs(int index, int y, int right)
    {
        var lblTerrainTypes = new XNALabel(WindowManager);
        lblTerrainTypes.Name = nameof(lblTerrainTypes) + index;
        lblTerrainTypes.X = Constants.UIEmptySideSpace;
        lblTerrainTypes.Y = y;
        lblTerrainTypes.FontIndex = Constants.UIBoldFont;
        lblTerrainTypes.Text = string.Format(Translate(this, "TerrainTypeGroups", "Terrain Types (Group #{0})"), index + 1);
        ContentPanel.AddChild(lblTerrainTypes);

        var tbTerrainTypes = new EditorTextBox(WindowManager);
        tbTerrainTypes.Name = nameof(tbTerrainTypes) + index;
        tbTerrainTypes.X = lblTerrainTypes.X;
        tbTerrainTypes.Y = lblTerrainTypes.Bottom + Constants.UIVerticalSpacing;
        tbTerrainTypes.Width = right - tbTerrainTypes.X;
        ContentPanel.AddChild(tbTerrainTypes);
        terrainTypeTextBoxes[index] = tbTerrainTypes;

        return tbTerrainTypes;
    }

    public List<TerrainGeneratorTerrainTypeGroup> GetTerrainTypeGroups()
    {
        var terrainTypeGroups = new List<TerrainGeneratorTerrainTypeGroup>();

        for (int i = 0; i < terrainTypeTextBoxes.Length; i++)
        {
            string text = terrainTypeTextBoxes[i].Text.Trim();
            if (string.IsNullOrWhiteSpace(text))
                continue;

            string[] parts = text.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            var terrainTypes = new List<TerrainType>();
            for (int a = 0; a < parts.Length; a++)
            {
                var terrainType = map.Rules.TerrainTypes.Find(tt => tt.ININame == parts[a]);
                if (terrainType == null)
                {
                    EditorMessageBox.Show(WindowManager, 
                        Translate(this, "GeneratorConfigError.TerrainTypeNotFound.Title", "Generator Config Error"),
                        string.Format(Translate(this, "GeneratorConfigError.TerrainTypeNotFound.Description",
                            "Specified terrain type '{0}' does not exist!"), parts[a]),
                        MessageBoxButtons.OK);
                    return null;
                }
                terrainTypes.Add(terrainType);
            }

            var terrainTypeGroup = new TerrainGeneratorTerrainTypeGroup(terrainTypes,
                OpenChances[i].DoubleValue,
                OccupiedChances[i].DoubleValue);

            terrainTypeGroups.Add(terrainTypeGroup);
        }

        return terrainTypeGroups;
    }

    public void LoadConfig(TerrainGeneratorConfiguration configuration)
    {
        for (int i = 0; i < configuration.TerrainTypeGroups.Count && i < MaxGroupCount; i++)
        {
            var ttGroup = configuration.TerrainTypeGroups[i];

            terrainTypeTextBoxes[i].Text = string.Join(",", ttGroup.TerrainTypes.Select(tt => tt.ININame));
            OpenChances[i].DoubleValue = ttGroup.OpenChance;
            OccupiedChances[i].DoubleValue = ttGroup.OverlapChance;
        }

        for (int i = configuration.TerrainTypeGroups.Count; i < terrainTypeTextBoxes.Length; i++)
        {
            terrainTypeTextBoxes[i].Text = string.Empty;
            OpenChances[i].DoubleValue = 0.0;
            OccupiedChances[i].DoubleValue = 0.0;
        }
    }
}
