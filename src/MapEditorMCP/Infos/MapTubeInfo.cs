namespace MapEditorMCP.Infos;

internal sealed record MapTubeInfo(int Index, int EntryX, int EntryY, int ExitX, int ExitY, int InitialFacing, List<int> Directions);

internal sealed record MapTubeList(int Revision, List<MapTubeInfo> Tubes);
