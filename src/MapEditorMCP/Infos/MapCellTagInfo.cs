namespace MapEditorMCP.Infos;

internal sealed class MapCellTagInfo
{
    public MapCellTagInfo(int x, int y, string tagId, string tagName)
    {
        X = x;
        Y = y;
        TagId = tagId;
        TagName = tagName;
    }

    public int X { get; }
    public int Y { get; }
    public string TagId { get; }
    public string TagName { get; }
}
