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

    private readonly EditorNumberTextBox[] openChances = new EditorNumberTextBox[MaxGroupCount];
    private readonly EditorNumberTextBox[] occupiedChances = new EditorNumberTextBox[MaxGroupCount];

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
            openChances[i] = AddChanceField("OpenChance" + i, openChanceText, openChanceX, y, input.Y);
            occupiedChances[i] = AddChanceField("OccupiedChance" + i, occupiedChanceText, occupiedChanceX, y, input.Y);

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
    protected abstract XNAControl AddGroupInputs(int index, int y, int right);

    protected double GetOpenChance(int index) => openChances[index].DoubleValue / 100.0;

    protected double GetOccupiedChance(int index) => occupiedChances[index].DoubleValue / 100.0;

    protected void SetChances(int index, double openChance, double occupiedChance)
    {
        openChances[index].DoubleValue = openChance * 100.0;
        occupiedChances[index].DoubleValue = occupiedChance * 100.0;
    }

    private EditorNumberTextBox AddChanceField(string name, string text, int x, int labelY, int inputY)
    {
        var label = new XNALabel(WindowManager);
        label.Name = "lbl" + name;
        label.X = x;
        label.Y = labelY;
        label.Text = text;
        ContentPanel.AddChild(label);

        var percentLabel = new XNALabel(WindowManager);
        percentLabel.Name = "lblPercent" + name;
        percentLabel.Text = Translate("TerrainGeneratorGroupsPanel.PercentSign", "%");
        ContentPanel.AddChild(percentLabel);
        percentLabel.X = x + ChanceWidth - percentLabel.Width;
        percentLabel.Y = inputY + (Constants.UITextBoxHeight - percentLabel.Height) / 2;

        var textBox = new EditorNumberTextBox(WindowManager);
        textBox.Name = "tb" + name;
        textBox.X = x;
        textBox.Y = inputY;
        textBox.AllowDecimals = true;
        textBox.Width = percentLabel.X - x - Constants.UIHorizontalSpacing;
        ContentPanel.AddChild(textBox);

        return textBox;
    }

    public override void Draw(GameTime gameTime)
    {
        RemapColor = UISettings.ActiveSettings.PanelBackgroundColor;
        base.Draw(gameTime);
    }
}
