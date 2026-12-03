using System.ComponentModel;

namespace MapEditorMCP.Infos;

public sealed class MapHouseColorAssignment
{
    [Description("INI name of the house returned by get_houses, for example \"United States House\".")]
    public string HouseName { get; set; }

    [Description("Color name defined in the map's rules, for example Aqua, Sky, NeonBlue or Purple.")]
    public string Color { get; set; }
}
