using Rampastring.XNAUI.XNAControls;

namespace TSMapEditor.UI.Sidebar;

interface ISidebarObjectPanel
{
    XNASuggestionTextBox SearchBox { get; }
    TreeView ObjectTreeView { get; }
}
