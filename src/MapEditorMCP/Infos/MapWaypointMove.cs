using System.ComponentModel;

namespace MapEditorMCP.Infos;

internal sealed class MapWaypointMove
{
    [Description("Identifier of the existing waypoint to move.")]
    public int Identifier { get; set; }

    [Description("X coordinate of the destination cell.")]
    public int X { get; set; }

    [Description("Y coordinate of the destination cell.")]
    public int Y { get; set; }
}
