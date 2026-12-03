using MapEditorLibrary;
using System;
using Rampastring.XNAUI;
using TSMapEditor.Settings;
using TSMapEditor.UI;
using TSMapEditor.UI.Controls;

namespace TSMapEditor.UI.Windows;

/// <summary>
/// Lets users edit application settings while a map is open.
/// </summary>
public class EditorSettingsWindow : INItializableWindow
{
    public EditorSettingsWindow(WindowManager windowManager, Action mcpSettingsChanged, Action displaySettingsChanged) : base(windowManager)
    {
        this.mcpSettingsChanged = mcpSettingsChanged;
        this.displaySettingsChanged = displaySettingsChanged;
        CenterByDefault = true;
    }

    private readonly Action mcpSettingsChanged;
    private readonly Action displaySettingsChanged;
    private SettingsPanel settingsPanel;

    public override void Initialize()
    {
        Name = nameof(EditorSettingsWindow);

        settingsPanel = new SettingsPanel(WindowManager);
        settingsPanel.X = Constants.UIEmptySideSpace;
        settingsPanel.Y = Constants.UIEmptyTopSpace;
        AddChild(settingsPanel);

        base.Initialize();

        settingsPanel.Height = settingsPanel.ContentBottom + Constants.UIEmptyBottomSpace;
        Width = settingsPanel.Right + Constants.UIEmptySideSpace;

        var btnApply = new EditorButton(WindowManager);
        btnApply.Name = nameof(btnApply);
        btnApply.Text = Translate(this, "Apply", "Apply");
        btnApply.Width = 95;
        btnApply.Height = Constants.UIButtonHeight;
        btnApply.X = Constants.UIEmptySideSpace;
        btnApply.Y = settingsPanel.Bottom + Constants.UIVerticalSpacing;
        AddChild(btnApply);
        btnApply.LeftClick += BtnApply_LeftClick;

        var btnClose = new EditorButton(WindowManager);
        btnClose.Name = nameof(btnClose);
        btnClose.Text = Translate(this, "Close", "Close");
        btnClose.Width = 95;
        btnClose.Height = Constants.UIButtonHeight;
        btnClose.X = Width - btnClose.Width - Constants.UIEmptySideSpace;
        btnClose.Y = btnApply.Y;
        AddChild(btnClose);
        btnClose.LeftClick += BtnClose_LeftClick;

        Height = btnApply.Bottom + Constants.UIEmptyBottomSpace;
    }

    public void Open()
    {
        settingsPanel.ReloadSettings();
        Show();
    }

    private void BtnApply_LeftClick(object sender, EventArgs e)
    {
        if (!settingsPanel.Validate())
            return;

        bool mcpConfigurationChanged = settingsPanel.MCPSettingsChanged;
        settingsPanel.ApplySettings();
        _ = UserSettings.Instance.SaveSettingsAsync();

        if (mcpConfigurationChanged)
            mcpSettingsChanged?.Invoke();

        displaySettingsChanged?.Invoke();

        Hide();
    }

    private void BtnClose_LeftClick(object sender, EventArgs e)
    {
        settingsPanel.ReloadSettings();
        Hide();
    }
}
