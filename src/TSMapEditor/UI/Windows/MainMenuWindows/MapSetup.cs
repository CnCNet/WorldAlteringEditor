using Rampastring.Tools;
using Rampastring.XNAUI;
using System;
using System.IO;
using TSMapEditor.Rendering;
using System.Collections.Generic;
using System.Linq;
using MapEditorLibrary;
using MapEditorLibrary.CCEngine;
using MapEditorLibrary.Initialization;
using MapEditorLibrary.GameMath;
using MapEditorLibrary.Models;
using MapEditorLibrary.CCEngine.TileData;
using MapEditorLibrary.Extensions;
using MapEditorLibrary.Misc;
using TSMapEditor.Settings;

namespace TSMapEditor.UI.Windows.MainMenuWindows;

/// <summary>
/// Owns temporary resources while initializing a map and loading its theater.
/// </summary>
public sealed class MapSetup : IDisposable
{
    private readonly List<string> mapLoadErrors = new List<string>();

    /// <summary>
    /// Tutorial lines for the session.
    /// The map takes ownership of the instance after setup succeeds.
    /// </summary>
    private TutorialLines pendingTutorialLines;
    private bool loadingFiles;
    private bool disposed;

    public Map LoadedMap { get; private set; }
    public CCFileManager FileManager { get; private set; }

    public IReadOnlyList<string> MapLoadErrors => mapLoadErrors;

    public void Dispose()
    {
        disposed = true;
        ReleaseTemporaryResources();
    }

    private void ReleaseTemporaryResources()
    {
        EndFileLoading();
        pendingTutorialLines?.ShutdownFSW();
        pendingTutorialLines = null;
    }

    private void EndFileLoading()
    {
        if (!loadingFiles)
            return;

        FileManager.EndMapLoading();
        loadingFiles = false;
    }

    /// <summary>
    /// Tries to load a map. If successful, returns null. If loading the map
    /// fails, returns an error message.
    /// </summary>
    /// <param name="gameDirectory">The path to the game directory.</param>
    /// <param name="createNew">Whether a new map should be created (instead of loading an existing map).</param>
    /// <param name="existingMapPath">The path to the existing map file to load, if loading an existing map. Can be null if creating a new map.</param>
    /// <param name="newMapParameters">The theater, size and starting level when creating a map.</param>
    /// <param name="windowManager">The XNAUI window manager.</param>
    /// <returns>Null if loading the map was successful, otherwise an error message.</returns>
    public string InitializeMap(string gameDirectory, bool createNew, string existingMapPath, CreateNewMapEventArgs newMapParameters, WindowManager windowManager = null)
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        ReleaseTemporaryResources();
        LoadedMap = null;
        mapLoadErrors.Clear();

        FileManager = new()
        {
            GameDirectory = gameDirectory,
            LogFileLoading = UserSettings.Instance.LogFileLoading
        };

        loadingFiles = true;
        FileManager.BeginMapLoading();
        FileManager.ReadConfig();

        var gameConfigIniFiles = new GameConfigINIFiles(gameDirectory, FileManager);

        // Search for tutorial lines from all directories specified in the file manager configuration
        string tutorialsPath = FileManager.FindFileFromDirectories(Constants.TutorialIniPath);
        if (tutorialsPath == null)
            tutorialsPath = Path.Combine(gameDirectory, Constants.TutorialIniPath);

        Action<Action> tutorialLinesModifyCallback = windowManager == null ? _ => { } : a => windowManager.AddCallback(a, null);
        pendingTutorialLines = new TutorialLines(tutorialsPath, tutorialLinesModifyCallback);
        var themes = new Themes(IniFileEx.FromPathOrMix(Constants.ThemeIniPath, gameDirectory, FileManager));
        var evaSpeeches = new EvaSpeeches(IniFileEx.FromPathOrMix(Constants.EvaIniPath, gameDirectory, FileManager));
        var sounds = new Sounds(IniFileEx.FromPathOrMix(Constants.SoundIniPath, gameDirectory, FileManager));

        Map map = new Map(FileManager);

        if (createNew)
        {
            if (newMapParameters == null)
                throw new NullReferenceException("Null new map parameters encountered when creating a new map!");

            map.InitNew(gameConfigIniFiles, newMapParameters.Theater, newMapParameters.MapSize, newMapParameters.StartingLevel);
        }
        else
        {
            try
            {
                IniFileEx mapIni = new(Path.Combine(gameDirectory, existingMapPath), FileManager);

                MapLoader.PreCheckMapIni(mapIni);

                map.LoadExisting(gameConfigIniFiles, mapIni);
            }
            catch (IniParseException ex)
            {
                return string.Format(Translate("MapSetup.InitializeMap.IniParseException", 
                    "The selected file does not appear to be a proper map file (INI file). Maybe it's corrupted?" +
                    Environment.NewLine + Environment.NewLine +
                    "Returned error: {0}"), ex.Message);
            }
            catch (MapLoadException ex)
            {
                return string.Format(Translate("MapSetup.InitializeMap.MapLoadException",
                    "Failed to load the selected map file." +
                    Environment.NewLine + Environment.NewLine +
                    "Returned error: {0}"), ex.Message);
            }
        }

        map.Rules.TutorialLines = pendingTutorialLines;
        map.Rules.Themes = themes;
        map.Rules.Speeches = evaSpeeches;
        map.Rules.Sounds = sounds;

        Console.WriteLine();
        Console.WriteLine("Map created.");

        LoadedMap = map;
        mapLoadErrors.AddRange(MapLoader.MapLoadErrors);

        return null;
    }

    private Theater InitTheater()
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        if (LoadedMap == null)
            throw new InvalidOperationException("Cannot load theater before a map has been initialized.");

        Theater theater = LoadedMap.EditorConfig.Theaters.Find(t => t.UIName.Equals(LoadedMap.TheaterName, StringComparison.InvariantCultureIgnoreCase));
        if (theater == null)
            throw new InvalidOperationException("Theater of map not found: " + LoadedMap.TheaterName);

        theater.ReadConfigINI(FileManager.GameDirectory, FileManager);

        foreach (string theaterMIXName in theater.ContentMIXName)
            FileManager.LoadRequiredMixFile(theaterMIXName);

        foreach (string theaterMIXName in theater.OptionalContentMIXName)
            FileManager.LoadOptionalMixFile(theaterMIXName);

        return theater;
    }

    private void FinishTheaterLoading(ITheater theater)
    {
        LoadedMap.TheaterInstance = theater;
        FillConnectedTileFoundations(theater);

        MapLoader.MapLoadErrors.Clear();
        MapLoader.MapLoadErrors.AddRange(mapLoadErrors);
        MapLoader.PostCheckMap(LoadedMap, theater);
        mapLoadErrors.Clear();
        mapLoadErrors.AddRange(MapLoader.MapLoadErrors);

        // Release the MIX files before initializing the editor UI.
        EndFileLoading();
    }

    /// <summary>
    /// Loads the theater graphics for the last-loaded map.
    /// </summary>
    /// <param name="windowManager">The window manager.</param>
    public void LoadTheaterGraphics(WindowManager windowManager)
    {
        Theater theater = InitTheater();
        var theaterGraphics = new TheaterGraphics(windowManager.GraphicsDevice, theater, FileManager, LoadedMap.Rules);
        FinishTheaterLoading(theaterGraphics);

        EditorGraphics editorGraphics = new EditorGraphics();

        LoadedMap.EditorConfig.PostTheaterInit(LoadedMap.Rules);

        var uiManager = new UIManager(windowManager, LoadedMap, theaterGraphics, editorGraphics);
        windowManager.AddAndInitializeControl(uiManager);
        pendingTutorialLines = null;

        const int margin = 60;
        string errorList = string.Join("\r\n\r\n", mapLoadErrors);
        int errorListHeight = (int)Renderer.GetTextDimensions(errorList, Constants.UIDefaultFont).Y;

        if (errorListHeight > windowManager.RenderResolutionY - margin)
        {
            EditorMessageBox.Show(windowManager, 
                Translate("MapSetup.ManyMapLoadErrors.Title", "Errors while loading map"),
                Translate("MapSetup.ManyMapLoadErrors.Description", "A massive number of errors was encountered while loading the map. See MapEditorLog.log for details."),
                MessageBoxButtons.OK);
        }
        else if (mapLoadErrors.Count > 0)
        {
            EditorMessageBox.Show(windowManager, 
                Translate("MapSetup.MapLoadErrors.Title", "Errors while loading map"),
                string.Format(Translate("MapSetup.MapLoadErrors.Description", 
                    "One or more errors were encountered while loading the map:" + Environment.NewLine + Environment.NewLine + "{0}"), errorList),
                MessageBoxButtons.OK);
        }
    }

    /// <summary>
    /// Loads theater data without forming GPU texture instances.
    /// </summary>
    public void LoadNonGraphicalTheater()
    {
        Theater theater = InitTheater();
        var theaterTileData = new TheaterTileData(theater, FileManager, LoadedMap.Rules);
        FinishTheaterLoading(theaterTileData);
        LoadedMap.EditorConfig.PostTheaterInit(LoadedMap.Rules);
        pendingTutorialLines = null;
    }

    /// <summary>
    /// Automatically fills the foundations of all connected tiles
    /// for which the foundation has not been specified in the config.
    /// </summary>
    private void FillConnectedTileFoundations(ITheater theaterTileInfo)
    {
        foreach (var connectedTileType in LoadedMap.EditorConfig.ConnectedTileTypes)
        {
            if (!connectedTileType.AllowedTheaters.Select(at => at.ToUpperInvariant()).Contains(LoadedMap.LoadedTheaterName.ToUpperInvariant()))
                continue;

            var tiles = connectedTileType.Tiles;
            tiles.RemoveAll(tile => tile.AllowedTheaters.Count > 0 &&
                !tile.AllowedTheaters.Contains(LoadedMap.LoadedTheaterName, StringComparer.OrdinalIgnoreCase));

            if (tiles.Count == 0)
                throw new INIConfigException($"Connected terrain type {connectedTileType.IniName} has 0 tiles!");

            foreach (var connectedTile in connectedTileType.Tiles)
            {
                TileSet tileSet = null;

                if (connectedTile.PossibleTileSetNames != null)
                {
                    for (int i = 0; i < connectedTile.PossibleTileSetNames.Count; i++)
                    {
                        tileSet = theaterTileInfo.Theater.TileSets.Find(ts => ts.SetName == connectedTile.PossibleTileSetNames[i] && ts.AllowToPlace);

                        if (tileSet != null)
                        {
                            Logger.Log($"TileSet resolved to {tileSet.SetName} (#{tileSet.Index}) for connected tile #{connectedTile.Index} of {connectedTileType.IniName}");
                            connectedTile.TileSetName = connectedTile.PossibleTileSetNames[i];
                            break;
                        }
                    }
                }

                if (tileSet == null)
                    tileSet = theaterTileInfo.Theater.TileSets.Find(ts => ts.SetName == connectedTile.TileSetName && ts.AllowToPlace);

                if (tileSet == null)
                {
                    string errorMessage = $"Unable to find TileSet \"{connectedTile.TileSetName}\" " +
                        $"for connected terrain type \"{connectedTileType.IniName}\", tile index {connectedTile.Index}";
#if DEBUG
                    throw new INIConfigException(errorMessage);
#else
                    Logger.Log("WARNING: " + errorMessage + ". Disabling the connected terrain type.");
                    connectedTileType.IsLegal = false;
                    break;
#endif
                }

                if (connectedTile.IndicesInTileSet.Count == 0)
                    continue;

                if (connectedTile.Foundation != null)
                    continue;

                connectedTile.Foundation = new HashSet<Point2D>();

                int firstTileIndexWithinSet = connectedTile.IndicesInTileSet[0];

                int totalFirstTileIndex = tileSet.StartTileIndex + firstTileIndexWithinSet;

                var tile = theaterTileInfo.GetTile(totalFirstTileIndex);

                for (int i = 0; i < tile.SubTileCount; i++)
                {
                    var subTile = tile.GetSubTile(i);
                    if (subTile == null)
                        continue;

                    var offset = tile.GetSubTileCoordOffset(i).Value;
                    connectedTile.Foundation.Add(offset);
                }
            }
        }

        ConnectedTileType.LinkTypes(LoadedMap.EditorConfig.ConnectedTileTypes, LoadedMap.LoadedTheaterName);
    }
}
