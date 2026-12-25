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
/// generator places smudges on the map.
/// </summary>
public class TerrainGeneratorSmudgeGroupsPanel : TerrainGeneratorGroupsPanel
{
    public TerrainGeneratorSmudgeGroupsPanel(WindowManager windowManager, Map map) : base(windowManager)
    {
        this.map = map;
    }

    private readonly Map map;

    private readonly EditorTextBox[] smudgeTypeTextBoxes = new EditorTextBox[MaxGroupCount];

    protected override EditorTextBox AddGroupInputs(int index, int y, int right)
    {
        var lblSmudgeTypes = new XNALabel(WindowManager);
        lblSmudgeTypes.Name = nameof(lblSmudgeTypes) + index;
        lblSmudgeTypes.X = Constants.UIEmptySideSpace;
        lblSmudgeTypes.Y = y;
        lblSmudgeTypes.FontIndex = Constants.UIBoldFont;
        lblSmudgeTypes.Text = string.Format(Translate(this, "SmudgeType", "Smudge Types (Group #{0})"), index + 1);
        ContentPanel.AddChild(lblSmudgeTypes);

        var tbSmudgeTypes = new EditorTextBox(WindowManager);
        tbSmudgeTypes.Name = nameof(tbSmudgeTypes) + index;
        tbSmudgeTypes.X = lblSmudgeTypes.X;
        tbSmudgeTypes.Y = lblSmudgeTypes.Bottom + Constants.UIVerticalSpacing;
        tbSmudgeTypes.Width = right - tbSmudgeTypes.X;
        ContentPanel.AddChild(tbSmudgeTypes);
        smudgeTypeTextBoxes[index] = tbSmudgeTypes;

        return tbSmudgeTypes;
    }

    public List<TerrainGeneratorSmudgeGroup> GetSmudgeGroups()
    {
        var smudgeGroups = new List<TerrainGeneratorSmudgeGroup>();

        for (int i = 0; i < smudgeTypeTextBoxes.Length; i++)
        {
            string text = smudgeTypeTextBoxes[i].Text.Trim();
            if (string.IsNullOrWhiteSpace(text))
                continue;

            string[] parts = text.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            var smudgeTypes = new List<SmudgeType>();
            for (int a = 0; a < parts.Length; a++)
            {
                var smudgeType = map.Rules.SmudgeTypes.Find(tt => tt.ININame == parts[a]);
                if (smudgeType == null)
                {
                    EditorMessageBox.Show(WindowManager, 
                        Translate(this, "GeneratorConfigError.SmudgeNotFound.Title", "Generator Config Error"),
                        string.Format(Translate(this, "GeneratorConfigError.SmudgeNotFound.Description", 
                            "Specified smudge type '{0}' does not exist!"), parts[a]),
                        MessageBoxButtons.OK);
                    return null;
                }
                smudgeTypes.Add(smudgeType);
            }

            var smudgeGroup = new TerrainGeneratorSmudgeGroup(smudgeTypes,
                OpenChances[i].DoubleValue,
                OccupiedChances[i].DoubleValue);

            smudgeGroups.Add(smudgeGroup);
        }

        return smudgeGroups;
    }

    public void LoadConfig(TerrainGeneratorConfiguration configuration)
    {
        for (int i = 0; i < configuration.SmudgeGroups.Count && i < MaxGroupCount; i++)
        {
            var smudgeGroup = configuration.SmudgeGroups[i];

            smudgeTypeTextBoxes[i].Text = string.Join(",", smudgeGroup.SmudgeTypes.Select(st => st.ININame));
            OpenChances[i].DoubleValue = smudgeGroup.OpenChance;
            OccupiedChances[i].DoubleValue = smudgeGroup.OverlapChance;
        }

        for (int i = configuration.SmudgeGroups.Count; i < smudgeTypeTextBoxes.Length; i++)
        {
            smudgeTypeTextBoxes[i].Text = string.Empty;
            OpenChances[i].DoubleValue = 0.0;
            OccupiedChances[i].DoubleValue = 0.0;
        }
    }
}
