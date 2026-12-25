using MapEditorLibrary;
using MapEditorLibrary.CCEngine;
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
/// generator places terrain tiles on the map.
/// </summary>
public class TerrainGeneratorTileGroupsPanel : TerrainGeneratorGroupsPanel
{
    public TerrainGeneratorTileGroupsPanel(WindowManager windowManager, Map map) : base(windowManager)
    {
        this.map = map;
    }

    private readonly Map map;

    private readonly EditorPopUpSelector[] tileSetSelectors = new EditorPopUpSelector[MaxGroupCount];
    private readonly EditorTextBox[] tileIndices = new EditorTextBox[MaxGroupCount];

    private SelectTileSetWindow selectTileSetWindow;

    private EditorPopUpSelector openedTileSetSelector;

    public override void Initialize()
    {
        selectTileSetWindow = new SelectTileSetWindow(WindowManager, map);
        var tileSetDarkeningPanel = DarkeningPanel.InitializeAndAddToParentControlWithChild(WindowManager, Parent.Parent, selectTileSetWindow);
        tileSetDarkeningPanel.Hidden += TileSetDarkeningPanel_Hidden;

        base.Initialize();
    }

    protected override EditorTextBox AddGroupInputs(int index, int y, int right)
    {
        var lblTileSet = new XNALabel(WindowManager);
        lblTileSet.Name = nameof(lblTileSet) + index;
        lblTileSet.X = Constants.UIEmptySideSpace;
        lblTileSet.Y = y;
        lblTileSet.FontIndex = Constants.UIBoldFont;
        lblTileSet.Text = string.Format(Translate(this, "TileSetGroups", "Tile Set (Group #{0})"), index + 1);
        ContentPanel.AddChild(lblTileSet);

        var selTileSet = new EditorPopUpSelector(WindowManager);
        selTileSet.Name = nameof(selTileSet) + index;
        selTileSet.X = lblTileSet.X;
        selTileSet.Y = lblTileSet.Bottom + Constants.UIVerticalSpacing;
        selTileSet.Width = 220;
        ContentPanel.AddChild(selTileSet);
        tileSetSelectors[index] = selTileSet;
        selTileSet.LeftClick += SelTileSet_LeftClick;

        var lblTileIndices = new XNALabel(WindowManager);
        lblTileIndices.Name = nameof(lblTileIndices) + index;
        lblTileIndices.X = selTileSet.Right + Constants.UIHorizontalSpacing;
        lblTileIndices.Y = lblTileSet.Y;
        lblTileIndices.Text = Translate(this, "TileSetIndices", "Indexes of tiles to place (leave blank for all)");
        ContentPanel.AddChild(lblTileIndices);

        var tbTileIndices = new EditorTextBox(WindowManager);
        tbTileIndices.Name = nameof(tbTileIndices) + index;
        tbTileIndices.X = lblTileIndices.X;
        tbTileIndices.Y = selTileSet.Y;
        tbTileIndices.Width = right - tbTileIndices.X;
        ContentPanel.AddChild(tbTileIndices);
        tileIndices[index] = tbTileIndices;

        return tbTileIndices;
    }

    private void TileSetDarkeningPanel_Hidden(object sender, EventArgs e)
    {
        openedTileSetSelector.Tag = selectTileSetWindow.SelectedObject;

        if (selectTileSetWindow.SelectedObject == null)
            openedTileSetSelector.Text = string.Empty;
        else
            openedTileSetSelector.Text = selectTileSetWindow.SelectedObject.TranslatedName;
    }

    private void SelTileSet_LeftClick(object sender, System.EventArgs e)
    {
        openedTileSetSelector = (EditorPopUpSelector)sender;
        selectTileSetWindow.Open((TileSet)openedTileSetSelector.Tag);
    }

    public List<TerrainGeneratorTileGroup> GetTileGroups()
    {
        var tileGroups = new List<TerrainGeneratorTileGroup>();

        for (int i = 0; i < tileSetSelectors.Length; i++)
        {
            var tileSet = (TileSet)tileSetSelectors[i].Tag;
            if (tileSet == null)
                continue;

            List<int> tileIndexesInSet = null;
            string tileIndicesText = tileIndices[i].Text.Trim();
            if (!string.IsNullOrEmpty(tileIndicesText))
            {
                string[] parts = tileIndicesText.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                tileIndexesInSet = parts.Select(str => Conversions.IntFromString(str, -1)).ToList();
                int invalidElement = tileIndexesInSet.Find(index => index <= -1 || index >= tileSet.LoadedTileCount);

                if (invalidElement != 0) // this can never be 0 if an invalid element exists, because each valid tileset has at least 1 tile
                {
                    EditorMessageBox.Show(WindowManager, 
                        Translate(this, "GeneratorConfigError.TileSetNotFound.Title", "Generator Config Error"),
                        string.Format(Translate(this, "GeneratorConfigError.TileSetNotFound.Description",
                            "Tile with index '{0}' does not exist in tile set '{1}'!"), invalidElement, tileSet.TranslatedName),
                        MessageBoxButtons.OK);
                    return null;
                }
            }

            var tileGroup = new TerrainGeneratorTileGroup(tileSet, tileIndexesInSet,
                OpenChances[i].DoubleValue,
                OccupiedChances[i].DoubleValue);

            tileGroups.Add(tileGroup);
        }

        return tileGroups;
    }

    public void LoadConfig(TerrainGeneratorConfiguration configuration)
    {
        for (int i = 0; i < configuration.TileGroups.Count && i < MaxGroupCount; i++)
        {
            var tileGroup = configuration.TileGroups[i];

            tileSetSelectors[i].Text = tileGroup.TileSet.TranslatedName;
            tileSetSelectors[i].Tag = tileGroup.TileSet;

            if (tileGroup.TileIndicesInSet == null)
                tileIndices[i].Text = string.Empty;
            else
                tileIndices[i].Text = string.Join(",", tileGroup.TileIndicesInSet.Select(index => index.ToString(CultureInfo.InvariantCulture)));

            OpenChances[i].DoubleValue = tileGroup.OpenChance;
            OccupiedChances[i].DoubleValue = tileGroup.OverlapChance;
        }

        for (int i = configuration.TileGroups.Count; i < tileSetSelectors.Length; i++)
        {
            tileSetSelectors[i].Text = string.Empty;
            tileSetSelectors[i].Tag = null;
            tileIndices[i].Text = string.Empty;
            OpenChances[i].DoubleValue = 0.0;
            OccupiedChances[i].DoubleValue = 0.0;
        }
    }
}
