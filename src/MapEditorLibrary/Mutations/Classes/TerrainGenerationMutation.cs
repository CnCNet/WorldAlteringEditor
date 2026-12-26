using MapEditorLibrary.CCEngine;
using MapEditorLibrary.CCEngine.TileData;
using MapEditorLibrary.GameMath;
using MapEditorLibrary.Models;
using MapEditorLibrary.Models.Enums;
using Microsoft.Xna.Framework;
using Rampastring.Tools;

namespace MapEditorLibrary.Mutations.Classes;

public class TerrainGeneratorConfiguration
{
    private const string TerrainTypeGroupString = "TerrainTypeGroup";
    private const string TileGroupString = "TileGroup";
    private const string OverlayGroupString = "OverlayGroup";
    private const string SmudgeGroupString = "SmudgeGroup";

    public TerrainGeneratorConfiguration(string name,
        string theater,
        bool isUserConfiguration,
        List<TerrainGeneratorTerrainTypeGroup> terrainTypeGroups,
        List<TerrainGeneratorTileGroup> tileGroups,
        List<TerrainGeneratorOverlayGroup> overlayGroups,
        List<TerrainGeneratorSmudgeGroup> smudgeGroups,
        Color? color = null)
    {
        Name = name;
        Theater = theater;
        Color = color;
        IsUserConfiguration = isUserConfiguration;
        TerrainTypeGroups = terrainTypeGroups;
        TileGroups = tileGroups;
        OverlayGroups = overlayGroups;
        SmudgeGroups = smudgeGroups;
    }

    public string Name { get; }
    public string Theater { get; }
    public Color? Color { get; }
    public bool IsUserConfiguration { get; }
    public List<TerrainGeneratorTerrainTypeGroup> TerrainTypeGroups { get; }
    public List<TerrainGeneratorTileGroup> TileGroups { get; }
    public List<TerrainGeneratorOverlayGroup> OverlayGroups { get; }
    public List<TerrainGeneratorSmudgeGroup> SmudgeGroups { get; }

    public IniSection GetIniConfigSection(string sectionName)
    {
        var iniSection = new IniSection(sectionName);

        iniSection.SetStringValue("Name", Name);
        iniSection.SetStringValue("Theater", Theater);
        if (Color != null)
            iniSection.SetStringValue("Color", Helpers.ColorToString(Color.Value, false));

        for (int i = 0; i < TerrainTypeGroups.Count; i++)
        {
            iniSection.SetStringValue(TerrainTypeGroupString + i, TerrainTypeGroups[i].GetConfigString());
        }

        for (int i = 0; i < TileGroups.Count; i++)
        {
            iniSection.SetStringValue(TileGroupString + i, TileGroups[i].GetConfigString());
        }

        for (int i = 0; i < OverlayGroups.Count; i++)
        {
            iniSection.SetStringValue(OverlayGroupString + i, OverlayGroups[i].GetConfigString());
        }

        for (int i = 0; i < SmudgeGroups.Count; i++)
        {
            iniSection.SetStringValue(SmudgeGroupString + i, SmudgeGroups[i].GetConfigString());
        }

        return iniSection;
    }

    public static TerrainGeneratorConfiguration FromConfigSection(IniSection section, Rules rules, Theater theater, bool isUserConfiguration)
        => FromConfigSection(section, isUserConfiguration, rules.TerrainTypes, theater.TileSets, rules.OverlayTypes, rules.SmudgeTypes);

    public static TerrainGeneratorConfiguration FromConfigSection(IniSection section, bool isUserConfiguration, 
        List<TerrainType> terrainTypes, List<TileSet> tilesets, List<OverlayType> overlayTypes, List<SmudgeType> smudgeTypes)
    {
        var terrainTypeGroups = new List<TerrainGeneratorTerrainTypeGroup>();
        var tileGroups = new List<TerrainGeneratorTileGroup>();
        var overlayGroups = new List<TerrainGeneratorOverlayGroup>();
        var smudgeGroups = new List<TerrainGeneratorSmudgeGroup>();

        string configName = section.GetStringValue("Name", "Unnamed Configuration");
        string theater = section.GetStringValue("Theater", string.Empty);
        Color? color = null;
        if (section.KeyExists("Color"))
            color = Helpers.ColorFromString(section.GetStringValue("Color", "255,255,255"));

        int i = 0;
        while (true)
        {
            string value = section.GetStringValue(TerrainTypeGroupString + i, null);
            if (string.IsNullOrWhiteSpace(value))
                break;

            var terrainTypeGroup = TerrainGeneratorTerrainTypeGroup.FromConfigString(terrainTypes, value);
            if (terrainTypeGroup == null)
            {
                Logger.Log($"Failed to load terrain type group #{i} from terrain generator configuration section {section.SectionName}. User preset: {isUserConfiguration}");
            }
            else
            {
                terrainTypeGroups.Add(terrainTypeGroup);
            }

            i++;
        }

        i = 0;
        while (true)
        {
            string value = section.GetStringValue(TileGroupString + i, null);
            if (string.IsNullOrWhiteSpace(value))
                break;

            var tileGroup = TerrainGeneratorTileGroup.FromConfigString(tilesets, value);
            if (tileGroup == null)
            {
                Logger.Log($"Failed to load tile group #{i} from terrain generator configuration section {section.SectionName}. User preset: {isUserConfiguration}");
            }
            else
            {
                tileGroups.Add(tileGroup);
            }

            i++;
        }

        i = 0;
        while (true)
        {
            string value = section.GetStringValue(OverlayGroupString + i, null);
            if (string.IsNullOrWhiteSpace(value))
                break;

            var overlayGroup = TerrainGeneratorOverlayGroup.FromConfigString(overlayTypes, value);
            if (overlayGroup == null)
            {
                Logger.Log($"Failed to load overlay group #{i} from terrain generator configuration section {section.SectionName}. User preset: {isUserConfiguration}");
            }
            else
            {
                overlayGroups.Add(overlayGroup);
            }

            i++;
        }

        i = 0;
        while (true)
        {
            string value = section.GetStringValue(SmudgeGroupString + i, null);
            if (string.IsNullOrWhiteSpace(value))
                break;

            var smudgeGroup = TerrainGeneratorSmudgeGroup.FromConfigString(smudgeTypes, value);
            if (smudgeGroup == null)
            {
                Logger.Log($"Failed to load smudge group #{i} from terrain generator configuration section {section.SectionName}. User preset: {isUserConfiguration}");
            }
            else
            {
                smudgeGroups.Add(smudgeGroup);
            }

            i++;
        }

        if (terrainTypeGroups.Count > 0 || tileGroups.Count > 0 || overlayGroups.Count > 0 || smudgeGroups.Count > 0)
            return new TerrainGeneratorConfiguration(configName, theater, isUserConfiguration, terrainTypeGroups, tileGroups, overlayGroups, smudgeGroups, color);

        return null;
    }
}

public class TerrainGeneratorTerrainTypeGroup
{
    public TerrainGeneratorTerrainTypeGroup(List<TerrainType> terrainTypes, double openChance, double overlapChance)
    {
        TerrainTypes = terrainTypes;
        OpenChance = openChance;
        OverlapChance = overlapChance;
    }

    public List<TerrainType> TerrainTypes { get; }
    public double OpenChance { get; }
    public double OverlapChance { get; }

    public string GetConfigString()
    {
        return $"{OpenChance},{OverlapChance}," + string.Join(",", TerrainTypes.Select(tt => tt.ININame));
    }

    public static TerrainGeneratorTerrainTypeGroup FromConfigString(List<TerrainType> allTerrainTypes, string config)
    {
        string[] parts = config.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3)
            return null;

        double openChance = Conversions.DoubleFromString(parts[0], 0.0);
        double overlapChance = Conversions.DoubleFromString(parts[1], 0.0);

        string[] terrainTypeStrings = new string[parts.Length - 2];
        Array.Copy(parts, 2, terrainTypeStrings, 0, terrainTypeStrings.Length);
        var terrainTypes = new List<TerrainType>();
        Array.ForEach(terrainTypeStrings, (terrainTypeName) =>
        {
            var terrainType = allTerrainTypes.Find(tt => tt.ININame == terrainTypeName);
            if (terrainType != null)
                terrainTypes.Add(terrainType);
        });

        if (terrainTypes.Count == 0)
            return null;

        return new TerrainGeneratorTerrainTypeGroup(terrainTypes, openChance, overlapChance);
    }
}

public class TerrainGeneratorTileGroup
{
    private const string CommaReplacement = "{comma}";

    public TerrainGeneratorTileGroup(TileSet tileSet, List<int> tileIndicesInSet, double openChance, double overlapChance)
    {
        TileSet = tileSet ?? throw new ArgumentNullException(nameof(tileSet));
        TileIndicesInSet = tileIndicesInSet;
        OpenChance = openChance;
        OverlapChance = overlapChance;
    }

    public TileSet TileSet { get; }
    public List<int> TileIndicesInSet { get; }
    public double OpenChance { get; }
    public double OverlapChance { get; }

    public string GetConfigString()
    {
        string config = $"{OpenChance},{OverlapChance},{TileSet.SetName.Replace(",", CommaReplacement)}";
        if (TileIndicesInSet != null && TileIndicesInSet.Count > 0)
        {
            config += "," + string.Join(",", TileIndicesInSet);
        }

        return config;
    }

    public static TerrainGeneratorTileGroup FromConfigString(List<TileSet> allTileSets, string config)
    {
        string[] parts = config.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length < 3)
            return null;

        double openChance = Conversions.DoubleFromString(parts[0], 0.0);
        double overlapChance = Conversions.DoubleFromString(parts[1], 0.0);

        string tileSetName = parts[2];
        // Hack to support comma in tileset name, YR unfortunately has one in an important LAT
        // and unlike objects, tilesets have no ININame that we could use instead
        tileSetName = parts[2].Replace(CommaReplacement, ",");

        var tileSet = allTileSets.Find(ts => ts.AllowToPlace && ts.LoadedTileCount > 0 && ts.SetName == tileSetName);
        if (tileSet == null)
            return null;

        List<int> tileIndices = null;
        if (parts.Length > 3)
        {
            tileIndices = new List<int>();

            for (int i = 3; i < parts.Length; i++)
            {
                tileIndices.Add(Conversions.IntFromString(parts[i], 0));
            }
        }

        return new TerrainGeneratorTileGroup(tileSet, tileIndices, openChance, overlapChance);
    }
}

public class TerrainGeneratorOverlayGroup
{
    public TerrainGeneratorOverlayGroup(OverlayType overlayType, List<int> frameIndices, double openChance, double overlapChance)
    {
        OverlayType = overlayType;
        FrameIndices = frameIndices;
        OpenChance = openChance;
        OverlapChance = overlapChance;
    }

    public OverlayType OverlayType { get; }
    public List<int> FrameIndices { get; }
    public double OpenChance { get; }
    public double OverlapChance { get; }

    public string GetConfigString()
    {
        string config = $"{OpenChance},{OverlapChance},{OverlayType.ININame}";
        if (FrameIndices != null && FrameIndices.Count > 0)
        {
            config += "," + string.Join(",", FrameIndices);
        }

        return config;
    }

    public static TerrainGeneratorOverlayGroup FromConfigString(List<OverlayType> allOverlayTypes, string config)
    {
        string[] parts = config.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length < 3)
            return null;

        double openChance = Conversions.DoubleFromString(parts[0], 0.0);
        double overlapChance = Conversions.DoubleFromString(parts[1], 0.0);
        var overlayType = allOverlayTypes.Find(ot => ot.ININame == parts[2]);
        if (overlayType == null)
            return null;

        List<int> frameIndices = null;
        if (parts.Length > 3)
        {
            frameIndices = new List<int>();

            for (int i = 3; i < parts.Length; i++)
            {
                frameIndices.Add(Conversions.IntFromString(parts[i], 0));
            }
        }

        return new TerrainGeneratorOverlayGroup(overlayType, frameIndices, openChance, overlapChance);
    }
}

public class TerrainGeneratorSmudgeGroup
{
    public TerrainGeneratorSmudgeGroup(List<SmudgeType> smudgeTypes, double openChance, double overlapChance)
    {
        SmudgeTypes = smudgeTypes;
        OpenChance = openChance;
        OverlapChance = overlapChance;
    }

    public List<SmudgeType> SmudgeTypes { get; }
    public double OpenChance { get; }
    public double OverlapChance { get; }

    public string GetConfigString()
    {
        return $"{OpenChance},{OverlapChance}," + string.Join(",", SmudgeTypes.Select(tt => tt.ININame));
    }

    public static TerrainGeneratorSmudgeGroup FromConfigString(List<SmudgeType> allSmudgeTypes, string config)
    {
        string[] parts = config.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3)
            return null;

        double openChance = Conversions.DoubleFromString(parts[0], 0.0);
        double overlapChance = Conversions.DoubleFromString(parts[1], 0.0);

        string[] smudgeTypeStrings = new string[parts.Length - 2];
        Array.Copy(parts, 2, smudgeTypeStrings, 0, smudgeTypeStrings.Length);
        var smudgeTypes = new List<SmudgeType>();
        Array.ForEach(smudgeTypeStrings, (smudgeTypeName) =>
        {
            var smudgeType = allSmudgeTypes.Find(st => st.ININame == smudgeTypeName);
            if (smudgeType != null)
                smudgeTypes.Add(smudgeType);
        });

        if (smudgeTypes.Count == 0)
            return null;

        return new TerrainGeneratorSmudgeGroup(smudgeTypes, openChance, overlapChance);
    }
}

public class TerrainGenerationMutation : Mutation
{
    public TerrainGenerationMutation(IMutationTarget mutationTarget, List<Point2D> cells, TerrainGeneratorConfiguration configuration)
        : this(mutationTarget, cells, configuration, mutationTarget.AutoLATEnabled)
    {
    }

    public TerrainGenerationMutation(
        IMutationTarget mutationTarget,
        List<Point2D> cells,
        TerrainGeneratorConfiguration configuration,
        bool autoLATEnabled)
        : base(mutationTarget)
    {
        seed = DateTime.Now.Millisecond;
        this.cells = cells;
        this.terrainGeneratorConfiguration = configuration;
        this.autoLATEnabled = autoLATEnabled;
    }

    /// <summary>
    /// Snapshots a freehand selection so later strokes cannot affect undo or redo.
    /// Unlike rectangular generation, all footprints must fit inside the selection.
    /// </summary>
    public TerrainGenerationMutation(IMutationTarget mutationTarget, PaintedArea area, TerrainGeneratorConfiguration configuration, int seed,
        MapMirroring mirroring = null)
        : this(mutationTarget, area.Cells.OrderBy(cell => cell.Y).ThenBy(cell => cell.X).ToList(), configuration)
    {
        Point2D pivot = mirroring?.GetDoubledMirroringPoint(Map.Size) ?? default;
        paintedCellSeeds = new Dictionary<Point2D, int>(cells.Count);
        foreach (Point2D cell in cells)
        {
            Point2D source = mirroring?.GetFirstCell(cell, pivot) ?? cell;
            paintedCellSeeds.Add(cell, HashCode.Combine(seed, source.X, source.Y));
        }
    }

    private readonly int seed;
    private readonly Dictionary<Point2D, int> paintedCellSeeds;
    private readonly List<Point2D> cells;
    private readonly TerrainGeneratorConfiguration terrainGeneratorConfiguration;
    private readonly bool autoLATEnabled;

    private readonly HashSet<Point2D> occupiedCells = new HashSet<Point2D>();

    private List<OriginalCellTerrainData> undoData;
    private HashSet<Point2D> undoDataCellCoords;
    private HashSet<Point2D> terrainCellWriteCoords;
    private readonly TerrainObjectPlacement terrainObjectPlacement = new TerrainObjectPlacement();
    private List<Point2D> placedOverlayCellCoords;
    private List<Point2D> placedSmudgeCellCoords;

    private bool wasPerformedWithAutoLatOn;

    public IReadOnlyCollection<Point2D> AffectedTerrainCells => undoDataCellCoords;
    public int TerrainCellWriteCount => terrainCellWriteCoords?.Count ?? 0;
    public int PlacedTerrainObjectCount => terrainObjectPlacement.Count;
    public int PlacedOverlayCount => placedOverlayCellCoords?.Count ?? 0;
    public int PlacedSmudgeCount => placedSmudgeCellCoords?.Count ?? 0;
    public bool AutoLATApplied => wasPerformedWithAutoLatOn;

    public override string GetDisplayString()
    {
        return string.Format(Translate(this, "DisplayString", 
            "Generate Terrain over {0} cells"), cells.Count);
    }

    public override void Perform()
    {
        Generate();
    }

    public override void Undo()
    {
        for (int i = undoData.Count - 1; i >= 0; i--)
        {
            OriginalCellTerrainData originalTerrainData = undoData[i];
            var mapCell = MutationTarget.Map.GetTile(originalTerrainData.CellCoords);
            mapCell.ChangeTileIndex(originalTerrainData.TileIndex, originalTerrainData.SubTileIndex);
            mapCell.Level = originalTerrainData.HeightLevel;
        }

        foreach (var cellCoords in placedOverlayCellCoords)
        {
            var mapCell = MutationTarget.Map.GetTile(cellCoords);
            mapCell.Overlay = null;
        }

        terrainObjectPlacement.Undo(Map);

        foreach (var cellCoords in placedSmudgeCellCoords)
        {
            var mapCell = MutationTarget.Map.GetTile(cellCoords);
            mapCell.Smudge = null;
        }

        MutationTarget.InvalidateMap();

        occupiedCells.Clear();
    }

    public void Generate()
    {
        var random = new Random(seed);

        undoData = new List<OriginalCellTerrainData>();
        undoDataCellCoords = new HashSet<Point2D>();
        terrainCellWriteCoords = new HashSet<Point2D>();
        placedOverlayCellCoords = new List<Point2D>();
        placedSmudgeCellCoords = new List<Point2D>();
        wasPerformedWithAutoLatOn = false;

        var terrainTypeGroups = terrainGeneratorConfiguration.TerrainTypeGroups;
        var tileGroups = terrainGeneratorConfiguration.TileGroups;
        var overlayGroups = terrainGeneratorConfiguration.OverlayGroups;
        var smudgeGroups = terrainGeneratorConfiguration.SmudgeGroups;

        // Adding a stroke should not reroll the previous one. Give each painted cell
        // independent rolls per group, shared by mirrored copies of that cell.
        int groupIndex = 0;

        double NextChance(Point2D cell) => paintedCellSeeds == null ? random.NextDouble() :
            (uint)HashCode.Combine(paintedCellSeeds[cell], groupIndex, 0) / (uint.MaxValue + 1.0);

        int NextIndex(Point2D cell, int count) => paintedCellSeeds == null ? random.Next(count) :
            (int)((uint)HashCode.Combine(paintedCellSeeds[cell], groupIndex, 1) % (uint)count);

        // Place terrain objects
        foreach (var terrainTypeGroup in terrainTypeGroups)
        {
            groupIndex++;
            if (terrainTypeGroup.TerrainTypes.Count == 0)
                continue;

            foreach (Point2D cellCoords in cells)
            {
                // A preview can clear the cached image. Road detection must agree on subsequent runs.
                var cell = Map.GetTile(cellCoords);
                var ground = Map.TheaterInstance.GetTile(cell.TileIndex).GetSubTile(cell.SubTileIndex);
                if (ground.TmpImage.TerrainType == Helpers.LandTypeToInt(LandType.Road))
                    continue;

                bool isOccupied = occupiedCells.Contains(cellCoords);
                double chance = isOccupied ? terrainTypeGroup.OverlapChance : terrainTypeGroup.OpenChance;

                if (NextChance(cellCoords) < chance)
                {
                    int index = NextIndex(cellCoords, terrainTypeGroup.TerrainTypes.Count);
                    var terrainType = terrainTypeGroup.TerrainTypes[index];
                    if (AllowTreeGroupOnCell(cellCoords, terrainType))
                        PlaceTreeGroupOnCell(cellCoords, terrainType);
                }
            }
        }

        // Place terrain
        foreach (var regularTileGroup in tileGroups)
        {
            groupIndex++;

            bool useSelectedTiles = regularTileGroup.TileIndicesInSet is { Count: > 0 };
            int tileCount = useSelectedTiles ? regularTileGroup.TileIndicesInSet.Count : regularTileGroup.TileSet.TilesInSet;
            if (tileCount == 0)
                continue;

            foreach (Point2D cellCoords in cells)
            {
                int indexInSet = NextIndex(cellCoords, tileCount);
                if (useSelectedTiles)
                    indexInSet = regularTileGroup.TileIndicesInSet[indexInSet];

                int totalIndex = regularTileGroup.TileSet.StartTileIndex + indexInSet;
                var tile = MutationTarget.Map.TheaterInstance.GetTile(totalIndex);

                double chance = regularTileGroup.OpenChance;
                if (IsPlacingTileOnOccupiedArea(cellCoords, tile))
                    chance = regularTileGroup.OverlapChance;

                if (NextChance(cellCoords) < chance)
                {
                    if (!AllowPlacingTileOnCell(cellCoords, tile))
                        continue;

                    PlaceTerrainTileAt(tile, cellCoords);
                }
            }
        }

        // Place overlay
        foreach (var overlayGroup in overlayGroups)
        {
            groupIndex++;

            bool useSelectedFrames = overlayGroup.FrameIndices is { Count: > 0 };
            int frameCount = useSelectedFrames ? overlayGroup.FrameIndices.Count : Map.TheaterInstance.GetOverlayFrameCount(overlayGroup.OverlayType);
            if (frameCount == 0)
                continue;

            foreach (Point2D cellCoords in cells)
            {
                double chance = overlayGroup.OpenChance;

                var cell = MutationTarget.Map.GetTile(cellCoords);
                ITileImage tile = MutationTarget.Map.TheaterInstance.GetTile(cell.TileIndex);
                ISubTileImage subTile = tile.GetSubTile(cell.SubTileIndex);

                if (overlayGroup.OverlayType.WaterBound)
                {
                    if (!Helpers.IsLandTypeWater(subTile.TmpImage.TerrainType))
                        continue;
                }
                else if (Helpers.IsLandTypeImpassable(subTile.TmpImage.TerrainType, true))
                {
                    continue;
                }

                if (cell.TerrainObject != null)
                {
                    if (cell.TerrainObject.TerrainType.SpawnsTiberium && overlayGroup.OverlayType.Tiberium)
                        continue;

                    chance = overlayGroup.OverlapChance;
                }

                if (cell.Overlay != null && cell.Overlay.OverlayType != null)
                    continue;

                if (NextChance(cellCoords) < chance)
                {
                    int frameIndex = NextIndex(cellCoords, frameCount);
                    if (useSelectedFrames)
                        frameIndex = overlayGroup.FrameIndices[frameIndex];

                    placedOverlayCellCoords.Add(cellCoords);
                    cell.Overlay = new Overlay()
                    {
                        OverlayType = overlayGroup.OverlayType,
                        FrameIndex = frameIndex,
                        Position = cellCoords
                    };
                }
            }
        }

        // Place smudges
        foreach (var smudgeGroup in smudgeGroups)
        {
            groupIndex++;
            if (smudgeGroup.SmudgeTypes.Count == 0)
                continue;

            foreach (Point2D cellCoords in cells)
            {
                bool isOccupied = occupiedCells.Contains(cellCoords);
                double chance = isOccupied ? smudgeGroup.OverlapChance : smudgeGroup.OpenChance;

                if (NextChance(cellCoords) < chance)
                {
                    int index = NextIndex(cellCoords, smudgeGroup.SmudgeTypes.Count);
                    var smudgeType = smudgeGroup.SmudgeTypes[index];
                    var mapCell = MutationTarget.Map.GetTile(cellCoords);
                    if (mapCell.Smudge != null || !SmudgeFits(cellCoords, smudgeType))
                        continue;

                    mapCell.Smudge = new Smudge() { SmudgeType = smudgeType, Position = cellCoords };
                    placedSmudgeCellCoords.Add(cellCoords);
                }
            }
        }

        // Apply auto-LAT
        if (autoLATEnabled)
        {
            ApplyAutoLATOnArea();
            wasPerformedWithAutoLatOn = true;
        }

        MutationTarget.InvalidateMap();
    }

    private bool SmudgeFits(Point2D cell, SmudgeType smudge)
    {
        if (paintedCellSeeds == null)
            return true;

        for (int y = 0; y < smudge.Height; y++)
        {
            for (int x = 0; x < smudge.Width; x++)
            {
                if (!paintedCellSeeds.ContainsKey(cell + new Point2D(x, y)))
                    return false;
            }
        }

        return true;
    }

    private void ApplyAutoLATOnArea()
    {
        var latTileSet = terrainGeneratorConfiguration.TileGroups.Select(tg => tg.TileSet)
            .FirstOrDefault(ts => Map.TheaterInstance.Theater.LATGrounds.Exists(lg => lg.GroundTileSet == ts));

        if (paintedCellSeeds != null)
        {
            ApplyAutoLATForCells(latTileSet?.Index ?? -1, terrainCellWriteCoords, AddCellToUndoData);
            return;
        }

        int minY = cells.Select(p => p.Y).Aggregate((y1, y2) => Math.Min(y1, y2));
        int maxY = cells.Select(p => p.Y).Aggregate((y1, y2) => Math.Max(y1, y2));
        int minX = cells.Select(p => p.X).Aggregate((x1, x2) => Math.Min(x1, x2));
        int maxX = cells.Select(p => p.X).Aggregate((x1, x2) => Math.Max(x1, x2));

        minY--;
        maxY++;
        minX--;
        maxX++;

        if (latTileSet != null)
        {
            ApplyAutoLATForTileSetPlacement(latTileSet.Index, minX, minY, maxX, maxY, AddCellToUndoData);
        }
        else
        {
            ApplyGenericAutoLAT(minX, minY, maxX, maxY, AddCellToUndoData);
        }
    }

    private void AddCellToUndoData(Point2D cellCoords)
    {
        if (!undoDataCellCoords.Add(cellCoords))
            return;

        var mapTile = Map.GetTileOrFail(cellCoords);

        undoData.Add(new OriginalCellTerrainData(cellCoords, mapTile.TileIndex, mapTile.SubTileIndex, mapTile.Level));
    }

    private void PlaceTerrainTileAt(ITileImage tile, Point2D cellCoords)
    {
        for (int i = 0; i < tile.SubTileCount; i++)
        {
            var subTile = tile.GetSubTile(i);
            if (subTile == null)
                continue;

            Point2D offset = tile.GetSubTileCoordOffset(i).Value;

            var mapTile = MutationTarget.Map.GetTile(cellCoords + offset);
            if (mapTile == null)
                continue;

            AddCellToUndoData(cellCoords + offset);
            terrainCellWriteCoords.Add(cellCoords + offset);

            mapTile.TileImage = null;
            mapTile.TileIndex = tile.TileID;
            mapTile.SubTileIndex = (byte)i;
        }
    }

    private bool AllowPlacingTileOnCell(Point2D cellCoords, ITileImage tile)
    {
        for (int i = 0; i < tile.SubTileCount; i++)
        {
            var subTile = tile.GetSubTile(i);
            if (subTile == null)
                continue;

            Point2D offset = tile.GetSubTileCoordOffset(i).Value;

            var mapTile = MutationTarget.Map.GetTile(cellCoords + offset);

            if (mapTile == null || (paintedCellSeeds != null && !paintedCellSeeds.ContainsKey(cellCoords + offset)))
                return false;

            var tileSetId = MutationTarget.Map.TheaterInstance.GetTileSetId(mapTile.TileIndex);
            bool isBase = MutationTarget.Map.TheaterInstance.Theater.LATGrounds.Exists(latg => latg.BaseTileSet != null && latg.BaseTileSet.Index == tileSetId);

            if (!mapTile.IsClearGround() && !isBase)
                return false;

            if (mapTile.HasTiberium() && Helpers.IsLandTypeImpassable(subTile.TmpImage.TerrainType, true))
                return false;
        }

        return true;
    }

    private bool IsPlacingTileOnOccupiedArea(Point2D cellCoords, ITileImage tile)
    {
        for (int i = 0; i < tile.SubTileCount; i++)
        {
            var subTile = tile.GetSubTile(i);
            if (subTile == null)
                continue;

            Point2D offset = tile.GetSubTileCoordOffset(i).Value;

            if (occupiedCells.Contains(cellCoords + offset))
                return true;
        }

        return false;
    }

    private bool AllowTreeGroupOnCell(Point2D cellCoords, TerrainType treeGroup)
    {
        var cell = MutationTarget.Map.GetTile(cellCoords);
        if (cell == null)
            return false;

        if (cell.TerrainObject != null)
            return false;

        ITileImage tile = MutationTarget.Map.TheaterInstance.GetTile(cell.TileIndex);
        ISubTileImage subTile = tile.GetSubTile(cell.SubTileIndex);
        if (Helpers.IsLandTypeImpassable(subTile.TmpImage.TerrainType, true))
            return false;

        if (treeGroup.ImpassableCells == null)
            return !occupiedCells.Contains(cellCoords);

        foreach (var offset in treeGroup.ImpassableCells)
        {
            var otherCellCoords = cellCoords + offset;
            if (paintedCellSeeds != null && !paintedCellSeeds.ContainsKey(otherCellCoords))
                return false;

            var otherCell = MutationTarget.Map.GetTile(otherCellCoords);
            if (otherCell == null)
                continue;

            tile = MutationTarget.Map.TheaterInstance.GetTile(otherCell.TileIndex);
            subTile = tile.GetSubTile(otherCell.SubTileIndex);
            if (subTile.TmpImage.TerrainType != 0x0)
                return false;

            if (otherCell.TerrainObject != null)
                return false;

            if (treeGroup.ImpassableCells != null && occupiedCells.Contains(otherCellCoords))
                return false;
        }

        return true;
    }

    private void PlaceTreeGroupOnCell(Point2D cellCoords, TerrainType treeGroup)
    {
        terrainObjectPlacement.Place(Map, treeGroup, cellCoords);

        if (treeGroup.ImpassableCells != null)
        {
            foreach (var offset in treeGroup.ImpassableCells)
                occupiedCells.Add(cellCoords + offset);
        }
        else
        {
            occupiedCells.Add(cellCoords);
        }
    }
}
