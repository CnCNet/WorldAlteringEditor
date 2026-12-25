using MapEditorLibrary;
using Microsoft.Xna.Framework;
using Rampastring.XNAUI;
using System;
using System.Collections.Generic;
using System.Linq;
using TSMapEditor.UI.Sidebar;

namespace TSMapEditor.UI.Controls;

/// <summary>
/// A tree that borrows item nodes and their previews from a sidebar tree.
/// Multiple selection uses checkboxes. Single selection uses the regular tree view.
/// </summary>
public sealed class CheckedTreeView : TreeView
{
    public CheckedTreeView(WindowManager windowManager) : base(windowManager)
    {
        OwnsTextures = false;
        TextBorderDistance = Constants.UIHorizontalSpacing;
        checkBoxLineHeight = Math.Max(LineHeight, UISettings.ActiveSettings.CheckBoxCheckedTexture.Height) + 4;
    }

    private readonly int checkBoxLineHeight;
    private readonly HashSet<TreeViewNode> checkedNodes = [];
    private List<TreeViewCategory> allCategories = [];
    private string filter = string.Empty;
    private TreeViewNode lastClickedNode;

    public bool AllowMultiple { get; private set; }

    public IReadOnlyCollection<TreeViewNode> SelectedNodes => AllowMultiple ? checkedNodes : SelectedNode == null ? [] : [SelectedNode];

    public void SetItems(List<TreeViewCategory> categories, Func<TreeViewNode, bool> isSelected, bool allowMultiple = true)
    {
        AllowMultiple = allowMultiple;
        LineHeight = allowMultiple ? checkBoxLineHeight : Constants.UITreeViewLineHeight;
        HoverOpacity = allowMultiple ? 1f : 0.5f;
        allCategories = categories;
        filter = string.Empty;
        checkedNodes.Clear();

        TreeViewNode selectedNode = null;

        foreach (var category in categories)
        {
            if (allowMultiple)
                checkedNodes.UnionWith(category.Nodes.Where(isSelected));
            else
                selectedNode ??= category.Nodes.FirstOrDefault(isSelected);

            category.IsOpened = allowMultiple ? category.Nodes.Any(checkedNodes.Contains) : category.Nodes.Contains(selectedNode);
        }

        if (checkedNodes.Count == 0 && selectedNode == null && categories.Count > 0)
            categories[0].IsOpened = true;

        ShowCategories(allCategories);

        if (selectedNode != null)
            SelectNode(selectedNode);
        else if (SelectedNode != null)
            SelectedNode = null;
        else
            OnSelectedItemChanged();
    }

    public void ClearSelection()
    {
        lastClickedNode = null;

        if (!AllowMultiple)
        {
            SelectedNode = null;
            return;
        }

        checkedNodes.Clear();
        OnSelectedItemChanged();
    }

    /// <summary>
    /// A matching category shows all its items. Otherwise its checkbox acts
    /// only on matching items, leaving checks outside the filter untouched.
    /// </summary>
    public void Filter(string text)
    {
        text = text.Trim();
        if (filter == text)
            return;

        filter = text;
        if (filter.Length == 0)
        {
            ShowCategories(allCategories);

            if (SelectedNode != null)
                SelectNode(SelectedNode);

            return;
        }

        var matches = new List<TreeViewCategory>();

        foreach (var category in allCategories)
        {
            var nodes = category.Text.Contains(filter, StringComparison.OrdinalIgnoreCase)
                ? category.Nodes
                : category.Nodes.FindAll(node => node.Text.Contains(filter, StringComparison.OrdinalIgnoreCase));

            if (nodes.Count > 0)
                matches.Add(new TreeViewCategory { Text = category.Text, Nodes = nodes, IsOpened = true });
        }

        ShowCategories(matches);
    }

    private void ShowCategories(List<TreeViewCategory> categories)
    {
        Categories = categories;
        lastClickedNode = null;
        HoveredNode = null;
        ViewTop = 0;
        RefreshScrollbar();
    }

    public override void OnLeftClick(InputEventArgs inputEventArgs)
    {
        // XNAUI checks for a double-click in OnLeftClick, so keep the previous row until it returns.
        base.OnLeftClick(inputEventArgs);
        lastClickedNode = HoveredNode;
    }

    public override void OnDoubleLeftClick(InputEventArgs inputEventArgs)
    {
        if (!AllowMultiple && SelectedNode != null && SelectedNode == lastClickedNode && SelectedNode == HoveredNode)
            base.OnDoubleLeftClick(inputEventArgs);
    }

    protected override void OnNodeMouseDown(TreeViewNode node, int x)
    {
        if (!AllowMultiple)
        {
            base.OnNodeMouseDown(node, x);
            return;
        }

        if (node is TreeViewCategory category)
        {
            if (x >= TextBorderDistance + UISettings.ActiveSettings.CheckBoxClearTexture.Width + Constants.UIHorizontalSpacing)
            {
                base.OnNodeMouseDown(node, x);
                return;
            }

            if (category.Nodes.All(checkedNodes.Contains))
                checkedNodes.ExceptWith(category.Nodes);
            else
                checkedNodes.UnionWith(category.Nodes);
        }
        else if (!checkedNodes.Remove(node))
            checkedNodes.Add(node);

        OnSelectedItemChanged();
    }

    protected override void DrawRowContent(TreeViewNode node, string text, int y, int height)
    {
        if (!AllowMultiple)
        {
            base.DrawRowContent(node, text, y, height);
            return;
        }

        var settings = UISettings.ActiveSettings;
        var checkBox = settings.CheckBoxClearTexture;
        int x = TextBorderDistance;
        int right = Width - ScrollBar.ScrollWidth - TextBorderDistance;
        int font = Constants.UIDefaultFont;
        bool partial = false;

        if (node is TreeViewCategory category)
        {
            int count = category.Nodes.Count(checkedNodes.Contains);

            if (count == category.Nodes.Count)
                checkBox = settings.CheckBoxCheckedTexture;
            else
                partial = count > 0;

            text += $" ({count}/{category.Nodes.Count})";
            font = Constants.UIBoldFont;
        }
        else
        {
            if (checkedNodes.Contains(node))
                checkBox = settings.CheckBoxCheckedTexture;

            x += checkBox.Width + Constants.UIHorizontalSpacing;
            int previewWidth = DrawNodeTexture(node, right, y, alignRight: true);
            right -= previewWidth + Constants.UIHorizontalSpacing;
        }

        DrawTexture(checkBox, new Rectangle(x, y + (height - checkBox.Height) / 2, checkBox.Width, checkBox.Height), Color.White);

        if (partial)
            FillRectangle(new Rectangle(x + 3, y + height / 2 - 1, checkBox.Width - 6, 3), settings.AltColor);

        x += checkBox.Width + Constants.UIHorizontalSpacing;

        text = Renderer.GetStringWithLimitedWidth(text, font, right - x);
        int textY = y + Renderer.GetSingleLineTextYPadding(font, height);

        DrawStringWithShadow(text, font, new Vector2(x, textY), settings.AltColor);
    }
}
