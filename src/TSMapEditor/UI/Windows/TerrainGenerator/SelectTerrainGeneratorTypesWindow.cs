using MapEditorLibrary;
using MapEditorLibrary.Models;
using Microsoft.Xna.Framework.Input;
using Rampastring.XNAUI;
using Rampastring.XNAUI.Input;
using Rampastring.XNAUI.XNAControls;
using System;
using System.Collections.Generic;
using System.Linq;
using TSMapEditor.UI.Controls;
using TSMapEditor.UI.Sidebar;

namespace TSMapEditor.UI.Windows.TerrainGenerator;

/// <summary>
/// Allows a user to select a terrain generator group's object types.
/// </summary>
public class SelectTerrainGeneratorTypesWindow : INItializableWindow
{
    public SelectTerrainGeneratorTypesWindow(WindowManager windowManager, EditorSidebar sidebar) : base(windowManager)
    {
        this.sidebar = sidebar;
    }

    private readonly EditorSidebar sidebar;
    private CheckedTreeView treeView;
    private EditorTextBox tbSearch;
    private XNALabel lblTitle;
    private XNALabel lblNoMatches;
    private EditorButton btnClear;
    private Action applySelection;

    public override void Initialize()
    {
        Name = nameof(SelectTerrainGeneratorTypesWindow);
        base.Initialize();

        treeView = FindChild<CheckedTreeView>(nameof(treeView));
        tbSearch = FindChild<EditorTextBox>(nameof(tbSearch));
        lblTitle = FindChild<XNALabel>(nameof(lblTitle));
        lblNoMatches = FindChild<XNALabel>(nameof(lblNoMatches));
        btnClear = FindChild<EditorButton>(nameof(btnClear));
        var lblSelected = FindChild<XNALabel>("lblSelected");
        var btnApply = FindChild<EditorButton>("btnApply");

        tbSearch.TextChanged += (s, e) =>
        {
            treeView.Filter(tbSearch.Text);
            lblNoMatches.Visible = treeView.Categories.Count == 0;
        };

        tbSearch.EnterPressed += (s, e) =>
        {
            if (!treeView.AllowMultiple)
                ConfirmSelection();
        };

        treeView.SelectedItemChanged += (s, e) =>
        {
            if (treeView.AllowMultiple)
            {
                lblSelected.Text = string.Format(Translate(this, "SelectedCount", "{0} selected"), treeView.SelectedNodes.Count);
            }
            else
            {
                lblSelected.Text = Renderer.GetStringWithLimitedWidth(treeView.SelectedNode?.Text ?? string.Empty,
                    lblSelected.FontIndex, btnApply.X - lblSelected.X - Constants.UIEmptySideSpace);
            }
        };

        treeView.DoubleLeftClick += (s, e) => ConfirmSelection();
        btnClear.LeftClick += (s, e) => treeView.ClearSelection();
        btnApply.LeftClick += (s, e) => ConfirmSelection();
        Keyboard.OnKeyDown += Keyboard_OnKeyDown;
    }

    public override void Kill()
    {
        Keyboard.OnKeyDown -= Keyboard_OnKeyDown;

        base.Kill();
    }

    private void Keyboard_OnKeyDown(object sender, KeyPressEventArgs e)
    {
        if (e.PressedKey == Keys.Enter && Enabled && WindowManager.HasFocus && !treeView.AllowMultiple)
        {
            e.Handled = true;
            ConfirmSelection();
        }
    }

    private void ConfirmSelection()
    {
        if (IsClosing)
            return;

        applySelection();
        Hide();
    }

    public void Open<T>(SidebarMode mode, IReadOnlyList<T> selection, Action<List<T>> onApply) where T : GameObjectType
    {
        lblTitle.Text = mode switch
        {
            SidebarMode.TerrainObjects => Translate(this, "TerrainTitle", "Select Terrain Types"),
            SidebarMode.Smudges => Translate(this, "SmudgeTitle", "Select Smudge Types"),
            SidebarMode.Overlay => Translate(this, "OverlayTitle", "Select Overlay Type"),
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };

        bool allowMultiple = mode != SidebarMode.Overlay;
        btnClear.Text = allowMultiple ? Translate(this, "btnClear.Text", "Clear All") : Translate(this, "Clear", "Clear");

        var selected = selection.ToHashSet();
        var categories = new List<TreeViewCategory>();

        foreach (var category in sidebar.GetObjectCategories(mode))
        {
            // Exclude sidebar tools such as erasers, collections and connected overlays.
            var nodes = category.Nodes.FindAll(node => node.Tag is T);

            if (nodes.Count > 0)
                categories.Add(new TreeViewCategory { Text = category.Text, Nodes = nodes });
        }

        // Older presets can include types that are no longer available.
        var otherTypes = selected.Except(categories.SelectMany(c => c.Nodes).Select(n => (T)n.Tag));
        var otherCategory = new TreeViewCategory { Text = Translate(this, "OtherPresetTypes", "Other preset types") };

        foreach (var type in otherTypes)
            otherCategory.Nodes.Add(new TreeViewNode { Text = $"{type.GetEditorDisplayName()} ({type.ININame})", Tag = type });

        if (otherCategory.Nodes.Count > 0)
            categories.Add(otherCategory);

        applySelection = () => onApply(GetSelection(selection));
        treeView.SetItems(categories, node => selected.Contains((T)node.Tag), allowMultiple);
        tbSearch.Text = string.Empty;
        lblNoMatches.Visible = categories.Count == 0;
        Show();
        WindowManager.SelectedControl = tbSearch;
    }

    private List<T> GetSelection<T>(IReadOnlyList<T> initialSelection) where T : GameObjectType
    {
        var selected = treeView.SelectedNodes.Select(node => (T)node.Tag).ToHashSet();

        // Preserve the order and weighting of repeated entries in existing presets.
        var result = initialSelection.Where(selected.Contains).ToList();
        result.AddRange(selected.Except(initialSelection));

        return result;
    }
}
