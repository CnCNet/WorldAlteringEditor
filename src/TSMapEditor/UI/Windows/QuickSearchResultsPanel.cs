using MapEditorLibrary;
using Microsoft.Xna.Framework;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using System;
using System.Collections.Generic;

namespace TSMapEditor.UI.Windows;

public sealed class QuickSearchResultsPanel : XNAScrollPanel
{
    private const int RowHeight = 48;

    public QuickSearchResultsPanel(WindowManager windowManager) : base(windowManager)
    {
        AllowScroll = (false, true);
        AllowKeyboardInput = false;
        ScrollStep = RowHeight;
    }

    public event EventHandler ResultDoubleClicked;

    public bool ColorTypeLabels { get; set; } = true;

    public QuickSearchResult SelectedResult => selectedIndex < 0 ? null : results[selectedIndex];

    private XNALabel lblMessage;
    private readonly List<ResultRow> rows = new List<ResultRow>();
    private XNAPanel listPanel;
    private IReadOnlyList<QuickSearchResult> results = Array.Empty<QuickSearchResult>();
    private int selectedIndex = -1;

    public override void Initialize()
    {
        base.Initialize();

        lblMessage = new XNALabel(WindowManager);
        lblMessage.Name = nameof(lblMessage);
        lblMessage.TextAnchor = LabelTextAnchorInfo.HORIZONTAL_CENTER;
        ContentPanel.AddChild(lblMessage);

        listPanel = new XNAPanel(WindowManager) { Name = nameof(listPanel), DrawBorders = false };
        ContentPanel.AddChild(listPanel);

        ClientRectangleUpdated += (s, e) => UpdateLayout();
        ViewPositionChanged += (s, e) => RefreshRows();
    }

    public void SetResults(IReadOnlyList<QuickSearchResult> results, string emptyMessage)
    {
        this.results = results;
        selectedIndex = results.Count == 0 ? -1 : 0;
        lblMessage.Visible = results.Count == 0;
        if (lblMessage.Visible)
            lblMessage.Text = emptyMessage;

        ScrollToTop();
        listPanel.Height = results.Count * RowHeight;
        UpdateLayout();
    }

    private void UpdateLayout()
    {
        lblMessage.AnchorPoint = new Vector2(Width / 2, Constants.UIEmptyTopSpace);
        listPanel.Width = ViewSize.X;
        RefreshRows();
    }

    public void MoveSelection(int delta)
    {
        if (results.Count == 0)
            return;

        int index = Math.Clamp(selectedIndex + delta, 0, results.Count - 1);
        SelectRow(index);
        ScrollTo(new Rectangle(0, index * RowHeight, listPanel.Width, RowHeight));
    }

    private void SelectRow(int index)
    {
        selectedIndex = index;
        RefreshRows();
    }

    private void RefreshRows()
    {
        // Reuse rows for the visible part of the list, including partially visible rows at either edge.
        var view = CurrentViewRectangle;
        int firstIndex = view.Top / RowHeight;
        int endIndex = Math.Min(results.Count, (view.Bottom + RowHeight - 1) / RowHeight);

        while (rows.Count < endIndex - firstIndex)
        {
            var row = new ResultRow(WindowManager);
            row.LeftClick += (s, e) => SelectRow(row.Index);
            row.DoubleLeftClick += (s, e) => ResultDoubleClicked?.Invoke(this, EventArgs.Empty);
            listPanel.AddChild(row);
            rows.Add(row);
        }

        for (int i = 0; i < rows.Count; i++)
        {
            int index = firstIndex + i;
            var row = rows[i];

            if (index >= endIndex)
            {
                row.Disable();
                continue;
            }

            row.Enable();
            row.SetResult(results[index], index, listPanel.Width, index == selectedIndex, ColorTypeLabels);
        }
    }

    private sealed class ResultRow : XNAPanel
    {
        private const int PreviewAreaWidth = 48;
        private const int VerticalPadding = 4;

        public ResultRow(WindowManager windowManager) : base(windowManager)
        {
            BackgroundTexture = AssetLoader.GetSolidUITexture(Color.White);
        }

        public int Index { get; private set; }

        private XNALabel lblName;
        private XNALabel lblType;
        private Rectangle previewBounds;
        private QuickSearchResult result;
        private QuickSearchResult lastClickedResult;
        private bool selected;

        public override void Initialize()
        {
            lblName = new XNALabel(WindowManager);
            lblName.Name = nameof(lblName);
            lblName.Y = VerticalPadding;
            lblName.FontIndex = Constants.UIBoldFont;
            lblName.TextColor = UISettings.ActiveSettings.AltColor;
            lblName.InputEnabled = false;
            AddChild(lblName);

            lblType = new XNALabel(WindowManager);
            lblType.Name = nameof(lblType);
            lblType.Y = 24;
            lblType.InputEnabled = false;
            AddChild(lblType);

            base.Initialize();
        }

        public void SetResult(QuickSearchResult result, int index, int width, bool selected, bool colorTypeLabels)
        {
            this.selected = selected;
            if (!selected)
                lastClickedResult = null;

            if (this.result == result && Index == index && Width == width)
                return;

            Index = index;
            this.result = result;
            lastClickedResult = null;
            ClientRectangle = new Rectangle(0, index * RowHeight + 1, width, RowHeight - 3);

            previewBounds = GetPreviewBounds();
            int textX = Constants.UIEmptySideSpace;
            if (!previewBounds.IsEmpty)
                textX += PreviewAreaWidth + Constants.UIHorizontalSpacing;

            int textWidth = width - textX - Constants.UIEmptySideSpace;
            lblName.X = textX;
            lblType.X = textX;
            lblName.Text = Renderer.GetStringWithLimitedWidth(result.DisplayName, lblName.FontIndex, textWidth);
            lblType.Text = Renderer.GetStringWithLimitedWidth(result.Type, lblType.FontIndex, textWidth);
            lblType.TextColor = colorTypeLabels ? result.TypeColor : UISettings.ActiveSettings.TextColor;
        }

        private Rectangle GetPreviewBounds()
        {
            var texture = result.Preview?.Texture;
            if (texture == null)
                return Rectangle.Empty;

            int maxHeight = Height - 2 * VerticalPadding;
            float scale = Math.Min(1f, Math.Min((float)PreviewAreaWidth / texture.Width, (float)maxHeight / texture.Height));
            int width = Math.Max(1, (int)Math.Round(texture.Width * scale));
            int height = Math.Max(1, (int)Math.Round(texture.Height * scale));

            return new Rectangle(Constants.UIEmptySideSpace + (PreviewAreaWidth - width) / 2, (Height - height) / 2, width, height);
        }

        public override void OnLeftClick(InputEventArgs inputEventArgs)
        {
            base.OnLeftClick(inputEventArgs);
            lastClickedResult = result;
        }

        public override void OnDoubleLeftClick(InputEventArgs inputEventArgs)
        {
            if (lastClickedResult == result)
                base.OnDoubleLeftClick(inputEventArgs);
        }

        public override void Draw(GameTime gameTime)
        {
            var settings = UISettings.ActiveSettings;
            RemapColor = selected ? settings.FocusColor : ((CustomUISettings)settings).ListBoxBackgroundColor;
            BorderColor = selected || IsActive ? result.TypeColor : result.TypeColor * 0.6f;

            base.Draw(gameTime);

            if (!previewBounds.IsEmpty)
                result.Preview.DrawPreview(this, previewBounds);
        }
    }
}
