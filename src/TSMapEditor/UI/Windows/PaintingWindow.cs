using MapEditorLibrary.Mutations.Classes;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using System;
using TSMapEditor.UI.Controls;
using TSMapEditor.UI.Windows.TerrainGenerator;

namespace TSMapEditor.UI.Windows;

public class PaintingWindow : SelectObjectWindow<TerrainGeneratorConfiguration>
{
    public PaintingWindow(WindowManager windowManager, TerrainGeneratorConfigWindow generatorWindow) : base(windowManager)
    {
        this.generatorWindow = generatorWindow;
    }

    private readonly TerrainGeneratorConfigWindow generatorWindow;
    private EditorButton btnSelect;
    private XNALabel lblNoPresets;

    public override void Initialize()
    {
        Name = nameof(PaintingWindow);
        base.Initialize();

        btnSelect = FindChild<EditorButton>(nameof(btnSelect));
        lblNoPresets = FindChild<XNALabel>(nameof(lblNoPresets));
    }

    public void Open() => Open(SelectedObject ?? generatorWindow.TerrainGeneratorConfig);

    protected override void ListObjects()
    {
        var previous = SelectedObject;
        lbObjectList.SelectedIndex = -1;
        lbObjectList.Clear();
        int selectedIndex = 0;

        // A custom preset may have been added or deleted since the last time the dialog was opened.
        foreach (var preset in generatorWindow.Presets)
        {
            if (preset == previous)
                selectedIndex = lbObjectList.Items.Count;

            lbObjectList.AddItem(new XNAListBoxItem
            {
                Text = preset.IsUserConfiguration ? string.Format(Translate(this, "CustomPreset", "{0} (custom)"), preset.Name) : preset.Name,
                Tag = preset,
                TextColor = preset.Color ?? lbObjectList.DefaultItemColor
            });
        }

        lblNoPresets.Visible = lbObjectList.Items.Count == 0;
        lbObjectList.SelectedIndex = lblNoPresets.Visible ? -1 : selectedIndex;
        btnSelect.AllowClick = lbObjectList.SelectedItem != null;
    }

    protected override void LbObjectList_SelectedIndexChanged(object sender, EventArgs e)
    {
        SelectedObject = (TerrainGeneratorConfiguration)lbObjectList.SelectedItem?.Tag;
        btnSelect.AllowClick = SelectedObject != null;
    }
}
