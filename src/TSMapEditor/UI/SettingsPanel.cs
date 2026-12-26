using MapEditorLibrary.GameMath;
using MapEditorLibrary.Misc;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using System;
using System.Globalization;
using System.Windows.Forms;
using TSMapEditor.Rendering;
using TSMapEditor.Settings;
using TSMapEditor.UI.Controls;
using TSMapEditor.UI.Windows;

namespace TSMapEditor.UI;

/// <summary>
/// A single screen resolution.
/// </summary>
sealed class ScreenResolution : IComparable<ScreenResolution>
{
    public ScreenResolution(int width, int height)
    {
        Width = width;
        Height = height;
    }

    /// <summary>
    /// The width of the resolution in pixels.
    /// </summary>
    public int Width { get; set; }

    /// <summary>
    /// The height of the resolution in pixels.
    /// </summary>
    public int Height { get; set; }

    public override string ToString()
    {
        return Width + "x" + Height;
    }

    public int CompareTo(ScreenResolution res2)
    {
        if (this.Width < res2.Width)
            return -1;
        else if (this.Width > res2.Width)
            return 1;
        else // equal
        {
            if (this.Height < res2.Height)
                return -1;
            else if (this.Height > res2.Height)
                return 1;
            else return 0;
        }
    }

    public override bool Equals(object obj)
    {
        var resolution = obj as ScreenResolution;

        if (resolution == null)
            return false;

        return CompareTo(resolution) == 0;
    }

    public override int GetHashCode()
    {
        return Width * 10000 + Height;
    }
}

public class SettingsPanel : INItializableWindow
{
    public SettingsPanel(WindowManager windowManager) : base(windowManager)
    {
        CenterByDefault = false;
        BackgroundTexture = AssetLoader.GetSolidUITexture(UISettings.ActiveSettings.BackgroundColor);
    }

    private XNADropDown ddLanguage;
    private XNADropDown ddRenderScale;
    private XNADropDown ddTargetFPS;
    private XNACheckBox chkBorderless;
    private XNADropDown ddTheme;
    private XNADropDown ddScrollRate;
    private XNADropDown ddPowerSavingMode;
    private XNACheckBox chkUseSpriteFonts;
    private XNACheckBox chkGraphicsLevel;
    private XNACheckBox chkEnableWindowGlassEffect;
    private XNACheckBox chkEnableWindowDropShadowEffect;
    private XNACheckBox chkSmartScriptActionCloning;
    private XNACheckBox chkSmartScriptDefaultValues;
    private XNACheckBox chkQuickTriggerParameterSelection;
    private XNACheckBox chkAutoFillInteriorFormations;
    private EditorTextBox tbTextEditorPath;
    private XNACheckBox chkEnableMCPServer;
    private EditorNumberTextBox tbMCPServerPort;

    public override void Kill()
    {
        ddTheme.SelectedIndexChanged -= DdTheme_SelectedIndexChanged;
        base.Kill();
    }

    public override void Initialize()
    {
        Name = nameof(SettingsPanel);
        base.Initialize();

        ddLanguage = FindChild<XNADropDown>(nameof(ddLanguage));
        TranslatorSetup.Translations.ForEach(tr => ddLanguage.AddItem(new XNADropDownItem() { Text = tr.UIName, Tag = tr }));
        ddLanguage.SelectedIndexChanged += DdLanguage_SelectedIndexChanged;

        const int MinWidth = 1024;
        const int MinHeight = 600;
        int MaxWidth = Screen.PrimaryScreen.Bounds.Width;
        int MaxHeight = Screen.PrimaryScreen.Bounds.Height;

        ddRenderScale = FindChild<XNADropDown>(nameof(ddRenderScale));
        var renderScales = new double[] { 4.0, 2.5, 3.0, 2.5, 2.0, 1.75, 1.5, 1.25, 1.0, 0.75, 0.5 };
        for (int i = 0; i < renderScales.Length; i++)
        {
            Point2D screenSize = new Point2D((int)(MaxWidth / renderScales[i]), (int)(MaxHeight / renderScales[i]));
            if (screenSize.X > MinWidth && screenSize.Y > MinHeight)
            {
                ddRenderScale.AddItem(new XNADropDownItem() { Text = renderScales[i].ToString("F2", CultureInfo.InvariantCulture) + "x", Tag = renderScales[i] });
            }
        }

        ddTargetFPS = FindChild<XNADropDown>(nameof(ddTargetFPS));
        var targetFramerates = new int[] { 1000, 480, 240, 144, 120, 90, 75, 60, 30, 20 };
        foreach (int frameRate in targetFramerates)
            ddTargetFPS.AddItem(new XNADropDownItem() { Text = frameRate.ToString(CultureInfo.InvariantCulture), Tag = frameRate });

        ddTheme = FindChild<XNADropDown>(nameof(ddTheme));
        foreach (var theme in EditorThemes.Themes)
            ddTheme.AddItem(theme.Key);

        ddTheme.SelectedIndexChanged += DdTheme_SelectedIndexChanged;

        ddScrollRate = FindChild<XNADropDown>(nameof(ddScrollRate));
        var scrollRateNames = new string[] 
        { 
            Translate(this, "ScrollRateFastest", "Fastest"),
            Translate(this, "ScrollRateFaster", "Faster"),
            Translate(this, "ScrollRateFast", "Fast"),
            Translate(this, "ScrollRateNormal", "Normal"),
            Translate(this, "ScrollRateSlow", "Slow"),
            Translate(this, "ScrollRateSlower", "Slower"),
            Translate(this, "ScrollRateSlowest", "Slowest"),
        };
        var scrollRateValues = new int[] { 21, 18, 15, 12, 9, 6, 3 };
        for (int i = 0; i < scrollRateNames.Length; i++)
        {
            ddScrollRate.AddItem(new XNADropDownItem() { Text = scrollRateNames[i], Tag = scrollRateValues[i] });
        }

        ddPowerSavingMode = FindChild<XNADropDown>(nameof(ddPowerSavingMode));
        foreach (var mode in Enum.GetValues<PowerSavingMode>())
        {
            ddPowerSavingMode.AddItem(new XNADropDownItem()
            {
                Text = Translate(this, "PowerSavingMode" + mode, mode.ToString()),
                Tag = mode
            });
        }

        chkBorderless = FindChild<XNACheckBox>(nameof(chkBorderless));

        chkUseSpriteFonts = FindChild<XNACheckBox>(nameof(chkUseSpriteFonts));
        chkUseSpriteFonts.CheckedChanged += ChkUseSpriteFonts_CheckedChanged;

        chkGraphicsLevel = FindChild<XNACheckBox>(nameof(chkGraphicsLevel));

        chkEnableWindowGlassEffect = FindChild<XNACheckBox>(nameof(chkEnableWindowGlassEffect));
        chkEnableWindowDropShadowEffect = FindChild<XNACheckBox>(nameof(chkEnableWindowDropShadowEffect));

        chkSmartScriptActionCloning = FindChild<XNACheckBox>(nameof(chkSmartScriptActionCloning));

        chkSmartScriptDefaultValues = FindChild<XNACheckBox>(nameof(chkSmartScriptDefaultValues));

        chkQuickTriggerParameterSelection = FindChild<XNACheckBox>(nameof(chkQuickTriggerParameterSelection));

        chkAutoFillInteriorFormations = FindChild<XNACheckBox>(nameof(chkAutoFillInteriorFormations));

        tbTextEditorPath = FindChild<EditorTextBox>(nameof(tbTextEditorPath));

        chkEnableMCPServer = FindChild<XNACheckBox>(nameof(chkEnableMCPServer));
        tbMCPServerPort = FindChild<EditorNumberTextBox>(nameof(tbMCPServerPort));

        LoadSettings();
    }

    private void DdTheme_SelectedIndexChanged(object sender, EventArgs e)
    {
        if (ddTheme.SelectedItem == null)
            return;

        UISettings.ActiveSettings = EditorThemes.Themes[ddTheme.SelectedItem.Text];
    }

    private void DdLanguage_SelectedIndexChanged(object sender, EventArgs e)
    {
        if (ddLanguage.SelectedItem == null)
            return;

        WindowManager.AddCallback(() =>
        {
            TranslatorSetup.SetActiveTranslation(((Translation)ddLanguage.SelectedItem.Tag).InternalName);

            RefreshLayout();
        });
    }

    private void ChkUseSpriteFonts_CheckedChanged(object sender, EventArgs e)
    {
        RendererExtensions.SwapFonts();
    }

    private void LoadSettings()
    {
        var userSettings = UserSettings.Instance;

        ddLanguage.SelectedIndex = TranslatorSetup.ActiveTranslation.Index;
        ddRenderScale.SelectedIndex = ddRenderScale.Items.FindIndex(i => (double)i.Tag == userSettings.RenderScale.GetValue());
        ddTargetFPS.SelectedIndex = ddTargetFPS.Items.FindIndex(item => (int)item.Tag == userSettings.TargetFPS.GetValue());

        int selectedTheme = ddTheme.Items.FindIndex(i => i.Text == userSettings.Theme);
        if (selectedTheme == -1)
            selectedTheme = ddTheme.Items.FindIndex(i => i.Text == "Default");
        ddTheme.SelectedIndex = selectedTheme;
        ddScrollRate.SelectedIndex = ddScrollRate.Items.FindIndex(item => (int)item.Tag == userSettings.ScrollRate.GetValue());
        ddPowerSavingMode.SelectedIndex = ddPowerSavingMode.Items.FindIndex(item => (PowerSavingMode)item.Tag == userSettings.PowerSaving.GetValue());

        chkBorderless.Checked = userSettings.Borderless;
        chkUseSpriteFonts.Checked = userSettings.UseSpriteFonts;
        chkGraphicsLevel.Checked = userSettings.GraphicsLevel > 0;
        chkEnableWindowGlassEffect.Checked = userSettings.EnableWindowGlassEffect;
        chkEnableWindowDropShadowEffect.Checked = userSettings.EnableWindowDropShadowEffect;
        chkSmartScriptActionCloning.Checked = userSettings.SmartScriptActionCloning;
        chkSmartScriptDefaultValues.Checked = userSettings.SmartScriptActionDefaultValues;
        chkQuickTriggerParameterSelection.Checked = userSettings.QuickTriggerParameterSelection;
        chkAutoFillInteriorFormations.Checked = userSettings.AutoFillInteriorFormations;

        tbTextEditorPath.Text = userSettings.TextEditorPath;

        chkEnableMCPServer.Checked = userSettings.EnableMCP;
        tbMCPServerPort.Value = userSettings.MCPServerPort;
    }

    public bool Validate()
    {
        int minimumPort = 0;
        int maximumPort = ushort.MaxValue;

        if (tbMCPServerPort.Value < minimumPort || tbMCPServerPort.Value >= maximumPort)
        {
            EditorMessageBox.Show(WindowManager, Translate(this, "InvalidMCPPort.Header", "Invalid MCP Port"), string.Format(Translate(this, "InvalidMCPPort.Description", "MCP port must be between {0} and {1}."), minimumPort, maximumPort), Windows.MessageBoxButtons.OK);
            return false;
        }

        return true;
    }

    public void ApplySettings()
    {
        var userSettings = UserSettings.Instance;

        userSettings.Language.UserDefinedValue = ((Translation)ddLanguage.SelectedItem.Tag).InternalName;
        userSettings.UseSpriteFonts.UserDefinedValue = chkUseSpriteFonts.Checked;
        userSettings.GraphicsLevel.UserDefinedValue = chkGraphicsLevel.Checked ? 1 : 0;
        userSettings.EnableWindowGlassEffect.UserDefinedValue = chkEnableWindowGlassEffect.Checked;
        userSettings.EnableWindowDropShadowEffect.UserDefinedValue = chkEnableWindowDropShadowEffect.Checked;
        userSettings.SmartScriptActionCloning.UserDefinedValue = chkSmartScriptActionCloning.Checked;
        userSettings.SmartScriptActionDefaultValues.UserDefinedValue = chkSmartScriptDefaultValues.Checked;
        userSettings.QuickTriggerParameterSelection.UserDefinedValue = chkQuickTriggerParameterSelection.Checked;
        userSettings.AutoFillInteriorFormations.UserDefinedValue = chkAutoFillInteriorFormations.Checked;

        userSettings.Theme.UserDefinedValue = ddTheme.SelectedItem.Text;
        if (ddScrollRate.SelectedItem != null)
            userSettings.ScrollRate.UserDefinedValue = (int)ddScrollRate.SelectedItem.Tag;

        if (ddPowerSavingMode.SelectedItem != null)
            userSettings.PowerSaving.UserDefinedValue = (PowerSavingMode)ddPowerSavingMode.SelectedItem.Tag;

        userSettings.Borderless.UserDefinedValue = chkBorderless.Checked;
        userSettings.FullscreenWindowed.UserDefinedValue = chkBorderless.Checked;

        if (ddRenderScale.SelectedItem != null)
            userSettings.RenderScale.UserDefinedValue = (double)ddRenderScale.SelectedItem.Tag;

        if (ddTargetFPS.SelectedItem != null)
        {
            userSettings.TargetFPS.UserDefinedValue = (int)ddTargetFPS.SelectedItem.Tag;
            WindowManager.Game.TargetElapsedTime = TimeSpan.FromMilliseconds(1000.0 / UserSettings.Instance.TargetFPS);
        }

        userSettings.TextEditorPath.UserDefinedValue = tbTextEditorPath.Text;

        UserSettings.Instance.EnableMCP.UserDefinedValue = chkEnableMCPServer.Checked;
        UserSettings.Instance.MCPServerPort.UserDefinedValue = tbMCPServerPort.Value;
    }
}
