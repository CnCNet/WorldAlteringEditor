using MapEditorLibrary;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using System;
using System.Collections.Generic;

namespace TSMapEditor.UI.Sidebar;

/// <summary>
/// A category in a tree view.
/// </summary>
public class TreeViewCategory : TreeViewNode
{
    public List<TreeViewNode> Nodes { get; set; } = new List<TreeViewNode>();
    public bool IsOpened { get; set; }
}

/// <summary>
/// A node in a tree view.
/// </summary>
public class TreeViewNode
{
    public Texture2D Texture { get; set; }
    public Texture2D RemapTexture { get; set; }
    public Color RemapColor { get; set; }
    public string Text { get; set; }
    public object Tag { get; set; }
}

public class TreeView : EditorPanel
{
    private const int MARGIN = Constants.UIEmptyTopSpace;

    public TreeView(WindowManager windowManager) : base(windowManager)
    {
        DrawMode = ControlDrawMode.UNIQUE_RENDER_TARGET;
        ScrollBar = new XNAScrollBar(WindowManager);
        ScrollBar.Name = "TreeViewScrollBar";
        ScrollBar.ScrollStep = LineHeight;
    }

    public event EventHandler SelectedItemChanged;
    public event EventHandler HoveredItemChanged;

    protected XNAScrollBar ScrollBar;

    private int _lineHeight = Constants.UITreeViewLineHeight;

    /// <summary>
    /// Gets or sets the height of a single item text in the tree view.
    /// </summary>
    public int LineHeight
    {
        get => _lineHeight;
        set { _lineHeight = value; ScrollBar.ScrollStep = value; }
    }

    public int CategoryMargin { get; set; } = 5;

    private int CategoryHeight => LineHeight + CategoryMargin * 2;

    /// <summary>
    /// Gets or sets the distance between the text of a tree view item
    /// and the panel border in pixels.
    /// </summary>
    public int TextBorderDistance { get; set; } = 3;

    private int _viewTop;

    public int ViewTop
    {
        get => _viewTop;
        set
        {
            if (value != _viewTop)
            {
                _viewTop = value;
                //TopIndexChanged?.Invoke(this, EventArgs.Empty);
                ScrollBar.RefreshButtonY(_viewTop);
            }
        }
    }

    private TreeViewNode _selectedNode;
    public TreeViewNode SelectedNode
    {
        get => _selectedNode;
        set
        {
            if (_selectedNode != value)
            {
                _selectedNode = value;
                SelectedItemChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private TreeViewNode _hoveredNode;
    public TreeViewNode HoveredNode
    {
        get => _hoveredNode;
        set
        {
            if (_hoveredNode != value)
            {
                _hoveredNode = value;
                HoveredItemChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public List<TreeViewCategory> Categories { get; set; } = new List<TreeViewCategory>();

    public void AddCategory(TreeViewCategory category)
    {
        Categories.Add(category);
        ApplyFilter();
    }

    private string filterText;
    private Dictionary<TreeViewCategory, List<TreeViewNode>> filteredNodes;

    /// <summary>
    /// Hides all nodes whose text does not contain the given text.
    /// Categories without matching nodes are hidden and the remaining ones are shown opened.
    /// Pass null or an empty string to clear the filter.
    /// </summary>
    public void SetFilter(string text)
    {
        text = string.IsNullOrWhiteSpace(text) ? null : text.Trim();

        if (text == filterText)
            return;

        filterText = text;
        ApplyFilter();
        ViewTop = 0;
        RefreshScrollbar();
    }

    private void ApplyFilter()
    {
        if (filterText == null)
        {
            filteredNodes = null;
            return;
        }

        filteredNodes = new Dictionary<TreeViewCategory, List<TreeViewNode>>();

        foreach (var category in Categories)
        {
            var matches = category.Nodes.FindAll(n => n.Text != null && n.Text.Contains(filterText, StringComparison.OrdinalIgnoreCase));
            if (matches.Count > 0)
                filteredNodes[category] = matches;
        }
    }

    private static readonly List<TreeViewNode> emptyNodes = new List<TreeViewNode>();

    private List<TreeViewNode> GetVisibleNodes(TreeViewCategory category)
    {
        if (filteredNodes == null)
            return category.Nodes;

        return filteredNodes.TryGetValue(category, out var list) ? list : emptyNodes;
    }

    private bool IsCategoryShown(TreeViewCategory category)
    {
        return filteredNodes == null || filteredNodes.ContainsKey(category);
    }

    private bool IsCategoryOpen(TreeViewCategory category)
    {
        return filteredNodes != null || category.IsOpened;
    }

    public void SelectNextNode()
    {
        if (Categories.Count == 0)
            return;

        if (SelectedNode == null)
            return;

        bool selectedNodeFound = false;

        foreach (var category in Categories)
        {
            var nodes = GetVisibleNodes(category);
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i] == SelectedNode)
                {
                    selectedNodeFound = true;

                    if (nodes.Count > i + 1)
                    {
                        SelectedNode = nodes[i + 1];
                        break;
                    }
                }
            }

            if (selectedNodeFound)
                break;
        }
    }

    public void SelectPreviousNode()
    {
        if (Categories.Count == 0)
            return;

        if (SelectedNode == null)
            return;

        bool selectedNodeFound = false;

        foreach (var category in Categories)
        {
            var nodes = GetVisibleNodes(category);
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i] == SelectedNode)
                {
                    selectedNodeFound = true;

                    if (i > 0)
                    {
                        SelectedNode = nodes[i - 1];
                        break;
                    }
                }
            }

            if (selectedNodeFound)
                break;
        }
    }

    /// <summary>
    /// Refreshes the scroll bar's status. Call when list box items are modified.
    /// </summary>
    public void RefreshScrollbar()
    {
        ScrollBar.Length = GetTotalContentHeight();
        ScrollBar.DisplayedPixelCount = Height - MARGIN * 2;
        ScrollBar.Refresh();
    }

    /// <summary>
    /// Selects the next node (after the currently selected one, wrapping around) that is
    /// visible with the current filter, and scrolls it into view.
    /// </summary>
    public void SelectNextVisibleMatch()
    {
        if (filterText == null)
            return;

        TreeViewNode first = null;
        TreeViewNode next = null;
        bool selectedFound = false;

        foreach (var category in Categories)
        {
            foreach (var node in GetVisibleNodes(category))
            {
                first ??= node;

                if (node == SelectedNode)
                    selectedFound = true;
                else if (selectedFound && next == null)
                    next = node;
            }
        }

        var target = next ?? first;
        if (target == null)
            return;

        SelectedNode = target;
        ScrollToNode(target);
    }

    private void ScrollToNode(TreeViewNode target)
    {
        int accumulatedHeight = 0;

        foreach (var category in Categories)
        {
            if (!IsCategoryShown(category))
                continue;

            accumulatedHeight += CategoryHeight;

            if (!IsCategoryOpen(category))
                continue;

            var nodes = GetVisibleNodes(category);
            int index = nodes.IndexOf(target);
            if (index > -1)
            {
                accumulatedHeight += index * LineHeight;

                if (accumulatedHeight + LineHeight + MARGIN > ViewTop + Height)
                    ViewTop += accumulatedHeight + LineHeight + MARGIN - (ViewTop + Height);
                else if (accumulatedHeight < ViewTop)
                    ViewTop = accumulatedHeight - LineHeight;

                RefreshScrollbar();
                return;
            }

            accumulatedHeight += nodes.Count * LineHeight;
        }
    }

    private int GetTotalContentHeight()
    {
        int height = 0;

        for (int i = 0; i < Categories.Count; i++)
        {
            if (!IsCategoryShown(Categories[i]))
                continue;

            height += CategoryMargin * 2 + LineHeight;

            if (IsCategoryOpen(Categories[i]))
            {
                height += GetVisibleNodes(Categories[i]).Count * LineHeight;
            }
        }

        return height;
    }

    /// <summary>
    /// Checks whether the tree view is scrolled so that
    /// the last item in the view is entirely visible.
    /// </summary>
    public bool IsScrolledToBottom()
    {
        return ViewTop + Height >= GetTotalContentHeight();
    }

    public void ScrollToBottom()
    {
        if (GetTotalContentHeight() < Height)
        {
            ViewTop = 0;
            return;
        }

        ViewTop = GetTotalContentHeight() - Height + MARGIN * 2;
    }

    public override void Initialize()
    {
        base.Initialize();

        ScrollBar.ClientRectangle = new Rectangle(Width - ScrollBar.ScrollWidth - 1,
            1, ScrollBar.ScrollWidth, Height - 2);
        ScrollBar.Scrolled += ScrollBar_Scrolled;
        AddChild(ScrollBar);
        ScrollBar.Refresh();

        ClientRectangleUpdated += TreeView_ClientRectangleUpdated;
    }

    private void TreeView_ClientRectangleUpdated(object sender, EventArgs e)
    {
        if (ScrollBar != null)
        {
            ScrollBar.ClientRectangle = new Rectangle(Width - ScrollBar.ScrollWidth - 1,
                1, ScrollBar.ScrollWidth, Height - 2);
            RefreshScrollbar();
        }
    }

    private void ScrollBar_Scrolled(object sender, EventArgs e)
    {
        ViewTop = ScrollBar.ViewTop;
    }

    public override void Kill()
    {
        for (int i = 0; i < Categories.Count; i++)
        {
            var category = Categories[i];
            if (category.Texture != null)
            {
                category.Texture.Dispose();
            }

            for (int n = 0; n < category.Nodes.Count; n++)
            {
                var node = category.Nodes[n];
                node.Texture?.Dispose();
                node.RemapTexture?.Dispose();
            }
        }

        base.Kill();
    }

    /// <summary>
    /// Handles input from a scroll wheel.
    /// </summary>
    public override void OnMouseScrolled(InputEventArgs inputEventArgs)
    {
        if (GetTotalContentHeight() < Height)
        {
            ViewTop = 0;
            return;
        }

        ViewTop -= Cursor.ScrollWheelValue * ScrollBar.ScrollStep;
        inputEventArgs.Handled = true;

        if (ViewTop < 0)
        {
            ViewTop = 0;
            return;
        }

        if (IsScrolledToBottom())
        {
            // Show as many items above the last item as possible
            ScrollToBottom();
        }

        base.OnMouseScrolled(inputEventArgs);
    }

    /// <summary>
    /// Updates the hovered item index while the cursor is on this control.
    /// </summary>
    public override void OnMouseOnControl()
    {
        HoveredNode = GetItemOnCursor(GetCursorPoint());

        base.OnMouseOnControl();   
    }

    public override void OnMouseLeave()
    {
        HoveredNode = null;

        base.OnMouseLeave();
    }

    public override void OnMouseLeftDown(InputEventArgs inputEventArgs)
    {
        inputEventArgs.Handled = true;

        var node = GetItemOnCursor(GetCursorPoint());

        if (node == null)
            return;

        var treeViewCategory = node as TreeViewCategory;
        if (treeViewCategory != null)
        {
            if (treeViewCategory.Nodes.Count == 0)
            {
                SelectedNode = node;
            }
            else if (filteredNodes == null)
            {
                treeViewCategory.IsOpened = !treeViewCategory.IsOpened;
                RefreshScrollbar();
            }
        }
        else
        {
            SelectedNode = node;
        }

        base.OnMouseLeftDown(inputEventArgs);
    }

    private TreeViewNode GetItemOnCursor(Point mouseLocation)
    {
        if (mouseLocation.X < 0)
            return null;

        if (ScrollBar.Visible)
        {
            if (mouseLocation.X > Width - ScrollBar.ScrollWidth)
                return null;
        }
        else if (mouseLocation.X > Width)
            return null;

        if (mouseLocation.Y > Height || mouseLocation.Y < MARGIN)
            return null;

        int height = MARGIN;
        int mouseY = mouseLocation.Y + ViewTop;

        for (int i = 0; i < Categories.Count; i++)
        {
            if (!IsCategoryShown(Categories[i]))
                continue;

            height += CategoryHeight;
            if (height > mouseY)
                return Categories[i];

            if (IsCategoryOpen(Categories[i]))
            {
                var nodes = GetVisibleNodes(Categories[i]);
                for (int j = 0; j < nodes.Count; j++)
                {
                    height += LineHeight;
                    if (height > mouseY)
                        return nodes[j];
                }
            }
        }

        return null;
    }

    public override void Draw(GameTime gameTime)
    {
        RemapColor = UISettings.ActiveSettings.PanelBackgroundColor;
        DrawPanel();

        int drawnWidth = Width;
        int height = MARGIN;
        for (int i = 0; i < Categories.Count; i++)
        {
            if (height > ViewTop + Height)
                break;

            TreeViewCategory category = Categories[i];
            if (!IsCategoryShown(category))
                continue;

            var visibleNodes = GetVisibleNodes(category);
            int x = TextBorderDistance;
            int y = height - ViewTop;

            if (ViewTop < height + CategoryHeight)
            {
                // This category header is at least partially visible, draw it!

                if (HoveredNode == category || SelectedNode == category)
                {
                    FillRectangle(new Rectangle(1, y, drawnWidth, CategoryHeight),
                        UISettings.ActiveSettings.FocusColor);
                }

                string text = null;
                if (category.Nodes.Count > 0)
                    text = IsCategoryOpen(category) ? "- " + category.Text : "+ " + category.Text;
                else
                    text = category.Text;

                DrawStringWithShadow(text, Constants.UIDefaultFont,
                    new Vector2(x, y + Renderer.GetSingleLineTextYPadding(Constants.UIDefaultFont, CategoryHeight)),
                    UISettings.ActiveSettings.AltColor);
            }

            height += CategoryHeight;
            y = height - ViewTop;

            if (IsCategoryOpen(category))
            {
                for (int j = 0; j < visibleNodes.Count; j++)
                {
                    if (height > ViewTop + Height)
                        break;

                    if (ViewTop < height + LineHeight)
                    {
                        // This node is at least partially visible, draw it!

                        var node = visibleNodes[j];
                        if (HoveredNode == node || SelectedNode == node)
                        {
                            FillRectangle(new Rectangle(1, y, drawnWidth, LineHeight),
                                UISettings.ActiveSettings.FocusColor);
                        }

                        if (node.Texture != null)
                        {
                            int textureHeight = node.Texture.Height;
                            int textureWidth = node.Texture.Width;
                            int textureYPosition = 0;

                            if (node.Texture.Height > LineHeight)
                            {
                                double scaleRatio = textureHeight / (double)LineHeight;
                                textureHeight = LineHeight;
                                textureWidth = (int)(textureWidth / scaleRatio);
                            }
                            else
                            {
                                textureYPosition = (LineHeight - textureHeight) / 2;
                            }

                            DrawTexture(node.Texture,
                                new Rectangle(Constants.UIEmptySideSpace,
                                y + textureYPosition,
                                textureWidth, textureHeight), Color.White);

                            if (node.RemapTexture != null)
                            {
                                DrawTexture(node.RemapTexture,
                                    new Rectangle(Constants.UIEmptySideSpace,
                                    y + textureYPosition,
                                    textureWidth, textureHeight), node.RemapColor);
                            }
                        }

                        x = TextBorderDistance + Constants.UITreeViewLineIndentation;
                        int textY = y + Renderer.GetSingleLineTextYPadding(Constants.UIDefaultFont, LineHeight);
                        DrawStringWithShadow(node.Text, Constants.UIDefaultFont, new Vector2(x, textY), UISettings.ActiveSettings.AltColor);
                    }

                    height += LineHeight;
                    y = height - ViewTop;
                }
            }
        }

        if (DrawBorders)
            DrawPanelBorders();

        DrawChildren(gameTime);
    }
}
