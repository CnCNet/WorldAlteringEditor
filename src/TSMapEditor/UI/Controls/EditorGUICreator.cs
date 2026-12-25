using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using TSMapEditor.UI.TriggerGraph;
using TSMapEditor.UI.Windows;

namespace TSMapEditor.UI.Controls;

public class EditorGUICreator : GUICreator
{
    private EditorGUICreator()
    {
        AddControl(typeof(EditorPanel));
        AddControl(typeof(EditorButton));
        AddControl(typeof(MenuButton));
        AddControl(typeof(EditorDescriptionPanel));
        AddControl(typeof(EditorListBox));
        AddControl(typeof(CheckedTreeView));
        AddControl(typeof(EditorTextBox));
        AddControl(typeof(EditorNumberTextBox));
        AddControl(typeof(EditorSuggestionTextBox));
        AddControl(typeof(EditorListBoxSearchTextBox));
        AddControl(typeof(EditorPopUpSelector));
        AddControl(typeof(EditorLinkLabel));
        AddControl(typeof(SortButton));
        AddControl(typeof(ScriptActionListBox));
        AddControl(typeof(XNAScrollPanel));
        AddControl(typeof(TriggerParameterPanel));
        AddControl(typeof(QuickSearchResultsPanel));
        AddControl(typeof(ReferenceListPanel));
        AddControl(typeof(TriggerGraphPanel));
    }

    private static EditorGUICreator _instance;
    public static EditorGUICreator Instance
    {
        get
        {
            if (_instance == null)
                _instance = new EditorGUICreator();

            return _instance;
        }
    }
}
