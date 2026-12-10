namespace MapEditorMCP.Infos;

internal sealed class MapBaseNodeInfo
{
    public MapBaseNodeInfo(string house, int index, string buildingType, int x, int y)
    {
        House = house;
        Index = index;
        BuildingType = buildingType;
        X = x;
        Y = y;
    }

    public string House { get; }
    public int Index { get; }
    public string BuildingType { get; }
    public int X { get; }
    public int Y { get; }
}
