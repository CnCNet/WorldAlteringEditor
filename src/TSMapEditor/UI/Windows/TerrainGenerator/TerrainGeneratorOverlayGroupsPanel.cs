using MapEditorLibrary;
using MapEditorLibrary.Models;
using MapEditorLibrary.Mutations.Classes;
using Rampastring.Tools;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TSMapEditor.UI.Controls;

namespace TSMapEditor.UI.Windows.TerrainGenerator;

/// <summary>
/// A panel that allows the user to customize how the terrain 
/// generator places overlay on the map.
/// </summary>
public class TerrainGeneratorOverlayGroupsPanel : TerrainGeneratorGroupsPanel
{
    public TerrainGeneratorOverlayGroupsPanel(WindowManager windowManager, Map map) : base(windowManager)
    {
        this.map = map;
    }

    private readonly Map map;

    private readonly EditorTextBox[] overlayNames = new EditorTextBox[MaxGroupCount];
    private readonly EditorTextBox[] frameIndices = new EditorTextBox[MaxGroupCount];

    protected override EditorTextBox AddGroupInputs(int index, int y, int right)
    {
        var lblOverlayType = new XNALabel(WindowManager);
        lblOverlayType.Name = nameof(lblOverlayType) + index;
        lblOverlayType.X = Constants.UIEmptySideSpace;
        lblOverlayType.Y = y;
        lblOverlayType.FontIndex = Constants.UIBoldFont;
        lblOverlayType.Text = string.Format(Translate(this, "OverlayNameType", "Overlay Type Name (Group #{0})"), index + 1);
        ContentPanel.AddChild(lblOverlayType);

        var selOverlayType = new EditorTextBox(WindowManager);
        selOverlayType.Name = nameof(selOverlayType) + index;
        selOverlayType.X = lblOverlayType.X;
        selOverlayType.Y = lblOverlayType.Bottom + Constants.UIVerticalSpacing;
        selOverlayType.Width = 220;
        ContentPanel.AddChild(selOverlayType);
        overlayNames[index] = selOverlayType;

        var lblFrameIndices = new XNALabel(WindowManager);
        lblFrameIndices.Name = nameof(lblFrameIndices) + index;
        lblFrameIndices.X = selOverlayType.Right + Constants.UIHorizontalSpacing;
        lblFrameIndices.Y = lblOverlayType.Y;
        lblFrameIndices.Text = Translate(this, "OverlayIndices", "Indexes of frames to place (leave blank for all)");
        ContentPanel.AddChild(lblFrameIndices);

        var tbFrameIndices = new EditorTextBox(WindowManager);
        tbFrameIndices.Name = nameof(tbFrameIndices) + index;
        tbFrameIndices.X = lblFrameIndices.X;
        tbFrameIndices.Y = selOverlayType.Y;
        tbFrameIndices.Width = right - tbFrameIndices.X;
        ContentPanel.AddChild(tbFrameIndices);
        frameIndices[index] = tbFrameIndices;

        return tbFrameIndices;
    }

    public List<TerrainGeneratorOverlayGroup> GetOverlayGroups()
    {
        var overlayGroups = new List<TerrainGeneratorOverlayGroup>();

        for (int i = 0; i < overlayNames.Length; i++)
        {
            string overlayTypeName = overlayNames[i].Text;
            if (string.IsNullOrWhiteSpace(overlayTypeName))
                continue;

            var overlayType = map.Rules.OverlayTypes.Find(ot => ot.ININame == overlayTypeName);
            if (overlayType == null)
            {
                EditorMessageBox.Show(WindowManager, 
                    Translate(this, "GeneratorConfigError.OverlayNotFound.Title", "Generator Config Error"),
                    string.Format(Translate(this, "GeneratorConfigError.OverlayNotFound.Description", 
                        "An overlay type named '{0}' does not exist! Make sure you typed the overlay type's INI name and spelled it correctly."), overlayTypeName), 
                    MessageBoxButtons.OK);
                return null;
            }

            List<int> frameIndexes = null;
            string frameIndexesText = frameIndices[i].Text.Trim();
            if (!string.IsNullOrEmpty(frameIndexesText))
            {
                string[] parts = frameIndexesText.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                frameIndexes = parts.Select(str => Conversions.IntFromString(str, -1)).ToList();
                int invalidElement = frameIndexes.Find(index => index <= -1 || index >= map.TheaterInstance.GetOverlayFrameCount(overlayType));

                if (invalidElement != 0) // this can never be 0 if an invalid element exists, because each valid overlay has at least 1 frame
                {
                    EditorMessageBox.Show(WindowManager, 
                        Translate(this, "GeneratorConfigError.InvalidFrame.Title", "Generator Config Error"),
                        string.Format(Translate(this, "GeneratorConfigError.InvalidFrame.Description",
                            "Frame '{0}' does not exist in overlay type '{1}'!"), invalidElement, overlayType.ININame),
                        MessageBoxButtons.OK);
                    return null;
                }
            }

            var overlayGroup = new TerrainGeneratorOverlayGroup(overlayType, frameIndexes,
                OpenChances[i].DoubleValue,
                OccupiedChances[i].DoubleValue);

            overlayGroups.Add(overlayGroup);
        }

        return overlayGroups;
    }

    public void LoadConfig(TerrainGeneratorConfiguration configuration)
    {
        for (int i = 0; i < configuration.OverlayGroups.Count && i < MaxGroupCount; i++)
        {
            var overlayGroup = configuration.OverlayGroups[i];

            overlayNames[i].Text = overlayGroup.OverlayType.ININame;

            if (overlayGroup.FrameIndices == null)
                frameIndices[i].Text = string.Empty;
            else
                frameIndices[i].Text = string.Join(",", overlayGroup.FrameIndices.Select(index => index.ToString(CultureInfo.InvariantCulture)));

            OpenChances[i].DoubleValue = overlayGroup.OpenChance;
            OccupiedChances[i].DoubleValue = overlayGroup.OverlapChance;
        }

        for (int i = configuration.OverlayGroups.Count; i < overlayNames.Length; i++)
        {
            overlayNames[i].Text = string.Empty;
            frameIndices[i].Text = string.Empty;
            OpenChances[i].DoubleValue = 0.0;
            OccupiedChances[i].DoubleValue = 0.0;
        }
    }
}
