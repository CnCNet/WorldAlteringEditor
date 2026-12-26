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

    public void DrawPreview(XNAControl control, Rectangle bounds)
    {
        control.DrawTexture(Texture, bounds, Color.White);

        if (RemapTexture != null)
            control.DrawTexture(RemapTexture, bounds, RemapColor);
    }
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

    protected void OnSelectedItemChanged() => SelectedItemChanged?.Invoke(this, EventArgs.Empty);

    protected XNAScrollBar ScrollBar;
    protected float HoverOpacity { get; set; } = 1f;

    /// <summary>
    /// Set to false for views that borrow their nodes from another tree.
    /// </summary>
    protected bool OwnsTextures { get; init; } = true;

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
                OnSelectedItemChanged();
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

    private string filter = string.Empty;

    /// <summary>
    /// All categories.
    /// </summary>
    public IReadOnlyList<TreeViewCategory> AllCategories { get; private set; } = [];

    /// <summary>
    /// The categories currently displayed, with only matching nodes when filtered.
    /// </summary>
    public IReadOnlyList<TreeViewCategory> Categories { get; private set; } = [];

    public bool IsFiltered => filter.Length > 0;
    protected bool MatchCategoryNames { get; init; }

    public void SetCategories(List<TreeViewCategory> categories)
    {
        AllCategories = categories;
        filter = string.Empty;
        ShowCategories(categories);
    }

    public void Filter(string text)
    {
        text = text.Trim();
        if (filter == text)
            return;

        filter = text;
        if (!IsFiltered)
        {
            ShowCategories(AllCategories);

            if (SelectedNode != null)
                SelectNode(SelectedNode);

            return;
        }

        var matches = new List<TreeViewCategory>();

        foreach (var category in AllCategories)
        {
            // Sidebar erasers are selectable rows without children.
            if (category.Nodes.Count == 0)
            {
                if (category.Tag != null && category.Text.Contains(filter, StringComparison.OrdinalIgnoreCase))
                    matches.Add(category);

                continue;
            }

            var nodes = MatchCategoryNames && category.Text.Contains(filter, StringComparison.OrdinalIgnoreCase)
                ? category.Nodes
                : category.Nodes.FindAll(node => node.Text.Contains(filter, StringComparison.OrdinalIgnoreCase));

            if (nodes.Count > 0)
                matches.Add(new TreeViewCategory { Text = category.Text, Nodes = nodes, IsOpened = true });
        }

        ShowCategories(matches);
    }

    protected virtual void ShowCategories(IReadOnlyList<TreeViewCategory> categories)
    {
        Categories = categories;
        HoveredNode = null;
        ViewTop = 0;
        RefreshScrollbar();
    }

    public void SelectNextNode() => SelectAdjacentNode(1);

    public void SelectPreviousNode() => SelectAdjacentNode(-1);

    private void SelectAdjacentNode(int step)
    {
        if (SelectedNode == null)
            return;

        foreach (var category in Categories)
        {
            int index = category.Nodes.IndexOf(SelectedNode);
            if (index < 0)
                continue;

            int nextIndex = index + step;
            if (nextIndex >= 0 && nextIndex < category.Nodes.Count)
                SelectNode(category.Nodes[nextIndex]);

            return;
        }
    }

    /// <summary>
    /// Refreshes the scroll bar's status. Call when list box items are modified.
    /// </summary>
    public void RefreshScrollbar()
    {
        ScrollBar.Length = GetTotalContentHeight();
        ScrollBar.DisplayedPixelCount = Height - MARGIN * 2;
        ViewTop = Math.Clamp(ViewTop, 0, Math.Max(0, ScrollBar.Length - ScrollBar.DisplayedPixelCount));
        ScrollBar.Refresh();
    }

    /// <summary>
    /// Selects a node in the current view, expanding its category and scrolling it into view.
    /// </summary>
    public bool SelectNode(TreeViewNode node)
    {
        int y = 0;
        foreach (var category in Categories)
        {
            if (category == node && category.Nodes.Count == 0)
            {
                SelectRow(node, y, CategoryHeight);
                return true;
            }

            y += CategoryHeight;

            int index = category.Nodes.IndexOf(node);
            if (index >= 0)
            {
                category.IsOpened = true;
                SelectRow(node, y + index * LineHeight, LineHeight);
                return true;
            }

            if (category.IsOpened)
                y += category.Nodes.Count * LineHeight;
        }

        return false;
    }

    private void SelectRow(TreeViewNode node, int y, int height)
    {
        SelectedNode = node;

        int viewHeight = Height - MARGIN * 2;
        if (y + height > ViewTop + viewHeight)
            ViewTop = y + height - viewHeight;
        else if (y < ViewTop)
            ViewTop = y;

        RefreshScrollbar();
    }

    private int GetTotalContentHeight()
    {
        int height = 0;

        for (int i = 0; i < Categories.Count; i++)
        {
            height += CategoryHeight;

            if (Categories[i].IsOpened)
            {
                height += Categories[i].Nodes.Count * LineHeight;
            }
        }

        return height;
    }

    /// <summary>
    /// Checks whether the tree view is scrolled so that
    /// the last item in the view is entirely visible.
    /// </summary>
    public bool IsScrolledToBottom() => ViewTop >= MaxViewTop;

    public void ScrollToBottom() => ViewTop = MaxViewTop;

    private int MaxViewTop => Math.Max(0, GetTotalContentHeight() + MARGIN * 2 - Height);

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
        if (OwnsTextures)
            DisposeTextures();

        base.Kill();
    }

    private void DisposeTextures()
    {
        foreach (var category in AllCategories)
        {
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
    }

    /// <summary>
    /// Handles input from a scroll wheel.
    /// </summary>
    public override void OnMouseScrolled(InputEventArgs inputEventArgs)
    {
        int maxViewTop = MaxViewTop;
        ViewTop = Math.Clamp(ViewTop - Cursor.ScrollWheelValue * ScrollBar.ScrollStep, 0, maxViewTop);

        if (maxViewTop == 0)
            return;

        inputEventArgs.Handled = true;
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

        var cursor = GetCursorPoint();
        var node = GetItemOnCursor(cursor);

        if (node == null)
            return;

        OnNodeMouseDown(node, cursor.X);
        base.OnMouseLeftDown(inputEventArgs);
    }

    protected virtual void OnNodeMouseDown(TreeViewNode node, int x)
    {
        if (node is TreeViewCategory category && category.Nodes.Count > 0)
        {
            category.IsOpened = !category.IsOpened;
            RefreshScrollbar();
        }
        else
        {
            SelectedNode = node;
        }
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

        int mouseY = mouseLocation.Y + ViewTop;
        if (mouseLocation.Y < 0 || mouseLocation.Y >= Height || mouseY < MARGIN)
            return null;

        int height = MARGIN;

        for (int i = 0; i < Categories.Count; i++)
        {
            height += CategoryHeight;
            if (height > mouseY)
                return Categories[i];

            if (Categories[i].IsOpened)
            {
                for (int j = 0; j < Categories[i].Nodes.Count; j++)
                {
                    height += LineHeight;
                    if (height > mouseY)
                        return Categories[i].Nodes[j];
                }
            }
        }

        return null;
    }

    private void DrawRow(TreeViewNode node, int y, int height)
    {
        if (HoveredNode == node || SelectedNode == node)
        {
            var color = UISettings.ActiveSettings.FocusColor;
            FillRectangle(new Rectangle(1, y, Width, height), SelectedNode == node ? color : color * HoverOpacity);
        }

        string text = node.Text;
        if (node is TreeViewCategory category && category.Nodes.Count > 0)
            text = (category.IsOpened ? "- " : "+ ") + text;

        DrawRowContent(node, text, y, height);
    }

    protected virtual void DrawRowContent(TreeViewNode node, string text, int y, int height)
    {
        int x = TextBorderDistance;
        if (node is not TreeViewCategory)
        {
            DrawNodeTexture(node, Constants.UIEmptySideSpace, y);
            x += Constants.UITreeViewLineIndentation;
        }

        int textY = y + Renderer.GetSingleLineTextYPadding(Constants.UIDefaultFont, height);
        DrawStringWithShadow(text, Constants.UIDefaultFont, new Vector2(x, textY), UISettings.ActiveSettings.AltColor);
    }

    /// <summary>
    /// Draws the preview within the row and returns its scaled width.
    /// </summary>
    protected int DrawNodeTexture(TreeViewNode node, int x, int y, bool alignRight = false)
    {
        if (node.Texture == null)
            return 0;

        int height = Math.Min(node.Texture.Height, LineHeight);
        int width = node.Texture.Width * height / node.Texture.Height;
        var bounds = new Rectangle(alignRight ? x - width : x, y + (LineHeight - height) / 2, width, height);

        node.DrawPreview(this, bounds);

        return width;
    }

    public override void Draw(GameTime gameTime)
    {
        RemapColor = UISettings.ActiveSettings.PanelBackgroundColor;
        DrawPanel();

        int y = MARGIN - ViewTop;

        foreach (var category in Categories)
        {
            if (y >= Height)
                break;

            if (y + CategoryHeight > 0)
                DrawRow(category, y, CategoryHeight);

            y += CategoryHeight;

            if (!category.IsOpened)
                continue;

            foreach (var node in category.Nodes)
            {
                if (y >= Height)
                    break;

                if (y + LineHeight > 0)
                    DrawRow(node, y, LineHeight);

                y += LineHeight;
            }
        }

        if (DrawBorders)
            DrawPanelBorders();

        DrawChildren(gameTime);
    }
}
