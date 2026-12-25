using MapEditorLibrary;
using Microsoft.Xna.Framework;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using System.Linq;
using TSMapEditor.UI.Controls;

namespace TSMapEditor.UI.Windows.TerrainGenerator;

/// <summary>
/// A vertically scrollable tab of terrain generator groups.
/// </summary>
public abstract class TerrainGeneratorGroupsPanel : XNAScrollPanel
{
    protected const int MaxGroupCount = 20;
    private const int VisibleGroupCount = 8;
    private const int ChanceWidth = 130;

    protected TerrainGeneratorGroupsPanel(WindowManager windowManager) : base(windowManager)
    {
        DrawBorders = true;
        AllowScroll = (false, true);
        AllowKeyboardInput = false;
        OverscrollMargin = new Point(0, Constants.UIEmptyBottomSpace);
    }

    protected EditorNumberTextBox[] OpenChances { get; } = new EditorNumberTextBox[MaxGroupCount];
    protected EditorNumberTextBox[] OccupiedChances { get; } = new EditorNumberTextBox[MaxGroupCount];

    public override void Initialize()
    {
        base.Initialize();

        BackgroundTexture = AssetLoader.GetSolidUITexture(Color.White);

        string openChanceText = Translate(this, "OpenCellChance", "Open cell chance:");
        string occupiedChanceText = Translate(this, "OccupiedCellChance", "Occupied cell chance:");
        int occupiedChanceX = Width - VerticalScrollBar.ScrollWidth - Constants.UIEmptySideSpace - ChanceWidth;
        int openChanceX = occupiedChanceX - Constants.UIHorizontalSpacing - ChanceWidth;
        int y = Constants.UIEmptyTopSpace;

        for (int i = 0; i < MaxGroupCount; i++)
        {
            var input = AddGroupInputs(i, y, openChanceX - Constants.UIHorizontalSpacing);
            OpenChances[i] = AddChanceField("OpenChance" + i, openChanceText, openChanceX, y, input.Y);
            OccupiedChances[i] = AddChanceField("OccupiedChance" + i, occupiedChanceText, occupiedChanceX, y, input.Y);

            if (i == 0)
                ScrollStep = input.Bottom - y + Constants.UIEmptyTopSpace;

            if (i + 1 == VisibleGroupCount)
                Height = input.Bottom + Constants.UIEmptyBottomSpace;

            y = input.Bottom + Constants.UIEmptyTopSpace;
        }

        UIHelpers.AutoAssignTextBoxNextControls(ContentPanel);

        foreach (var textBox in ContentPanel.Children.OfType<XNATextBox>())
        {
            textBox.SelectedChanged += (s, e) =>
            {
                if (WindowManager.SelectedControl == textBox)
                    ScrollTo(new Rectangle(0, textBox.Bottom - ScrollStep, ViewSize.X, ScrollStep + Constants.UIEmptyBottomSpace));
            };
        }
    }

    /// <summary>
    /// Adds the group-specific fields up to the given right edge and returns the last input for row alignment.
    /// </summary>
    protected abstract EditorTextBox AddGroupInputs(int index, int y, int right);

    private EditorNumberTextBox AddChanceField(string name, string text, int x, int labelY, int inputY)
    {
        var label = new XNALabel(WindowManager);
        label.Name = "lbl" + name;
        label.X = x;
        label.Y = labelY;
        label.Text = text;
        ContentPanel.AddChild(label);

        var textBox = new EditorNumberTextBox(WindowManager);
        textBox.Name = "tb" + name;
        textBox.X = x;
        textBox.Y = inputY;
        textBox.AllowDecimals = true;
        textBox.Width = ChanceWidth;
        ContentPanel.AddChild(textBox);

        return textBox;
    }

    public override void Draw(GameTime gameTime)
    {
        RemapColor = UISettings.ActiveSettings.PanelBackgroundColor;
        base.Draw(gameTime);
    }
}
