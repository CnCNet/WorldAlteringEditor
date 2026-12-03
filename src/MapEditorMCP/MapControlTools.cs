using MapEditorLibrary;
using MapEditorLibrary.GameMath;
using MapEditorLibrary.Models;
using Microsoft.Xna.Framework;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using Rampastring.Tools;
using System.ComponentModel;

namespace MapEditorMCP;

/// <summary>
/// MCP tools that change the map's total size and its playable area (LocalSize).
/// </summary>
[McpServerToolType]
internal sealed class MapControlTools
{
    public MapControlTools(Map map, GameThreadDispatcher gameThreadDispatcher)
    {
        this.map = map;
        this.gameThreadDispatcher = gameThreadDispatcher;
    }

    private readonly Map map;
    private readonly GameThreadDispatcher gameThreadDispatcher;

    [McpServerTool(Name = "get_map_size", ReadOnly = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("Returns the map's total size in cells, its playable area (the area inside the map that the game shows to players), " +
        "and the largest width and height the editor supports.")]
    public Task<MapSizeInfo> GetMapSize(CancellationToken cancellationToken = default)
    {
        Logger.Log($"{nameof(MapControlTools)}.{nameof(GetMapSize)}");
        return gameThreadDispatcher.InvokeAsync(() => CreateSizeInfo(), cancellationToken);
    }

    [McpServerTool(Name = "resize_map", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false, UseStructuredContent = true)]
    [Description("Changes the map's total size by adding cells to each edge, like the editor's Expand Map window. Positive values add cells " +
        "to that edge; negative values remove cells. Terrain, objects, waypoints and tags move with the map, and anything that ends up " +
        "outside the new borders is deleted. This does not change the playable area; use set_playable_area for that. Resizing is not " +
        "recorded in the undo history. Only resize when the user asked for it.")]
    public Task<MapSizeInfo> ResizeMap(
        [Description("Cells to add to the north edge. Negative values remove cells.")] int north = 0,
        [Description("Cells to add to the south edge. Negative values remove cells.")] int south = 0,
        [Description("Cells to add to the east edge. Negative values remove cells.")] int east = 0,
        [Description("Cells to add to the west edge. Negative values remove cells.")] int west = 0,
        CancellationToken cancellationToken = default)
    {
        Logger.Log($"{nameof(MapControlTools)}.{nameof(ResizeMap)}");

        return gameThreadDispatcher.InvokeAsync(() =>
        {
            int newWidth = map.Size.X + east + west;
            if (newWidth <= 0 || newWidth > Constants.MaxMapWidth)
            {
                throw new McpException($"The given values would make the map's width {newWidth}. " +
                    $"It must be between 1 and {Constants.MaxMapWidth}.");
            }

            int newHeight = map.Size.Y + north + south;
            if (newHeight <= 0 || newHeight > Constants.MaxMapHeight)
            {
                throw new McpException($"The given values would make the map's height {newHeight}. " +
                    $"It must be between 1 and {Constants.MaxMapHeight}.");
            }

            // Same shift rules as the Expand Map window: shifting east means increasing the X coord,
            // shifting south means increasing the Y coord. Expanding north or west moves existing content.
            int eastShift = north + west;
            int southShift = north + east;

            map.Resize(new Point2D(newWidth, newHeight), eastShift, southShift);
            return CreateSizeInfo();
        }, cancellationToken);
    }

    [McpServerTool(Name = "set_playable_area", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("Sets the playable area: the rectangle of cells inside the map that the game shows to players (the map's LocalSize). " +
        "The rectangle must fit inside the map's total size. Use get_map_size first to see the current values. " +
        "Changing the playable area is not recorded in the undo history.")]
    public Task<MapSizeInfo> SetPlayableArea(
        [Description("X coordinate of the playable area's top-left cell.")] int x,
        [Description("Y coordinate of the playable area's top-left cell.")] int y,
        [Description("Width of the playable area in cells.")] int width,
        [Description("Height of the playable area in cells.")] int height,
        CancellationToken cancellationToken = default)
    {
        Logger.Log($"{nameof(MapControlTools)}.{nameof(SetPlayableArea)}");

        return gameThreadDispatcher.InvokeAsync(() =>
        {
            if (width <= 0 || height <= 0)
                throw new McpException("The playable area's width and height must both be greater than 0.");

            if (x < 0 || y < 0 || x + width > map.Size.X || y + height > map.Size.Y)
            {
                throw new McpException($"The playable area must fit inside the map, which is {map.Size.X}x{map.Size.Y} cells. " +
                    $"Got x={x}, y={y}, width={width}, height={height}.");
            }

            map.LocalSize = new Rectangle(x, y, width, height);
            return CreateSizeInfo();
        }, cancellationToken);
    }

    private MapSizeInfo CreateSizeInfo()
    {
        return new MapSizeInfo
        {
            Width = map.Size.X,
            Height = map.Size.Y,
            TotalCells = map.GetCellCount(),
            PlayableX = map.LocalSize.X,
            PlayableY = map.LocalSize.Y,
            PlayableWidth = map.LocalSize.Width,
            PlayableHeight = map.LocalSize.Height,
            MaxWidth = Constants.MaxMapWidth,
            MaxHeight = Constants.MaxMapHeight
        };
    }
}

public sealed class MapSizeInfo
{
    [Description("Total map width in cells.")]
    public int Width { get; init; }

    [Description("Total map height in cells.")]
    public int Height { get; init; }

    [Description("Number of cells in the map.")]
    public int TotalCells { get; init; }

    [Description("X coordinate of the playable area's top-left cell.")]
    public int PlayableX { get; init; }

    [Description("Y coordinate of the playable area's top-left cell.")]
    public int PlayableY { get; init; }

    [Description("Width of the playable area in cells.")]
    public int PlayableWidth { get; init; }

    [Description("Height of the playable area in cells.")]
    public int PlayableHeight { get; init; }

    [Description("Largest map width the editor supports, in cells.")]
    public int MaxWidth { get; init; }

    [Description("Largest map height the editor supports, in cells.")]
    public int MaxHeight { get; init; }
}
