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
using TSMapEditor.UI.Sidebar;

namespace TSMapEditor.UI.Windows.TerrainGenerator;

/// <summary>
/// A panel that allows the user to customize how the terrain 
/// generator places overlay on the map.
/// </summary>
public class TerrainGeneratorOverlayGroupsPanel : TerrainGeneratorTypeGroupsPanel<OverlayType>
{
    public TerrainGeneratorOverlayGroupsPanel(WindowManager windowManager, Map map, SelectTerrainGeneratorTypesWindow selectTypesWindow)
        : base(windowManager, selectTypesWindow, SidebarMode.Overlay)
    {
        this.map = map;
    }

    private readonly Map map;
    private readonly EditorTextBox[] frameIndices = new EditorTextBox[MaxGroupCount];

    protected override EditorTextBox AddGroupInputs(int index, int y, int right)
    {
        var selOverlayType = AddTypeSelector(index, y, Constants.UIEmptySideSpace + 220, "OverlayType",
            Translate(this, "OverlayNameType", "Overlay Type Name (Group #{0})"));

        var lblFrameIndices = new XNALabel(WindowManager);
        lblFrameIndices.Name = nameof(lblFrameIndices) + index;
        lblFrameIndices.X = selOverlayType.Right + Constants.UIHorizontalSpacing;
        lblFrameIndices.Y = y;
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

    protected override void SetSelection(int index, IReadOnlyList<OverlayType> types)
    {
        // Clear frame indexes if the overlay is changed; different overlay types typically also have different frames.
        // A blank field allows all frames.
        var previous = GetSelection(index).SingleOrDefault();
        if (previous != null && previous != types.SingleOrDefault())
            frameIndices[index].Text = string.Empty;

        base.SetSelection(index, types);
    }

    public List<TerrainGeneratorOverlayGroup> GetOverlayGroups()
    {
        var overlayGroups = new List<TerrainGeneratorOverlayGroup>();

        for (int i = 0; i < MaxGroupCount; i++)
        {
            var overlayType = GetSelection(i).SingleOrDefault();
            if (overlayType == null)
                continue;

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
        for (int i = 0; i < MaxGroupCount; i++)
        {
            var group = configuration.OverlayGroups.ElementAtOrDefault(i);

            SetSelection(i, group == null ? [] : [group.OverlayType]);
            frameIndices[i].Text = group?.FrameIndices == null
                ? string.Empty
                : string.Join(",", group.FrameIndices.Select(index => index.ToString(CultureInfo.InvariantCulture)));
            OpenChances[i].DoubleValue = group?.OpenChance ?? 0.0;
            OccupiedChances[i].DoubleValue = group?.OverlapChance ?? 0.0;
        }
    }
}
