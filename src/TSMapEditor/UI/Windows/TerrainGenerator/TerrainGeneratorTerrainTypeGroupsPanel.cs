using MapEditorLibrary.Models;
using MapEditorLibrary.Mutations.Classes;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using System.Collections.Generic;
using System.Linq;
using TSMapEditor.UI.Sidebar;

namespace TSMapEditor.UI.Windows.TerrainGenerator;

/// <summary>
/// A panel that allows the user to customize how the terrain
/// generator places terrain types on the map.
/// </summary>
public class TerrainGeneratorTerrainTypeGroupsPanel : TerrainGeneratorTypeGroupsPanel<TerrainType>
{
    public TerrainGeneratorTerrainTypeGroupsPanel(WindowManager windowManager, SelectTerrainGeneratorTypesWindow selectTypesWindow)
        : base(windowManager, selectTypesWindow, SidebarMode.TerrainObjects)
    {
    }

    protected override XNAControl AddGroupInputs(int index, int y, int right)
    {
        return AddTypeSelector(index, y, right, "TerrainTypes", Translate(this, "TerrainTypeGroups", "Terrain Types (Group #{0})"));
    }

    public List<TerrainGeneratorTerrainTypeGroup> GetTerrainTypeGroups()
    {
        var groups = new List<TerrainGeneratorTerrainTypeGroup>();

        for (int i = 0; i < MaxGroupCount; i++)
        {
            var types = GetSelection(i);
            if (types.Count == 0)
                continue;

            groups.Add(new TerrainGeneratorTerrainTypeGroup([.. types], OpenChances[i].DoubleValue, OccupiedChances[i].DoubleValue));
        }

        return groups;
    }

    public void LoadConfig(TerrainGeneratorConfiguration configuration)
    {
        for (int i = 0; i < MaxGroupCount; i++)
        {
            var group = configuration.TerrainTypeGroups.ElementAtOrDefault(i);

            SetSelection(i, group?.TerrainTypes ?? []);
            OpenChances[i].DoubleValue = group?.OpenChance ?? 0.0;
            OccupiedChances[i].DoubleValue = group?.OverlapChance ?? 0.0;
        }
    }
}
