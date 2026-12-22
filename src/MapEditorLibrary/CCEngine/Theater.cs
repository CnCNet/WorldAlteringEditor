using Rampastring.Tools;
using MapEditorLibrary.Models;
using MapEditorLibrary.Extensions;
using MapEditorLibrary.Misc;
using System.Globalization;

namespace MapEditorLibrary.CCEngine;

public class LATGround
{
    public LATGround(string displayName, TileSet groundTileSet, TileSet transitionTileSet, TileSet baseTileSet, IEnumerable<int> connectToTileSetIndices)
    {
        DisplayName = displayName;
        GroundTileSet = groundTileSet;
        TransitionTileSet = transitionTileSet;
        BaseTileSet = baseTileSet;

        if (connectToTileSetIndices != null)
            ConnectToTileSetIndices.AddRange(connectToTileSetIndices);
    }

    public string DisplayName { get; }
    public TileSet GroundTileSet { get; }
    public TileSet TransitionTileSet { get; }
    public TileSet BaseTileSet { get; }
    public List<int> ConnectToTileSetIndices = new List<int>();
}

/// <summary>
/// A ground type and the ramp tiles that slope it.
/// </summary>
public class GroundRampSet
{
    public GroundRampSet(TileSet groundTileSet, TileSet rampTileSet)
    {
        GroundTileSet = groundTileSet;
        RampTileSet = rampTileSet;
    }

    public TileSet GroundTileSet { get; }
    public TileSet RampTileSet { get; }
}

public class TheaterIceTileSets
{
    public TheaterIceTileSets(Theater theater, IniFile theaterIni)
    {
        int ice1SetId = theaterIni.GetIntValue("General", "Ice1Set", -1);
        int ice2SetId = theaterIni.GetIntValue("General", "Ice2Set", -1);
        int ice3SetId = theaterIni.GetIntValue("General", "Ice3Set", -1);
        int iceShoreSetId = theaterIni.GetIntValue("General", "IceShoreSet", -1);

        Ice1Set = theater.TryGetTileSetById(ice1SetId);
        Ice2Set = theater.TryGetTileSetById(ice2SetId);
        Ice3Set = theater.TryGetTileSetById(ice3SetId);
        IceShoreSet = theater.TryGetTileSetById(iceShoreSetId);
    }

    public TileSet Ice1Set { get; private set; }
    public TileSet Ice2Set { get; private set; }
    public TileSet Ice3Set { get; private set; }
    public TileSet IceShoreSet { get; private set; }
}

public class Theater : INIDefineable
{
    private const string GENERAL_SECTION = "General";

    public Theater(string name)
    {
        UIName = name;
    }

    public string UIName { get; }
    public string ConfigINIPath { get; set; }
    public List<string> ContentMIXName { get; set; }
    public List<string> OptionalContentMIXName { get; set; }
    public string TerrainPaletteName { get; set; }
    public string UnitPaletteName { get; set; }
    public string TiberiumPaletteName { get; set; }
    public string FileExtension { get; set; }
    public string FallbackTileFileExtension { get; set; }
    public char NewTheaterBuildingLetter { get; set; }

    public List<string> RoughConnectToTileSets { get; set; }
    public List<string> SandConnectToTileSets { get; set; }
    public List<string> PaveConnectToTileSets { get; set; }
    public List<string> GreenConnectToTileSets { get; set; }

    private readonly List<(string GroundTileSetIndex, string RampTileSetIndex)> morphableGroundValues = new();

    public TheaterIceTileSets IceTileSetInfo { get; private set; }

    public List<TileSet> TileSets = new List<TileSet>();
    public List<LATGround> LATGrounds = new List<LATGround>();
    public TileSet RampTileSet { get; set; }

    /// <summary>
    /// The ground types that have ramps. The first one is always clear ground.
    /// </summary>
    public List<GroundRampSet> GroundRampSets = new List<GroundRampSet>();

    public TileSet BridgeTileSet { get; set; }
    public TileSet TrainBridgeTileSet { get; set; }
    public TileSet WoodBridgeTileSet { get; set; }

    // Tile graphics and absolute tile indices are only available once the theater has loaded.
    public List<string> TerrainBrushConfigs { get; } = new List<string>();

    public override void ReadPropertiesFromIniSection(IniSection iniSection)
    {
        base.ReadPropertiesFromIniSection(iniSection);

        TerrainBrushConfigs.Clear();
        for (int i = 0; ; i++)
        {
            string key = "TerrainBrush" + i.ToString(CultureInfo.InvariantCulture);
            if (!iniSection.KeyExists(key))
                break;

            TerrainBrushConfigs.Add(iniSection.GetStringValue(key, string.Empty));
        }

        // Ground types that have their own ramps, in addition to clear ground
        morphableGroundValues.Clear();
        for (int i = 1; iniSection.KeyExists($"MorphableGround{i}Tile"); i++)
        {
            morphableGroundValues.Add((iniSection.GetStringValue($"MorphableGround{i}Tile", string.Empty),
                iniSection.GetStringValue($"MorphableGround{i}Ramps", string.Empty)));
        }
    }

    public TileSet FindTileSet(string tileSetName) => TileSets.Find(ts => ts.SetName == tileSetName);

    public void ReadConfigINI(string baseDirectoryPath, CCFileManager ccFileManager)
    {
        TileSets.Clear();

        IniFileEx theaterIni = IniFileEx.FromPathOrMix(ConfigINIPath, baseDirectoryPath, ccFileManager);

        if (!theaterIni.SectionExists(GENERAL_SECTION))
        {
            throw new FileNotFoundException("Theater config INI not found or invalid: " + ConfigINIPath);
        }

        int i;

        for (i = 0; i < 10000; i++)
        {
            IniSection tileSetSection = theaterIni.GetSection($"TileSet{i:D4}");

            if (tileSetSection == null)
                break;

            TileSet tileSet = new TileSet(i);
            tileSet.Read(tileSetSection);
            TileSets.Add(tileSet);
        }

        IceTileSetInfo = new TheaterIceTileSets(this, theaterIni);

        i = 1;
        while (true)
        {
            if (!InitLATGround(theaterIni, $"Ground{i}Tile", $"Ground{i}Lat", $"Ground{i}Base", $"Ground{i}Name", $"Ground{i}ConnectTo", null))
                break;

            i++;
        }

        // DTA
        InitLATGround(theaterIni, "PvmntTile", "ClearToPvmntLat", null, null, null, "Pavement");

        // TS terrain
        InitLATGround(theaterIni, "RoughTile", "ClearToRoughLat", null, null, "RoughConnectTo", "Rough", RoughConnectToTileSets);
        InitLATGround(theaterIni, "SandTile", "ClearToSandLat", null, null, "SandConnectTo", "Sand", SandConnectToTileSets);
        InitLATGround(theaterIni, "PaveTile", "ClearToPaveLat", null, null, "PaveConnectTo", "Pavement", PaveConnectToTileSets);
        InitLATGround(theaterIni, "GreenTile", "ClearToGreenLat", null, null, "GreenConnectTo", "Green", GreenConnectToTileSets);
        InitLATGround(theaterIni, "CrystalTile", "ClearToCrystalLat", null, null, null, "Crystal");
        InitLATGround(theaterIni, "BlueMoldTile", "ClearToBlueMoldLat", null, null, null, "Blue Mold");

        RampTileSet = GetTileSetFromKey(theaterIni, "RampBase", false);
        BridgeTileSet = GetTileSetFromKey(theaterIni, "BridgeSet", false);
        TrainBridgeTileSet = GetTileSetFromKey(theaterIni, "TrainBridgeSet", true); // Unfortunately, YR terrain expansion was dumb and removed this key
        WoodBridgeTileSet = GetTileSetFromKey(theaterIni, "WoodBridgeSet", true); // Wood bridges are optional as they do not exist in TS

        InitGroundRampSets();
    }

    private void InitGroundRampSets()
    {
        GroundRampSets.Clear();
        GroundRampSets.Add(new GroundRampSet(TileSets[0], RampTileSet));

        for (int i = 0; i < morphableGroundValues.Count; i++)
        {
            int number = i + 1;
            TileSet groundTileSet = GetMorphableGroundTileSet($"MorphableGround{number}Tile", morphableGroundValues[i].GroundTileSetIndex);
            TileSet rampTileSet = GetMorphableGroundTileSet($"MorphableGround{number}Ramps", morphableGroundValues[i].RampTileSetIndex);

            if (rampTileSet.TilesInSet < RampTileSet.TilesInSet)
                throw new INIConfigException($"Tile set {rampTileSet.Index} of MorphableGround{number}Ramps= for theater {UIName} has fewer tiles than the RampBase tile set.");

            // The original theater INIs don't mark all of these as morphable
            groundTileSet.Morphable = true;
            rampTileSet.Morphable = true;

            GroundRampSets.Add(new GroundRampSet(groundTileSet, rampTileSet));
        }
    }

    private TileSet GetMorphableGroundTileSet(string key, string tileSetIndex)
    {
        int index = Conversions.IntFromString(tileSetIndex, -1);
        if (index < 0 || index >= TileSets.Count)
            throw new INIConfigException($"Invalid tile set index \"{tileSetIndex}\" in {key}= for theater {UIName}.");

        return TileSets[index];
    }

    /// <summary>
    /// Returns the ground ramp set that a tile set belongs to, or the one of clear ground if it belongs to none.
    /// </summary>
    public GroundRampSet GetGroundRampSet(int tileSetIndex)
    {
        return GroundRampSets.Find(grs => grs.GroundTileSet.Index == tileSetIndex || grs.RampTileSet.Index == tileSetIndex) ?? GroundRampSets[0];
    }

    public bool IsRampTile(int tileIndex) => GroundRampSets.Exists(grs => grs.RampTileSet.ContainsTile(tileIndex));

    private TileSet GetTileSetFromKey(IniFile theaterIni, string key, bool optional)
    {
        int index = theaterIni.GetIntValue("General", key, -1);

        if (index < 0 || index >= TileSets.Count)
        {
            if (optional)
                return null;

            throw new INIConfigException($"Invalid value specified for {key}= in the theater configuration file!");
        }

        return TileSets[index];
    }

    public TileSet TryGetTileSetById(int id)
    {
        if (id < 0 || id >= TileSets.Count)
            return null;

        return TileSets[id];
    }

    private bool InitLATGround(IniFile theaterIni, string tileSetKey, string transitionTileSetKey, string baseTileSetKey, string nameKey, string connectToKey, string defaultName, IEnumerable<string> connectedTileSetIndices = null)
    {
        int groundTileSetIndex = theaterIni.GetIntValue(GENERAL_SECTION, tileSetKey, -1);
        int transitionTileSetIndex = theaterIni.GetIntValue(GENERAL_SECTION, transitionTileSetKey, -1);

        int baseTileSetIndex = -1;
        if (!string.IsNullOrEmpty(baseTileSetKey))
            baseTileSetIndex = theaterIni.GetIntValue(GENERAL_SECTION, baseTileSetKey, -1);

        if (groundTileSetIndex < 0 || transitionTileSetIndex < 0)
            return false;

        if (groundTileSetIndex >= TileSets.Count || transitionTileSetIndex >= TileSets.Count)
            return false;

        string displayName = defaultName;
        if (!string.IsNullOrEmpty(nameKey))
            displayName = theaterIni.GetStringValue(GENERAL_SECTION, nameKey, displayName);

        if (displayName == null)
        {
            string groundTileSetName = TileSets[groundTileSetIndex].SetName;
            displayName = groundTileSetName.Substring(0, Math.Min(groundTileSetName.Length, 4));
        }

        List<int> indices = new List<int>();

        if ((connectedTileSetIndices == null || !connectedTileSetIndices.Any()) && !string.IsNullOrEmpty(connectToKey))
            connectedTileSetIndices = theaterIni.GetStringValue(GENERAL_SECTION, connectToKey, string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries);

        if (connectedTileSetIndices != null)
        {
            foreach (string indexStr in  connectedTileSetIndices)
            {
                int index = Conversions.IntFromString(indexStr, -1);

                if (index != -1)
                    indices.Add(index);
            }
        }

        LATGrounds.Add(new LATGround(
            displayName,
            TileSets[groundTileSetIndex],
            TileSets[transitionTileSetIndex],
            baseTileSetIndex > -1 ? TileSets[baseTileSetIndex] : TileSets[0], indices));

        return true;
    }
}
