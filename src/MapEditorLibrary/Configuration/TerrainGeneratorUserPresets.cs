using MapEditorLibrary.Models;
using MapEditorLibrary.Mutations.Classes;
using Rampastring.Tools;
using System.Globalization;

namespace MapEditorLibrary.Configuration;

public class TerrainGeneratorUserPresets
{
    public TerrainGeneratorUserPresets(Map map)
    {
        this.map = map;
    }

    private readonly Map map;

    private const string ConfigFileName = "TerrainGeneratorUserPresets.ini";

    private readonly List<(TerrainGeneratorConfiguration Config, IniSection OriginalSection)> presets = new();

    public List<TerrainGeneratorConfiguration> GetConfigurationsForCurrentTheater()
        => presets.Select(p => p.Config).Where(c => c != null && c.Theater.Equals(map.LoadedTheaterName, StringComparison.OrdinalIgnoreCase)).ToList();

    private bool isDirty;

    public void Load()
    {
        string path = GetConfigFilePath();
        if (!File.Exists(path))
            return;

        var iniFile = new IniFile(path);
        int i = 0;
        while (true)
        {
            string sectionName = "Preset" + i.ToString(CultureInfo.InvariantCulture);
            var iniSection = iniFile.GetSection(sectionName);
            if (iniSection == null)
                break;

            var config = TerrainGeneratorConfiguration.FromConfigSection(iniSection, map.Rules, map.TheaterInstance.Theater, true);

            presets.Add((config, iniSection));
            if (config == null)
                Logger.Log($"Failed to load terrain generator config from user preset #{i}!");

            i++;
        }
    }

    public bool SaveIfDirty()
    {
        if (!isDirty)
            return true;

        return ForceSave();
    }

    public bool ForceSave()
    {
        string path = GetConfigFilePath();

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
        }
        catch (IOException ex)
        {
            Logger.Log("IOException while trying to create directories for terrain generator user presets file! Returned error: " + ex.Message);
            return false;
        }

        IniFile iniFile = new IniFile();

        for (int i = 0; i < presets.Count; i++)
        {
            string sectionName = "Preset" + i.ToString(CultureInfo.InvariantCulture);
            var (config, originalSection) = presets[i];
            iniFile.AddSection(originalSection?.Clone(sectionName) ?? config.GetIniConfigSection(sectionName));
        }

        try
        {
            iniFile.WriteIniFile(path);
        }
        catch (IOException ex)
        {
            Logger.Log("IOException while saving terrain generator presets! Returned error: " + ex.Message);
            return false;
        }

        isDirty = false;
        return true;
    }

    private int FindConfigIndex(string name) =>
        presets.FindIndex(p => p.Config != null && p.Config.Name == name && p.Config.Theater.Equals(map.LoadedTheaterName, StringComparison.OrdinalIgnoreCase));

    public void DeleteConfig(string name)
    {
        int index = FindConfigIndex(name);
        if (index > -1)
        {
            presets.RemoveAt(index);
            isDirty = true;
        }
    }

    public void AddConfig(TerrainGeneratorConfiguration configuration)
    {
        if (FindConfigIndex(configuration.Name) >= 0)
            throw new ArgumentException($"A configuration with the name {configuration.Name} already exists!");

        presets.Add((configuration, null));
        isDirty = true;
    }

    private string GetConfigFilePath() => Path.Combine(Path.GetDirectoryName(Environment.ProcessPath), Constants.UserDataFolder, ConfigFileName);
}
