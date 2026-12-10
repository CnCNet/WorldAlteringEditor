using MapEditorLibrary;
using MapEditorLibrary.CCEngine;
using MapEditorLibrary.CCEngine.TileData;
using MapEditorLibrary.Configuration;
using MapEditorLibrary.GameMath;
using MapEditorLibrary.Models;
using MapEditorLibrary.Models.Enums;
using MapEditorLibrary.Mutations;
using MapEditorLibrary.Mutations.Classes;
using MapEditorMCP.Infos;
using MapEditorMCP.MCPMutations;
using Microsoft.Xna.Framework;

namespace MapEditorMCP;

internal class MCPMapEditResult
{
    public MCPMapEditResult(int revision, List<CellInfo> affectedCells)
    {
        Revision = revision;
        AffectedCells = affectedCells;
    }

    public int Revision { get; }
    public List<CellInfo> AffectedCells { get; }
}

internal sealed class MapFacadeValidationException : Exception
{
    public MapFacadeValidationException(string message) : base(message)
    {
    }
}

/// <summary>
/// Facade that performs operations on the map for the Model Context Protocol component.
/// </summary>
internal class MapFacade
{
    private const int MaxTechnoQueryResults = 1_000;
    private const int MaxObjectDeletionCount = 1_000;
    private const int MaxConnectedTilePathVertexCount = 256;
    private const int MaxMapOperationDimension = 256;
    private const int MaxMapOperationCellCount = 10_000;
    private const int MaxMutationHistoryEntries = 1_000;
    private const int UnderdetailedAreaSize = 10;

    private static readonly string[] ValidMissions = new[]
    {
        "Ambush", "Area Guard", "Attack", "Capture", "Construction", "Enter", "Guard", "Harmless", "Harvest", "Hunt", "Missile", "Move", "Open",
        "Patrol", "QMove", "Repair", "Rescue", "Retreat", "Return", "Sabotage", "Selling", "Sleep", "Sticky", "Stop", "Unload"
    };

    private static readonly int[] ValidVeterancyLevels = new[] { 0, 50, 100, 150, 200 };

    private static readonly Point2D[] ResourceFieldNeighborOffsets = new[]
    {
        new Point2D(-1, -1), new Point2D(0, -1), new Point2D(1, -1),
        new Point2D(-1, 0),                            new Point2D(1, 0),
        new Point2D(-1, 1),  new Point2D(0, 1),  new Point2D(1, 1)
    };

    public MapFacade(Map map, MutationManager mutationManager, IMutationTarget mutationTarget)
    {
        this.map = map;
        this.mutationManager = mutationManager;
        this.mutationTarget = mutationTarget;
    }

    private readonly Map map;
    private readonly MutationManager mutationManager;
    private readonly IMutationTarget mutationTarget;

    public MapTubeList GetTubes()
    {
        var tubes = map.Tubes.Select((tube, index) => new MapTubeInfo(index, tube.EntryPoint.X, tube.EntryPoint.Y,
            tube.ExitPoint.X, tube.ExitPoint.Y, (int)tube.UnitInitialFacing,
            tube.Directions.TakeWhile(direction => direction != TubeDirection.None).Select(direction => (int)direction).ToList())).ToList();

        return new MapTubeList(mutationManager.Revision, tubes);
    }

    public int PlaceTube(int x, int y, List<int> directions, bool bidirectional, int? expectedRevision)
    {
        if (expectedRevision.HasValue)
            ValidateExpectedRevision(expectedRevision.Value, "placing a tunnel tube");

        if (directions == null || directions.Count == 0 || directions.Count >= MaxMapOperationCellCount)
            throw new MapFacadeValidationException($"Provide 1 to {MaxMapOperationCellCount - 1} direction steps.");

        if (map.Tubes.Count + (bidirectional ? 2 : 1) > Map.MaxTubes)
            throw new MapFacadeValidationException($"The placement would exceed the map limit of {Map.MaxTubes} tunnel tubes.");

        var entry = new Point2D(x, y);
        if (map.GetTile(entry) == null)
            throw new MapFacadeValidationException($"Invalid tube entrance cell {entry}.");

        var visited = new HashSet<Point2D> { entry };
        var steps = new List<TubeDirection>(directions.Count + 1);
        var exit = entry;
        foreach (int value in directions)
        {
            if (value < (int)TubeDirection.First || value > (int)TubeDirection.Max)
                throw new MapFacadeValidationException($"Invalid tube direction {value}. Expected a value from 0 to 7.");

            var direction = (TubeDirection)value;
            exit = exit.NextPointFromTubeDirection(direction);
            if (map.GetTile(exit) == null || !visited.Add(exit))
                throw new MapFacadeValidationException($"Tube path leaves the map or revisits a cell at {exit}.");

            steps.Add(direction);
        }

        if (map.Tubes.Exists(tube => tube.EntryPoint == entry || (bidirectional && tube.EntryPoint == exit)))
            throw new MapFacadeValidationException("A tube already starts at a requested entrance.");

        steps.Add(TubeDirection.None);
        var tube = new Tube(entry, exit, steps[0], steps);
        PerformMCPMutation(new PlaceTubeMutation(mutationTarget, tube, bidirectional), "place_tube", visited);

        return mutationManager.Revision;
    }

    public int DeleteTube(int index, int expectedRevision)
    {
        ValidateExpectedRevision(expectedRevision, "deleting a tunnel tube");

        if (index < 0 || index >= map.Tubes.Count)
            throw new MapFacadeValidationException($"Invalid tube index {index}.");

        var tube = map.Tubes[index];
        var current = tube.EntryPoint;
        var cells = new HashSet<Point2D> { current, tube.ExitPoint };
        foreach (TubeDirection direction in tube.Directions)
        {
            if (direction == TubeDirection.None)
                break;

            current = current.NextPointFromTubeDirection(direction);
            cells.Add(current);
        }

        PerformMCPMutation(new DeleteTubeMutation(mutationTarget, tube), "delete_tube", cells);

        return mutationManager.Revision;
    }

    public MapInfo GetMapInfo()
    {
        return new MapInfo(map.LoadedTheaterName, map.Size.X, map.Size.Y, Constants.IsFlatWorld);
    }

    public int GetMapRevision()
    {
        return mutationManager.Revision;
    }

    public bool IsCellWithinMap(int x, int y) => map.IsCoordWithinMap(x, y);

    public MapMutationHistoryInfo GetMutationHistory(int limit)
    {
        if (limit < 1 || limit > MaxMutationHistoryEntries)
        {
            throw new MapFacadeValidationException(
                $"Mutation history limit must be from 1 through {MaxMutationHistoryEntries}.");
        }

        var undoHistory = new List<MapMutationHistoryEntry>(Math.Min(limit, mutationManager.UndoList.Count));
        for (int i = mutationManager.UndoList.Count - 1; i >= 0 && undoHistory.Count < limit; i--)
        {
            bool isTop = i == mutationManager.UndoList.Count - 1;
            undoHistory.Add(CreateMutationHistoryEntry(
                mutationManager.UndoList[i],
                canUndo: isTop,
                canRedo: false,
                blockReason: isTop ? GetUndoBlockReason(mutationManager.UndoList[i]) : null));
        }

        var redoHistory = new List<MapMutationHistoryEntry>(Math.Min(limit, mutationManager.RedoList.Count));
        for (int i = mutationManager.RedoList.Count - 1; i >= 0 && redoHistory.Count < limit; i--)
        {
            bool isTop = i == mutationManager.RedoList.Count - 1;
            redoHistory.Add(CreateMutationHistoryEntry(
                mutationManager.RedoList[i],
                canUndo: false,
                canRedo: isTop,
                blockReason: isTop ? GetRedoBlockReason(mutationManager.RedoList[i]) : null));
        }

        return new MapMutationHistoryInfo(
            mutationManager.Revision,
            mutationManager.UndoList.Count,
            mutationManager.RedoList.Count,
            undoHistory,
            redoHistory);
    }

    public MapMutationOperationResult UndoLatest(int expectedRevision, long expectedMutationId)
    {
        ValidateExpectedRevision(expectedRevision, "undoing the latest mutation");

        if (!mutationManager.CanUndo())
            throw new MapFacadeValidationException("The editor undo history is empty.");

        IMutation mutation = mutationManager.UndoList[^1];
        MutationHistoryMetadata metadata = GetMutationMetadata(mutation);
        if (metadata.MutationId != expectedMutationId)
        {
            throw new MapFacadeValidationException(
                $"The latest undo mutation changed from ID {expectedMutationId} to {metadata.MutationId}. Query mutation history again before undoing it.");
        }

        ThrowIfBlocked(GetUndoBlockReason(mutation));
        mutationManager.UndoOne();

        return new MapMutationOperationResult(
            mutationManager.Revision,
            CreateMutationHistoryEntry(mutation, canUndo: false, canRedo: true),
            mutationManager.UndoList.Count,
            mutationManager.RedoList.Count,
            CanUndoLatestMutationThroughMCP(),
            CanRedoLatestMutationThroughMCP());
    }

    public MapMutationOperationResult RedoLatest(int expectedRevision, long expectedMutationId)
    {
        ValidateExpectedRevision(expectedRevision, "redoing the latest mutation");

        if (!mutationManager.CanRedo())
            throw new MapFacadeValidationException("The editor redo history is empty.");

        IMutation mutation = mutationManager.RedoList[^1];
        MutationHistoryMetadata metadata = GetMutationMetadata(mutation);
        if (metadata.MutationId != expectedMutationId)
        {
            throw new MapFacadeValidationException(
                $"The latest redo mutation changed from ID {expectedMutationId} to {metadata.MutationId}. Query mutation history again before redoing it.");
        }

        ThrowIfBlocked(GetRedoBlockReason(mutation));
        mutationManager.Redo();

        return new MapMutationOperationResult(
            mutationManager.Revision,
            CreateMutationHistoryEntry(mutation, canUndo: true, canRedo: false),
            mutationManager.UndoList.Count,
            mutationManager.RedoList.Count,
            CanUndoLatestMutationThroughMCP(),
            CanRedoLatestMutationThroughMCP());
    }

    /// <summary>
    /// Undoes MCP-created entries from the top of the undo history down to and including
    /// the given entry. Validates the whole range first and changes nothing if any entry in
    /// it was created outside MCP (a manual edit by the user), so manual work is never undone.
    /// </summary>
    public MapMutationBatchUndoResult UndoThrough(int expectedRevision, long mutationId)
    {
        ValidateExpectedRevision(expectedRevision, "undoing through a mutation");

        int targetIndex = mutationManager.UndoList.FindLastIndex(candidate => candidate.HistoryMetadata?.MutationId == mutationId);
        if (targetIndex < 0)
        {
            throw new MapFacadeValidationException(
                $"Mutation ID {mutationId} is not in the undo history. It may already have been undone or discarded; query mutation history again.");
        }

        int count = mutationManager.UndoList.Count - targetIndex;
        if (count > MaxMutationHistoryEntries)
            throw new MapFacadeValidationException($"undo_through can undo at most {MaxMutationHistoryEntries} entries at once.");

        for (int i = mutationManager.UndoList.Count - 1; i >= targetIndex; i--)
        {
            IMutation candidate = mutationManager.UndoList[i];
            if (candidate.HistoryMetadata == null)
            {
                throw new MapFacadeValidationException(
                    $"Undoing through mutation ID {mutationId} would also undo a manual edit made by the user " +
                    $"(\"{candidate.GetDisplayString()}\", {mutationManager.UndoList.Count - 1 - i} entries from the top). Nothing was undone.");
            }
        }

        var undone = new List<MapMutationHistoryEntry>(count);
        while (mutationManager.UndoList.Count > targetIndex)
        {
            IMutation mutation = mutationManager.UndoList[^1];
            string blockReason = GetUndoBlockReason(mutation);
            if (blockReason != null)
            {
                string progress = undone.Count == 0
                    ? "Nothing was undone."
                    : $"{undone.Count} newer entries were undone before stopping; they can be redone with redo_latest.";
                throw new MapFacadeValidationException(
                    $"Stopped at mutation ID {mutation.HistoryMetadata.MutationId}: {blockReason} {progress}");
            }

            mutationManager.UndoOne();
            undone.Add(CreateMutationHistoryEntry(mutation, canUndo: false, canRedo: false));
        }

        return new MapMutationBatchUndoResult(
            mutationManager.Revision,
            undone,
            mutationManager.UndoList.Count,
            mutationManager.RedoList.Count,
            CanUndoLatestMutationThroughMCP(),
            CanRedoLatestMutationThroughMCP());
    }

    /// <summary>
    /// Returns a detailed review of one MCP-created history entry, whether it is currently
    /// applied (undo history) or undone (redo history).
    /// </summary>
    public MapActionReviewInfo ReviewAction(long mutationId, int maxFieldChangesPerElement)
    {
        if (maxFieldChangesPerElement < 1 || maxFieldChangesPerElement > 10_000)
            throw new MapFacadeValidationException("maxFieldChangesPerElement must be from 1 through 10000.");

        bool inUndoStack = true;
        int index = mutationManager.UndoList.FindLastIndex(candidate => candidate.HistoryMetadata?.MutationId == mutationId);
        List<IMutation> stack = mutationManager.UndoList;

        if (index < 0)
        {
            inUndoStack = false;
            stack = mutationManager.RedoList;
            index = stack.FindLastIndex(candidate => candidate.HistoryMetadata?.MutationId == mutationId);
        }

        if (index < 0)
        {
            throw new MapFacadeValidationException(
                $"Mutation ID {mutationId} is not in the undo or redo history. Entries are dropped when a new edit clears the redo history, " +
                "when the map is reloaded, or when an unsafe undo or redo discards them.");
        }

        IMutation mutation = stack[index];
        bool isTop = index == stack.Count - 1;
        string blockReason = isTop ? (inUndoStack ? GetUndoBlockReason(mutation) : GetRedoBlockReason(mutation)) : null;

        int nonMcpAbove = 0;
        for (int i = index + 1; i < stack.Count; i++)
        {
            if (stack[i].HistoryMetadata == null)
                nonMcpAbove++;
        }

        return new MapActionReviewInfo
        {
            Entry = CreateMutationHistoryEntry(mutation, canUndo: inUndoStack && isTop, canRedo: !inUndoStack && isTop, blockReason),
            HistoryStack = inUndoStack ? "Undo" : "Redo",
            PositionFromTop = stack.Count - 1 - index,
            NonMcpEntriesAbove = nonMcpAbove,
            SuggestedViewRegion = GetSuggestedViewRegion(mutation.HistoryMetadata.AffectedCells),
            ScriptingChanges = mutation is ScriptingChangeMutation scriptingMutation
                ? CreateScriptingReview(scriptingMutation, inUndoStack, maxFieldChangesPerElement)
                : null
        };
    }

    private MapCellRectangleInfo GetSuggestedViewRegion(MutationAffectedCells affectedCells)
    {
        const int margin = 3;

        if (affectedCells == null || !affectedCells.IsKnown || affectedCells.Count == 0 ||
            affectedCells.MinX == null || affectedCells.MinY == null || affectedCells.MaxX == null || affectedCells.MaxY == null)
        {
            return null;
        }

        int minX = Math.Max(0, affectedCells.MinX.Value - margin);
        int minY = Math.Max(0, affectedCells.MinY.Value - margin);
        int maxX = affectedCells.MaxX.Value + margin;
        int maxY = affectedCells.MaxY.Value + margin;

        return new MapCellRectangleInfo(minX, minY, maxX - minX + 1, maxY - minY + 1);
    }

    private List<ScriptingElementChangeReviewInfo> CreateScriptingReview(ScriptingChangeMutation mutation, bool isApplied, int maxFieldChanges)
    {
        var reviews = new List<ScriptingElementChangeReviewInfo>(mutation.Changes.Count);

        foreach (ScriptingElementChange change in mutation.Changes)
        {
            object identityModel = change.AfterSnapshot ?? change.BeforeSnapshot ?? change.Model;

            List<KeyValuePair<string, string>> beforeFields = change.BeforeSnapshot == null
                ? new List<KeyValuePair<string, string>>()
                : ScriptingModelOperations.DescribeFields(change.Kind, change.BeforeSnapshot, map);
            List<KeyValuePair<string, string>> afterFields = change.AfterSnapshot == null
                ? new List<KeyValuePair<string, string>>()
                : ScriptingModelOperations.DescribeFields(change.Kind, change.AfterSnapshot, map);

            // While applied, the element should look like the "after" state (or be gone if deleted);
            // while undone, like the "before" state (or be gone if created).
            string expectedHash = isApplied ? change.AfterHash : change.BeforeHash;
            bool matches = expectedHash == null
                ? !ScriptingModelOperations.GetLocalList(map, change.Kind).Cast<object>().Any(item => ReferenceEquals(item, change.Model))
                : mutation.MatchesCurrentState(change, expectedHash);

            reviews.Add(new ScriptingElementChangeReviewInfo
            {
                Kind = change.Kind.ToString(),
                ChangeType = change.ChangeType.ToString(),
                Id = Scripting.ScriptingChangePlanner.GetElementId(change.Kind, identityModel),
                Index = Scripting.ScriptingChangePlanner.GetElementIndex(change.Kind, identityModel),
                Name = Scripting.ScriptingChangePlanner.GetElementName(change.Kind, identityModel),
                ContentHashBefore = change.BeforeHash,
                ContentHashAfter = change.AfterHash,
                MatchesExpectedCurrentState = matches,
                FieldChanges = DiffFields(beforeFields, afterFields, maxFieldChanges)
            });
        }

        return reviews;
    }

    private static List<ScriptingFieldChangeInfo> DiffFields(List<KeyValuePair<string, string>> before,
        List<KeyValuePair<string, string>> after, int maxChanges)
    {
        var beforeByField = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var field in before)
            beforeByField[field.Key] = field.Value;

        var afterByField = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var field in after)
            afterByField[field.Key] = field.Value;

        // Keep the canonical field order: fields of the after state first, then removed fields.
        var orderedFields = after.Select(field => field.Key)
            .Concat(before.Select(field => field.Key))
            .Distinct(StringComparer.Ordinal);

        var changes = new List<ScriptingFieldChangeInfo>();
        foreach (string field in orderedFields)
        {
            beforeByField.TryGetValue(field, out string beforeValue);
            afterByField.TryGetValue(field, out string afterValue);

            bool inBefore = beforeByField.ContainsKey(field);
            bool inAfter = afterByField.ContainsKey(field);
            if (inBefore && inAfter && string.Equals(beforeValue, afterValue, StringComparison.Ordinal))
                continue;

            if (changes.Count == maxChanges)
            {
                changes.Add(new ScriptingFieldChangeInfo("(truncated)", null, "More field changes exist; raise maxFieldChangesPerElement to see them."));
                break;
            }

            changes.Add(new ScriptingFieldChangeInfo(field, inBefore ? beforeValue : null, inAfter ? afterValue : null));
        }

        return changes;
    }

    private static string GetUndoBlockReason(IMutation mutation)
        => (mutation as IGuardedMutation)?.GetUndoBlockReason();

    private static string GetRedoBlockReason(IMutation mutation)
        => (mutation as IGuardedMutation)?.GetRedoBlockReason();

    private static void ThrowIfBlocked(string blockReason)
    {
        if (blockReason != null)
        {
            throw new MapFacadeValidationException(blockReason +
                " Nothing was changed. Use review_action to see the recorded before/after state and submit an explicit change instead.");
        }
    }

    public List<MapObjectTypeInfo> GetTerrainTypes(string nameFilter = null)
    {
        string normalizedFilter = nameFilter?.Trim();

        return map.Rules.TerrainTypes
            .Where(terrainType => terrainType.EditorVisible && terrainType.IsValidForTheater(map.LoadedTheaterName))
            .Select(terrainType => new MapObjectTypeInfo(
                terrainType.ININame,
                terrainType.GetEditorDisplayName(),
                terrainType.EditorCategory))
            .Where(typeInfo => string.IsNullOrWhiteSpace(normalizedFilter) ||
                ContainsIgnoringCase(typeInfo.ININame, normalizedFilter) ||
                ContainsIgnoringCase(typeInfo.UIName, normalizedFilter) ||
                ContainsIgnoringCase(typeInfo.EditorCategory, normalizedFilter))
            .OrderBy(typeInfo => typeInfo.EditorCategory)
            .ThenBy(typeInfo => typeInfo.UIName)
            .ThenBy(typeInfo => typeInfo.ININame)
            .ToList();
    }

    public List<TerrainObjectCollectionInfo> GetTerrainObjectCollections(string nameFilter = null)
    {
        string normalizedFilter = nameFilter?.Trim();

        return map.EditorConfig.TerrainObjectCollections
            .Where(collection => collection.Entries.Length > 0 && collection.IsValidForTheater(map.LoadedTheaterName))
            .Select(collection => new TerrainObjectCollectionInfo(
                collection.Name,
                collection.UIName,
                collection.Entries
                    .Select(entry => new TerrainObjectCollectionEntryInfo(
                        entry.TerrainType.ININame,
                        entry.TerrainType.GetEditorDisplayName()))
                    .ToList()))
            .Where(collectionInfo => string.IsNullOrWhiteSpace(normalizedFilter) ||
                ContainsIgnoringCase(collectionInfo.Name, normalizedFilter) ||
                ContainsIgnoringCase(collectionInfo.UIName, normalizedFilter) ||
                collectionInfo.Entries.Exists(entry =>
                    ContainsIgnoringCase(entry.ININame, normalizedFilter) ||
                    ContainsIgnoringCase(entry.UIName, normalizedFilter)))
            .OrderBy(collectionInfo => collectionInfo.UIName)
            .ThenBy(collectionInfo => collectionInfo.Name)
            .ToList();
    }

    public List<OverlayTypeInfo> GetOverlayTypes(string nameFilter = null)
    {
        string normalizedFilter = nameFilter?.Trim();

        return map.Rules.OverlayTypes
            .Where(overlayType => overlayType.EditorVisible && overlayType.IsValidForTheater(map.LoadedTheaterName))
            .Select(overlayType => new OverlayTypeInfo(
                overlayType.ININame,
                overlayType.GetEditorDisplayName(),
                GetEffectiveEditorCategory(overlayType),
                GetPlaceableOverlayFrameCount(overlayType),
                overlayType.Tiberium,
                overlayType.Wall,
                overlayType.WaterBound,
                overlayType.IsVeins,
                overlayType.IsVeinholeMonster,
                map.EditorConfig.ConnectedOverlays
                    .Where(connectedOverlay => connectedOverlay.Frames.TrueForAll(frame => frame.OverlayType.IsValidForTheater(map.LoadedTheaterName)))
                    .Where(connectedOverlay => connectedOverlay.Frames.Exists(frame => frame.OverlayType == overlayType))
                    .Select(connectedOverlay => connectedOverlay.Name)
                    .ToList()))
            .Where(typeInfo => string.IsNullOrWhiteSpace(normalizedFilter) ||
                ContainsIgnoringCase(typeInfo.ININame, normalizedFilter) ||
                ContainsIgnoringCase(typeInfo.UIName, normalizedFilter) ||
                ContainsIgnoringCase(typeInfo.EditorCategory, normalizedFilter) ||
                typeInfo.ConnectedOverlayNames.Exists(name => ContainsIgnoringCase(name, normalizedFilter)))
            .OrderBy(typeInfo => typeInfo.EditorCategory)
            .ThenBy(typeInfo => typeInfo.UIName)
            .ThenBy(typeInfo => typeInfo.ININame)
            .ToList();
    }

    public List<OverlayCollectionInfo> GetOverlayCollections(string nameFilter = null)
    {
        string normalizedFilter = nameFilter?.Trim();

        return map.EditorConfig.OverlayCollections
            .Where(collection => collection.Entries.Length > 0 && collection.IsValidForTheater(map.LoadedTheaterName))
            .Select(collection => new OverlayCollectionInfo(
                collection.Name,
                collection.UIName,
                collection.Entries
                    .Select(entry => new OverlayCollectionEntryInfo(
                        entry.OverlayType.ININame,
                        entry.OverlayType.GetEditorDisplayName(),
                        entry.Frame))
                    .ToList()))
            .Where(collectionInfo => string.IsNullOrWhiteSpace(normalizedFilter) ||
                ContainsIgnoringCase(collectionInfo.Name, normalizedFilter) ||
                ContainsIgnoringCase(collectionInfo.UIName, normalizedFilter) ||
                collectionInfo.Entries.Exists(entry =>
                    ContainsIgnoringCase(entry.ININame, normalizedFilter) ||
                    ContainsIgnoringCase(entry.UIName, normalizedFilter)))
            .OrderBy(collectionInfo => collectionInfo.UIName)
            .ThenBy(collectionInfo => collectionInfo.Name)
            .ToList();
    }

    public List<ConnectedOverlayTypeInfo> GetConnectedOverlayTypes(string nameFilter = null)
    {
        string normalizedFilter = nameFilter?.Trim();

        return map.EditorConfig.ConnectedOverlays
            .Where(connectedOverlay => connectedOverlay.Frames.TrueForAll(frame => frame.OverlayType.IsValidForTheater(map.LoadedTheaterName)))
            .Select(connectedOverlay => new ConnectedOverlayTypeInfo(
                connectedOverlay.Name,
                connectedOverlay.UIName,
                connectedOverlay.ConnectionMask,
                connectedOverlay.RelatedOverlays.Select(relatedOverlay => relatedOverlay.Name).ToList(),
                connectedOverlay.Frames
                    .Select(frame => new ConnectedOverlayFrameInfo(frame.OverlayType.ININame, frame.FrameIndex, frame.ConnectsTo))
                    .ToList()))
            .Where(typeInfo => string.IsNullOrWhiteSpace(normalizedFilter) ||
                ContainsIgnoringCase(typeInfo.Name, normalizedFilter) ||
                ContainsIgnoringCase(typeInfo.UIName, normalizedFilter) ||
                typeInfo.RelatedOverlayNames.Exists(name => ContainsIgnoringCase(name, normalizedFilter)) ||
                typeInfo.Frames.Exists(frame => ContainsIgnoringCase(frame.OverlayININame, normalizedFilter)))
            .OrderBy(typeInfo => typeInfo.UIName)
            .ThenBy(typeInfo => typeInfo.Name)
            .ToList();
    }

    public List<ConnectedTileTypeInfo> GetConnectedTileTypes(string nameFilter = null)
    {
        string normalizedFilter = nameFilter?.Trim();

        return map.EditorConfig.ConnectedTileTypes
            .Where(IsConnectedTileTypeAvailable)
            .Select(connectedTileType => new ConnectedTileTypeInfo(
                connectedTileType.IniName,
                connectedTileType.Name,
                connectedTileType.FrontOnly,
                connectedTileType.Tiles.Count,
                connectedTileType.SupportsEndPieces))
            .Where(typeInfo => string.IsNullOrWhiteSpace(normalizedFilter) ||
                ContainsIgnoringCase(typeInfo.ININame, normalizedFilter) ||
                ContainsIgnoringCase(typeInfo.Name, normalizedFilter))
            .OrderBy(typeInfo => typeInfo.Name)
            .ThenBy(typeInfo => typeInfo.ININame)
            .ToList();
    }

    public List<MapBuildingTypeInfo> GetBuildingTypes(string nameFilter = null)
    {
        string normalizedFilter = nameFilter?.Trim();

        return map.Rules.BuildingTypes
            .Where(buildingType => buildingType.EditorVisible && buildingType.IsValidForTheater(map.LoadedTheaterName))
            .Select(buildingType =>
            {
                var foundation = buildingType.ArtConfig.Foundation;
                bool usesOriginOnly = foundation.Width == 0 || foundation.Height == 0;

                return new MapBuildingTypeInfo(
                    buildingType.ININame,
                    buildingType.GetEditorDisplayName(),
                    GetEffectiveEditorCategory(buildingType),
                    usesOriginOnly ? 1 : foundation.Width,
                    usesOriginOnly ? 1 : foundation.Height,
                    usesOriginOnly ? 1 : (foundation.FoundationCells?.Length ?? 0));
            })
            .Where(typeInfo => string.IsNullOrWhiteSpace(normalizedFilter) ||
                ContainsIgnoringCase(typeInfo.ININame, normalizedFilter) ||
                ContainsIgnoringCase(typeInfo.UIName, normalizedFilter) ||
                ContainsIgnoringCase(typeInfo.EditorCategory, normalizedFilter))
            .OrderBy(typeInfo => typeInfo.EditorCategory)
            .ThenBy(typeInfo => typeInfo.UIName)
            .ThenBy(typeInfo => typeInfo.ININame)
            .ToList();
    }

    private List<MapObjectTypeInfo> GetTechnoTypes(IEnumerable<TechnoType> technoTypes, string nameFilter)
    {
        string normalizedFilter = nameFilter?.Trim();

        return technoTypes
            .Where(technoType => technoType.EditorVisible && technoType.IsValidForTheater(map.LoadedTheaterName))
            .Select(technoType => new MapObjectTypeInfo(
                technoType.ININame,
                technoType.GetEditorDisplayName(),
                GetEffectiveEditorCategory(technoType)))
            .Where(typeInfo => string.IsNullOrWhiteSpace(normalizedFilter) ||
                ContainsIgnoringCase(typeInfo.ININame, normalizedFilter) ||
                ContainsIgnoringCase(typeInfo.UIName, normalizedFilter) ||
                ContainsIgnoringCase(typeInfo.EditorCategory, normalizedFilter))
            .OrderBy(typeInfo => typeInfo.EditorCategory)
            .ThenBy(typeInfo => typeInfo.UIName)
            .ThenBy(typeInfo => typeInfo.ININame)
            .ToList();
    }

    public List<MapObjectTypeInfo> GetAircraftTypes(string nameFilter = null)
    {
        return GetTechnoTypes(map.Rules.AircraftTypes, nameFilter);
    }

    public List<MapObjectTypeInfo> GetInfantryTypes(string nameFilter = null)
    {
        return GetTechnoTypes(map.Rules.InfantryTypes, nameFilter);
    }

    public List<MapObjectTypeInfo> GetVehicleTypes(string nameFilter = null)
    {
        return GetTechnoTypes(map.Rules.UnitTypes, nameFilter);
    }

    public MapTechnoQueryResult GetTechnos(string rttiFilter, string typeNameFilter, string ownerNameFilter, Rectangle? area)
    {
        string normalizedRTTI = NormalizeTechnoRTTI(rttiFilter);
        IEnumerable<TechnoBase> technos = map.Structures.Cast<TechnoBase>()
            .Concat(map.Units)
            .Concat(map.Infantry)
            .Concat(map.Aircraft);

        if (normalizedRTTI != null)
            technos = technos.Where(techno => techno.WhatAmI().ToString() == normalizedRTTI);
        if (!string.IsNullOrWhiteSpace(typeNameFilter))
            technos = technos.Where(techno => ContainsIgnoringCase(techno.GetObjectType().ININame, typeNameFilter.Trim()));
        if (!string.IsNullOrWhiteSpace(ownerNameFilter))
            technos = technos.Where(techno => ContainsIgnoringCase(techno.Owner?.ININame, ownerNameFilter.Trim()));
        if (area.HasValue)
            technos = technos.Where(techno => area.Value.Contains(techno.Position.X, techno.Position.Y));

        var result = technos.Select(techno => CellInfo.FromTechno(map, techno)).ToList();
        if (result.Count > MaxTechnoQueryResults)
        {
            throw new MapFacadeValidationException(
                $"The query matched {result.Count} technos, exceeding the limit of {MaxTechnoQueryResults}. Add type, owner, kind, or area filters.");
        }

        return new MapTechnoQueryResult(mutationManager.Revision, result);
    }

    public List<MapHouseInfo> GetHouses(string nameFilter = null)
    {
        string normalizedFilter = nameFilter?.Trim();

        return map.GetHouses()
            .Select(house => new MapHouseInfo(house.ININame, house.HouseType?.ININame, house.Color))
            .Where(houseInfo => string.IsNullOrWhiteSpace(normalizedFilter) ||
                ContainsIgnoringCase(houseInfo.ININame, normalizedFilter) ||
                ContainsIgnoringCase(houseInfo.HouseTypeName, normalizedFilter) ||
                ContainsIgnoringCase(houseInfo.Color, normalizedFilter))
            .OrderBy(houseInfo => houseInfo.ININame)
            .ToList();
    }

    public List<MapHouseInfo> CreateHouse(string houseName, string countryName, string color)
    {
        string name = houseName?.Trim();
        if (string.IsNullOrEmpty(name))
            throw new MapFacadeValidationException("A house name must be provided.");

        if (map.GetHouses().Exists(h => string.Equals(h.ININame, name, StringComparison.OrdinalIgnoreCase)))
            throw new MapFacadeValidationException($"A house named '{name}' already exists.");

        string countryIniName = countryName?.Trim();
        HouseType houseType = map.FindHouseType(countryIniName) ??
            throw new MapFacadeValidationException($"Country '{countryName}' does not exist. Use the houseTypeName values returned by get_houses.");

        RulesColor rulesColor = map.Rules.Colors.Find(c => string.Equals(c.Name, color?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (rulesColor == null)
        {
            string validColors = string.Join(", ", map.Rules.Colors.Select(c => c.Name));
            throw new MapFacadeValidationException($"Color '{color}' is not defined in the rules. Valid colors: {validColors}.");
        }

        var house = new House(name, houseType)
        {
            Credits = 0,
            Edge = "West",
            IQ = 0,
            PercentBuilt = 100,
            PlayerControl = false,
            TechLevel = Constants.MaxHouseTechLevel,
            ID = map.GetHouses().Count,
            Country = houseType.ININame,
            Color = rulesColor.Name,
            XNAColor = rulesColor.XNAColor
        };

        house.Allies = [house];
        map.AddHouse(house);

        return GetHouses();
    }

    public List<MapHouseInfo> SetHouseColors(List<MapHouseColorAssignment> assignments)
    {
        if (assignments == null || assignments.Count == 0)
            throw new MapFacadeValidationException("At least one house color assignment must be provided.");

        var changes = new List<HouseColorChange>();
        var seenHouses = new HashSet<House>();

        foreach (var assignment in assignments)
        {
            House house = map.GetHouses().Find(h => string.Equals(h.ININame, assignment.HouseName?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (house == null)
                throw new MapFacadeValidationException($"House '{assignment.HouseName}' does not exist. Use get_houses to list the houses on this map.");

            if (!seenHouses.Add(house))
                throw new MapFacadeValidationException($"House '{house.ININame}' is listed more than once.");

            RulesColor color = map.Rules.Colors.Find(c => string.Equals(c.Name, assignment.Color?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (color == null)
            {
                string validColors = string.Join(", ", map.Rules.Colors.Select(c => c.Name));
                throw new MapFacadeValidationException($"Color '{assignment.Color}' is not defined in the rules. Valid colors: {validColors}.");
            }

            if (house.Color == color.Name && house.XNAColor == color.XNAColor)
                continue;

            changes.Add(new HouseColorChange(house, house.Color, house.XNAColor, color.Name, color.XNAColor));
        }

        if (changes.Count == 0)
            throw new MapFacadeValidationException("All of the given houses already have the requested colors.");

        PerformMCPMutation(new SetHouseColorsMutation(mutationTarget, changes), "set_house_colors", Enumerable.Empty<MapTile>());

        return GetHouses();
    }

    public List<MapHouseInfo> SetHouseAllies(string houseName, List<string> allyNames, bool mutual)
    {
        if (string.IsNullOrWhiteSpace(houseName))
            throw new MapFacadeValidationException("A house name must be provided.");
        if (allyNames == null)
            throw new MapFacadeValidationException("An ally list must be provided. Use an empty list for no allies besides the house itself.");

        House FindHouse(string name)
        {
            House found = map.GetHouses().Find(h => string.Equals(h.ININame, name?.Trim(), StringComparison.OrdinalIgnoreCase));
            return found ?? throw new MapFacadeValidationException($"House '{name}' does not exist. Use get_houses to list the houses on this map.");
        }

        House house = FindHouse(houseName);
        var newAllies = new List<House> { house };
        foreach (string allyName in allyNames)
        {
            House ally = FindHouse(allyName);
            if (!newAllies.Contains(ally))
                newAllies.Add(ally);
        }

        var changes = new List<HouseAlliesChange>();
        if (!newAllies.SequenceEqual(house.Allies))
            changes.Add(new HouseAlliesChange(house, new List<House>(house.Allies), newAllies));

        if (mutual)
        {
            foreach (House other in map.GetHouses())
            {
                if (other == house)
                    continue;

                var otherAllies = new List<House>(other.Allies);
                bool shouldBeAllied = newAllies.Contains(other);
                bool isAllied = otherAllies.Contains(house);
                if (shouldBeAllied == isAllied)
                    continue;

                if (shouldBeAllied)
                    otherAllies.Add(house);
                else
                    otherAllies.Remove(house);

                changes.Add(new HouseAlliesChange(other, new List<House>(other.Allies), otherAllies));
            }
        }

        if (changes.Count == 0)
            return GetHouses();

        PerformMCPMutation(new SetHouseAlliesMutation(mutationTarget, changes), "set_house_allies", Enumerable.Empty<MapTile>());
        return GetHouses();
    }

    public MCPMapEditResult SetCellTags(string tagNameOrId, List<MapCellCoordinate> cells, bool remove)
    {
        if (cells == null || cells.Count == 0)
            throw new MapFacadeValidationException("At least one cell coordinate must be provided.");
        if (cells.Count > MaxMapOperationCellCount)
            throw new MapFacadeValidationException($"At most {MaxMapOperationCellCount} cell coordinates can be set in one call.");

        Tag tag = null;
        if (!remove)
            tag = ResolveAttachedTag(tagNameOrId);

        var distinctCoords = new List<Point2D>();
        var seen = new HashSet<Point2D>();
        for (int i = 0; i < cells.Count; i++)
        {
            MapCellCoordinate cell = cells[i];
            if (cell == null)
                throw new MapFacadeValidationException($"Cell coordinate {i} cannot be null.");

            var coords = new Point2D(cell.X, cell.Y);
            if (map.GetTile(coords) == null)
                throw new MapFacadeValidationException($"Cell coordinate {i} at ({cell.X}, {cell.Y}) is outside the map.");

            if (seen.Add(coords))
                distinctCoords.Add(coords);
        }

        var changes = new List<CellTagChange>();
        foreach (Point2D coords in distinctCoords)
        {
            Tag oldTag = map.GetTile(coords).CellTag?.Tag;
            if (oldTag == tag)
                continue;

            changes.Add(new CellTagChange(coords, oldTag, tag));
        }

        if (changes.Count == 0)
            return new MCPMapEditResult(mutationManager.Revision, new List<CellInfo>());

        PerformMCPMutation(new SetCellTagsMutation(mutationTarget, changes), "set_cell_tags", changes.Select(c => c.Coords));
        return new MCPMapEditResult(mutationManager.Revision, new List<CellInfo>());
    }

    public List<MapCellTagInfo> GetCellTags(string tagNameOrId = null)
    {
        Tag filter = string.IsNullOrWhiteSpace(tagNameOrId) ? null : ResolveAttachedTag(tagNameOrId);

        return map.CellTags
            .Where(cellTag => filter == null || cellTag.Tag == filter)
            .OrderBy(cellTag => cellTag.Position.Y)
            .ThenBy(cellTag => cellTag.Position.X)
            .Select(cellTag => new MapCellTagInfo(cellTag.Position.X, cellTag.Position.Y, cellTag.Tag.ID, cellTag.Tag.Name))
            .ToList();
    }

    public List<MapHouseInfo> SetHousePlayerControl(List<string> houseNames, bool playerControl)
    {
        if (houseNames == null || houseNames.Count == 0)
            throw new MapFacadeValidationException("At least one house name must be provided.");

        var changes = new List<HousePlayerControlChange>();
        var seenHouses = new HashSet<House>();

        foreach (string houseName in houseNames)
        {
            House house = map.GetHouses().Find(h => string.Equals(h.ININame, houseName?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (house == null)
                throw new MapFacadeValidationException($"House '{houseName}' does not exist. Use get_houses to list the houses on this map.");

            if (!seenHouses.Add(house))
                throw new MapFacadeValidationException($"House '{house.ININame}' is listed more than once.");

            if (house.PlayerControl == playerControl)
                continue;

            changes.Add(new HousePlayerControlChange(house, house.PlayerControl, playerControl));
        }

        if (changes.Count == 0)
            return GetHouses();

        PerformMCPMutation(new SetHousePlayerControlMutation(mutationTarget, changes), "set_house_player_control", Enumerable.Empty<MapTile>());
        return GetHouses();
    }

    public List<MapBaseNodeInfo> GetBaseNodes(string houseName = null)
    {
        string normalizedHouse = houseName?.Trim();

        return map.GetHouses()
            .Where(house => string.IsNullOrWhiteSpace(normalizedHouse) || string.Equals(house.ININame, normalizedHouse, StringComparison.OrdinalIgnoreCase))
            .SelectMany(house => house.BaseNodes.Select((node, index) => new MapBaseNodeInfo(house.ININame, index, node.StructureTypeName, node.Position.X, node.Position.Y)))
            .ToList();
    }

    public int DeleteBaseNodes(List<string> houseNames, List<string> buildingTypes)
    {
        var houseFilter = houseNames == null || houseNames.Count == 0
            ? null
            : new HashSet<string>(houseNames.Select(name => name?.Trim()), StringComparer.OrdinalIgnoreCase);
        var typeFilter = buildingTypes == null || buildingTypes.Count == 0
            ? null
            : new HashSet<string>(buildingTypes.Select(name => name?.Trim()), StringComparer.OrdinalIgnoreCase);

        if (houseFilter != null)
        {
            foreach (string name in houseFilter)
            {
                if (!map.GetHouses().Exists(h => string.Equals(h.ININame, name, StringComparison.OrdinalIgnoreCase)))
                    throw new MapFacadeValidationException($"House '{name}' does not exist. Use get_houses to list the houses on this map.");
            }
        }

        var deletions = new List<BaseNodeDeletion>();
        foreach (House house in map.GetHouses())
        {
            if (houseFilter != null && !houseFilter.Contains(house.ININame))
                continue;

            for (int i = 0; i < house.BaseNodes.Count; i++)
            {
                BaseNode node = house.BaseNodes[i];
                if (typeFilter != null && !typeFilter.Contains(node.StructureTypeName))
                    continue;

                deletions.Add(new BaseNodeDeletion(house, node, i));
            }
        }

        if (deletions.Count == 0)
            return 0;

        PerformMCPMutation(new DeleteBaseNodesMutation(mutationTarget, deletions), "delete_base_nodes", deletions.Select(d => d.Node.Position));
        return deletions.Count;
    }

    public List<MapWaypointInfo> GetWaypoints(int? identifier = null)
    {
        if (identifier.HasValue && (identifier.Value < 0 || identifier.Value >= Constants.MaxWaypoint))
        {
            throw new MapFacadeValidationException(
                $"Waypoint identifier must be from 0 through {Constants.MaxWaypoint - 1}.");
        }

        return map.Waypoints
            .Where(waypoint => !identifier.HasValue || waypoint.Identifier == identifier.Value)
            .OrderBy(waypoint => waypoint.Identifier)
            .Select(CellInfo.FromWaypoint)
            .ToList();
    }

    public List<MapTileSetInfo> GetTileSets(string nameFilter = null)
    {
        string normalizedFilter = nameFilter?.Trim();

        return map.TheaterInstance.Theater.TileSets
            .Where(IsTileSetPlaceable)
            .Select(tileSet =>
            {
                var tilesWithUsableGraphics = new List<TileIndexInfo>();
                var tilesWithoutUsableGraphics = new List<TileIndexInfo>();

                for (int tileIndexInTileSet = 0; tileIndexInTileSet < tileSet.LoadedTileCount; tileIndexInTileSet++)
                {
                    int absoluteTileIndex = tileSet.StartTileIndex + tileIndexInTileSet;
                    var tileIndexInfo = new TileIndexInfo(absoluteTileIndex, tileIndexInTileSet);
                    ITileImage tile = mutationTarget.TheaterGraphicsData.GetTile(absoluteTileIndex);

                    if (HasUsableTileGraphics(tile))
                        tilesWithUsableGraphics.Add(tileIndexInfo);
                    else
                        tilesWithoutUsableGraphics.Add(tileIndexInfo);
                }

                return new MapTileSetInfo(
                    tileSet.Index,
                    tileSet.SetName,
                    tileSet.TranslatedName,
                    tileSet.StartTileIndex,
                    tileSet.LoadedTileCount,
                    tileSet.Only1x1,
                    tilesWithUsableGraphics,
                    tilesWithoutUsableGraphics);
            })
            .Where(tileSetInfo => string.IsNullOrWhiteSpace(normalizedFilter) ||
                ContainsIgnoringCase(tileSetInfo.SetName, normalizedFilter) ||
                ContainsIgnoringCase(tileSetInfo.UIName, normalizedFilter))
            .OrderBy(tileSetInfo => tileSetInfo.UIName)
            .ThenBy(tileSetInfo => tileSetInfo.SetName)
            .ToList();
    }

    public TerrainTileInfo GetTileDetails(int absoluteTileIndex)
    {
        if (absoluteTileIndex < 0 || absoluteTileIndex >= mutationTarget.TheaterGraphicsData.TileCount)
        {
            throw new MapFacadeValidationException(
                $"Absolute tile index {absoluteTileIndex} is outside the loaded theater's range of 0 through {mutationTarget.TheaterGraphicsData.TileCount - 1}.");
        }

        ITileImage tile = mutationTarget.TheaterGraphicsData.GetTile(absoluteTileIndex);
        if (tile == null || tile.TileSetId < 0 || tile.TileSetId >= map.TheaterInstance.Theater.TileSets.Count)
            throw new MapFacadeValidationException($"Absolute tile index {absoluteTileIndex} has invalid tile-set metadata.");

        TileSet tileSet = map.TheaterInstance.Theater.TileSets[tile.TileSetId];
        var validSubTiles = new List<SubTileInfo>();
        if (tile.Width > 0 && tile.Height > 0)
        {
            for (int subTileIndex = 0; subTileIndex < tile.SubTileCount; subTileIndex++)
            {
                ISubTileImage subTile = tile.GetSubTile(subTileIndex);
                Point2D? coordOffset = tile.GetSubTileCoordOffset(subTileIndex);
                if (subTile?.TmpImage == null || !coordOffset.HasValue)
                    continue;

                validSubTiles.Add(new SubTileInfo(
                    subTileIndex,
                    coordOffset.Value.X,
                    coordOffset.Value.Y,
                    subTile.TmpImage.Height,
                    subTile.TmpImage.TerrainType,
                    subTile.TmpImage.RampType.ToString()));
            }
        }

        return new TerrainTileInfo(
            absoluteTileIndex,
            tileSet.Index,
            tileSet.SetName,
            tileSet.TranslatedName,
            tile.TileIndexInTileSet,
            HasUsableTileGraphics(tile),
            tile.Width,
            tile.Height,
            tile.SubTileCount,
            validSubTiles);
    }

    public List<TerrainGeneratorPresetSummary> GetTerrainGeneratorPresets()
    {
        return LoadTerrainGeneratorPresets()
            .Select(preset =>
            {
                TerrainGeneratorConfiguration configuration = preset.Configuration;
                return new TerrainGeneratorPresetSummary(
                    preset.PresetId,
                    configuration.Name,
                    configuration.Theater,
                    configuration.IsUserConfiguration,
                    GetTerrainGeneratorValidationErrors(configuration).Count == 0,
                    configuration.TerrainTypeGroups.Count,
                    configuration.TileGroups.Count,
                    configuration.OverlayGroups.Count,
                    configuration.SmudgeGroups.Count);
            })
            .OrderBy(preset => preset.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(preset => preset.PresetId, StringComparer.Ordinal)
            .ToList();
    }

    public TerrainGeneratorPresetInfo GetTerrainGeneratorPreset(string presetId)
    {
        TerrainGeneratorPresetDefinition preset = FindTerrainGeneratorPreset(presetId);
        TerrainGeneratorConfiguration configuration = preset.Configuration;

        return new TerrainGeneratorPresetInfo(
            preset.PresetId,
            configuration.Name,
            configuration.Theater,
            configuration.IsUserConfiguration,
            GetTerrainGeneratorValidationErrors(configuration),
            configuration.TerrainTypeGroups
                .Select(group => new TerrainGeneratorTerrainTypeGroupInfo(
                    group.OpenChance,
                    group.OverlapChance,
                    group.TerrainTypes
                        .Where(terrainType => terrainType != null)
                        .Select(terrainType => terrainType.ININame)
                        .ToList()))
                .ToList(),
            configuration.TileGroups
                .Select(group => new TerrainGeneratorTileGroupInfo(
                    group.OpenChance,
                    group.OverlapChance,
                    group.TileSet?.SetName,
                    group.TileIndicesInSet == null || group.TileIndicesInSet.Count == 0,
                    group.TileIndicesInSet?.ToList() ?? new List<int>()))
                .ToList(),
            configuration.OverlayGroups
                .Select(group => new TerrainGeneratorOverlayGroupInfo(
                    group.OpenChance,
                    group.OverlapChance,
                    group.OverlayType?.ININame,
                    group.FrameIndices == null || group.FrameIndices.Count == 0,
                    group.FrameIndices?.ToList() ?? new List<int>()))
                .ToList(),
            configuration.SmudgeGroups
                .Select(group => new TerrainGeneratorSmudgeGroupInfo(
                    group.OpenChance,
                    group.OverlapChance,
                    group.SmudgeTypes
                        .Where(smudgeType => smudgeType != null)
                        .Select(smudgeType => smudgeType.ININame)
                        .ToList()))
                .ToList());
    }

    public List<CellInfo> InspectRegion(Rectangle rectangle)
    {
        var returnValue = new List<CellInfo>();

        for (int y = rectangle.Y; y < rectangle.Bottom; y++)
        {
            for (int x = rectangle.X; x < rectangle.Right; x++)
            {
                var coords = new Point2D(x, y);
                if (!map.IsCoordWithinMap(coords))
                    continue;

                var mapCell = map.GetTile(coords);
                if (mapCell == null)
                    continue;

                returnValue.Add(CellInfo.FromMapCell(map, mapCell));
            }
        }

        return returnValue;
    }

    public MapResourceFieldInfo CalculateResourceFieldValue(int x, int y)
    {
        var startCoords = new Point2D(x, y);
        var startTile = map.GetTile(startCoords);
        if (startTile == null)
            throw new MapFacadeValidationException($"Cell ({x}, {y}) is outside the map.");
        if (!startTile.HasTiberium())
            throw new MapFacadeValidationException($"Cell ({x}, {y}) does not contain a harvestable resource.");

        var fieldCellCoords = new HashSet<Point2D> { startCoords };
        var cellsToVisit = new Queue<Point2D>();
        cellsToVisit.Enqueue(startCoords);

        long totalValue = 0;
        int minX = x;
        int minY = y;
        int maxX = x;
        int maxY = y;

        while (cellsToVisit.Count > 0)
        {
            Point2D cellCoords = cellsToVisit.Dequeue();
            MapTile mapTile = map.GetTile(cellCoords);
            TiberiumType tiberiumType = mapTile.Overlay.OverlayType.TiberiumType;
            if (tiberiumType != null)
                totalValue += (long)mapTile.Overlay.FrameIndex * tiberiumType.Value;

            minX = Math.Min(minX, cellCoords.X);
            minY = Math.Min(minY, cellCoords.Y);
            maxX = Math.Max(maxX, cellCoords.X);
            maxY = Math.Max(maxY, cellCoords.Y);

            foreach (Point2D neighborOffset in ResourceFieldNeighborOffsets)
            {
                Point2D neighborCoords = cellCoords + neighborOffset;
                if (fieldCellCoords.Contains(neighborCoords))
                    continue;

                MapTile neighborTile = map.GetTile(neighborCoords);
                if (neighborTile == null || !neighborTile.HasTiberium())
                    continue;

                fieldCellCoords.Add(neighborCoords);
                cellsToVisit.Enqueue(neighborCoords);
            }
        }

        return new MapResourceFieldInfo(
            totalValue,
            fieldCellCoords.Count,
            new MapCellArea(minX, minY, maxX - minX + 1, maxY - minY + 1));
    }

    public MapValidationResult ValidateMap()
    {
        List<string> issues = map.CheckForIssues();
        List<MapCellArea> underdetailedAreas = FindUnderdetailedAreas();

        foreach (MapCellArea area in underdetailedAreas)
        {
            issues.Add(
                $"Underdetailed area at ({area.X}, {area.Y}) with size {area.Width}x{area.Height} contains only clear terrain and no map objects or overlays.");
        }

        return new MapValidationResult(mutationManager.Revision, issues, underdetailedAreas);
    }

    public MCPMapEditResult ModifyTechnos(List<MapTechnoReference> technoReferences, MapTechnoModificationProperties properties, int? expectedRevision)
    {
        if (expectedRevision.HasValue && expectedRevision.Value != mutationManager.Revision)
        {
            throw new MapFacadeValidationException(
                $"The map revision changed from {expectedRevision.Value} to {mutationManager.Revision}. " +
                "Query the technos again before modifying them, or omit expectedRevision to allow concurrent edits.");
        }

        if (technoReferences == null || technoReferences.Count == 0)
            throw new MapFacadeValidationException("At least one techno reference must be provided.");
        if (technoReferences.Count > MaxTechnoQueryResults)
            throw new MapFacadeValidationException($"At most {MaxTechnoQueryResults} technos can be modified in one call.");
        if (properties == null || !HasAnyModification(properties))
            throw new MapFacadeValidationException("At least one property modification must be provided.");

        ValidateCommonModificationProperties(properties);

        var technos = technoReferences.Select(ResolveTechnoReference).ToList();
        if (technos.Distinct().Count() != technos.Count)
            throw new MapFacadeValidationException("The techno reference list contains duplicates.");

        var changes = new List<TechnoPropertyChange>();
        foreach (var techno in technos)
        {
            var oldProperties = TechnoPropertiesSnapshot.Capture(techno);
            var newProperties = TechnoPropertiesSnapshot.Capture(techno);
            ApplyModificationProperties(techno, newProperties, properties);

            if (!oldProperties.HasSameValuesAs(newProperties))
                changes.Add(new TechnoPropertyChange(techno, oldProperties, newProperties));
        }

        if (changes.Count == 0)
            throw new MapFacadeValidationException("All selected technos already have the requested property values.");

        var affectedMapTiles = technos
            .Select(techno => map.GetTile(techno.Position))
            .Where(mapTile => mapTile != null)
            .Distinct()
            .ToList();

        PerformMCPMutation(new ModifyTechnosMutation(mutationTarget, changes), "modify_technos", affectedMapTiles);

        var affectedCells = affectedMapTiles
            .Select(mapTile => CellInfo.FromMapCell(map, mapTile))
            .ToList();

        return new MCPMapEditResult(mutationManager.Revision, affectedCells);
    }

    public MCPMapEditResult DeleteObjects(List<MapTechnoReference> technoReferences, List<MapTerrainObjectReference> terrainObjectReferences)
    {
        int technoReferenceCount = technoReferences?.Count ?? 0;
        int terrainObjectReferenceCount = terrainObjectReferences?.Count ?? 0;
        int totalReferenceCount = technoReferenceCount + terrainObjectReferenceCount;

        if (totalReferenceCount == 0)
            throw new MapFacadeValidationException("At least one techno or terrain object reference must be provided.");
        if (totalReferenceCount > MaxObjectDeletionCount)
            throw new MapFacadeValidationException($"At most {MaxObjectDeletionCount} objects can be deleted in one call.");

        var objects = new List<GameObject>(totalReferenceCount);
        if (technoReferences != null)
        {
            foreach (var technoReference in technoReferences)
            {
                var techno = ResolveTechnoReference(technoReference);
                if (map.GetTile(techno.Position) == null)
                    throw new MapFacadeValidationException($"Techno objectId {techno.ObjectId} is outside the valid map area and cannot be deleted through the MCP server.");

                objects.Add(techno);
            }
        }

        if (terrainObjectReferences != null)
        {
            foreach (var terrainObjectReference in terrainObjectReferences)
                objects.Add(ResolveTerrainObjectReference(terrainObjectReference));
        }

        if (objects.Distinct().Count() != objects.Count)
            throw new MapFacadeValidationException("The object reference lists contain duplicates.");

        var affectedMapTiles = GetAffectedMapTiles(objects);
        PerformMCPMutation(new DeleteMapObjectsMutation(mutationTarget, objects), "delete_objects", affectedMapTiles);

        return new MCPMapEditResult(
            mutationManager.Revision,
            affectedMapTiles.Select(mapTile => CellInfo.FromMapCell(map, mapTile)).ToList());
    }

    public MCPMapEditResult EraseOverlay(int x, int y, int width, int height)
    {
        if (width <= 0 || height <= 0)
            throw new MapFacadeValidationException("The overlay erasure width and height must both be greater than zero.");

        if (width > MaxMapOperationDimension || height > MaxMapOperationDimension || (long)width * height > MaxMapOperationCellCount)
        {
            throw new MapFacadeValidationException(
                $"The overlay erasure area is too large. Each dimension may be at most {MaxMapOperationDimension} cells " +
                $"and the total area may be at most {MaxMapOperationCellCount} cells.");
        }

        var overlayTiles = new List<MapTile>();
        for (int yOffset = 0; yOffset < height; yOffset++)
        {
            for (int xOffset = 0; xOffset < width; xOffset++)
            {
                var mapTile = map.GetTile(x + xOffset, y + yOffset);
                if (mapTile?.Overlay != null)
                    overlayTiles.Add(mapTile);
            }
        }

        if (overlayTiles.Count == 0)
            throw new MapFacadeValidationException($"The requested {width}x{height} area at ({x}, {y}) contains no overlay.");

        var affectedMapTiles = overlayTiles
            .SelectMany(mapTile => GetMapTileAndSurroundings(mapTile.CoordsToPoint()))
            .Distinct()
            .ToList();

        var mutation = new PlaceOverlayMutation(mutationTarget, null, null, new Point2D(x, y), new BrushSize(width, height));
        PerformMCPMutation(mutation, "erase_overlay", affectedMapTiles);

        return new MCPMapEditResult(
            mutationManager.Revision,
            affectedMapTiles.Select(mapTile => CellInfo.FromMapCell(map, mapTile)).ToList());
    }

    public MCPMapEditResult PlaceOverlaysBatch(List<MapOverlayPlacement> placements, int? expectedRevision)
    {
        if (expectedRevision.HasValue && expectedRevision.Value != mutationManager.Revision)
        {
            throw new MapFacadeValidationException(
                $"The map revision changed from {expectedRevision.Value} to {mutationManager.Revision}. Query the map again before placing overlays.");
        }

        if (placements == null || placements.Count == 0)
            throw new MapFacadeValidationException("At least one overlay placement must be provided.");
        if (placements.Count > MaxMapOperationCellCount)
            throw new MapFacadeValidationException($"At most {MaxMapOperationCellCount} overlays can be placed in one batch.");

        var resolvedPlacements = new List<(OverlayType OverlayType, Point2D CellCoords, int? FrameIndex)>(placements.Count);
        var distinctCellCoords = new HashSet<Point2D>();
        bool hasChange = false;

        for (int i = 0; i < placements.Count; i++)
        {
            MapOverlayPlacement placement = placements[i];
            if (placement == null)
                throw new MapFacadeValidationException($"Overlay placement {i} cannot be null.");
            if (string.IsNullOrWhiteSpace(placement.OverlayTypeName))
                throw new MapFacadeValidationException($"Overlay placement {i} must specify an overlay type INI name.");

            OverlayType overlayType = map.Rules.OverlayTypes.Find(
                candidate => string.Equals(candidate.ININame, placement.OverlayTypeName, StringComparison.OrdinalIgnoreCase));
            if (overlayType == null)
                throw new MapFacadeValidationException($"Overlay type '{placement.OverlayTypeName}' does not exist in the loaded rules.");
            if (!overlayType.EditorVisible)
                throw new MapFacadeValidationException($"Overlay type '{overlayType.ININame}' is not available for placement in the editor.");
            if (!overlayType.IsValidForTheater(map.LoadedTheaterName))
                throw new MapFacadeValidationException($"Overlay type '{overlayType.ININame}' is not valid for theater '{map.LoadedTheaterName}'.");

            ValidateOverlayFrame(overlayType, placement.FrameIndex ?? 0);

            var cellCoords = new Point2D(placement.X, placement.Y);
            MapTile mapTile = map.GetTile(cellCoords);
            if (mapTile == null)
                throw new MapFacadeValidationException($"Overlay placement {i} at ({placement.X}, {placement.Y}) is outside the map.");
            if (!distinctCellCoords.Add(cellCoords))
                throw new MapFacadeValidationException($"Cell coordinate ({placement.X}, {placement.Y}) is included more than once.");

            int requestedFrameIndex = placement.FrameIndex ?? 0;
            if (mapTile.Overlay?.OverlayType != overlayType || mapTile.Overlay.FrameIndex != requestedFrameIndex)
                hasChange = true;

            resolvedPlacements.Add((overlayType, cellCoords, placement.FrameIndex));
        }

        if (!hasChange)
            throw new MapFacadeValidationException("Every requested cell already contains the requested overlay and frame settings.");

        var affectedMapTiles = distinctCellCoords
            .SelectMany(coords => GetMapTilesWithinRadius(coords, 2))
            .Distinct()
            .OrderBy(mapTile => mapTile.Y)
            .ThenBy(mapTile => mapTile.X)
            .ToList();

        PerformMCPMutation(
            new PlaceOverlayBatchMutation(mutationTarget, resolvedPlacements),
            "place_overlays_batch",
            affectedMapTiles);

        return new MCPMapEditResult(
            mutationManager.Revision,
            affectedMapTiles.Select(mapTile => CellInfo.FromMapCell(map, mapTile)).ToList());
    }

    public MCPMapEditResult PlaceOverlayCollectionBatch(
        string collectionName,
        List<MapCellCoordinate> cells,
        int? expectedRevision)
    {
        if (expectedRevision.HasValue && expectedRevision.Value != mutationManager.Revision)
        {
            throw new MapFacadeValidationException(
                $"The map revision changed from {expectedRevision.Value} to {mutationManager.Revision}. " +
                "Query the map again before placing the overlay collection.");
        }

        if (string.IsNullOrWhiteSpace(collectionName))
            throw new MapFacadeValidationException("An overlay collection name must be provided.");
        if (cells == null || cells.Count == 0)
            throw new MapFacadeValidationException("At least one cell coordinate must be provided.");
        if (cells.Count > MaxMapOperationCellCount)
            throw new MapFacadeValidationException($"At most {MaxMapOperationCellCount} overlay collection entries can be placed in one batch.");

        var collection = map.EditorConfig.OverlayCollections.Find(
            candidate => string.Equals(candidate.Name, collectionName, StringComparison.OrdinalIgnoreCase));
        if (collection == null)
            throw new MapFacadeValidationException($"Overlay collection '{collectionName}' does not exist in the active configuration.");
        if (collection.Entries.Length == 0)
            throw new MapFacadeValidationException($"Overlay collection '{collection.Name}' contains no entries.");
        if (!collection.IsValidForTheater(map.LoadedTheaterName))
            throw new MapFacadeValidationException($"Overlay collection '{collection.Name}' is not valid for theater '{map.LoadedTheaterName}'.");

        foreach (var entry in collection.Entries)
        {
            if (!entry.OverlayType.IsValidForTheater(map.LoadedTheaterName))
            {
                throw new MapFacadeValidationException(
                    $"Overlay collection '{collection.Name}' contains overlay '{entry.OverlayType.ININame}', " +
                    $"which is not valid for theater '{map.LoadedTheaterName}'.");
            }

            ValidateOverlayFrame(entry.OverlayType, entry.Frame);
        }

        var distinctCellCoords = new HashSet<Point2D>();
        for (int i = 0; i < cells.Count; i++)
        {
            MapCellCoordinate cell = cells[i];
            if (cell == null)
                throw new MapFacadeValidationException($"Cell coordinate {i} cannot be null.");

            var cellCoords = new Point2D(cell.X, cell.Y);
            if (map.GetTile(cellCoords) == null)
                throw new MapFacadeValidationException($"Cell coordinate {i} at ({cell.X}, {cell.Y}) is outside the map.");
            if (!distinctCellCoords.Add(cellCoords))
                throw new MapFacadeValidationException($"Cell coordinate ({cell.X}, {cell.Y}) is included more than once.");
        }

        var orderedCellCoords = distinctCellCoords
            .OrderBy(coords => coords.Y)
            .ThenBy(coords => coords.X)
            .ToList();
        var affectedMapTiles = orderedCellCoords
            .SelectMany(coords => GetMapTilesWithinRadius(coords, 2))
            .Distinct()
            .OrderBy(mapTile => mapTile.Y)
            .ThenBy(mapTile => mapTile.X)
            .ToList();

        PerformMCPMutation(
            new PlaceOverlayCollectionBatchMutation(mutationTarget, collection, orderedCellCoords),
            "place_overlay_collection_batch",
            affectedMapTiles);

        return new MCPMapEditResult(
            mutationManager.Revision,
            affectedMapTiles.Select(mapTile => CellInfo.FromMapCell(map, mapTile)).ToList());
    }

    public MCPMapEditResult PlaceConnectedOverlay(string connectedOverlayName, int x, int y, int width, int height)
    {
        if (string.IsNullOrWhiteSpace(connectedOverlayName))
            throw new MapFacadeValidationException("A connected overlay type name must be provided.");

        var connectedOverlay = map.EditorConfig.ConnectedOverlays.Find(
            candidate => string.Equals(candidate.Name, connectedOverlayName, StringComparison.OrdinalIgnoreCase));
        if (connectedOverlay == null)
            throw new MapFacadeValidationException($"Connected overlay type '{connectedOverlayName}' does not exist in the editor configuration.");
        if (!connectedOverlay.Frames.TrueForAll(frame => frame.OverlayType.IsValidForTheater(map.LoadedTheaterName)))
            throw new MapFacadeValidationException($"Connected overlay type '{connectedOverlay.Name}' is not valid for theater '{map.LoadedTheaterName}'.");

        foreach (var connectedOverlayFrame in connectedOverlay.Frames)
            ValidateOverlayFrame(connectedOverlayFrame.OverlayType, connectedOverlayFrame.FrameIndex);

        var targetMapTiles = GetValidatedMapTilesInArea(x, y, width, height, "connected overlay placement");
        var affectedMapTiles = targetMapTiles
            .SelectMany(mapTile => GetMapTileAndSurroundings(mapTile.CoordsToPoint()))
            .Distinct()
            .ToList();

        PerformMCPMutation(
            new PlaceConnectedOverlayMutation(
                mutationTarget,
                connectedOverlay,
                new Point2D(x, y),
                new BrushSize(width, height)),
            "place_connected_overlay",
            affectedMapTiles);

        return new MCPMapEditResult(
            mutationManager.Revision,
            affectedMapTiles.Select(mapTile => CellInfo.FromMapCell(map, mapTile)).ToList());
    }

    public MCPMapEditResult DrawConnectedTiles(string connectedTileTypeName, List<ConnectedTilePathVertex> path,
        string side, int randomSeed, int extraHeight)
    {
        return DrawConnectedTiles(connectedTileTypeName, path, side, randomSeed, extraHeight,
            useEndPieces: false, closed: false);
    }

    public MCPMapEditResult DrawConnectedTiles(string connectedTileTypeName, List<ConnectedTilePathVertex> path,
        string side, int randomSeed, int extraHeight, bool useEndPieces = false, bool closed = false)
    {
        if (string.IsNullOrWhiteSpace(connectedTileTypeName))
            throw new MapFacadeValidationException("A connected tile type INI name must be provided.");

        var connectedTileType = map.EditorConfig.ConnectedTileTypes.Find(
            candidate => string.Equals(candidate.IniName, connectedTileTypeName, StringComparison.OrdinalIgnoreCase));
        if (connectedTileType == null)
            throw new MapFacadeValidationException($"Connected tile type '{connectedTileTypeName}' does not exist in the editor configuration.");
        if (!connectedTileType.IsLegal)
            throw new MapFacadeValidationException($"Connected tile type '{connectedTileTypeName}' is not available because it is configured incorrectly.");
        if (!IsConnectedTileTypeAvailableInTheater(connectedTileType))
            throw new MapFacadeValidationException($"Connected tile type '{connectedTileType.IniName}' is not valid for theater '{map.LoadedTheaterName}'.");

        if (Constants.IsFlatWorld && extraHeight != 0)
            throw new MapFacadeValidationException("Extra height must be 0 when the active mod has flat maps.");

        if (path == null)
            throw new MapFacadeValidationException("A connected tile path must be provided.");
        if (path.Count < 2)
            throw new MapFacadeValidationException("A connected tile path must contain at least two vertices.");
        if (path.Count > MaxConnectedTilePathVertexCount)
            throw new MapFacadeValidationException($"A connected tile path may contain at most {MaxConnectedTilePathVertexCount} vertices.");

        var pathCoords = new List<Point2D>(path.Count);
        for (int i = 0; i < path.Count; i++)
        {
            ConnectedTilePathVertex vertex = path[i];
            if (vertex == null)
                throw new MapFacadeValidationException($"Connected tile path vertex {i} cannot be null.");

            var coords = new Point2D(vertex.X, vertex.Y);
            if (map.GetTile(coords) == null)
                throw new MapFacadeValidationException($"Connected tile path vertex {i} at ({vertex.X}, {vertex.Y}) is outside the map.");
            if (i > 0 && coords == pathCoords[i - 1])
                throw new MapFacadeValidationException($"Connected tile path vertices {i - 1} and {i} cannot have the same coordinates.");

            pathCoords.Add(coords);
        }

        if (closed && pathCoords.Distinct().Count() < 3)
            throw new MapFacadeValidationException("A closed connected tile path must contain at least three distinct vertices.");

        ConnectedTileSide startingSide;
        if (string.Equals(side, nameof(ConnectedTileSide.Front), StringComparison.OrdinalIgnoreCase))
            startingSide = ConnectedTileSide.Front;
        else if (string.Equals(side, nameof(ConnectedTileSide.Back), StringComparison.OrdinalIgnoreCase))
            startingSide = ConnectedTileSide.Back;
        else
            throw new MapFacadeValidationException("Connected tile side must be Front or Back.");

        if (connectedTileType.FrontOnly && startingSide != ConnectedTileSide.Front)
            throw new MapFacadeValidationException($"Connected tile type '{connectedTileType.IniName}' only supports the Front side.");

        if (useEndPieces && !closed && !connectedTileType.SupportsEndPieces)
            throw new MapFacadeValidationException($"Connected tile type '{connectedTileType.IniName}' does not support ending pieces.");

        int originLevel = map.GetTile(pathCoords[0]).Level;
        if (extraHeight < 0 || extraHeight > Constants.MaxMapHeightLevel - originLevel)
        {
            throw new MapFacadeValidationException(
                $"extraHeight must be from 0 through {Constants.MaxMapHeightLevel - originLevel} for the first path vertex's current height.");
        }

        ValidateConnectedTileType(connectedTileType);

        bool effectiveUseEndPieces = useEndPieces && !closed;
        var planResult = ConnectedTilePlanner.Plan(
            connectedTileType,
            pathCoords,
            startingSide,
            randomSeed,
            effectiveUseEndPieces,
            closed,
            coords => map.GetTile(coords) != null);

        if (!planResult.IsSuccess)
        {
            string failureReason = string.IsNullOrWhiteSpace(planResult.Message)
                ? planResult.Status switch
                {
                    ConnectedTilePlanStatus.InvalidInput => "the path is invalid",
                    ConnectedTilePlanStatus.NoSolution => "no exact connection pattern fits the requested path",
                    ConnectedTilePlanStatus.SearchLimit => "the search limit was reached before an exact pattern was found",
                    _ => "the connected tile planner failed"
                }
                : planResult.Message;

            throw new MapFacadeValidationException(
                $"Unable to plan the connected tile formation: {failureReason}");
        }

        var mutation = new DrawConnectedTilesMutation(
            mutationTarget,
            planResult.Plan,
            randomSeed,
            (byte)extraHeight);

        PerformMCPMutation(mutation, "draw_connected_tiles", mutation.AffectedCellCoords);

        return new MCPMapEditResult(
            mutationManager.Revision,
            mutation.AffectedCellCoords
                .Select(coords => CellInfo.FromMapCell(map, map.GetTile(coords)))
                .OrderBy(cellInfo => cellInfo.Y)
                .ThenBy(cellInfo => cellInfo.X)
                .ToList());
    }

    public MCPMapEditResult PlaceWaypoint(int identifier, int x, int y, string editorColor)
    {
        if (identifier < 0 || identifier >= Constants.MaxWaypoint)
        {
            throw new MapFacadeValidationException(
                $"Waypoint identifier must be from 0 through {Constants.MaxWaypoint - 1}.");
        }

        if (map.Waypoints.Exists(waypoint => waypoint.Identifier == identifier))
            throw new MapFacadeValidationException($"Waypoint {identifier} already exists on the map.");

        var cellCoords = new Point2D(x, y);
        var mapTile = map.GetTile(cellCoords);
        if (mapTile == null)
            throw new MapFacadeValidationException($"Cell ({x}, {y}) is outside the map.");

        string resolvedEditorColor = ResolveWaypointColor(editorColor);
        PerformMCPMutation(
            new PlaceWaypointMutation(mutationTarget, cellCoords, identifier, resolvedEditorColor),
            "place_waypoint",
            new[] { mapTile });

        return new MCPMapEditResult(
            mutationManager.Revision,
            new List<CellInfo> { CellInfo.FromMapCell(map, mapTile) });
    }

    public MCPMapEditResult EditWaypoints(List<int> deleteIdentifiers, List<MapWaypointMove> moves)
    {
        deleteIdentifiers ??= new List<int>();
        moves ??= new List<MapWaypointMove>();

        if (deleteIdentifiers.Count == 0 && moves.Count == 0)
            throw new MapFacadeValidationException("Give at least one waypoint to delete or move.");

        var seenIdentifiers = new HashSet<int>();
        var affectedTiles = new List<MapTile>();
        var deletions = new List<Waypoint>();

        foreach (int identifier in deleteIdentifiers)
        {
            if (!seenIdentifiers.Add(identifier))
                throw new MapFacadeValidationException($"Waypoint {identifier} is listed more than once.");

            Waypoint waypoint = map.Waypoints.Find(w => w.Identifier == identifier);
            if (waypoint == null)
                throw new MapFacadeValidationException($"Waypoint {identifier} does not exist on the map.");

            deletions.Add(waypoint);
            affectedTiles.Add(map.GetTile(waypoint.Position));
        }

        var moveChanges = new List<WaypointMoveChange>();

        foreach (var move in moves)
        {
            if (!seenIdentifiers.Add(move.Identifier))
                throw new MapFacadeValidationException($"Waypoint {move.Identifier} is listed more than once.");

            Waypoint waypoint = map.Waypoints.Find(w => w.Identifier == move.Identifier);
            if (waypoint == null)
                throw new MapFacadeValidationException($"Waypoint {move.Identifier} does not exist on the map.");

            var destination = new Point2D(move.X, move.Y);
            var destinationTile = map.GetTile(destination);
            if (destinationTile == null)
                throw new MapFacadeValidationException($"Cell ({move.X}, {move.Y}) is outside the map.");

            moveChanges.Add(new WaypointMoveChange(waypoint, waypoint.Position, destination));
            affectedTiles.Add(map.GetTile(waypoint.Position));
            affectedTiles.Add(destinationTile);
        }

        PerformMCPMutation(
            new EditWaypointsMutation(mutationTarget, deletions, moveChanges),
            "edit_waypoints",
            affectedTiles.Distinct().ToList());

        return new MCPMapEditResult(
            mutationManager.Revision,
            affectedTiles
                .Distinct()
                .Select(tile => CellInfo.FromMapCell(map, tile))
                .OrderBy(cellInfo => cellInfo.Y)
                .ThenBy(cellInfo => cellInfo.X)
                .ToList());
    }

    public MCPMapEditResult PlaceTerrainObjectsBatch(
        List<MapTerrainObjectPlacement> placements,
        int? expectedRevision)
    {
        if (expectedRevision.HasValue && expectedRevision.Value != mutationManager.Revision)
        {
            throw new MapFacadeValidationException(
                $"The map revision changed from {expectedRevision.Value} to {mutationManager.Revision}. Query the map again before placing terrain objects.");
        }

        if (placements == null || placements.Count == 0)
            throw new MapFacadeValidationException("At least one terrain object placement must be provided.");
        if (placements.Count > MaxMapOperationCellCount)
            throw new MapFacadeValidationException($"At most {MaxMapOperationCellCount} terrain objects can be placed in one batch.");

        var resolvedPlacements = new List<(TerrainType TerrainType, Point2D CellCoords)>(placements.Count);
        var distinctCellCoords = new HashSet<Point2D>();
        for (int i = 0; i < placements.Count; i++)
        {
            MapTerrainObjectPlacement placement = placements[i];
            if (placement == null)
                throw new MapFacadeValidationException($"Terrain object placement {i} cannot be null.");
            if (string.IsNullOrWhiteSpace(placement.TerrainTypeName))
                throw new MapFacadeValidationException($"Terrain object placement {i} must specify a terrain object type INI name.");

            TerrainType terrainType = map.Rules.TerrainTypes.Find(
                candidate => string.Equals(candidate.ININame, placement.TerrainTypeName, StringComparison.OrdinalIgnoreCase));
            if (terrainType == null)
                throw new MapFacadeValidationException($"Terrain object type '{placement.TerrainTypeName}' does not exist in the loaded rules.");
            if (!terrainType.EditorVisible)
                throw new MapFacadeValidationException($"Terrain object type '{terrainType.ININame}' is not available for placement in the editor.");
            if (!terrainType.IsValidForTheater(map.LoadedTheaterName))
            {
                throw new MapFacadeValidationException(
                    $"Terrain object type '{terrainType.ININame}' is not valid for theater '{map.LoadedTheaterName}'.");
            }

            var cellCoords = new Point2D(placement.X, placement.Y);
            MapTile mapTile = map.GetTile(cellCoords);
            if (mapTile == null)
                throw new MapFacadeValidationException($"Terrain object placement {i} at ({placement.X}, {placement.Y}) is outside the map.");
            if (!distinctCellCoords.Add(cellCoords))
                throw new MapFacadeValidationException($"Cell coordinate ({placement.X}, {placement.Y}) is included more than once.");
            if (mapTile.TerrainObject != null)
            {
                throw new MapFacadeValidationException(
                    $"Cell ({placement.X}, {placement.Y}) already contains terrain object '{mapTile.TerrainObject.TerrainType.ININame}'.");
            }

            resolvedPlacements.Add((terrainType, cellCoords));
        }

        var mutation = new PlaceTerrainObjectBatchMutation(mutationTarget, resolvedPlacements);
        PerformMCPMutation(
            mutation,
            "place_terrain_objects_batch",
            resolvedPlacements.Select(placement => placement.CellCoords).ToList());

        return new MCPMapEditResult(
            mutationManager.Revision,
            resolvedPlacements
                .Select(placement => CellInfo.FromMapCell(map, map.GetTile(placement.CellCoords)))
                .ToList());
    }

    public MCPMapEditResult PlaceTerrainObjectCollectionBatch(
        string collectionName,
        List<MapCellCoordinate> cells,
        int? expectedRevision)
    {
        if (expectedRevision.HasValue && expectedRevision.Value != mutationManager.Revision)
        {
            throw new MapFacadeValidationException(
                $"The map revision changed from {expectedRevision.Value} to {mutationManager.Revision}. " +
                "Query the map again before placing the terrain object collection.");
        }

        if (string.IsNullOrWhiteSpace(collectionName))
            throw new MapFacadeValidationException("A terrain object collection name must be provided.");
        if (cells == null || cells.Count == 0)
            throw new MapFacadeValidationException("At least one cell coordinate must be provided.");
        if (cells.Count > MaxMapOperationCellCount)
            throw new MapFacadeValidationException($"At most {MaxMapOperationCellCount} terrain objects can be placed in one batch.");

        var collection = map.EditorConfig.TerrainObjectCollections.Find(
            candidate => string.Equals(candidate.Name, collectionName, StringComparison.OrdinalIgnoreCase));
        if (collection == null)
            throw new MapFacadeValidationException($"Terrain object collection '{collectionName}' does not exist in the editor configuration.");
        if (collection.Entries.Length == 0)
            throw new MapFacadeValidationException($"Terrain object collection '{collection.Name}' contains no entries.");
        if (!collection.IsValidForTheater(map.LoadedTheaterName))
            throw new MapFacadeValidationException($"Terrain object collection '{collection.Name}' is not valid for theater '{map.LoadedTheaterName}'.");

        var distinctCellCoords = new HashSet<Point2D>();
        for (int i = 0; i < cells.Count; i++)
        {
            MapCellCoordinate cell = cells[i];
            if (cell == null)
                throw new MapFacadeValidationException($"Cell coordinate {i} cannot be null.");

            var cellCoords = new Point2D(cell.X, cell.Y);
            MapTile mapTile = map.GetTile(cellCoords);
            if (mapTile == null)
                throw new MapFacadeValidationException($"Cell coordinate {i} at ({cell.X}, {cell.Y}) is outside the map.");
            if (!distinctCellCoords.Add(cellCoords))
                throw new MapFacadeValidationException($"Cell coordinate ({cell.X}, {cell.Y}) is included more than once.");
            if (mapTile.TerrainObject != null)
            {
                throw new MapFacadeValidationException(
                    $"Cell ({cell.X}, {cell.Y}) already contains terrain object '{mapTile.TerrainObject.TerrainType.ININame}'.");
            }
        }

        var orderedCellCoords = distinctCellCoords
            .OrderBy(coords => coords.Y)
            .ThenBy(coords => coords.X)
            .ToList();

        var mutation = new PlaceTerrainObjectCollectionBatchMutation(mutationTarget, collection, orderedCellCoords);
        PerformMCPMutation(mutation, "place_terrain_object_collection_batch", orderedCellCoords);

        return new MCPMapEditResult(
            mutationManager.Revision,
            orderedCellCoords.Select(coords => CellInfo.FromMapCell(map, map.GetTile(coords))).ToList());
    }

    public MCPMapEditResult PlaceBuilding(string buildingTypeName, string ownerName, int x, int y, bool allowOverlap, MapBuildingPlacementProperties properties)
    {
        if (string.IsNullOrWhiteSpace(buildingTypeName))
            throw new MapFacadeValidationException("A building type INI name must be provided.");

        if (string.IsNullOrWhiteSpace(ownerName))
            throw new MapFacadeValidationException("An owner house name must be provided.");

        var buildingType = map.Rules.BuildingTypes.Find(bt => string.Equals(bt.ININame, buildingTypeName, StringComparison.OrdinalIgnoreCase));
        if (buildingType == null)
            throw new MapFacadeValidationException($"Building type '{buildingTypeName}' does not exist in the loaded rules.");

        if (!buildingType.EditorVisible)
            throw new MapFacadeValidationException($"Building type '{buildingType.ININame}' is not available for placement in the editor.");

        if (!buildingType.IsValidForTheater(map.LoadedTheaterName))
            throw new MapFacadeValidationException($"Building type '{buildingType.ININame}' is not valid for theater '{map.LoadedTheaterName}'.");

        var owner = map.GetHouses().Find(
            house => string.Equals(house.ININame, ownerName, StringComparison.OrdinalIgnoreCase));
        if (owner == null)
            throw new MapFacadeValidationException($"House '{ownerName}' does not exist on the map.");

        var cellCoords = new Point2D(x, y);
        if (!map.IsCoordWithinMap(cellCoords) || map.GetTile(cellCoords) == null)
            throw new MapFacadeValidationException($"Cell ({x}, {y}) is outside the map.");

        var structure = new Structure(buildingType)
        {
            Owner = owner,
            Position = cellCoords,
            AIRepairable = buildingType.Repairable && owner.DefaultRepairableStructures
        };
        ApplyBuildingPlacementProperties(structure, properties);

        var foundationCells = new List<MapTile>();
        Point2D? invalidFoundationCoords = null;
        buildingType.ArtConfig.DoForFoundationCoordsOrOrigin(offset =>
        {
            var foundationCoords = cellCoords + offset;
            var foundationCell = map.IsCoordWithinMap(foundationCoords) ? map.GetTile(foundationCoords) : null;
            if (foundationCell == null)
            {
                invalidFoundationCoords ??= foundationCoords;
                return;
            }

            foundationCells.Add(foundationCell);
        });

        if (invalidFoundationCoords.HasValue)
        {
            throw new MapFacadeValidationException(
                $"The building foundation extends outside the map at ({invalidFoundationCoords.Value.X}, {invalidFoundationCoords.Value.Y}).");
        }

        if (!map.CanPlaceObjectAt(structure, cellCoords, false, allowOverlap))
        {
            throw new MapFacadeValidationException(
                $"Building '{buildingType.ININame}' cannot be placed at ({x}, {y}) because its foundation overlaps another building.");
        }

        PerformMCPMutation(new PlaceBuildingMutation(mutationTarget, structure), "place_building", foundationCells);

        return new MCPMapEditResult(
            mutationManager.Revision,
            foundationCells.Select(cell => CellInfo.FromMapCell(map, cell)).ToList());
    }

    public MCPMapEditResult PlaceAircraft(string aircraftTypeName, string ownerName, int x, int y, bool allowOverlap, MapFootPlacementProperties properties)
    {
        if (string.IsNullOrWhiteSpace(aircraftTypeName))
            throw new MapFacadeValidationException("An aircraft type INI name must be provided.");

        if (string.IsNullOrWhiteSpace(ownerName))
            throw new MapFacadeValidationException("An owner house name must be provided.");

        var aircraftType = map.Rules.AircraftTypes.Find(
            at => string.Equals(at.ININame, aircraftTypeName, StringComparison.OrdinalIgnoreCase));
        if (aircraftType == null)
            throw new MapFacadeValidationException($"Aircraft type '{aircraftTypeName}' does not exist in the loaded rules.");

        if (!aircraftType.EditorVisible)
            throw new MapFacadeValidationException($"Aircraft type '{aircraftType.ININame}' is not available for placement in the editor.");

        if (!aircraftType.IsValidForTheater(map.LoadedTheaterName))
            throw new MapFacadeValidationException($"Aircraft type '{aircraftType.ININame}' is not valid for theater '{map.LoadedTheaterName}'.");

        var owner = map.GetHouses().Find(house => string.Equals(house.ININame, ownerName, StringComparison.OrdinalIgnoreCase));
        if (owner == null)
            throw new MapFacadeValidationException($"House '{ownerName}' does not exist on the map.");

        var cellCoords = new Point2D(x, y);
        if (!map.IsCoordWithinMap(cellCoords) || map.GetTile(cellCoords) == null)
            throw new MapFacadeValidationException($"Cell ({x}, {y}) is outside the map.");

        var aircraft = new Aircraft(aircraftType)
        {
            Owner = owner,
            Position = cellCoords
        };
        ApplyFootPlacementProperties(aircraft, properties, false, false);

        if (!map.CanPlaceObjectAt(aircraft, cellCoords, false, allowOverlap))
        {
            throw new MapFacadeValidationException(
                $"Aircraft '{aircraftType.ININame}' cannot be placed at ({x}, {y}) because the cell already contains aircraft.");
        }

        PerformMCPMutation(
            new PlaceAircraftMutation(mutationTarget, aircraft),
            "place_aircraft",
            new[] { map.GetTile(cellCoords) });

        return new MCPMapEditResult(
            mutationManager.Revision,
            new List<CellInfo> { CellInfo.FromMapCell(map, map.GetTile(cellCoords)) });
    }

    public MCPMapEditResult PlaceInfantry(string infantryTypeName, string ownerName, int x, int y, MapFootPlacementProperties properties)
    {
        if (string.IsNullOrWhiteSpace(infantryTypeName))
            throw new MapFacadeValidationException("An infantry type INI name must be provided.");

        if (string.IsNullOrWhiteSpace(ownerName))
            throw new MapFacadeValidationException("An owner house name must be provided.");

        var infantryType = map.Rules.InfantryTypes.Find(it => string.Equals(it.ININame, infantryTypeName, StringComparison.OrdinalIgnoreCase));
        if (infantryType == null)
            throw new MapFacadeValidationException($"Infantry type '{infantryTypeName}' does not exist in the loaded rules.");

        if (!infantryType.EditorVisible)
            throw new MapFacadeValidationException($"Infantry type '{infantryType.ININame}' is not available for placement in the editor.");

        if (!infantryType.IsValidForTheater(map.LoadedTheaterName))
            throw new MapFacadeValidationException($"Infantry type '{infantryType.ININame}' is not valid for theater '{map.LoadedTheaterName}'.");

        var owner = map.GetHouses().Find(house => string.Equals(house.ININame, ownerName, StringComparison.OrdinalIgnoreCase));
        if (owner == null)
            throw new MapFacadeValidationException($"House '{ownerName}' does not exist on the map.");

        var cellCoords = new Point2D(x, y);
        var mapTile = map.IsCoordWithinMap(cellCoords) ? map.GetTile(cellCoords) : null;
        if (mapTile == null)
            throw new MapFacadeValidationException($"Cell ({x}, {y}) is outside the map.");

        SubCell freeSubCell = GetInfantryPlacementSubCell(mapTile, properties?.SubCell);
        if (freeSubCell == SubCell.None)
        {
            throw new MapFacadeValidationException(
                $"Infantry '{infantryType.ININame}' cannot be placed at ({x}, {y}) because all usable infantry subcells are occupied.");
        }

        var infantry = new Infantry(infantryType)
        {
            Owner = owner,
            Position = cellCoords,
            SubCell = freeSubCell
        };

        ApplyFootPlacementProperties(infantry, properties, true, true);

        PerformMCPMutation(new PlaceInfantryMutation(mutationTarget, infantry), "place_infantry", new[] { mapTile });

        return new MCPMapEditResult(
            mutationManager.Revision,
            new List<CellInfo> { CellInfo.FromMapCell(map, mapTile) });
    }

    public MCPMapEditResult PlaceVehicle(string vehicleTypeName, string ownerName, int x, int y, bool allowOverlap, MapFootPlacementProperties properties)
    {
        if (string.IsNullOrWhiteSpace(vehicleTypeName))
            throw new MapFacadeValidationException("A vehicle type INI name must be provided.");

        if (string.IsNullOrWhiteSpace(ownerName))
            throw new MapFacadeValidationException("An owner house name must be provided.");

        var vehicleType = map.Rules.UnitTypes.Find(ut => string.Equals(ut.ININame, vehicleTypeName, StringComparison.OrdinalIgnoreCase));
        if (vehicleType == null)
            throw new MapFacadeValidationException($"Vehicle type '{vehicleTypeName}' does not exist in the loaded rules.");

        if (!vehicleType.EditorVisible)
            throw new MapFacadeValidationException($"Vehicle type '{vehicleType.ININame}' is not available for placement in the editor.");

        if (!vehicleType.IsValidForTheater(map.LoadedTheaterName))
            throw new MapFacadeValidationException($"Vehicle type '{vehicleType.ININame}' is not valid for theater '{map.LoadedTheaterName}'.");

        var owner = map.GetHouses().Find(house => string.Equals(house.ININame, ownerName, StringComparison.OrdinalIgnoreCase));
        if (owner == null)
            throw new MapFacadeValidationException($"House '{ownerName}' does not exist on the map.");

        var cellCoords = new Point2D(x, y);
        if (!map.IsCoordWithinMap(cellCoords) || map.GetTile(cellCoords) == null)
            throw new MapFacadeValidationException($"Cell ({x}, {y}) is outside the map.");

        var vehicle = new Unit(vehicleType)
        {
            Owner = owner,
            Position = cellCoords
        };

        ApplyFootPlacementProperties(vehicle, properties, true, false);

        if (!map.CanPlaceObjectAt(vehicle, cellCoords, false, allowOverlap))
        {
            throw new MapFacadeValidationException(
                $"Vehicle '{vehicleType.ININame}' cannot be placed at ({x}, {y}) because the cell already contains a vehicle.");
        }

        PerformMCPMutation(
            new PlaceVehicleMutation(mutationTarget, vehicle),
            "place_vehicle",
            new[] { map.GetTile(cellCoords) });

        return new MCPMapEditResult(
            mutationManager.Revision,
            new List<CellInfo> { CellInfo.FromMapCell(map, map.GetTile(cellCoords)) });
    }

    public MCPMapEditResult PlaceTerrainTile(string tileSetName, int tileIndexInTileSet, int x, int y,
        int brushWidth, int brushHeight, bool autoLAT)
    {
        if (string.IsNullOrWhiteSpace(tileSetName))
            throw new MapFacadeValidationException("A tile set name must be provided.");

        var tileSet = map.TheaterInstance.Theater.TileSets.Find(
            ts => ts.AllowToPlace && string.Equals(ts.SetName, tileSetName, StringComparison.OrdinalIgnoreCase));
        if (tileSet == null)
            throw new MapFacadeValidationException($"Tile set '{tileSetName}' does not exist in the loaded theater.");

        if (!IsTileSetPlaceable(tileSet))
            throw new MapFacadeValidationException($"Tile set '{tileSet.SetName}' is not available for placement in the editor.");

        if (tileIndexInTileSet < 0 || tileIndexInTileSet >= tileSet.LoadedTileCount)
        {
            throw new MapFacadeValidationException(
                $"Tile index {tileIndexInTileSet} is outside tile set '{tileSet.SetName}', which contains {tileSet.LoadedTileCount} tiles.");
        }

        // Use an existing brush size instance if preconfigured. If not, create a new one.
        var brushSize = map.EditorConfig.BrushSizes.Find(bs => bs.Width == brushWidth && bs.Height == brushHeight);
        if (brushSize == null)
            brushSize = new BrushSize(brushWidth, brushHeight);

        if (tileSet.Only1x1 && (brushSize.Width != 1 || brushSize.Height != 1))
            throw new MapFacadeValidationException($"Tile set '{tileSet.SetName}' only supports a 1x1 brush.");

        int tileIndex = tileSet.StartTileIndex + tileIndexInTileSet;
        if (tileIndex < 0 || tileIndex >= mutationTarget.TheaterGraphicsData.TileCount)
            throw new MapFacadeValidationException($"Absolute tile index {tileIndex} is not loaded.");

        ITileImage tile = map.TheaterInstance.GetTile(tileIndex);
        if (!HasUsableTileGraphics(tile))
        {
            throw new MapFacadeValidationException($"Tile {tileIndexInTileSet} from tile set '{tileSet.SetName}' has no usable tile graphics.");
        }

        var cellCoords = new Point2D(x, y);
        ValidateTerrainTileFootprint(tile, cellCoords, brushSize);

        var mutation = new PlaceTerrainTileMutation(
            mutationTarget,
            cellCoords,
            tile,
            0,
            brushSize,
            autoLAT,
            false);

        if (!mutation.ShouldPerform())
        {
            throw new MapFacadeValidationException($"Tile {tileIndexInTileSet} from tile set '{tileSet.SetName}' cannot be placed at ({x}, {y}).");
        }

        int footprintWidth = tile.Width * brushSize.Width;
        int footprintHeight = tile.Height * brushSize.Height;
        var affectedArea = autoLAT
            ? new Rectangle(x - 1, y - 1, footprintWidth + 3, footprintHeight + 3)
            : new Rectangle(x, y, footprintWidth, footprintHeight);

        var affectedMapTiles = GetMapTilesInRectangle(affectedArea);
        PerformMCPMutation(mutation, "place_terrain_tile", affectedMapTiles);

        return new MCPMapEditResult(
            mutationManager.Revision,
            affectedMapTiles.Select(mapTile => CellInfo.FromMapCell(map, mapTile)).ToList());
    }

    public MCPMapEditResult SetCellsTerrain(List<MapCellCoordinate> cells, int tileIndex, int subTileIndex, int? expectedRevision)
    {
        if (expectedRevision.HasValue && expectedRevision.Value != mutationManager.Revision)
        {
            throw new MapFacadeValidationException(
                $"The map revision changed from {expectedRevision.Value} to {mutationManager.Revision}. " +
                "Query the map again before setting terrain, or omit expectedRevision to allow concurrent edits.");
        }

        if (cells == null || cells.Count == 0)
            throw new MapFacadeValidationException("At least one cell coordinate must be provided.");
        if (cells.Count > MaxMapOperationCellCount)
            throw new MapFacadeValidationException($"At most {MaxMapOperationCellCount} cell coordinates can be set in one call.");

        if (tileIndex < 0 || tileIndex >= mutationTarget.TheaterGraphicsData.TileCount)
            throw new MapFacadeValidationException($"Absolute tile index {tileIndex} is not loaded.");

        ITileImage tile = mutationTarget.TheaterGraphicsData.GetTile(tileIndex);
        if (!HasUsableTileGraphics(tile))
            throw new MapFacadeValidationException($"Absolute tile index {tileIndex} has no usable tile graphics.");

        if (subTileIndex < 0 || subTileIndex >= tile.SubTileCount || subTileIndex > byte.MaxValue ||
            tile.GetSubTile(subTileIndex)?.TmpImage == null || !tile.GetSubTileCoordOffset(subTileIndex).HasValue)
        {
            throw new MapFacadeValidationException(
                $"Sub-tile index {subTileIndex} is not valid for absolute tile index {tileIndex}.");
        }

        var distinctCoords = new HashSet<Point2D>();
        for (int i = 0; i < cells.Count; i++)
        {
            MapCellCoordinate cell = cells[i];
            if (cell == null)
                throw new MapFacadeValidationException($"Cell coordinate {i} cannot be null.");

            var cellCoords = new Point2D(cell.X, cell.Y);
            if (map.GetTile(cellCoords) == null)
                throw new MapFacadeValidationException($"Cell coordinate {i} at ({cell.X}, {cell.Y}) is outside the map.");

            distinctCoords.Add(cellCoords);
        }

        var changedCoords = distinctCoords
            .Where(coords =>
            {
                MapTile mapTile = map.GetTile(coords);
                return mapTile.TileIndex != tileIndex || mapTile.SubTileIndex != subTileIndex;
            })
            .OrderBy(coords => coords.Y)
            .ThenBy(coords => coords.X)
            .ToList();

        if (changedCoords.Count == 0)
            return new MCPMapEditResult(mutationManager.Revision, new List<CellInfo>());

        PerformMCPMutation(
            new SetCellsTerrainMutation(
                mutationTarget,
                changedCoords,
                tileIndex,
                (byte)subTileIndex),
            "set_cells_terrain",
            changedCoords);

        return new MCPMapEditResult(
            mutationManager.Revision,
            changedCoords.Select(coords => CellInfo.FromMapCell(map, map.GetTile(coords))).ToList());
    }

    public MCPMapEditResult SetCellsHeight(List<MapCellCoordinate> cells, int height, int? expectedRevision)
    {
        if (expectedRevision.HasValue && expectedRevision.Value != mutationManager.Revision)
        {
            throw new MapFacadeValidationException(
                $"The map revision changed from {expectedRevision.Value} to {mutationManager.Revision}. " +
                "Query the map again before setting cell height, or omit expectedRevision to allow concurrent edits.");
        }

        if (Constants.IsFlatWorld)
            throw new MapFacadeValidationException("The active mod has flat maps and does not support cell height.");

        if (height < 0 || height > Constants.MaxMapHeightLevel)
        {
            throw new MapFacadeValidationException(
                $"Cell height must be from 0 through {Constants.MaxMapHeightLevel}.");
        }

        if (cells == null || cells.Count == 0)
            throw new MapFacadeValidationException("At least one cell coordinate must be provided.");
        if (cells.Count > MaxMapOperationCellCount)
            throw new MapFacadeValidationException($"At most {MaxMapOperationCellCount} cell coordinates can be set in one call.");

        var distinctCoords = new HashSet<Point2D>();
        for (int i = 0; i < cells.Count; i++)
        {
            MapCellCoordinate cell = cells[i];
            if (cell == null)
                throw new MapFacadeValidationException($"Cell coordinate {i} cannot be null.");

            var cellCoords = new Point2D(cell.X, cell.Y);
            if (map.GetTile(cellCoords) == null)
                throw new MapFacadeValidationException($"Cell coordinate {i} at ({cell.X}, {cell.Y}) is outside the map.");

            distinctCoords.Add(cellCoords);
        }

        var changedCoords = distinctCoords
            .Where(coords => map.GetTile(coords).Level != height)
            .OrderBy(coords => coords.Y)
            .ThenBy(coords => coords.X)
            .ToList();

        if (changedCoords.Count == 0)
            return new MCPMapEditResult(mutationManager.Revision, new List<CellInfo>());

        PerformMCPMutation(
            new SetCellsHeightMutation(mutationTarget, changedCoords, (byte)height),
            "set_cells_height",
            changedCoords);

        return new MCPMapEditResult(
            mutationManager.Revision,
            changedCoords.Select(coords => CellInfo.FromMapCell(map, map.GetTile(coords))).ToList());
    }

    public TerrainGenerationResult GenerateTerrain(
        string presetId,
        int x,
        int y,
        int width,
        int height,
        bool autoLAT,
        int? expectedRevision)
    {
        if (expectedRevision.HasValue && expectedRevision.Value != mutationManager.Revision)
        {
            throw new MapFacadeValidationException(
                $"The map revision changed from {expectedRevision.Value} to {mutationManager.Revision}. " +
                "Query the map again before generating terrain, or omit expectedRevision to allow concurrent edits.");
        }

        if (width <= 0 || height <= 0)
            throw new MapFacadeValidationException("The terrain generation width and height must both be greater than zero.");

        if (width > MaxMapOperationDimension || height > MaxMapOperationDimension || (long)width * height > MaxMapOperationCellCount)
        {
            throw new MapFacadeValidationException(
                $"The terrain generation area is too large. Each dimension may be at most {MaxMapOperationDimension} cells " +
                $"and the total rectangular area may be at most {MaxMapOperationCellCount} cells.");
        }

        long lastX = (long)x + width - 1;
        long lastY = (long)y + height - 1;
        if (lastX > int.MaxValue || lastX < int.MinValue || lastY > int.MaxValue || lastY < int.MinValue)
            throw new MapFacadeValidationException("The terrain generation rectangle exceeds the supported coordinate range.");

        TerrainGeneratorPresetDefinition preset = FindTerrainGeneratorPreset(presetId);
        List<string> validationErrors = GetTerrainGeneratorValidationErrors(preset.Configuration);
        if (validationErrors.Count > 0)
        {
            throw new MapFacadeValidationException(
                $"Terrain Generator preset '{preset.Configuration.Name}' is not usable: {string.Join(" ", validationErrors)}");
        }

        var cells = new List<Point2D>(width * height);
        for (int yOffset = 0; yOffset < height; yOffset++)
        {
            for (int xOffset = 0; xOffset < width; xOffset++)
            {
                var cellCoords = new Point2D((int)((long)x + xOffset), (int)((long)y + yOffset));
                if (map.GetTile(cellCoords) != null)
                    cells.Add(cellCoords);
            }
        }

        if (cells.Count == 0)
            throw new MapFacadeValidationException("The terrain generation rectangle contains no valid map cells.");

        List<MapTile> affectedMapTiles = GetPotentialTerrainGenerationAffectedMapTiles(cells, preset.Configuration, autoLAT);
        MutationAffectedCells potentialAffectedCells = CreateMutationAffectedCells(
            affectedMapTiles.Select(mapTile => mapTile.CoordsToPoint()));
        var mutation = new TerrainGenerationMutation(mutationTarget, cells, preset.Configuration, autoLAT);
        PerformMCPMutation(
            mutation,
            "generate_terrain",
            affectedMapTiles);

        return new TerrainGenerationResult(
            mutationManager.Revision,
            preset.PresetId,
            cells.Count,
            mutation.TerrainCellWriteCount,
            mutation.PlacedTerrainObjectCount,
            mutation.PlacedOverlayCount,
            mutation.PlacedSmudgeCount,
            mutation.AutoLATApplied,
            potentialAffectedCells);
    }

    private void PerformMCPMutation(Mutation mutation, string toolName, IEnumerable<MapTile> affectedMapTiles)
    {
        PerformMCPMutation(
            mutation,
            toolName,
            affectedMapTiles.Where(mapTile => mapTile != null).Select(mapTile => mapTile.CoordsToPoint()));
    }

    private void PerformMCPMutation(Mutation mutation, string toolName, IEnumerable<Point2D> affectedCellCoords)
    {
        MutationAffectedCells affectedCells = CreateMutationAffectedCells(affectedCellCoords);
        mutationManager.PerformMutation(mutation, MutationManager.MCPMutationOrigin, toolName, affectedCells);
    }

    private static MutationAffectedCells CreateMutationAffectedCells(IEnumerable<Point2D> affectedCellCoords)
    {
        var distinctCoords = affectedCellCoords.Distinct().ToList();
        if (distinctCoords.Count == 0)
            return new MutationAffectedCells(true, 0, null, null, null, null);

        return new MutationAffectedCells(
            true,
            distinctCoords.Count,
            distinctCoords.Min(coords => coords.X),
            distinctCoords.Min(coords => coords.Y),
            distinctCoords.Max(coords => coords.X),
            distinctCoords.Max(coords => coords.Y));
    }

    private List<MapCellArea> FindUnderdetailedAreas()
    {
        int mapArrayHeight = map.Tiles.Length;
        int mapArrayWidth = map.Tiles.Length == 0 ? 0 : map.Tiles.Max(row => row.Length);
        if (mapArrayWidth < UnderdetailedAreaSize || mapArrayHeight < UnderdetailedAreaSize)
            return new List<MapCellArea>();

        var blockedCellPrefixSums = new int[mapArrayHeight + 1, mapArrayWidth + 1];
        for (int y = 0; y < mapArrayHeight; y++)
        {
            for (int x = 0; x < mapArrayWidth; x++)
            {
                MapTile mapTile = x < map.Tiles[y].Length ? map.Tiles[y][x] : null;
                int blockedCell = mapTile == null || !IsUnderdetailedMapTile(mapTile) ? 1 : 0;
                blockedCellPrefixSums[y + 1, x + 1] = blockedCell +
                    blockedCellPrefixSums[y, x + 1] +
                    blockedCellPrefixSums[y + 1, x] -
                    blockedCellPrefixSums[y, x];
            }
        }

        var claimedCells = new bool[mapArrayHeight, mapArrayWidth];
        var underdetailedAreas = new List<MapCellArea>();
        for (int y = 0; y <= mapArrayHeight - UnderdetailedAreaSize; y++)
        {
            for (int x = 0; x <= mapArrayWidth - UnderdetailedAreaSize; x++)
            {
                if (GetPrefixRectangleSum(blockedCellPrefixSums, x, y, UnderdetailedAreaSize, UnderdetailedAreaSize) > 0 ||
                    IsAnyCellClaimed(claimedCells, x, y, UnderdetailedAreaSize, UnderdetailedAreaSize))
                {
                    continue;
                }

                underdetailedAreas.Add(new MapCellArea(x, y, UnderdetailedAreaSize, UnderdetailedAreaSize));
                SetCellsClaimed(claimedCells, x, y, UnderdetailedAreaSize, UnderdetailedAreaSize);
            }
        }

        return underdetailedAreas;
    }

    private static bool IsUnderdetailedMapTile(MapTile mapTile)
    {
        return mapTile.IsClearGround() &&
            mapTile.TerrainObject == null &&
            mapTile.Overlay == null &&
            mapTile.Smudge == null &&
            mapTile.Structures.Count == 0 &&
            mapTile.Vehicles.Count == 0 &&
            mapTile.Aircraft.Count == 0 &&
            mapTile.Infantry.All(infantry => infantry == null);
    }

    private static int GetPrefixRectangleSum(int[,] prefixSums, int x, int y, int width, int height)
    {
        int right = x + width;
        int bottom = y + height;
        return prefixSums[bottom, right] - prefixSums[y, right] - prefixSums[bottom, x] + prefixSums[y, x];
    }

    private static bool IsAnyCellClaimed(bool[,] claimedCells, int x, int y, int width, int height)
    {
        for (int cellY = y; cellY < y + height; cellY++)
        {
            for (int cellX = x; cellX < x + width; cellX++)
            {
                if (claimedCells[cellY, cellX])
                    return true;
            }
        }

        return false;
    }

    private static void SetCellsClaimed(bool[,] claimedCells, int x, int y, int width, int height)
    {
        for (int cellY = y; cellY < y + height; cellY++)
        {
            for (int cellX = x; cellX < x + width; cellX++)
                claimedCells[cellY, cellX] = true;
        }
    }

    private MapMutationHistoryEntry CreateMutationHistoryEntry(IMutation mutation, bool canUndo, bool canRedo, string blockReason = null)
    {
        return new MapMutationHistoryEntry(
            mutation.HistoryMetadata,
            mutationManager.Revision,
            mutation.GetType().Name,
            mutation.GetDisplayString(),
            mutation is ScriptingChangeMutation ? MapMutationKinds.Scripting : MapMutationKinds.Map,
            canUndo,
            canRedo,
            blockReason);
    }

    private MutationHistoryMetadata GetMutationMetadata(IMutation mutation)
    {
        return mutation.HistoryMetadata ??
            throw new MapFacadeValidationException("The latest history entry was created outside MCP and cannot be undone or redone through MCP.");
    }

    private bool CanUndoLatestMutationThroughMCP()
    {
        return mutationManager.CanUndo() && mutationManager.UndoList[^1].HistoryMetadata != null &&
            GetUndoBlockReason(mutationManager.UndoList[^1]) == null;
    }

    private bool CanRedoLatestMutationThroughMCP()
    {
        return mutationManager.CanRedo() && mutationManager.RedoList[^1].HistoryMetadata != null &&
            GetRedoBlockReason(mutationManager.RedoList[^1]) == null;
    }

    private void ValidateExpectedRevision(int expectedRevision, string operationDescription)
    {
        if (expectedRevision != mutationManager.Revision)
        {
            throw new MapFacadeValidationException(
                $"The map revision changed from {expectedRevision} to {mutationManager.Revision}. Query mutation history again before {operationDescription}.");
        }
    }

    private void ApplyModificationProperties(TechnoBase techno, TechnoPropertiesSnapshot snapshot, MapTechnoModificationProperties properties)
    {
        if (properties.Owner != null)
            snapshot.Owner = ResolveHouse(properties.Owner);
        if (properties.Health.HasValue)
            snapshot.Health = properties.Health.Value;
        if (properties.Facing.HasValue)
            snapshot.Facing = (byte)properties.Facing.Value;
        if (properties.AttachedTag != null)
            snapshot.AttachedTag = ResolveAttachedTag(properties.AttachedTag);
        else if (properties.ClearAttachedTag)
            snapshot.AttachedTag = null;

        if (techno is Structure structure)
        {
            if (HasFootModification(properties))
                throw new MapFacadeValidationException("Mobile techno properties cannot be applied to buildings.");

            ApplyBuildingModificationProperties(structure, snapshot, properties);
            return;
        }

        if (HasBuildingModification(properties))
            throw new MapFacadeValidationException("Building properties cannot be applied to Unit, Infantry, or Aircraft objects.");
        if (techno is Aircraft && properties.OnBridge.HasValue)
            throw new MapFacadeValidationException("The onBridge property is not valid for aircraft.");

        if (properties.Mission != null)
            snapshot.Mission = ResolveMission(properties.Mission);
        if (properties.Veterancy.HasValue)
            snapshot.Veterancy = properties.Veterancy.Value;
        if (properties.Group.HasValue)
            snapshot.Group = properties.Group.Value;
        if (properties.OnBridge.HasValue)
            snapshot.OnBridge = properties.OnBridge.Value;
        if (properties.AutocreateNoRecruitable.HasValue)
            snapshot.AutocreateNoRecruitable = properties.AutocreateNoRecruitable.Value;
        if (properties.AutocreateYesRecruitable.HasValue)
            snapshot.AutocreateYesRecruitable = properties.AutocreateYesRecruitable.Value;
    }

    private void ApplyBuildingModificationProperties(Structure structure, TechnoPropertiesSnapshot snapshot, MapTechnoModificationProperties properties)
    {
        if (properties.AISellable.HasValue)
            snapshot.AISellable = properties.AISellable.Value;
        if (properties.AIRebuildable.HasValue)
            snapshot.AIRebuildable = properties.AIRebuildable.Value;
        if (properties.Powered.HasValue)
            snapshot.Powered = properties.Powered.Value;
        if (properties.AIRepairable.HasValue)
            snapshot.AIRepairable = properties.AIRepairable.Value;
        if (properties.Nominal.HasValue)
            snapshot.Nominal = properties.Nominal.Value;
        if (properties.Spotlight.HasValue)
            snapshot.Spotlight = (SpotlightType)properties.Spotlight.Value;

        ApplyBuildingUpgradeModification(structure, snapshot, properties.Upgrade1, properties.ClearUpgrade1, 0);
        ApplyBuildingUpgradeModification(structure, snapshot, properties.Upgrade2, properties.ClearUpgrade2, 1);
        ApplyBuildingUpgradeModification(structure, snapshot, properties.Upgrade3, properties.ClearUpgrade3, 2);
    }

    private void ApplyBuildingUpgradeModification(Structure structure, TechnoPropertiesSnapshot snapshot, string upgradeName,
        bool clearUpgrade, int upgradeIndex)
    {
        if (upgradeName == null && !clearUpgrade)
            return;

        if (upgradeIndex >= structure.ObjectType.Upgrades)
        {
            throw new MapFacadeValidationException(
                $"Building type '{structure.ObjectType.ININame}' does not support upgrade slot #{upgradeIndex + 1}.");
        }

        snapshot.Upgrades[upgradeIndex] = clearUpgrade ? null : ResolveBuildingUpgrade(structure.ObjectType, upgradeName, upgradeIndex);
    }

    private void ValidateCommonModificationProperties(MapTechnoModificationProperties properties)
    {
        if (properties.Health.HasValue && (properties.Health.Value < 1 || properties.Health.Value > Constants.ObjectHealthMax))
            throw new MapFacadeValidationException($"Health must be from 1 through {Constants.ObjectHealthMax}.");
        if (properties.Facing.HasValue && (properties.Facing.Value < 0 || properties.Facing.Value > Constants.FacingMax))
            throw new MapFacadeValidationException($"Facing must be from 0 through {Constants.FacingMax}.");
        if (properties.AttachedTag != null && properties.ClearAttachedTag)
            throw new MapFacadeValidationException("attachedTag and clearAttachedTag cannot be used together.");
        if (properties.Veterancy.HasValue && Array.IndexOf(ValidVeterancyLevels, properties.Veterancy.Value) < 0)
            throw new MapFacadeValidationException("Veterancy must be 0, 50, 100, 150, or 200.");
        if (properties.Mission != null)
            ResolveMission(properties.Mission);
        if (properties.Spotlight.HasValue && !Enum.IsDefined(typeof(SpotlightType), properties.Spotlight.Value))
            throw new MapFacadeValidationException("Spotlight must be 0, 1, or 2.");
        if (properties.Upgrade1 != null && properties.ClearUpgrade1)
            throw new MapFacadeValidationException("upgrade1 and clearUpgrade1 cannot be used together.");
        if (properties.Upgrade2 != null && properties.ClearUpgrade2)
            throw new MapFacadeValidationException("upgrade2 and clearUpgrade2 cannot be used together.");
        if (properties.Upgrade3 != null && properties.ClearUpgrade3)
            throw new MapFacadeValidationException("upgrade3 and clearUpgrade3 cannot be used together.");

        if (properties.Owner != null)
            ResolveHouse(properties.Owner);
        if (properties.AttachedTag != null)
            ResolveAttachedTag(properties.AttachedTag);
    }

    private TechnoBase ResolveTechnoReference(MapTechnoReference technoReference)
    {
        if (technoReference == null)
            throw new MapFacadeValidationException("A techno reference cannot be null.");
        if (technoReference.ObjectId <= 0)
            throw new MapFacadeValidationException("A techno reference objectId must be greater than zero.");

        TechnoBase techno = map.Structures.Cast<TechnoBase>()
            .Concat(map.Units)
            .Concat(map.Infantry)
            .Concat(map.Aircraft)
            .FirstOrDefault(candidate => candidate.ObjectId == technoReference.ObjectId);

        return techno ?? throw new MapFacadeValidationException($"Techno objectId {technoReference.ObjectId} does not exist on the current map.");
    }

    private TerrainObject ResolveTerrainObjectReference(MapTerrainObjectReference terrainObjectReference)
    {
        if (terrainObjectReference == null)
            throw new MapFacadeValidationException("A terrain object reference cannot be null.");

        if (string.IsNullOrWhiteSpace(terrainObjectReference.ININame))
            throw new MapFacadeValidationException("A terrain object reference must include an INI name.");

        var mapTile = map.GetTile(terrainObjectReference.X, terrainObjectReference.Y);
        if (mapTile == null)
            throw new MapFacadeValidationException($"Cell ({terrainObjectReference.X}, {terrainObjectReference.Y}) is outside the map.");

        var terrainObject = mapTile.TerrainObject;
        if (terrainObject == null)
            throw new MapFacadeValidationException($"Cell ({terrainObjectReference.X}, {terrainObjectReference.Y}) does not contain a terrain object.");

        if (!string.Equals(terrainObject.TerrainType.ININame, terrainObjectReference.ININame, StringComparison.OrdinalIgnoreCase))
        {
            throw new MapFacadeValidationException(
                $"Cell ({terrainObjectReference.X}, {terrainObjectReference.Y}) contains terrain object " +
                $"'{terrainObject.TerrainType.ININame}', not '{terrainObjectReference.ININame}'.");
        }

        return terrainObject;
    }

    private List<MapTile> GetAffectedMapTiles(List<GameObject> objects)
    {
        var affectedMapTiles = new List<MapTile>();
        foreach (var mapObject in objects)
        {
            if (mapObject is Structure structure)
            {
                structure.ObjectType.ArtConfig.DoForFoundationCoordsOrOrigin(offset =>
                {
                    var mapTile = map.GetTile(structure.Position + offset);
                    if (mapTile != null)
                        affectedMapTiles.Add(mapTile);
                });
            }
            else
            {
                var mapTile = map.GetTile(mapObject.Position);
                if (mapTile != null)
                    affectedMapTiles.Add(mapTile);
            }
        }

        return affectedMapTiles.Distinct().ToList();
    }

    private IEnumerable<MapTile> GetMapTileAndSurroundings(Point2D cellCoords)
    {
        return GetMapTilesWithinRadius(cellCoords, 1);
    }

    private IEnumerable<MapTile> GetMapTilesWithinRadius(Point2D cellCoords, int radius)
    {
        for (int yOffset = -radius; yOffset <= radius; yOffset++)
        {
            for (int xOffset = -radius; xOffset <= radius; xOffset++)
            {
                var mapTile = map.GetTile(cellCoords + new Point2D(xOffset, yOffset));
                if (mapTile != null)
                    yield return mapTile;
            }
        }
    }

    private List<MapTile> GetValidatedMapTilesInArea(int x, int y, int width, int height, string operationName)
    {
        if (width <= 0 || height <= 0)
            throw new MapFacadeValidationException($"The {operationName} width and height must both be greater than zero.");

        if (width > MaxMapOperationDimension || height > MaxMapOperationDimension || (long)width * height > MaxMapOperationCellCount)
        {
            throw new MapFacadeValidationException(
                $"The {operationName} area is too large. Each dimension may be at most {MaxMapOperationDimension} cells " +
                $"and the total area may be at most {MaxMapOperationCellCount} cells.");
        }

        var mapTiles = new List<MapTile>(width * height);
        for (int yOffset = 0; yOffset < height; yOffset++)
        {
            for (int xOffset = 0; xOffset < width; xOffset++)
            {
                int targetX = x + xOffset;
                int targetY = y + yOffset;
                var mapTile = map.GetTile(targetX, targetY);
                if (mapTile == null)
                    throw new MapFacadeValidationException($"The {operationName} area includes cell ({targetX}, {targetY}), which is outside the map.");

                mapTiles.Add(mapTile);
            }
        }

        return mapTiles;
    }

    private List<MapTile> GetMapTilesInRectangle(Rectangle rectangle)
    {
        var mapTiles = new List<MapTile>();
        for (int y = rectangle.Y; y < rectangle.Bottom; y++)
        {
            for (int x = rectangle.X; x < rectangle.Right; x++)
            {
                var mapTile = map.GetTile(x, y);
                if (mapTile != null)
                    mapTiles.Add(mapTile);
            }
        }

        return mapTiles;
    }

    private List<TerrainGeneratorPresetDefinition> LoadTerrainGeneratorPresets()
    {
        try
        {
            var presets = new List<TerrainGeneratorPresetDefinition>();
            var presetsIni = Helpers.ReadConfigINI("TerrainGeneratorPresets.ini");

            foreach (string sectionName in presetsIni.GetSections())
            {
                string theater = presetsIni.GetStringValue(sectionName, "Theater", string.Empty);
                if (!string.IsNullOrWhiteSpace(theater) &&
                    !theater.Equals(map.TheaterName, StringComparison.InvariantCultureIgnoreCase))
                {
                    continue;
                }

                TerrainGeneratorConfiguration configuration = TerrainGeneratorConfiguration.FromConfigSection(
                    presetsIni.GetSection(sectionName),
                    false,
                    map.Rules.TerrainTypes,
                    map.TheaterInstance.Theater.TileSets,
                    map.Rules.OverlayTypes,
                    map.Rules.SmudgeTypes);

                if (configuration != null)
                    presets.Add(new TerrainGeneratorPresetDefinition($"built-in:{sectionName}", configuration));
            }

            var userPresets = new TerrainGeneratorUserPresets(map);
            userPresets.Load();
            foreach (TerrainGeneratorConfiguration configuration in userPresets.GetConfigurationsForCurrentTheater())
            {
                presets.Add(new TerrainGeneratorPresetDefinition($"user:{configuration.Name}", configuration));
            }

            return presets;
        }
        catch (Exception ex)
        {
            throw new MapFacadeValidationException($"Failed to load Terrain Generator presets: {ex.Message}");
        }
    }

    private TerrainGeneratorPresetDefinition FindTerrainGeneratorPreset(string presetId)
    {
        if (string.IsNullOrWhiteSpace(presetId))
            throw new MapFacadeValidationException("A Terrain Generator preset ID must be provided.");

        TerrainGeneratorPresetDefinition preset = LoadTerrainGeneratorPresets()
            .Find(candidate => string.Equals(candidate.PresetId, presetId, StringComparison.Ordinal));

        if (preset == null)
        {
            throw new MapFacadeValidationException(
                $"Terrain Generator preset ID '{presetId}' does not exist for the loaded theater. Query get_terrain_generator_presets for exact IDs.");
        }

        return preset;
    }

    private List<string> GetTerrainGeneratorValidationErrors(TerrainGeneratorConfiguration configuration)
    {
        var errors = new List<string>();
        if (configuration == null)
        {
            errors.Add("The preset has no configuration.");
            return errors;
        }

        if (!string.IsNullOrWhiteSpace(configuration.Theater) &&
            !configuration.Theater.Equals(map.TheaterName, StringComparison.OrdinalIgnoreCase) &&
            !configuration.Theater.Equals(map.LoadedTheaterName, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add($"The preset is for theater '{configuration.Theater}', not '{map.LoadedTheaterName}'.");
        }

        if (configuration.TerrainTypeGroups.Count == 0 && configuration.TileGroups.Count == 0 &&
            configuration.OverlayGroups.Count == 0 && configuration.SmudgeGroups.Count == 0)
        {
            errors.Add("The preset contains no generator groups.");
        }

        for (int i = 0; i < configuration.TerrainTypeGroups.Count; i++)
        {
            TerrainGeneratorTerrainTypeGroup group = configuration.TerrainTypeGroups[i];
            ValidateTerrainGeneratorChances(group.OpenChance, group.OverlapChance, $"Terrain-object group {i}", errors);

            if (group.TerrainTypes == null || group.TerrainTypes.Count == 0)
            {
                errors.Add($"Terrain-object group {i} contains no loaded terrain types.");
                continue;
            }

            if (group.TerrainTypes.Any(terrainType => terrainType == null || !terrainType.IsValidForTheater(map.LoadedTheaterName)))
                errors.Add($"Terrain-object group {i} contains a terrain type that is not valid for the loaded theater.");
        }

        for (int i = 0; i < configuration.TileGroups.Count; i++)
        {
            TerrainGeneratorTileGroup group = configuration.TileGroups[i];
            ValidateTerrainGeneratorChances(group.OpenChance, group.OverlapChance, $"Tile group {i}", errors);

            if (group.TileSet == null || !group.TileSet.AllowToPlace || group.TileSet.LoadedTileCount <= 0)
            {
                errors.Add($"Tile group {i} does not reference a loaded, placeable tile set.");
                continue;
            }

            IEnumerable<int> tileIndices = group.TileIndicesInSet == null || group.TileIndicesInSet.Count == 0
                ? Enumerable.Range(0, group.TileSet.LoadedTileCount)
                : group.TileIndicesInSet;
            bool hasUsableTile = false;

            foreach (int tileIndexInSet in tileIndices)
            {
                if (tileIndexInSet < 0 || tileIndexInSet >= group.TileSet.LoadedTileCount)
                {
                    errors.Add($"Tile group {i} references invalid relative tile index {tileIndexInSet} in tile set '{group.TileSet.SetName}'.");
                    continue;
                }

                int absoluteTileIndex = group.TileSet.StartTileIndex + tileIndexInSet;
                if (absoluteTileIndex >= 0 && absoluteTileIndex < mutationTarget.TheaterGraphicsData.TileCount &&
                    HasUsableTileGraphics(mutationTarget.TheaterGraphicsData.GetTile(absoluteTileIndex)))
                {
                    hasUsableTile = true;
                }
            }

            if (!hasUsableTile)
                errors.Add($"Tile group {i} contains no tile with usable graphics.");
        }

        for (int i = 0; i < configuration.OverlayGroups.Count; i++)
        {
            TerrainGeneratorOverlayGroup group = configuration.OverlayGroups[i];
            ValidateTerrainGeneratorChances(group.OpenChance, group.OverlapChance, $"Overlay group {i}", errors);

            if (group.OverlayType == null || !group.OverlayType.IsValidForTheater(map.LoadedTheaterName))
            {
                errors.Add($"Overlay group {i} does not reference an overlay valid for the loaded theater.");
                continue;
            }

            int frameCount = map.TheaterInstance.GetOverlayFrameCount(group.OverlayType);
            if (frameCount <= 0)
            {
                errors.Add($"Overlay group {i} references overlay '{group.OverlayType.ININame}', which has no loaded frames.");
                continue;
            }

            if (group.FrameIndices != null)
            {
                foreach (int frameIndex in group.FrameIndices)
                {
                    if (frameIndex < 0 || frameIndex >= frameCount)
                    {
                        errors.Add($"Overlay group {i} references invalid frame {frameIndex} for overlay '{group.OverlayType.ININame}'.");
                    }
                }
            }
        }

        for (int i = 0; i < configuration.SmudgeGroups.Count; i++)
        {
            TerrainGeneratorSmudgeGroup group = configuration.SmudgeGroups[i];
            ValidateTerrainGeneratorChances(group.OpenChance, group.OverlapChance, $"Smudge group {i}", errors);

            if (group.SmudgeTypes == null || group.SmudgeTypes.Count == 0)
            {
                errors.Add($"Smudge group {i} contains no loaded smudge types.");
                continue;
            }

            if (group.SmudgeTypes.Any(smudgeType => smudgeType == null || !smudgeType.IsValidForTheater(map.LoadedTheaterName)))
                errors.Add($"Smudge group {i} contains a smudge type that is not valid for the loaded theater.");
        }

        return errors;
    }

    private static void ValidateTerrainGeneratorChances(
        double openChance,
        double occupiedChance,
        string groupName,
        List<string> errors)
    {
        if (double.IsNaN(openChance) || double.IsInfinity(openChance) || openChance < 0.0 || openChance > 1.0)
            errors.Add($"{groupName} has open-cell chance {openChance}, which is outside 0.0 through 1.0.");

        if (double.IsNaN(occupiedChance) || double.IsInfinity(occupiedChance) || occupiedChance < 0.0 || occupiedChance > 1.0)
            errors.Add($"{groupName} has occupied-cell chance {occupiedChance}, which is outside 0.0 through 1.0.");
    }

    private List<MapTile> GetPotentialTerrainGenerationAffectedMapTiles(
        List<Point2D> cells,
        TerrainGeneratorConfiguration configuration,
        bool autoLAT)
    {
        int maxTileOffsetX = 0;
        int maxTileOffsetY = 0;

        foreach (TerrainGeneratorTileGroup group in configuration.TileGroups)
        {
            IEnumerable<int> tileIndices = group.TileIndicesInSet == null || group.TileIndicesInSet.Count == 0
                ? Enumerable.Range(0, group.TileSet.LoadedTileCount)
                : group.TileIndicesInSet;

            foreach (int tileIndexInSet in tileIndices)
            {
                if (tileIndexInSet < 0 || tileIndexInSet >= group.TileSet.LoadedTileCount)
                    continue;

                ITileImage tile = mutationTarget.TheaterGraphicsData.GetTile(group.TileSet.StartTileIndex + tileIndexInSet);
                if (tile == null)
                    continue;

                maxTileOffsetX = Math.Max(maxTileOffsetX, tile.Width - 1);
                maxTileOffsetY = Math.Max(maxTileOffsetY, tile.Height - 1);
            }
        }

        int minX = cells.Min(coords => coords.X);
        int minY = cells.Min(coords => coords.Y);
        int maxX = cells.Max(coords => coords.X) + maxTileOffsetX;
        int maxY = cells.Max(coords => coords.Y) + maxTileOffsetY;

        if (autoLAT)
        {
            minX--;
            minY--;
            maxX = Math.Max(maxX, cells.Max(coords => coords.X) + 1);
            maxY = Math.Max(maxY, cells.Max(coords => coords.Y) + 1);
        }

        minX = Math.Max(0, minX);
        minY = Math.Max(0, minY);
        maxX = Math.Min(Map.TileBufferSize - 1, maxX);
        maxY = Math.Min(Map.TileBufferSize - 1, maxY);

        var affectedMapTiles = new List<MapTile>();
        for (int targetY = minY; targetY <= maxY; targetY++)
        {
            for (int targetX = minX; targetX <= maxX; targetX++)
            {
                MapTile mapTile = map.GetTile(targetX, targetY);
                if (mapTile != null)
                    affectedMapTiles.Add(mapTile);
            }
        }

        return affectedMapTiles;
    }

    private int GetPlaceableOverlayFrameCount(OverlayType overlayType)
    {
        return mutationTarget.TheaterGraphicsData.GetOverlayFrameCount(overlayType);
    }

    private bool IsConnectedTileTypeAvailable(ConnectedTileType connectedTileType)
    {
        return IsConnectedTileTypeAvailableInTheater(connectedTileType);
    }

    private bool IsConnectedTileTypeAvailableInTheater(ConnectedTileType connectedTileType)
    {
        return connectedTileType.AllowedTheaters.Exists(
            theaterName => string.Equals(theaterName, map.LoadedTheaterName, StringComparison.OrdinalIgnoreCase));
    }

    private void ValidateConnectedTileType(ConnectedTileType connectedTileType)
    {
        if (connectedTileType.Tiles.Count == 0)
            throw new MapFacadeValidationException($"Connected tile type '{connectedTileType.IniName}' does not contain any tiles.");

        foreach (ConnectedTile connectedTile in connectedTileType.Tiles)
        {
            var tileSet = map.TheaterInstance.Theater.TileSets.Find(
                candidate => candidate.AllowToPlace && string.Equals(candidate.SetName, connectedTile.TileSetName, StringComparison.OrdinalIgnoreCase));
            if (tileSet == null)
            {
                throw new MapFacadeValidationException(
                    $"Connected tile type '{connectedTileType.IniName}' references unavailable tile set '{connectedTile.TileSetName}'.");
            }

            if (connectedTile.Foundation == null || connectedTile.Foundation.Count == 0)
            {
                throw new MapFacadeValidationException(
                    $"Connected tile type '{connectedTileType.IniName}' tile {connectedTile.Index} has no usable foundation.");
            }

            foreach (int tileIndexInSet in connectedTile.IndicesInTileSet)
            {
                if (tileIndexInSet < 0 || tileIndexInSet >= tileSet.LoadedTileCount ||
                    mutationTarget.TheaterGraphicsData.GetTile(tileSet.StartTileIndex + tileIndexInSet) == null)
                {
                    throw new MapFacadeValidationException(
                        $"Connected tile type '{connectedTileType.IniName}' tile {connectedTile.Index} references unavailable " +
                        $"tile index {tileIndexInSet} in tile set '{tileSet.SetName}'.");
                }
            }
        }
    }

    private void ValidateOverlayFrame(OverlayType overlayType, int frameIndex)
    {
        int placeableFrameCount = GetPlaceableOverlayFrameCount(overlayType);
        if (placeableFrameCount == 0)
            throw new MapFacadeValidationException($"Overlay type '{overlayType.ININame}' has no graphics for the current theater.");

        if (frameIndex < 0 || frameIndex >= placeableFrameCount)
        {
            throw new MapFacadeValidationException(
                $"Overlay type '{overlayType.ININame}' has {placeableFrameCount} placeable frames; frameIndex must be from 0 " +
                $"through {placeableFrameCount - 1}. " +
                "Higher raw SHP frame indexes are reserved for engine-managed shadows and cannot be placed directly.");
        }
    }

    private House ResolveHouse(string ownerName)
    {
        if (string.IsNullOrWhiteSpace(ownerName))
            throw new MapFacadeValidationException("An owner house name cannot be empty.");

        return map.GetHouses().Find(house => string.Equals(house.ININame, ownerName, StringComparison.OrdinalIgnoreCase)) ??
            throw new MapFacadeValidationException($"House '{ownerName}' does not exist on the map.");
    }

    private static string ResolveWaypointColor(string editorColor)
    {
        if (editorColor == null)
            return null;

        if (string.IsNullOrWhiteSpace(editorColor))
            throw new MapFacadeValidationException("A waypoint editor color cannot be empty.");

        int colorIndex = Array.FindIndex(
            Waypoint.SupportedColors,
            supportedColor => string.Equals(supportedColor.Name, editorColor.Trim(), StringComparison.OrdinalIgnoreCase));

        if (colorIndex < 0)
        {
            throw new MapFacadeValidationException(
                $"Waypoint editor color '{editorColor}' is not supported. Valid colors are: " +
                $"{string.Join(", ", Waypoint.SupportedColors.Select(color => color.Name))}.");
        }

        return Waypoint.SupportedColors[colorIndex].Name;
    }

    private static string ResolveMission(string missionName)
    {
        string mission = Array.Find(ValidMissions, validMission => string.Equals(validMission, missionName, StringComparison.OrdinalIgnoreCase));
        return mission ?? throw new MapFacadeValidationException($"Mission '{missionName}' is not available in the editor.");
    }

    private static bool HasAnyModification(MapTechnoModificationProperties properties)
    {
        return properties.Owner != null || properties.Health.HasValue || properties.Facing.HasValue ||
            properties.AttachedTag != null || properties.ClearAttachedTag ||
            HasFootModification(properties) || HasBuildingModification(properties);
    }

    private static bool HasFootModification(MapTechnoModificationProperties properties)
    {
        return properties.Mission != null || properties.Veterancy.HasValue || properties.Group.HasValue || properties.OnBridge.HasValue ||
            properties.AutocreateNoRecruitable.HasValue || properties.AutocreateYesRecruitable.HasValue;
    }

    private static bool HasBuildingModification(MapTechnoModificationProperties properties)
    {
        return properties.AISellable.HasValue || properties.AIRebuildable.HasValue || properties.Powered.HasValue ||
            properties.AIRepairable.HasValue || properties.Nominal.HasValue || properties.Spotlight.HasValue ||
            properties.Upgrade1 != null || properties.Upgrade2 != null || properties.Upgrade3 != null ||
            properties.ClearUpgrade1 || properties.ClearUpgrade2 || properties.ClearUpgrade3;
    }

    private void ApplyBuildingPlacementProperties(Structure structure, MapBuildingPlacementProperties properties)
    {
        if (properties == null)
            return;

        ApplyTechnoPlacementProperties(structure, properties.Health, properties.Facing, properties.AttachedTag);

        if (properties.AISellable.HasValue)
            structure.AISellable = properties.AISellable.Value;
        if (properties.AIRebuildable.HasValue)
            structure.AIRebuildable = properties.AIRebuildable.Value;
        if (properties.Powered.HasValue)
            structure.Powered = properties.Powered.Value;
        if (properties.AIRepairable.HasValue)
            structure.AIRepairable = properties.AIRepairable.Value;
        if (properties.Nominal.HasValue)
            structure.Nominal = properties.Nominal.Value;

        if (properties.Spotlight.HasValue)
        {
            if (!Enum.IsDefined(typeof(SpotlightType), properties.Spotlight.Value))
                throw new MapFacadeValidationException("Spotlight must be 0, 1, or 2.");

            structure.Spotlight = (SpotlightType)properties.Spotlight.Value;
        }

        bool upgradesChanged = false;
        upgradesChanged |= ApplyBuildingUpgrade(structure, properties.Upgrade1, 0);
        upgradesChanged |= ApplyBuildingUpgrade(structure, properties.Upgrade2, 1);
        upgradesChanged |= ApplyBuildingUpgrade(structure, properties.Upgrade3, 2);
        if (upgradesChanged)
            structure.UpdatePowerUpAnims();
    }

    private bool ApplyBuildingUpgrade(Structure structure, string upgradeName, int upgradeIndex)
    {
        if (upgradeName == null)
            return false;

        structure.Upgrades[upgradeIndex] = ResolveBuildingUpgrade(structure.ObjectType, upgradeName, upgradeIndex);
        return true;
    }

    private BuildingType ResolveBuildingUpgrade(BuildingType buildingType, string upgradeName, int upgradeIndex)
    {
        if (string.IsNullOrWhiteSpace(upgradeName))
            throw new MapFacadeValidationException($"Building upgrade #{upgradeIndex + 1} cannot be empty.");

        if (upgradeIndex >= buildingType.Upgrades)
        {
            throw new MapFacadeValidationException(
                $"Building type '{buildingType.ININame}' does not support upgrade slot #{upgradeIndex + 1}.");
        }

        var upgrade = map.Rules.BuildingTypes.Find(bt => string.Equals(bt.ININame, upgradeName, StringComparison.OrdinalIgnoreCase));
        if (upgrade == null)
            throw new MapFacadeValidationException($"Building upgrade type '{upgradeName}' does not exist in the loaded rules.");

        if (!string.Equals(upgrade.PowersUpBuilding, buildingType.ININame, StringComparison.OrdinalIgnoreCase))
        {
            throw new MapFacadeValidationException(
                $"Building type '{upgrade.ININame}' is not a valid upgrade for '{buildingType.ININame}'.");
        }

        return upgrade;
    }

    private void ApplyFootPlacementProperties<T>(Foot<T> foot, MapFootPlacementProperties properties, bool supportsOnBridge, bool supportsSubCell)
        where T : TechnoType
    {
        if (properties == null)
            return;

        if (properties.OnBridge.HasValue && !supportsOnBridge)
            throw new MapFacadeValidationException("The onBridge property is not valid for aircraft.");

        if (properties.SubCell.HasValue && !supportsSubCell)
            throw new MapFacadeValidationException("The subCell property is only valid for infantry.");

        ApplyTechnoPlacementProperties(foot, properties.Health, properties.Facing, properties.AttachedTag);

        if (properties.Mission != null)
        {
            string mission = Array.Find(ValidMissions, validMission => string.Equals(validMission, properties.Mission, StringComparison.OrdinalIgnoreCase));
            if (mission == null)
                throw new MapFacadeValidationException($"Mission '{properties.Mission}' is not available in the editor.");

            foot.Mission = mission;
        }

        if (properties.Veterancy.HasValue)
        {
            if (Array.IndexOf(ValidVeterancyLevels, properties.Veterancy.Value) < 0)
                throw new MapFacadeValidationException("Veterancy must be 0, 50, 100, 150, or 200.");

            foot.Veterancy = properties.Veterancy.Value;
        }

        if (properties.Group.HasValue)
            foot.Group = properties.Group.Value;
        if (properties.OnBridge.HasValue)
            foot.High = properties.OnBridge.Value;
        if (properties.AutocreateNoRecruitable.HasValue)
            foot.AutocreateNoRecruitable = properties.AutocreateNoRecruitable.Value;
        if (properties.AutocreateYesRecruitable.HasValue)
            foot.AutocreateYesRecruitable = properties.AutocreateYesRecruitable.Value;
    }

    private void ApplyTechnoPlacementProperties(TechnoBase techno, int? health, int? facing, string attachedTag)
    {
        if (health.HasValue)
        {
            if (health.Value < 1 || health.Value > Constants.ObjectHealthMax)
                throw new MapFacadeValidationException($"Health must be from 1 through {Constants.ObjectHealthMax}.");

            techno.HP = health.Value;
        }

        if (facing.HasValue)
        {
            if (facing.Value < 0 || facing.Value > Constants.FacingMax)
                throw new MapFacadeValidationException($"Facing must be from 0 through {Constants.FacingMax}.");

            techno.Facing = (byte)facing.Value;
        }

        if (attachedTag != null)
            techno.AttachedTag = ResolveAttachedTag(attachedTag);
    }

    private Tag ResolveAttachedTag(string tagNameOrID)
    {
        if (string.IsNullOrWhiteSpace(tagNameOrID))
            throw new MapFacadeValidationException("An attached tag cannot be empty.");

        var tagByID = map.Tags.Find(tag => string.Equals(tag.ID, tagNameOrID, StringComparison.OrdinalIgnoreCase));
        if (tagByID != null)
            return tagByID;

        var tagsByName = map.Tags.FindAll(tag => string.Equals(tag.Name, tagNameOrID, StringComparison.OrdinalIgnoreCase));
        if (tagsByName.Count == 0)
            throw new MapFacadeValidationException($"Tag '{tagNameOrID}' does not exist on the map.");
        if (tagsByName.Count > 1)
            throw new MapFacadeValidationException($"Multiple tags are named '{tagNameOrID}'; use the tag ID instead.");

        return tagsByName[0];
    }

    private static SubCell GetInfantryPlacementSubCell(MapTile mapTile, int? requestedSubCell)
    {
        if (!requestedSubCell.HasValue)
            return mapTile.GetFreeSubCellSpot();

        if (requestedSubCell.Value != (int)SubCell.Right && requestedSubCell.Value != (int)SubCell.Left && requestedSubCell.Value != (int)SubCell.Bottom)
            throw new MapFacadeValidationException("An infantry subcell must be 2 (Right), 3 (Left), or 4 (Bottom).");

        var subCell = (SubCell)requestedSubCell.Value;
        if (mapTile.Infantry[(int)subCell] != null)
        {
            throw new MapFacadeValidationException(
                $"Infantry cannot be placed at ({mapTile.X}, {mapTile.Y}) because subcell {requestedSubCell.Value} ({subCell}) is occupied.");
        }

        return subCell;
    }

    private void ValidateTerrainTileFootprint(ITileImage tile, Point2D cellCoords, BrushSize brushSize)
    {
        for (int brushY = 0; brushY < brushSize.Height; brushY++)
        {
            for (int brushX = 0; brushX < brushSize.Width; brushX++)
            {
                for (int subTileIndex = 0; subTileIndex < tile.SubTileCount; subTileIndex++)
                {
                    Point2D? subTileOffset = tile.GetSubTileCoordOffset(subTileIndex);
                    if (subTileOffset == null)
                        continue;

                    var targetCoords = cellCoords +
                        new Point2D(brushX * tile.Width, brushY * tile.Height) +
                        subTileOffset.Value;

                    if (!map.IsCoordWithinMap(targetCoords) || map.GetTile(targetCoords) == null)
                    {
                        throw new MapFacadeValidationException(
                            $"The terrain placement footprint extends outside the map at ({targetCoords.X}, {targetCoords.Y}).");
                    }
                }
            }
        }
    }

    private static bool IsTileSetPlaceable(TileSet tileSet)
    {
        return tileSet.AllowToPlace && tileSet.LoadedTileCount > 0 && tileSet.NonMarbleMadness < 0;
    }

    private static bool HasUsableTileGraphics(ITileImage tile)
    {
        if (tile == null || tile.Width <= 0 || tile.Height <= 0 || tile.SubTileCount <= 0)
            return false;

        for (int subTileIndex = 0; subTileIndex < tile.SubTileCount; subTileIndex++)
        {
            if (tile.GetSubTile(subTileIndex)?.TmpImage != null && tile.GetSubTileCoordOffset(subTileIndex).HasValue)
                return true;
        }

        return false;
    }

    private static string GetEffectiveEditorCategory(GameObjectType gameObjectType)
    {
        string editorCategory = gameObjectType.EditorCategory;
        if (string.IsNullOrWhiteSpace(editorCategory) && gameObjectType is TechnoType technoType)
            editorCategory = technoType.Owner;

        return string.IsNullOrWhiteSpace(editorCategory) ? "Uncategorized" : editorCategory;
    }

    private static string NormalizeTechnoRTTI(string rtti)
    {
        if (string.IsNullOrWhiteSpace(rtti))
            return null;

        string normalizedRTTI = rtti.Trim();
        if (string.Equals(normalizedRTTI, nameof(RTTIType.Building), StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalizedRTTI, "Structure", StringComparison.OrdinalIgnoreCase))
            return nameof(RTTIType.Building);
        if (string.Equals(normalizedRTTI, nameof(RTTIType.Unit), StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalizedRTTI, "Vehicle", StringComparison.OrdinalIgnoreCase))
            return nameof(RTTIType.Unit);
        if (string.Equals(normalizedRTTI, nameof(RTTIType.Infantry), StringComparison.OrdinalIgnoreCase))
            return nameof(RTTIType.Infantry);
        if (string.Equals(normalizedRTTI, nameof(RTTIType.Aircraft), StringComparison.OrdinalIgnoreCase))
            return nameof(RTTIType.Aircraft);

        throw new MapFacadeValidationException($"RTTI '{rtti}' is not a techno kind. Use Building, Unit, Infantry, or Aircraft.");
    }

    private static bool ContainsIgnoringCase(string value, string searchValue)
    {
        return value?.IndexOf(searchValue, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private sealed class TerrainGeneratorPresetDefinition
    {
        public TerrainGeneratorPresetDefinition(string presetId, TerrainGeneratorConfiguration configuration)
        {
            PresetId = presetId;
            Configuration = configuration;
        }

        public string PresetId { get; }
        public TerrainGeneratorConfiguration Configuration { get; }
    }
}
