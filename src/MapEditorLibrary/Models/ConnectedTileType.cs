using MapEditorLibrary.GameMath;
using MapEditorLibrary.Misc;
using Microsoft.Xna.Framework;
using Rampastring.Tools;
using System.Globalization;
using System.Text.RegularExpressions;

namespace MapEditorLibrary.Models;

public enum ConnectedTileSide
{
    Front,
    Back
}

public readonly struct TileConnectionPoint
{
    /// <summary>
    /// Zero-based index of the connection point within its tile.
    /// </summary>
    public int Index { get; init; }

    /// <summary>
    /// INI name of the connected tile type that can attach to this point.
    /// </summary>
    public string TypeName { get; init; }

    /// <summary>
    /// Offset of this connection point relative to the tile's (0,0) point
    /// </summary>
    public Point2D CoordinateOffset { get; init; }

    /// <summary>
    /// Start or end the path at the connecting cell's elevation instead of the tile's base.
    /// </summary>
    public bool UseCellHeight { get; init; }

    /// <summary>
    /// Signed number of levels to add to the tile's base or, when UseCellHeight is set,
    /// to the connecting cell's elevation. For example, the uphill end of a road slope adds one level.
    /// </summary>
    public int HeightOffset { get; init; }

    /// <summary>
    /// Mask of bits determining which way the connection point "faces".
    /// Ordered in the same way as the Directions enum
    /// </summary>
    public byte ConnectionMask { get; init; }

    /// <summary>
    /// Connection mask with its first and last half swapped to bitwise and it with the opposing cliff's mask
    /// </summary>
    public byte ReversedConnectionMask => (byte)((ConnectionMask >> 4) + (0b11110000 & (ConnectionMask << 4)));

    /// <summary>
    /// List of tiles this connection point must connect to. RequiredTiles take priority over ForbiddenTiles
    /// </summary>
    public int[] RequiredTiles { get; init; }

    /// <summary>
    /// List of tiles this connection point cannot connect to. RequiredTiles take priority over ForbiddenTiles
    /// </summary>
    public int[] ForbiddenTiles { get; init; }

    /// <summary>
    /// Whether the connection point faces "backwards" or "forwards"
    /// </summary>
    public ConnectedTileSide Side { get; init; }

    internal bool SharesEdgeWith(TileConnectionPoint other) =>
        TypeName != other.TypeName && CoordinateOffset == other.CoordinateOffset &&
        UseCellHeight == other.UseCellHeight && HeightOffset == other.HeightOffset &&
        Side == other.Side && ConnectionMask != 0 && ConnectionMask == other.ConnectionMask;
}

public class ConnectedTile
{
    private readonly (int First, int Second)[] transitionPairs = [];

    public ConnectedTile(IniSection iniSection, int index)
    {
        Index = index;
        TypeName = iniSection.SectionName.Split('.')[0];
        AllowedTheaters = iniSection.GetListValue("AllowedTheaters", ',', static s => s.Trim());
        ManualOnly = iniSection.GetBooleanValue("ManualOnly", false);

        string indicesString = iniSection.GetStringValue("TileIndices", null);
        if (indicesString == null || !Regex.IsMatch(indicesString, "^((?:\\d+?,)*(?:\\d+?))$"))
            throw new INIConfigException($"Connected Tile {iniSection.SectionName} has invalid TileIndices list: {indicesString}!");

        string tileSet = iniSection.GetStringValue("TileSet", null);
        if (string.IsNullOrWhiteSpace(tileSet))
        {
            PossibleTileSetNames = iniSection.GetListValue("TileSets", ',', static s => s.Trim());

            if (PossibleTileSetNames.Count == 0)
                throw new INIConfigException($"Connected Tile {iniSection.SectionName} has no TileSet!");
        }
        else
        {
            TileSetName = tileSet;
        }

        IndicesInTileSet = indicesString.Split(',').Select(s => int.Parse(s, CultureInfo.InvariantCulture)).ToList();

        var connectionPointValues = new SortedDictionary<int, string>();

        foreach (var keyValuePair in iniSection.Keys)
        {
            Match match = Regex.Match(keyValuePair.Key, "^ConnectionPoint(\\d+)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!match.Success)
                continue;

            if (!int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int connectionPointIndex))
            {
                throw new INIConfigException(
                    $"Connected Tile {iniSection.SectionName} has an invalid connection point index in key {keyValuePair.Key}!");
            }

            if (!connectionPointValues.TryAdd(connectionPointIndex, keyValuePair.Value))
            {
                throw new INIConfigException(
                    $"Connected Tile {iniSection.SectionName} defines ConnectionPoint{connectionPointIndex} multiple times!");
            }
        }

        if (!connectionPointValues.ContainsKey(0))
            throw new INIConfigException($"Connected Tile {iniSection.SectionName} has no ConnectionPoint0!");

        int expectedConnectionPointIndex = 0;
        foreach (int connectionPointIndex in connectionPointValues.Keys)
        {
            if (connectionPointIndex != expectedConnectionPointIndex)
            {
                throw new INIConfigException(
                    $"Connected Tile {iniSection.SectionName} has no ConnectionPoint{expectedConnectionPointIndex}; " +
                    "connection point indices must be contiguous!");
            }

            expectedConnectionPointIndex++;
        }

        ConnectionPoints = new TileConnectionPoint[connectionPointValues.Count];

        for (int i = 0; i < ConnectionPoints.Length; i++)
        {
            string coordsString = connectionPointValues[i];
            if (coordsString == null || !Regex.IsMatch(coordsString, "^\\d+?,\\d+?$"))
                throw new INIConfigException($"Connected Tile {iniSection.SectionName} has invalid ConnectionPoint{i} value: {coordsString}!");

            Point2D coords = Point2D.FromString(coordsString);

            string directionsString = iniSection.GetStringValue($"ConnectionPoint{i}.Directions", null);
            string[] directionParts = directionsString?.Split(',') ?? Array.Empty<string>();
            byte directions = 0;

            // Try parsing the string as a comma-separated list of named directions
            if (directionParts.Length > 0)
            {
                foreach (string part in directionParts)
                {
                    byte dir = DirectionFromString(part);
                    if (dir != byte.MaxValue)
                        directions |= dir;
                }
            }
            
            // We failed to read any named directions, try as a bit mask
            if (directions == 0)
            {
                if (directionsString == null || directionsString.Length != (int)Direction.Count || Regex.IsMatch(directionsString, "[^01]"))
                    throw new INIConfigException($"Connected Tile {iniSection.SectionName} has invalid ConnectionPoint{i}.Directions value: {directionsString}!");

                directions = Convert.ToByte(directionsString, 2);
            }

            string sideString = iniSection.GetStringValue($"ConnectionPoint{i}.Side", string.Empty);
            ConnectedTileSide side = sideString.ToLowerInvariant() switch
            {
                "front" => ConnectedTileSide.Front,
                "back" => ConnectedTileSide.Back,
                "" => ConnectedTileSide.Front,
                _ => throw new INIConfigException($"Connected Tile {iniSection.SectionName} has an invalid ConnectionPoint{i}.Side value: {sideString}!")
            };

            string heightOffsetString = iniSection.GetStringValue($"ConnectionPoint{i}.HeightOffset", "0");
            if (!int.TryParse(heightOffsetString, NumberStyles.Integer, CultureInfo.InvariantCulture, out int heightOffset) ||
                heightOffset is < -Constants.MaxMapHeightLevel or > Constants.MaxMapHeightLevel)
            {
                throw new INIConfigException($"Connected Tile {iniSection.SectionName} has an invalid ConnectionPoint{i}.HeightOffset value: {heightOffsetString}! " +
                    $"Expected an integer between {-Constants.MaxMapHeightLevel} and {Constants.MaxMapHeightLevel}.");
            }

            int[] requiredTiles, forbiddenTiles;

            var requiredTilesList = iniSection.GetListValue($"ConnectionPoint{i}.RequiredTiles", ',',
                value => int.Parse(value, CultureInfo.InvariantCulture));

            if (requiredTilesList.Count > 0)
            {
                requiredTiles = requiredTilesList.ToArray();
                forbiddenTiles = Array.Empty<int>();
            }
            else
            {
                var forbiddenTilesList = iniSection.GetListValue($"ConnectionPoint{i}.ForbiddenTiles", ',',
                    value => int.Parse(value, CultureInfo.InvariantCulture));

                forbiddenTiles = forbiddenTilesList.ToArray();
                requiredTiles = Array.Empty<int>();
            }

            ConnectionPoints[i] = new TileConnectionPoint
            {
                Index = i,
                TypeName = iniSection.GetStringValue($"ConnectionPoint{i}.Type", TypeName).Trim(),
                ConnectionMask = directions,
                CoordinateOffset = coords,
                UseCellHeight = iniSection.GetBooleanValue($"ConnectionPoint{i}.UseCellHeight", false),
                HeightOffset = heightOffset,
                Side = side,
                RequiredTiles = requiredTiles,
                ForbiddenTiles = forbiddenTiles
            };
        }

        if (iniSection.KeyExists("TransitionPairs"))
            transitionPairs = ParseTransitionPairs(iniSection);

        if (iniSection.KeyExists("Foundation"))
        {
            string foundationString = iniSection.GetStringValue("Foundation", string.Empty);
            if (!Regex.IsMatch(foundationString, "^((?:\\d+?,\\d+?\\|)*(?:\\d+?,\\d+?))$"))
                throw new INIConfigException($"Connected Tile {iniSection.SectionName} has an invalid Foundation: {foundationString}!");

            Foundation = foundationString.Split("|").Select(Point2D.FromString).ToHashSet();
        }

        ExtraPriority = -iniSection.GetIntValue("ExtraPriority", IsStraight(ConnectionPoints) ? -1 : 0); // negated because sorting is in ascending order by default, but it's more intuitive to have larger numbers be more important
        DistanceModifier = iniSection.GetIntValue("DistanceModifier", IsDiagonal(ConnectionPoints) ? -3 : 0);
    }

    /// <summary>
    /// Tile's in-editor index
    /// </summary>
    public int Index { get; set; }

    /// <summary>
    /// INI name of the type that defines this tile and owns its index.
    /// </summary>
    public string TypeName { get; }

    /// <summary>
    /// Optional restriction for pieces that only exist in some of the type's theaters.
    /// </summary>
    public List<string> AllowedTheaters { get; }

    /// <summary>
    /// Only connect to existing instances of this piece, even if it has just one or two points.
    /// </summary>
    public bool ManualOnly { get; }

    /// <summary>
    /// Candidates for the tile set's name.
    /// </summary>
    public List<string> PossibleTileSetNames { get; }

    /// <summary>
    /// Resolved name of the tile's Tile Set
    /// </summary>
    public string TileSetName { get; set; }

    /// <summary>
    /// Indices of tiles relative to the Tile Set
    /// </summary>
    public List<int> IndicesInTileSet { get; set; }

    /// <summary>
    /// Places this tile connects to other tiles
    /// </summary>
    public TileConnectionPoint[] ConnectionPoints { get; set; }

    /// <summary>
    /// Whether this tile has one connection point and can cap an open connected-tile path.
    /// </summary>
    public bool IsEndingPiece => !ManualOnly && ConnectionPoints.Length == 1;

    /// <summary>
    /// Whether this tile has two connection points and can be used as a linear path segment.
    /// </summary>
    public bool IsLinear => !ManualOnly && ConnectionPoints.Length == 2;

    /// <summary>
    /// A two-ended tile that changes the connected tile type at a path endpoint.
    /// </summary>
    public bool IsTransition => IsLinear && ConnectionPoints[0].TypeName != ConnectionPoints[1].TypeName;

    /// <summary>
    /// Whether this tile has three or more connection points and can form a junction.
    /// </summary>
    public bool IsJunction => ConnectionPoints.Length >= 3;

    // Both kinds expose their individual branches when placed on the map.
    internal bool HasSelectableBranches => IsJunction || ManualOnly;

    /// <summary>
    /// Set of all relative cell coordinates this tile occupies
    /// </summary>
    public HashSet<Point2D> Foundation { get; set; }

    /// <summary>
    /// Extra priority to be used as a secondary key when sorting tiles
    /// </summary>
    public int ExtraPriority { get; set; }

    /// <summary>
    /// A distance modifier added directly to the FScore. Use with caution!
    /// </summary>
    public int DistanceModifier { get; set; }

    private (int First, int Second)[] ParseTransitionPairs(IniSection section)
    {
        if (ManualOnly)
            throw new INIConfigException($"Connected Tile {section.SectionName} cannot combine ManualOnly with TransitionPairs!");

        if (!IsJunction)
            throw new INIConfigException($"Connected Tile {section.SectionName} can only specify TransitionPairs on a junction!");

        var pairs = new List<(int, int)>();
        foreach (string pair in section.GetStringValue("TransitionPairs", string.Empty).Split('|'))
        {
            string[] parts = pair.Split(',', StringSplitOptions.TrimEntries);
            if (parts.Length != 2 ||
                !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int first) ||
                !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int second) ||
                first >= ConnectionPoints.Length || second >= ConnectionPoints.Length)
            {
                throw new INIConfigException($"Connected Tile {section.SectionName} has invalid connection point indices in TransitionPairs: '{pair}'!");
            }

            var a = ConnectionPoints[first];
            var b = ConnectionPoints[second];
            if (a.TypeName == b.TypeName || a.ConnectionMask == 0 || b.ConnectionMask == 0)
                throw new INIConfigException($"Connected Tile {section.SectionName} transition '{pair}' requires two enabled points of different types!");

            if (pairs.Contains((first, second)) || pairs.Contains((second, first)))
                throw new INIConfigException($"Connected Tile {section.SectionName} defines transition '{pair}' more than once!");

            pairs.Add((first, second));
        }

        return pairs.ToArray();
    }

    /// <summary>
    /// Expose only the selected pair to the path planner. The map still uses the full
    /// junction for hit testing, including any branches left open after placement.
    /// </summary>
    internal IEnumerable<ConnectedTile> GetTransitions()
    {
        if (IsTransition)
        {
            yield return this;
            yield break;
        }

        foreach (var (first, second) in transitionPairs)
        {
            // LinkTypes runs after the theater has resolved the tile set and foundation.
            var transition = (ConnectedTile)MemberwiseClone();
            transition.ConnectionPoints =
            [
                ConnectionPoints[first] with { Index = 0 },
                ConnectionPoints[second] with { Index = 1 }
            ];
            yield return transition;
        }
    }

    private bool IsStraight(TileConnectionPoint[] connectionPoints)
    {
        if (connectionPoints.Length != 2)
            return false;

        int mask = connectionPoints[0].ConnectionMask & connectionPoints[1].ReversedConnectionMask;
        return mask > 0;
    }

    private bool IsDiagonal(TileConnectionPoint[] connectionPoints)
    {
        if (connectionPoints.Length != 2)
            return false;

        var directions = Helpers.GetDirectionsInMask((byte)(connectionPoints[0].ConnectionMask &
                                                            connectionPoints[1].ReversedConnectionMask));

        return directions.Contains(Direction.E) ||
               directions.Contains(Direction.S) ||
               directions.Contains(Direction.W) ||
               directions.Contains(Direction.N);
    }

    private static byte DirectionFromString(string str)
    {
        switch (str.Trim().ToUpperInvariant())
        {
            case "NORTH":
            case "TOPRIGHT":
                return 1 << 7;

            case "NORTHEAST":
            case "RIGHT":
                return 1 << 6;

            case "EAST":
            case "BOTTOMRIGHT":
                return 1 << 5;

            case "SOUTHEAST":
            case "BOTTOM":
                return 1 << 4;

            case "SOUTH":
            case "BOTTOMLEFT":
                return 1 << 3;

            case "SOUTHWEST":
            case "LEFT":
                return 1 << 2;

            case "WEST":
            case "TOPLEFT":
                return 1 << 1;

            case "NORTHWEST":
            case "TOP":
                return 1 << 0;
        }

        return byte.MaxValue;
    }
}

public class ConnectedTileType
{
    private readonly List<ConnectedTile> relatedTiles = new();
    private readonly HashSet<ConnectedTile> occupancyOnlyTiles = new();
    private readonly List<ConnectedTile> transitions = new();
    private readonly Dictionary<string, ConnectedTileType> transitionTypes = new();

    public static ConnectedTileType FromIniSection(IniFile iniFile, string sectionName)
    {
        IniSection cliffSection = iniFile.GetSection(sectionName);
        if (cliffSection == null)
            return null;

        string cliffName = cliffSection.GetStringValue("Name", null);

        if (string.IsNullOrEmpty(cliffName))
            return null;

        var allowedTheaters = cliffSection.GetListValue("AllowedTheaters", ',', s => s);

        bool frontOnly = cliffSection.GetBooleanValue("FrontOnly", false);

        Color? color = null;
        if (cliffSection.KeyExists("Color"))
            color = cliffSection.GetColorValue("Color", Microsoft.Xna.Framework.Color.White);

        return new ConnectedTileType(iniFile, sectionName, cliffName, frontOnly, allowedTheaters, color)
        {
            FillInterior = cliffSection.GetListValue("FillInterior", ',', static s => s.Trim()),
            FillInteriorPassableOnly = cliffSection.GetBooleanValue("FillInteriorPassableOnly", false),
            RaiseInterior = cliffSection.GetBooleanValue("RaiseInterior", false)
        };
    }

    private ConnectedTileType(IniFile iniFile, string iniName, string name, bool frontOnly, List<string> allowedTheaters, Color? color)
    {
        IniName = iniName;
        Name = Translate(this, iniName, name);
        AllowedTheaters = allowedTheaters;
        FrontOnly = frontOnly;
        Color = color;

        Tiles = new List<ConnectedTile>();

        foreach (var sectionName in iniFile.GetSections())
        {
            var parts = sectionName.Split('.');
            if (parts.Length != 2 || parts[0] != IniName || !int.TryParse(parts[1], out int index))
                continue;

            if (Tiles.Exists(tile => tile.Index == index))
            {
                throw new INIConfigException(
                    $"Connected Tile {iniName} has multiple tiles with the same index {index}!");
            }

            Tiles.Add(new ConnectedTile(iniFile.GetSection(sectionName), index));
        }
    }

    public string IniName { get; }
    public string Name { get; }
    public bool FrontOnly { get; }
    public IReadOnlyList<string> FillInterior { get; private init; }
    public bool FillInteriorPassableOnly { get; private init; }
    public bool RaiseInterior { get; private init; }
    public Color? Color { get; set; }
    public List<string> AllowedTheaters { get; set; }
    public List<ConnectedTile> Tiles { get; }
    public bool SupportsEndPieces => Tiles.Exists(tile => tile.IsEndingPiece && tile.ConnectionPoints[0].TypeName == IniName);

    /// <summary>
    /// Determines whether the connected tile type is properly configured and usable in the editor.
    /// Intentionally never assigned to anything else in debug mode - but is in release mode.
    /// </summary>
    public bool IsLegal { get; set; } = true;

    public bool IsValidForTheater(string theaterName) =>
        IsLegal && AllowedTheaters.Exists(t => t.Equals(theaterName, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Links definitions after the current theater's tile sets have been resolved.
    /// A transition is declared once and can be approached from either end.
    /// </summary>
    public static void LinkTypes(IReadOnlyList<ConnectedTileType> types, string theaterName)
    {
        var activeTypes = types.Where(type => type.IsValidForTheater(theaterName)).ToList();
        var activeNames = activeTypes.Select(type => type.IniName).ToHashSet();
        var tiles = activeTypes.SelectMany(type => type.Tiles).ToList();

        foreach (ConnectedTile tile in tiles)
        {
            foreach (TileConnectionPoint point in tile.ConnectionPoints)
            {
                if (point.TypeName != tile.TypeName && !types.Any(type => type.IniName == point.TypeName))
                {
                    throw new INIConfigException($"Connected Tile {tile.TypeName}.{tile.Index} references " +
                        $"unknown connected tile type '{point.TypeName}' in ConnectionPoint{point.Index}.Type!");
                }
            }
        }

        var transitions = tiles.SelectMany(tile => tile.GetTransitions())
            .Where(tile => tile.ConnectionPoints.All(point => activeNames.Contains(point.TypeName))).ToList();

        foreach (ConnectedTileType type in activeTypes)
        {
            type.relatedTiles.Clear();
            type.transitions.Clear();
            type.transitionTypes.Clear();
            type.transitions.AddRange(transitions.Where(tile => tile.ConnectionPoints.Any(point => point.TypeName == type.IniName)));

            // Index existing tiles with a directly usable branch, or one a single
            // transition can reach. Keep the original tiles here so all points are available.
            var reachable = type.transitions.SelectMany(tile => tile.ConnectionPoints)
                .Select(point => point.TypeName).ToHashSet();
            foreach (ConnectedTileType other in activeTypes)
            {
                if (other != type && reachable.Contains(other.IniName))
                    type.transitionTypes.Add(other.IniName, other);
            }

            reachable.Add(type.IniName);
            type.relatedTiles.AddRange(tiles.Where(tile => tile.TypeName != type.IniName &&
                tile.ConnectionPoints.Any(point => reachable.Contains(point.TypeName))));

            // A manual piece can accept multiple terrain types on one edge. Include the other
            // types when checking for occupants, without making them available to draw.
            var sharedTypes = new HashSet<string>();
            foreach (ConnectedTile junction in type.AnchorTiles.Where(tile => tile.HasSelectableBranches))
            {
                foreach (TileConnectionPoint point in junction.ConnectionPoints)
                {
                    if (reachable.Contains(point.TypeName))
                        continue;

                    if (junction.ConnectionPoints.Any(other => reachable.Contains(other.TypeName) && point.SharesEdgeWith(other)))
                        sharedTypes.Add(point.TypeName);
                }
            }

            type.occupancyOnlyTiles.Clear();
            if (sharedTypes.Count > 0)
            {
                type.occupancyOnlyTiles.UnionWith(tiles.Where(tile =>
                    tile.ConnectionPoints.Any(point => sharedTypes.Contains(point.TypeName))));
                type.occupancyOnlyTiles.ExceptWith(type.AnchorTiles);
            }
        }
    }

    internal IEnumerable<ConnectedTile> AnchorTiles => Tiles.Concat(relatedTiles);
    internal IReadOnlySet<ConnectedTile> OccupancyOnlyTiles => occupancyOnlyTiles;
    internal IReadOnlyList<ConnectedTile> Transitions => transitions;
    internal ConnectedTileType GetTransitionType(string name) => transitionTypes.GetValueOrDefault(name);
}
