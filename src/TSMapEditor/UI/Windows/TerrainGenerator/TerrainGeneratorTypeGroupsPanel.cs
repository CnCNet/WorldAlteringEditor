using MapEditorLibrary;
using MapEditorLibrary.Models;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using System;
using System.Collections.Generic;
using System.Linq;
using TSMapEditor.UI.Controls;
using TSMapEditor.UI.Sidebar;

namespace TSMapEditor.UI.Windows.TerrainGenerator;

/// <summary>
/// A terrain generator tab whose groups select object types with a tree view.
/// </summary>
public abstract class TerrainGeneratorTypeGroupsPanel<T> : TerrainGeneratorGroupsPanel where T : GameObjectType
{
    protected TerrainGeneratorTypeGroupsPanel(WindowManager windowManager, SelectTerrainGeneratorTypesWindow selectTypesWindow, SidebarMode mode)
        : base(windowManager)
    {
        this.selectTypesWindow = selectTypesWindow;
        this.mode = mode;
    }

    private readonly SelectTerrainGeneratorTypesWindow selectTypesWindow;
    private readonly SidebarMode mode;
    private readonly EditorPopUpSelector[] selectors = new EditorPopUpSelector[MaxGroupCount];

    protected XNAControl AddTypeSelector(int index, int y, int right, string name, string labelText)
    {
        var label = new XNALabel(WindowManager);
        label.Name = "lbl" + name + index;
        label.X = Constants.UIEmptySideSpace;
        label.Y = y;
        label.FontIndex = Constants.UIBoldFont;
        label.Text = string.Format(labelText, index + 1);
        ContentPanel.AddChild(label);

        var selector = new EditorPopUpSelector(WindowManager);
        selector.Name = "sel" + name + index;
        selector.X = label.X;
        selector.Y = label.Bottom + Constants.UIVerticalSpacing;
        selector.Width = right - selector.X;
        selector.Tag = Array.Empty<T>();
        selector.LeftClick += (s, e) => selectTypesWindow.Open(mode, GetSelection(index), types => SetSelection(index, types));
        ContentPanel.AddChild(selector);
        selectors[index] = selector;

        return selector;
    }

    protected IReadOnlyList<T> GetSelection(int index) => (IReadOnlyList<T>)selectors[index].Tag;

    protected virtual void SetSelection(int index, IReadOnlyList<T> types)
    {
        selectors[index].Tag = types;
        selectors[index].Text = string.Join(", ", types.Select(type => type.ININame));
    }
}
