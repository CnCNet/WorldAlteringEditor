using MapEditorLibrary.GameMath;
using Microsoft.Xna.Framework;
using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;

namespace MapEditorLibrary.Models;

public enum ConnectedTilePlanStatus
{
    Success,
    InvalidInput,
    NoSolution,
    SearchLimit
}

public readonly record struct ConnectedTileAnchor(ConnectedTile Tile, Point2D Location, int ConnectionPointIndex, int BaseLevel)
{
    public TileConnectionPoint ConnectionPoint => Tile.ConnectionPoints[ConnectionPointIndex];
    public Point2D Coordinates => Location + ConnectionPoint.CoordinateOffset;
}

public sealed class ConnectedTilePlacement
{
    internal ConnectedTilePlacement(ConnectedTile tile, Point2D location,
        TileConnectionPoint? entryPoint, TileConnectionPoint? exitPoint)
    {
        Tile = tile;
        Location = location;
        EntryPoint = entryPoint;
        ExitPoint = exitPoint;
    }

    public ConnectedTile Tile { get; }
    public Point2D Location { get; }
    public TileConnectionPoint? EntryPoint { get; }
    public TileConnectionPoint? ExitPoint { get; }

    public Point2D? EntryCoordinates => EntryPoint.HasValue
        ? Location + EntryPoint.Value.CoordinateOffset
        : null;

    public Point2D? ExitCoordinates => ExitPoint.HasValue
        ? Location + ExitPoint.Value.CoordinateOffset
        : null;
}

public sealed class ConnectedTilePlan
{
    internal ConnectedTilePlan(ConnectedTileType type, Point2D origin,
        List<ConnectedTilePlacement> placements, bool isClosed, bool usesEndPieces)
    {
        Type = type;
        Origin = origin;
        Placements = new ReadOnlyCollection<ConnectedTilePlacement>(placements);
        IsClosed = isClosed;
        UsesEndPieces = usesEndPieces;
    }

    public ConnectedTileType Type { get; }
    public ConnectedTileType ConnectedTileType => Type;
    public Point2D Origin { get; }
    public Point2D Start => Origin;
    public IReadOnlyList<ConnectedTilePlacement> Placements { get; }
    public bool IsClosed { get; }
    public bool UsesEndPieces { get; }

    public bool FacesInward()
    {
        if (!IsClosed)
            return false;

        // Follow the actual joins, since the planner can move the seam or turn at a vertex.
        // In map coordinates a clockwise loop has positive signed area and encloses its right side.
        static long Cross(Point2D a, Point2D b) => (long)a.X * b.Y - (long)b.X * a.Y;

        Point2D previous = Placements[^1].ExitCoordinates.Value;
        var first = Placements[0];
        bool frontFacesRight = ConnectedTilePlanner.FrontFacesRight(previous, first.EntryCoordinates.Value);
        bool facesRight = first.EntryPoint.Value.Side == ConnectedTileSide.Front ? frontFacesRight : !frontFacesRight;
        long signedArea = 0;

        foreach (var placement in Placements)
        {
            Point2D entry = placement.EntryCoordinates.Value;
            Point2D exit = placement.ExitCoordinates.Value;
            signedArea += Cross(previous, entry) + Cross(entry, exit);
            previous = exit;
        }

        return facesRight ? signedArea > 0 : signedArea < 0;
    }
}

public sealed class ConnectedTilePlanResult
{
    private ConnectedTilePlanResult(ConnectedTilePlanStatus status, ConnectedTilePlan plan, string message)
    {
        Status = status;
        Plan = plan;
        Message = message;
    }

    public ConnectedTilePlanStatus Status { get; }
    public bool Success => Status == ConnectedTilePlanStatus.Success;
    public bool IsSuccess => Success;
    public ConnectedTilePlan Plan { get; }
    public string Message { get; }

    internal static ConnectedTilePlanResult Succeeded(ConnectedTilePlan plan)
        => new ConnectedTilePlanResult(ConnectedTilePlanStatus.Success, plan, null);

    internal static ConnectedTilePlanResult Failed(ConnectedTilePlanStatus status, string message)
        => new ConnectedTilePlanResult(status, null, message);
}

/// <summary>
/// Creates an immutable placement plan for connected terrain. Planning is deliberately separate from
/// map mutation so a validated preview can be committed without running the bounded search again.
/// </summary>
public static class ConnectedTilePlanner
{
    private const int MaxExpandedNodesPerLegacySegment = 1_000;
    private const int MaxQueuedNodesPerLegacySegment = 8_000;
    private const int MaxExpandedNodesPerStrictSegment = 25_000;
    private const int MaxQueuedNodesPerStrictSegment = 100_000;
    private const int MaxPlacementCount = 2_048;
    private const int MaxBoundaryStates = 24;
    private const int MaxInitialBoundaryStates = 8;
    private const int MaxTransitionExtensions = 2;
    private const int MaxStackAllocatedPathVertexCount = 256;

    private const float TileSizePenaltyPerFoundationCell = 0.07f;
    private const int RepeatPenaltyAncestorWindow = 5;
    private const float RepeatPenaltyPerWeightedUse = 0.75f;
    private const float RepeatPenaltyPerFoundationCell = 0.12f;
    private const float TurnTilePenalty = 1.0f;
    private const float NodeScoreJitterAmplitude = 0.02f;

    private static readonly ConditionalWeakTable<ConnectedTileType, SearchTileCache> SearchTileCaches = new();

    private enum SegmentGoal
    {
        Point,
        EndingPiece,
        ClosedSeam,
        ExistingConnection
    }

    private readonly struct SearchTile
    {
        public SearchTile(ConnectedTile tile)
        {
            Tile = tile;
            FoundationCells = new Point2D[tile.Foundation.Count];
            tile.Foundation.CopyTo(FoundationCells);
        }

        public ConnectedTile Tile { get; }
        public Point2D[] FoundationCells { get; }
    }

    private sealed class SearchTileCache
    {
        public SearchTileCache(ConnectedTileType type)
        {
            Tiles = type.Tiles.ToArray();
            Foundations = new HashSet<Point2D>[Tiles.Length];
            FoundationCounts = new int[Tiles.Length];

            var linearTiles = new List<SearchTile>();
            var endingTiles = new List<SearchTile>();
            for (int i = 0; i < Tiles.Length; i++)
            {
                ConnectedTile tile = Tiles[i];
                Foundations[i] = tile.Foundation;
                FoundationCounts[i] = tile.Foundation?.Count ?? 0;
                if (!HasUsableFoundation(tile) || tile.IsTransition || tile.ConnectionPoints[0].TypeName != type.IniName)
                    continue;

                // Junctions are manual. Transitions are considered only at existing anchors.
                if (tile.IsLinear)
                    linearTiles.Add(new SearchTile(tile));
                else if (tile.IsEndingPiece)
                    endingTiles.Add(new SearchTile(tile));
            }

            LinearTiles = linearTiles.ToArray();
            EndingTiles = endingTiles.ToArray();
        }

        public ConnectedTile[] Tiles { get; }
        public HashSet<Point2D>[] Foundations { get; }
        public int[] FoundationCounts { get; }
        public SearchTile[] LinearTiles { get; }
        public SearchTile[] EndingTiles { get; }

        public bool Matches(ConnectedTileType type)
        {
            if (type.Tiles.Count != Tiles.Length)
                return false;

            for (int i = 0; i < Tiles.Length; i++)
            {
                ConnectedTile tile = type.Tiles[i];
                if (!ReferenceEquals(tile, Tiles[i]) ||
                    !ReferenceEquals(tile.Foundation, Foundations[i]) ||
                    (tile.Foundation?.Count ?? 0) != FoundationCounts[i])
                {
                    return false;
                }
            }

            return true;
        }
    }

    private sealed class SearchNode
    {
        private SearchNode() { }

        public SearchNode(SearchNode parent, SearchTile searchTile, Point2D location,
            int entryPointIndex, int exitPointIndex, float gScore)
        {
            Parent = parent;
            SearchTile = searchTile;
            Location = location;
            EntryPointIndex = entryPointIndex;
            ExitPointIndex = exitPointIndex;
            GScore = gScore;
            Depth = (parent?.Depth ?? 0) + 1;

            if (parent?.FirstPlacement != null)
                FirstPlacement = parent.FirstPlacement;
            else if (searchTile.Tile != null)
                FirstPlacement = this;
        }

        public SearchNode Parent { get; private init; }
        public SearchNode FirstPlacement { get; private set; }
        public SearchTile SearchTile { get; private init; }
        public ConnectedTile Tile => SearchTile.Tile;
        public Point2D Location { get; private init; }
        public int EntryPointIndex { get; private init; }
        public int ExitPointIndex { get; private init; }
        public float GScore { get; private init; }
        public int Depth { get; private init; }
        public bool IsExisting { get; private init; }
        private string SyntheticStartingType { get; init; }
        private ConnectedTileSide SyntheticStartingSide { get; init; }
        public byte StartingDirectionMask { get; init; } = byte.MaxValue;

        public bool HasExitPoint => Tile == null || ExitPointIndex >= 0;

        public TileConnectionPoint ExitPoint
        {
            get
            {
                if (Tile != null)
                {
                    TileConnectionPoint point = Tile.ConnectionPoints[ExitPointIndex];
                    if (StartingDirectionMask != byte.MaxValue)
                        return point with { ConnectionMask = (byte)(point.ConnectionMask & StartingDirectionMask) };

                    return point;
                }

                return new TileConnectionPoint
                {
                    Index = -1,
                    TypeName = SyntheticStartingType,
                    ConnectionMask = StartingDirectionMask,
                    CoordinateOffset = Point2D.Zero,
                    Side = SyntheticStartingSide,
                    RequiredTiles = Array.Empty<int>(),
                    ForbiddenTiles = Array.Empty<int>()
                };
            }
        }

        public Point2D ExitCoordinates => Tile == null
            ? Location
            : Location + Tile.ConnectionPoints[ExitPointIndex].CoordinateOffset;

        public static SearchNode MakeSyntheticStart(Point2D location, string typeName, ConnectedTileSide startingSide, byte connectionMask)
        {
            return new SearchNode
            {
                Location = location,
                EntryPointIndex = -1,
                ExitPointIndex = -1,
                SyntheticStartingType = typeName,
                SyntheticStartingSide = startingSide,
                StartingDirectionMask = connectionMask,
                GScore = 0.0f,
                Depth = 0
            };
        }

        public static SearchNode MakeExistingStart(ConnectedTileAnchor anchor)
        {
            return new SearchNode
            {
                SearchTile = new SearchTile(anchor.Tile),
                Location = anchor.Location,
                EntryPointIndex = -1,
                ExitPointIndex = anchor.ConnectionPointIndex,
                IsExisting = true
            };
        }
    }

    private sealed class SegmentSearchResult
    {
        public List<SearchNode> ExactNodes { get; } = new List<SearchNode>();
        public SearchNode BestNode { get; set; }
        public bool SearchWasLimited { get; set; }
    }

    /// <summary>
    /// Directions in which a connection keeps the same front/back facing as the
    /// given path segment. Reversing travel swaps the meaning of the two sides.
    /// </summary>
    public static byte GetStartingDirectionMask(Point2D start, Point2D end) =>
        FrontFacesRight(start, end) ? (byte)0b11110000 : (byte)0b00001111;

    internal static bool FrontFacesRight(Point2D start, Point2D end) =>
        Helpers.DirectionFromPoints(start, end) is Direction.NE or Direction.E or Direction.SE or Direction.S;

    /// <summary>
    /// Plans a connected path. The starting side is relative to the first segment.
    /// A front seam direction mask can override the facing of a closed path.
    /// An existing anchor replaces the corresponding endpoint and any cap there.
    /// </summary>
    public static ConnectedTilePlanResult Plan(ConnectedTileType type, IReadOnlyList<Point2D> path,
        ConnectedTileSide startingSide, int randomSeed, bool useEndPieces, bool closed,
        Func<Point2D, bool> isCellValid, byte? frontSeamDirectionMask = null,
        ConnectedTileAnchor? startAnchor = null, ConnectedTileAnchor? endAnchor = null, Func<Point2D, bool> canPlaceOnCell = null)
    {
        if (type == null)
            return ConnectedTilePlanResult.Failed(ConnectedTilePlanStatus.InvalidInput, "A connected tile type is required.");

        if (path == null)
            return ConnectedTilePlanResult.Failed(ConnectedTilePlanStatus.InvalidInput, "A connected tile path is required.");

        if (isCellValid == null)
            return ConnectedTilePlanResult.Failed(ConnectedTilePlanStatus.InvalidInput, "A map-cell validator is required.");

        Span<Point2D> vertices = path.Count <= MaxStackAllocatedPathVertexCount
            ? stackalloc Point2D[path.Count]
            : new Point2D[path.Count];
        for (int i = 0; i < path.Count; i++)
            vertices[i] = path[i];

        int vertexCount = vertices.Length;
        if (closed && vertexCount > 1 && vertices[0] == vertices[vertexCount - 1])
            vertexCount--;

        int minimumVertexCount = closed ? 3 : 2;
        if (vertexCount < minimumVertexCount)
        {
            return ConnectedTilePlanResult.Failed(ConnectedTilePlanStatus.InvalidInput,
                closed
                    ? "A closed connected tile path requires at least three vertices."
                    : "A connected tile path requires at least two vertices.");
        }

        if (closed && !HasThreeDistinctVertices(vertices[..vertexCount]))
        {
            return ConnectedTilePlanResult.Failed(ConnectedTilePlanStatus.InvalidInput,
                "A closed connected tile path requires at least three distinct vertices.");
        }

        for (int i = 0; i < vertexCount; i++)
        {
            if (!isCellValid(vertices[i]))
            {
                return ConnectedTilePlanResult.Failed(ConnectedTilePlanStatus.InvalidInput,
                    $"Connected tile path vertex {i} is outside the valid map area.");
            }

            if (i > 0 && vertices[i] == vertices[i - 1])
            {
                return ConnectedTilePlanResult.Failed(ConnectedTilePlanStatus.InvalidInput,
                    $"Connected tile path vertices {i - 1} and {i} cannot be identical.");
            }
        }

        Point2D origin = vertices[0];
        vertices = vertices[..vertexCount];

        bool IsValidAnchor(ConnectedTileAnchor anchor, Point2D vertex) => !closed && anchor.Tile != null &&
            type.AnchorTiles.Contains(anchor.Tile) && HasUsableFoundation(anchor.Tile) &&
            anchor.ConnectionPointIndex >= 0 && anchor.ConnectionPointIndex < anchor.Tile.ConnectionPoints.Length &&
            anchor.Coordinates == vertex && CanAttach(type, anchor);

        if ((startAnchor.HasValue && !IsValidAnchor(startAnchor.Value, origin)) ||
            (endAnchor.HasValue && !IsValidAnchor(endAnchor.Value, vertices[^1])))
        {
            return ConnectedTilePlanResult.Failed(ConnectedTilePlanStatus.InvalidInput,
                "An existing connection point must match an endpoint of an open path.");
        }

        bool CanPlaceOnCell(Point2D cell) => isCellValid(cell) && (canPlaceOnCell == null || canPlaceOnCell(cell)) &&
            (!endAnchor.HasValue || !endAnchor.Value.Tile.Foundation.Contains(cell - endAnchor.Value.Location));

        // A cap pointing the other way can turn immediately and put the rest of the
        // cliff on the opposite side. Constrain the first join, leaving later turns free.
        byte? startingDirectionMask = null;
        if (closed && frontSeamDirectionMask is byte frontMask)
            startingDirectionMask = startingSide == ConnectedTileSide.Front ? frontMask : (byte)~frontMask;
        else if (!type.FrontOnly && !startAnchor.HasValue)
            startingDirectionMask = GetStartingDirectionMask(origin, vertices[1]);

        Func<Point2D, bool> isPlacementCellValid = endAnchor.HasValue || canPlaceOnCell != null ? CanPlaceOnCell : isCellValid;
        var result = PlanPath(type, vertices, origin, startingSide, randomSeed, useEndPieces, closed,
            isPlacementCellValid, startingDirectionMask, startAnchor, endAnchor);
        if (closed && startingDirectionMask.HasValue && result.Status == ConnectedTilePlanStatus.SearchLimit)
        {
            // The same loop can be easier to close at a different vertex.
            // Keep the facing constraint and the original vertex used for elevation.
            vertices[1..].CopyTo(vertices);
            vertices[^1] = origin;

            var retry = PlanPath(type, vertices, origin, startingSide, randomSeed, useEndPieces, closed,
                isPlacementCellValid, startingDirectionMask, startAnchor, endAnchor);
            if (retry.IsSuccess)
                return retry;
        }

        return result;
    }

    private static ConnectedTilePlanResult PlanPath(ConnectedTileType type, ReadOnlySpan<Point2D> vertices,
        Point2D origin, ConnectedTileSide startingSide, int randomSeed, bool useEndPieces, bool closed,
        Func<Point2D, bool> isCellValid, byte? startingDirectionMask, ConnectedTileAnchor? startAnchor, ConnectedTileAnchor? endAnchor)
    {
        SearchTileCache searchTileCache = GetSearchTileCache(type);
        SearchTile[] linearTiles = searchTileCache.LinearTiles;
        SearchTile[] endingTiles = searchTileCache.EndingTiles;

        List<SearchNode> endTransitions = null;
        if (endAnchor is ConnectedTileAnchor end && end.ConnectionPoint.TypeName != type.IniName)
        {
            endTransitions = FindTransitionPaths(type, end, isCellValid);
            if (endTransitions.Count == 0)
                return ConnectedTilePlanResult.Failed(ConnectedTilePlanStatus.NoSolution, "No transition fits at the end of the path.");
        }

        bool useStartingCap = useEndPieces && !closed && !startAnchor.HasValue;
        bool useEndingCap = useEndPieces && !closed && !endAnchor.HasValue;
        bool strict = useStartingCap || useEndingCap || closed || endAnchor.HasValue;

        List<SearchNode> frontier;
        if (startAnchor is ConnectedTileAnchor existingStart)
        {
            frontier = existingStart.ConnectionPoint.TypeName == type.IniName
                ? new List<SearchNode> { SearchNode.MakeExistingStart(existingStart) }
                : FindTransitionPaths(type, existingStart, isCellValid);

            if (frontier.Count == 0)
                return ConnectedTilePlanResult.Failed(ConnectedTilePlanStatus.NoSolution, "No transition fits at the start of the path.");
        }
        else if (useStartingCap)
        {
            frontier = MakeStartingEndingNodes(endingTiles, vertices[0], startingSide, startingDirectionMask ?? byte.MaxValue, isCellValid);
            if (frontier.Count == 0)
            {
                return ConnectedTilePlanResult.Failed(ConnectedTilePlanStatus.NoSolution,
                    "No compatible starting ending piece can be placed at the first vertex.");
            }
        }
        else if (closed && startingDirectionMask is byte mask)
        {
            // A corner can straddle the seam. Entering from the opposite direction
            // needs the opposite connection side to preserve the same facing.
            var oppositeSide = startingSide == ConnectedTileSide.Front ? ConnectedTileSide.Back : ConnectedTileSide.Front;
            frontier = new List<SearchNode>
            {
                SearchNode.MakeSyntheticStart(vertices[0], type.IniName, startingSide, mask),
                SearchNode.MakeSyntheticStart(vertices[0], type.IniName, oppositeSide, (byte)~mask)
            };
        }
        else
        {
            frontier = new List<SearchNode>
            {
                SearchNode.MakeSyntheticStart(vertices[0], type.IniName, startingSide, startingDirectionMask ?? byte.MaxValue)
            };
        }

        var openSet = new PriorityQueue<SearchNode, (float Score, int ExtraPriority, long Sequence)>();
        bool earlierSearchWasLimited = false;
        int segmentCount = vertices.Length - 1 + (closed ? 1 : 0);

        for (int segmentIndex = 0; segmentIndex < segmentCount; segmentIndex++)
        {
            bool isFirstSegment = segmentIndex == 0;
            bool isLastSegment = segmentIndex == segmentCount - 1;
            Point2D destination = closed && isLastSegment
                ? vertices[0]
                : vertices[segmentIndex + 1];

            if (!isFirstSegment)
                frontier = BackUpOnePlacement(frontier);

            SegmentGoal goal = SegmentGoal.Point;
            if (isLastSegment)
            {
                if (closed)
                    goal = SegmentGoal.ClosedSeam;
                else if (endAnchor.HasValue)
                    goal = SegmentGoal.ExistingConnection;
                else if (useEndingCap)
                    goal = SegmentGoal.EndingPiece;
            }

            // A broad initial frontier can include paths that reach the first vertex by circling
            // most of a closed outline, effectively erasing the requested starting side.
            int exactResultLimit;
            if (!strict || isLastSegment)
                exactResultLimit = 1;
            else if (isFirstSegment)
                exactResultLimit = MaxInitialBoundaryStates;
            else
                exactResultLimit = MaxBoundaryStates;

            SegmentSearchResult searchResult = SearchSegment(
                openSet,
                frontier,
                destination,
                vertices[0],
                linearTiles,
                isLastSegment ? endTransitions : null,
                endingTiles,
                allowSideChangingTiles: !isFirstSegment || strict || startAnchor.HasValue,
                goal,
                randomSeed,
                exactResultLimit,
                strict,
                isCellValid,
                endAnchor);

            earlierSearchWasLimited |= searchResult.SearchWasLimited;

            if (searchResult.ExactNodes.Count > 0)
            {
                frontier = searchResult.ExactNodes;
                continue;
            }

            if (!strict && searchResult.BestNode != null)
            {
                frontier = new List<SearchNode> { searchResult.BestNode };
                continue;
            }

            ConnectedTilePlanStatus failureStatus = earlierSearchWasLimited
                ? ConnectedTilePlanStatus.SearchLimit
                : ConnectedTilePlanStatus.NoSolution;

            return ConnectedTilePlanResult.Failed(failureStatus,
                failureStatus == ConnectedTilePlanStatus.SearchLimit
                    ? "The connected tile search limit was reached before an exact formation was found."
                    : "No exact connected tile formation matches the requested path.");
        }

        SearchNode finalNode = frontier.Count > 0 ? frontier[0] : null;
        if (finalNode == null)
        {
            return ConnectedTilePlanResult.Failed(ConnectedTilePlanStatus.NoSolution,
                "No connected tile placements were found.");
        }

        var placements = BuildPlacements(finalNode);
        if (placements.Count == 0 && (startAnchor.HasValue || endAnchor.HasValue))
        {
            return ConnectedTilePlanResult.Failed(
                earlierSearchWasLimited ? ConnectedTilePlanStatus.SearchLimit : ConnectedTilePlanStatus.NoSolution,
                "No new connected tile placements were found.");
        }

        var plan = new ConnectedTilePlan(type, origin, placements, closed, useStartingCap || useEndingCap);
        return ConnectedTilePlanResult.Succeeded(plan);
    }

    private static SegmentSearchResult SearchSegment(
        PriorityQueue<SearchNode, (float Score, int ExtraPriority, long Sequence)> openSet,
        IReadOnlyList<SearchNode> seeds, Point2D destination,
        Point2D origin, SearchTile[] linearTiles, List<SearchNode> endTransitions, SearchTile[] endingTiles,
        bool allowSideChangingTiles, SegmentGoal goal, int randomSeed, int exactResultLimit, bool strict,
        Func<Point2D, bool> isCellValid, ConnectedTileAnchor? endAnchor)
    {
        var result = new SegmentSearchResult();
        openSet.Clear();
        long sequence = 0;
        int maxExpandedNodes = strict
            ? MaxExpandedNodesPerStrictSegment
            : MaxExpandedNodesPerLegacySegment;
        int maxQueuedNodes = strict
            ? MaxQueuedNodesPerStrictSegment
            : MaxQueuedNodesPerLegacySegment;

        for (int seedIndex = 0; seedIndex < seeds.Count; seedIndex++)
        {
            SearchNode seed = seeds[seedIndex];
            if (seed == null || !seed.HasExitPoint)
                continue;

            if (openSet.Count >= maxQueuedNodes)
            {
                result.SearchWasLimited = true;
                break;
            }

            openSet.Enqueue(seed, (GetNodePriorityScore(seed, destination, randomSeed),
                seed.Tile?.ExtraPriority ?? 0, sequence++));
        }

        float bestDistance = float.PositiveInfinity;
        int expandedNodeCount = 0;
        bool hitDepthLimit = false;
        var nextNodes = new List<SearchNode>();

        while (openSet.Count > 0)
        {
            if (expandedNodeCount >= maxExpandedNodes || openSet.Count > maxQueuedNodes)
            {
                result.SearchWasLimited = true;
                break;
            }

            SearchNode currentNode = openSet.Dequeue();
            expandedNodeCount++;

            float currentDistance = Distance(currentNode.ExitCoordinates, destination);
            if (currentDistance < bestDistance)
            {
                bestDistance = currentDistance;
                result.BestNode = currentNode;
            }

            if (goal == SegmentGoal.Point && currentNode.ExitCoordinates == destination)
            {
                result.ExactNodes.Add(currentNode);
                if (result.ExactNodes.Count >= exactResultLimit)
                {
                    if (strict && exactResultLimit > 1 && openSet.Count > 0)
                        result.SearchWasLimited = true;

                    break;
                }

                continue;
            }

            if (goal == SegmentGoal.ClosedSeam && CanCloseAtOrigin(currentNode, origin))
            {
                result.ExactNodes.Add(currentNode);
                break;
            }

            if (goal == SegmentGoal.ExistingConnection && CanJoinExistingConnection(currentNode, endAnchor.Value))
            {
                result.ExactNodes.Add(currentNode);
                break;
            }

            if (goal == SegmentGoal.EndingPiece)
            {
                SearchNode terminalNode = GetBestTerminalEndingNode(
                    currentNode, endingTiles, destination, randomSeed, isCellValid);
                if (terminalNode != null)
                {
                    result.ExactNodes.Add(terminalNode);
                    break;
                }
            }

            if (currentNode.Depth >= MaxPlacementCount)
            {
                hitDepthLimit = true;
                continue;
            }

            nextNodes.Clear();
            int remainingCapacity = maxQueuedNodes - openSet.Count;
            if (endTransitions != null)
                AddEndTransitions(nextNodes, currentNode, endTransitions, remainingCapacity, isCellValid);

            AddLinearNodes(nextNodes, currentNode, linearTiles, remainingCapacity, isCellValid, allowSideChangingTiles);
            foreach (SearchNode next in nextNodes)
            {
                openSet.Enqueue(next, (GetNodePriorityScore(next, destination, randomSeed),
                    next.Tile.ExtraPriority, sequence++));
            }

            if (nextNodes.Count >= remainingCapacity)
                result.SearchWasLimited = true;
        }

        if (hitDepthLimit)
            result.SearchWasLimited = true;

        return result;
    }

    private static void AddLinearNodes(List<SearchNode> nodes, SearchNode currentNode, SearchTile[] tiles,
        int limit, Func<Point2D, bool> isCellValid, bool allowSideChangingTiles = true)
    {
        if (nodes.Count >= limit)
            return;

        TileConnectionPoint currentExitPoint = currentNode.ExitPoint;
        Point2D currentExitCoordinates = currentNode.ExitCoordinates;

        foreach (SearchTile searchTile in tiles)
        {
            ConnectedTile tile = searchTile.Tile;
            if (!allowSideChangingTiles && tile.ConnectionPoints[0].Side != tile.ConnectionPoints[1].Side)
                continue;

            foreach (TileConnectionPoint entryPoint in tile.ConnectionPoints)
            {
                if (!CanEnterTile(currentNode, tile, entryPoint))
                    continue;

                byte directionMask = (byte)(entryPoint.ReversedConnectionMask & currentExitPoint.ConnectionMask);
                for (int directionIndex = 0; directionIndex < (int)Direction.Count; directionIndex++)
                {
                    if ((directionMask & (0b10000000 >> directionIndex)) == 0)
                        continue;

                    Point2D offset = Helpers.VisualDirectionToPoint((Direction)directionIndex) - entryPoint.CoordinateOffset;
                    var next = TryPlaceLinearTile(currentNode, searchTile, entryPoint.Index, currentExitCoordinates + offset, isCellValid);
                    if (next == null)
                        continue;

                    nodes.Add(next);
                    if (nodes.Count >= limit)
                        return;
                }
            }
        }
    }

    private static SearchNode TryPlaceLinearTile(SearchNode parent, SearchTile tile, int entryIndex,
        Point2D location, Func<Point2D, bool> isCellValid)
    {
        if (!CanPlaceFoundation(parent, tile, location, isCellValid))
            return null;

        int exitIndex = 1 - entryIndex;
        Point2D exitCoordinates = location + tile.Tile.ConnectionPoints[exitIndex].CoordinateOffset;
        float gScore = parent.GScore + Distance(parent.ExitCoordinates, exitCoordinates);
        return new SearchNode(parent, tile, location, entryIndex, exitIndex, gScore);
    }

    private static List<SearchNode> MakeStartingEndingNodes(SearchTile[] endingTiles,
        Point2D origin, ConnectedTileSide startingSide, byte startingDirectionMask, Func<Point2D, bool> isCellValid)
    {
        var nodes = new List<SearchNode>();

        for (int tileIndex = 0; tileIndex < endingTiles.Length; tileIndex++)
        {
            SearchTile searchTile = endingTiles[tileIndex];
            ConnectedTile endingTile = searchTile.Tile;
            TileConnectionPoint point = endingTile.ConnectionPoints[0];
            if (point.Side != startingSide || (point.ConnectionMask & startingDirectionMask) == 0)
                continue;

            Point2D location = origin - point.CoordinateOffset;
            if (!CanPlaceFoundation(null, searchTile, location, isCellValid))
                continue;

            nodes.Add(new SearchNode(null, searchTile, location, -1, 0, 0.0f) { StartingDirectionMask = startingDirectionMask });
        }

        return nodes;
    }

    private static SearchNode GetBestTerminalEndingNode(SearchNode currentNode,
        SearchTile[] endingTiles, Point2D destination, int randomSeed,
        Func<Point2D, bool> isCellValid)
    {
        SearchNode bestNode = null;
        TileConnectionPoint currentExitPoint = currentNode.ExitPoint;
        Point2D currentExitCoordinates = currentNode.ExitCoordinates;

        for (int tileIndex = 0; tileIndex < endingTiles.Length; tileIndex++)
        {
            SearchTile searchTile = endingTiles[tileIndex];
            ConnectedTile endingTile = searchTile.Tile;
            TileConnectionPoint entryPoint = endingTile.ConnectionPoints[0];
            if (!CanEnterTile(currentNode, endingTile, entryPoint))
                continue;

            byte directionMask = (byte)(entryPoint.ReversedConnectionMask & currentExitPoint.ConnectionMask);
            for (int directionIndex = 0; directionIndex < (int)Direction.Count; directionIndex++)
            {
                if ((directionMask & (byte)(0b10000000 >> directionIndex)) == 0)
                    continue;

                Direction direction = (Direction)directionIndex;
                Point2D placementOffset = Helpers.VisualDirectionToPoint(direction) - entryPoint.CoordinateOffset;
                Point2D location = currentExitCoordinates + placementOffset;
                Point2D entryCoordinates = location + entryPoint.CoordinateOffset;

                if (entryCoordinates != destination)
                    continue;

                if (!CanPlaceFoundation(currentNode, searchTile, location, isCellValid))
                    continue;

                float gScore = currentNode.GScore + Distance(currentExitCoordinates, entryCoordinates);
                var terminalNode = new SearchNode(currentNode, searchTile, location,
                    0, -1, gScore);
                if (bestNode == null || IsBetterTerminalNode(terminalNode, bestNode, randomSeed))
                    bestNode = terminalNode;
            }
        }

        return bestNode;
    }

    private static bool IsBetterTerminalNode(SearchNode candidate, SearchNode currentBest, int randomSeed)
    {
        if (candidate.Tile.ExtraPriority != currentBest.Tile.ExtraPriority)
            return candidate.Tile.ExtraPriority < currentBest.Tile.ExtraPriority;

        return GetStableNodeHash(candidate, randomSeed) < GetStableNodeHash(currentBest, randomSeed);
    }

    internal static bool CanAttach(ConnectedTileType type, ConnectedTileAnchor anchor) =>
        anchor.ConnectionPoint.TypeName == type.IniName || FindTransitionPaths(type, anchor, static _ => true).Count > 0;

    /// <summary>
    /// Search outwards from either existing endpoint. Prefer a direct transition.
    /// A corner may need a short straight followed by a turn to clear its own footprint.
    /// Only complete connections can seed or finish a path.
    /// </summary>
    private static List<SearchNode> FindTransitionPaths(ConnectedTileType type, ConnectedTileAnchor anchor,
        Func<Point2D, bool> isCellValid)
    {
        var paths = new List<SearchNode>();
        var source = type.GetTransitionType(anchor.ConnectionPoint.TypeName);
        if (source == null || !HasUsableFoundation(anchor.Tile))
            return paths;

        var transitions = type.Transitions.Where(HasUsableFoundation).Select(tile => new SearchTile(tile)).ToArray();
        var frontier = new List<SearchNode> { SearchNode.MakeExistingStart(anchor) };
        for (int depth = 0; depth <= MaxTransitionExtensions && frontier.Count > 0; depth++)
        {
            foreach (SearchNode node in frontier)
                AddLinearNodes(paths, node, transitions, MaxQueuedNodesPerLegacySegment, isCellValid);

            if (paths.Count > 0 || depth == MaxTransitionExtensions)
                break;

            var extensions = new List<SearchNode>();
            var linearTiles = GetSearchTileCache(source).LinearTiles;
            foreach (SearchNode node in frontier)
                AddLinearNodes(extensions, node, linearTiles, MaxQueuedNodesPerLegacySegment, isCellValid);

            frontier = extensions;
        }

        return paths;
    }

    private static void AddEndTransitions(List<SearchNode> nodes, SearchNode current, List<SearchNode> transitions,
        int limit, Func<Point2D, bool> isCellValid)
    {
        foreach (SearchNode transition in transitions)
        {
            if (nodes.Count >= limit)
                return;

            if (current.Depth + transition.Depth > MaxPlacementCount ||
                !ConnectionPointsMeet(current.ExitCoordinates, current.ExitPoint, transition.ExitCoordinates, transition.ExitPoint) ||
                !CanEnterTile(current, transition.Tile, transition.ExitPoint))
            {
                continue;
            }

            // The end was planned from the anchor towards us. Append its pieces
            // in reverse, checking their footprints against the path so far.
            SearchNode terminal = current;
            for (SearchNode piece = transition; !piece.IsExisting; piece = piece.Parent)
            {
                terminal = TryPlaceLinearTile(terminal, piece.SearchTile, piece.ExitPointIndex, piece.Location, isCellValid);
                if (terminal == null)
                    break;
            }

            if (terminal != null)
                nodes.Add(terminal);
        }
    }

    private static bool CanEnterTile(SearchNode currentNode, ConnectedTile candidateTile,
        TileConnectionPoint candidateEntry)
    {
        if (!currentNode.HasExitPoint)
            return false;

        TileConnectionPoint currentExitPoint = currentNode.ExitPoint;
        if (candidateEntry.Side != currentExitPoint.Side)
            return false;

        if (currentNode.Tile != null && (candidateEntry.TypeName != currentExitPoint.TypeName ||
            !ConnectionPointAllowsTile(candidateEntry, currentNode.Tile)))
        {
            return false;
        }

        // Existing two-point configurations apply RequiredTiles / ForbiddenTiles from the
        // incoming candidate only. Anchors, caps and transitions constrain both sides.
        if (!ConnectionPointAllowsTile(currentExitPoint, candidateTile) &&
            (currentNode.IsExisting || currentNode.Tile?.IsEndingPiece == true ||
             currentNode.Tile?.IsTransition == true || candidateTile.IsTransition))
        {
            return false;
        }

        return (candidateEntry.ReversedConnectionMask & currentExitPoint.ConnectionMask) != 0;
    }

    private static bool CanCloseAtOrigin(SearchNode finalNode, Point2D origin)
    {
        SearchNode firstNode = finalNode.FirstPlacement;
        if (finalNode.Tile == null || !finalNode.HasExitPoint ||
            firstNode == null || firstNode.EntryPointIndex < 0)
            return false;

        if (finalNode.Depth < 2 || finalNode.ExitCoordinates != origin)
            return false;

        TileConnectionPoint finalExit = finalNode.ExitPoint;
        TileConnectionPoint firstEntry = firstNode.Tile.ConnectionPoints[firstNode.EntryPointIndex];

        return ConnectionPointAllowsTile(firstEntry, finalNode.Tile) &&
            ConnectionPointsMeet(finalNode.ExitCoordinates, finalExit, firstNode.Location + firstEntry.CoordinateOffset, firstEntry);
    }

    private static bool CanJoinExistingConnection(SearchNode node, ConnectedTileAnchor anchor)
    {
        return node.Tile != null && !node.IsExisting &&
            ConnectionPointAllowsTile(node.ExitPoint, anchor.Tile) &&
            ConnectionPointAllowsTile(anchor.ConnectionPoint, node.Tile) &&
            ConnectionPointsMeet(node.ExitCoordinates, node.ExitPoint, anchor.Coordinates, anchor.ConnectionPoint);
    }

    internal static bool ConnectionPointsMeet(Point2D exitCoordinates, TileConnectionPoint exitPoint,
        Point2D entryCoordinates, TileConnectionPoint entryPoint)
    {
        if (exitPoint.TypeName != entryPoint.TypeName || exitPoint.Side != entryPoint.Side)
            return false;

        Point2D delta = entryCoordinates - exitCoordinates;
        byte compatibleDirections = (byte)(exitPoint.ConnectionMask & entryPoint.ReversedConnectionMask);

        for (int directionIndex = 0; directionIndex < (int)Direction.Count; directionIndex++)
        {
            if ((compatibleDirections & (byte)(0b10000000 >> directionIndex)) == 0)
                continue;

            Direction direction = (Direction)directionIndex;
            if (Helpers.VisualDirectionToPoint(direction) == delta)
                return true;
        }

        return false;
    }

    private static bool ConnectionPointAllowsTile(TileConnectionPoint point, ConnectedTile tile)
    {
        // Numeric tile IDs are local to the type named by the point.
        if (point.RequiredTiles?.Length > 0)
            return point.TypeName == tile.TypeName && Array.IndexOf(point.RequiredTiles, tile.Index) >= 0;

        return !(point.ForbiddenTiles?.Length > 0) || point.TypeName != tile.TypeName ||
            Array.IndexOf(point.ForbiddenTiles, tile.Index) < 0;
    }

    private static bool CanPlaceFoundation(SearchNode parent, SearchTile searchTile,
        Point2D location, Func<Point2D, bool> isCellValid)
    {
        Point2D[] foundationCells = searchTile.FoundationCells;
        for (int foundationIndex = 0; foundationIndex < foundationCells.Length; foundationIndex++)
        {
            Point2D foundationCell = foundationCells[foundationIndex];
            Point2D absoluteCell = foundationCell + location;
            if (!isCellValid(absoluteCell))
                return false;

            SearchNode ancestor = parent;
            while (ancestor != null)
            {
                if (ancestor.Tile != null)
                {
                    Point2D[] occupiedFoundationCells = ancestor.SearchTile.FoundationCells;
                    for (int occupiedIndex = 0; occupiedIndex < occupiedFoundationCells.Length;
                         occupiedIndex++)
                    {
                        Point2D occupiedFoundationCell = occupiedFoundationCells[occupiedIndex];
                        if (occupiedFoundationCell + ancestor.Location == absoluteCell)
                            return false;
                    }
                }

                ancestor = ancestor.Parent;
            }
        }

        return true;
    }

    private static SearchTileCache GetSearchTileCache(ConnectedTileType type)
    {
        if (SearchTileCaches.TryGetValue(type, out SearchTileCache cache) && cache.Matches(type))
            return cache;

        lock (SearchTileCaches)
        {
            if (SearchTileCaches.TryGetValue(type, out cache) && cache.Matches(type))
                return cache;

            SearchTileCaches.Remove(type);
            return SearchTileCaches.GetValue(type, static connectedTileType => new SearchTileCache(connectedTileType));
        }
    }

    private static bool HasUsableFoundation(ConnectedTile tile)
        => tile.Foundation != null && tile.Foundation.Count > 0;

    private static List<SearchNode> BackUpOnePlacement(IReadOnlyList<SearchNode> nodes)
    {
        var backedUpNodes = new List<SearchNode>(nodes.Count);
        for (int nodeIndex = 0; nodeIndex < nodes.Count; nodeIndex++)
        {
            SearchNode node = nodes[nodeIndex];
            // Keep the entire connection to the existing start when a waypoint
            // lands on the transition. Its parent can still be the other type.
            SearchNode backedUpNode = node.Tile?.IsTransition == true ? node : node.Parent ?? node;
            if (!backedUpNodes.Contains(backedUpNode))
                backedUpNodes.Add(backedUpNode);
        }

        return backedUpNodes;
    }

    private static bool HasThreeDistinctVertices(ReadOnlySpan<Point2D> vertices)
    {
        Point2D first = vertices[0];
        int secondIndex = 1;
        while (secondIndex < vertices.Length && vertices[secondIndex] == first)
            secondIndex++;

        if (secondIndex >= vertices.Length)
            return false;

        Point2D second = vertices[secondIndex];
        for (int i = secondIndex + 1; i < vertices.Length; i++)
        {
            if (vertices[i] != first && vertices[i] != second)
                return true;
        }

        return false;
    }

    private static List<ConnectedTilePlacement> BuildPlacements(SearchNode finalNode)
    {
        var placements = new List<ConnectedTilePlacement>();
        SearchNode node = finalNode;

        while (node != null)
        {
            if (node.Tile != null && !node.IsExisting)
            {
                TileConnectionPoint? entryPoint = node.EntryPointIndex >= 0
                    ? node.Tile.ConnectionPoints[node.EntryPointIndex]
                    : null;
                TileConnectionPoint? exitPoint = node.ExitPointIndex >= 0
                    ? node.Tile.ConnectionPoints[node.ExitPointIndex]
                    : null;
                placements.Add(new ConnectedTilePlacement(node.Tile, node.Location,
                    entryPoint, exitPoint));
            }

            node = node.Parent;
        }

        placements.Reverse();
        return placements;
    }

    private static float GetNodePriorityScore(SearchNode node, Point2D destination, int randomSeed)
    {
        float hScore = Distance(node.ExitCoordinates, destination);
        float fScore = node.GScore * 0.7f + hScore + (node.Tile?.DistanceModifier ?? 0);
        if (node.Tile == null)
            return fScore;

        int foundationCellCount = Math.Max(node.SearchTile.FoundationCells.Length, 1);
        float sizePenalty = (foundationCellCount - 1) * TileSizePenaltyPerFoundationCell;
        float repeatedWeightedUseCount = CountPreviousTileUsesInRecentAncestors(
            node, RepeatPenaltyAncestorWindow);
        float repeatPenalty = repeatedWeightedUseCount * RepeatPenaltyPerWeightedUse *
            (1.0f + (foundationCellCount - 1) * RepeatPenaltyPerFoundationCell);
        float turnPenalty = IsTurningTile(node.Tile) ? TurnTilePenalty : 0.0f;

        uint hash = GetStableNodeHash(node, randomSeed);
        float jitter = ((hash & 1023) / 1023.0f - 0.5f) * 2.0f * NodeScoreJitterAmplitude;

        return fScore + sizePenalty + repeatPenalty + turnPenalty + jitter;
    }

    private static uint GetStableNodeHash(SearchNode node, int randomSeed)
    {
        uint hash = 2166136261;
        hash = MixHash(hash, unchecked((uint)randomSeed));
        hash = MixHash(hash, unchecked((uint)node.Location.X));
        hash = MixHash(hash, unchecked((uint)node.Location.Y));
        hash = MixHash(hash, unchecked((uint)node.ExitPointIndex));
        hash = MixHash(hash, unchecked((uint)(node.Tile?.Index ?? -1)));
        return hash;
    }

    private static uint MixHash(uint hash, uint value)
    {
        hash ^= value;
        hash *= 16777619;
        return hash;
    }

    private static bool IsTurningTile(ConnectedTile tile)
    {
        if (!tile.IsLinear)
            return false;

        int oppositeMask = tile.ConnectionPoints[0].ConnectionMask &
                           tile.ConnectionPoints[1].ReversedConnectionMask;
        if (oppositeMask == 0)
            return true;

        return !tile.ConnectionPoints[0].CoordinateOffset
            .IsInStraightLineWith(tile.ConnectionPoints[1].CoordinateOffset);
    }

    private static float CountPreviousTileUsesInRecentAncestors(SearchNode node, int ancestorWindow)
    {
        if (node.Tile == null)
            return 0.0f;

        float weightedUses = 0.0f;
        int depth = 1;
        SearchNode current = node.Parent;

        while (current != null && depth <= ancestorWindow)
        {
            if (current.Tile == node.Tile)
            {
                float recencyWeight = (ancestorWindow - depth + 1) / (float)ancestorWindow;
                weightedUses += recencyWeight;
            }

            current = current.Parent;
            depth++;
        }

        return weightedUses;
    }

    private static float Distance(Point2D first, Point2D second)
        => Vector2.Distance(first.ToXNAVector(), second.ToXNAVector());
}
