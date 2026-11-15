/*
Generate Random Map for World-Altering Editor (Yuri's Revenge)
Ported from the tsclient script. Uses the loaded YR theater, rules and RMGMD.INI.
SPDX-License-Identifier: GPL-3.0-or-later

Includes material adapted from OpenTS's reconstruction of Tiberian Sun
(revision dbfbfbf), derived in part from Electronic Arts' Red Alert release.
Copyright 2026 ra2-decomp contributors (YR mapgen.cpp, revision eef08d2b).
Copyright 2025 Electronic Arts Inc.
Copyright 2026 OpenTS contributors.
Modified for World-Altering Editor. Adapted source files include mapgen.cpp,
map.cpp, random.cpp, and priority.h.

Source: https://github.com/OpenTS-Developers/TibSun/tree/dbfbfbf/code
License: https://github.com/OpenTS-Developers/TibSun/blob/dbfbfbf/LICENSE.md
Seed parity source: https://github.com/OpenTS-Developers/OpenTS/tree/42db31be0610/code
License: https://github.com/OpenTS-Developers/OpenTS/blob/42db31be0610/LICENSE.md
YR source: https://github.com/gibbo101/ra2-decomp/blob/eef08d2b/src/mapgen.cpp
License: https://github.com/gibbo101/ra2-decomp/blob/eef08d2b/COPYING.md
For the GNU GPL, version 3 or later, see the accompanying WAE LICENSE.txt.

ADDITIONAL TERMS per GNU GPL Section 7

No trademark or publicity rights are granted. This license does NOT give you
any right, title or interest in "Command & Conquer" or any other Electronic Arts
trademark. You may not distribute any modification of this program using any
Electronic Arts trademark or claim any affiliation or association with
Electronic Arts Inc. or its affiliates or their employees.

Any propagation or conveyance of this program must include this copyright
notice and these terms.

If you convey this program (or any modifications of it) and assume
contractual liability for the program to recipients of it, you agree to
indemnify Electronic Arts for any liability that those contractual
assumptions impose on Electronic Arts.

You may not misrepresent the origins of this program; modified versions of
the program must be marked as such and not identified as the original program.

This disclaimer supplements the one included in the General Public License.
TO THE FULLEST EXTENT PERMISSIBLE UNDER APPLICABLE LAW, THIS PROGRAM IS
PROVIDED TO YOU "AS IS," WITH ALL FAULTS, WITHOUT WARRANTY OF ANY KIND, AND
YOUR USE IS AT YOUR SOLE RISK. THE ENTIRE RISK OF SATISFACTORY QUALITY AND
PERFORMANCE RESIDES WITH YOU. ELECTRONIC ARTS DISCLAIMS ANY AND ALL EXPRESS,
IMPLIED OR STATUTORY WARRANTIES, INCLUDING IMPLIED WARRANTIES OF
MERCHANTABILITY, SATISFACTORY QUALITY, FITNESS FOR A PARTICULAR PURPOSE,
NONINFRINGEMENT OF THIRD PARTY RIGHTS, AND WARRANTIES (IF ANY) ARISING FROM A
COURSE OF DEALING, USAGE, OR TRADE PRACTICE. ELECTRONIC ARTS DOES NOT WARRANT
AGAINST INTERFERENCE WITH YOUR ENJOYMENT OF THE PROGRAM; THAT THE PROGRAM WILL
MEET YOUR REQUIREMENTS; THAT OPERATION OF THE PROGRAM WILL BE UNINTERRUPTED OR
ERROR-FREE, OR THAT THE PROGRAM WILL BE COMPATIBLE WITH THIRD PARTY SOFTWARE
OR THAT ANY ERRORS IN THE PROGRAM WILL BE CORRECTED. NO ORAL OR WRITTEN ADVICE
PROVIDED BY ELECTRONIC ARTS OR ANY AUTHORIZED REPRESENTATIVE SHALL CREATE A
WARRANTY. SOME JURISDICTIONS DO NOT ALLOW THE EXCLUSION OF OR LIMITATIONS ON
IMPLIED WARRANTIES OR THE LIMITATIONS ON THE APPLICABLE STATUTORY RIGHTS OF A
CONSUMER, SO SOME OR ALL OF THE ABOVE EXCLUSIONS AND LIMITATIONS MAY NOT APPLY
TO YOU.
*/

using System;
using System.Collections.Generic;
using System.Linq;
using MapEditorLibrary;
using MapEditorLibrary.CCEngine;
using MapEditorLibrary.CCEngine.TileData;
using MapEditorLibrary.Extensions;
using MapEditorLibrary.GameMath;
using MapEditorLibrary.Misc;
using MapEditorLibrary.Models;
using MapEditorLibrary.Mutations.Classes.HeightMutations;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Rampastring.Tools;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using TSMapEditor.Scripts;
using TSMapEditor.Settings;
using TSMapEditor.UI.Controls;
using TSMapEditor.UI.Windows;
using LandType = MapEditorLibrary.Models.Enums.LandType;
using TerrainOccupation = MapEditorLibrary.Models.Enums.TerrainOccupation;

namespace WAEScript
{
    public class GenerateRandomMapScript
    {
        public int ApiVersion => 2;
        public ScriptDependencies ScriptDependencies { get; set; }

        public void Perform()
        {
            string theater = ScriptDependencies.Map.LoadedTheaterName.ToUpperInvariant();
            if (!Constants.IsRA2YR || theater is not ("TEMPERATE" or "SNOW" or "DESERT" or "URBAN" or "NEWURBAN" or "LUNAR"))
            {
                EditorMessageBox.Show(ScriptDependencies.WindowManager, Text("Title", "Generate Random Map"),
                    Text("UnsupportedTheater.YR", "Open a Yuri's Revenge map with the original theater assets."),
                    MessageBoxButtons.OK);

                return;
            }

            var window = new GeneratorWindow(ScriptDependencies);
            ScriptDependencies.WindowController.RegisterWindow(window);
            window.Closed += (_, _) => ScriptDependencies.WindowController.UnregisterWindow(window);
            ScriptDependencies.WindowManager.AddCallback(() => window.Open());
        }

        private static string Text(string key, string value) => Translator.Translate("MapScripts.RandomMap." + key, value);

        internal enum MapType
        {
            Archipelago,
            Continent,
            TeamContinents,
            Inland,
            Mountainous
        }

        internal enum GemLayout
        {
            None,
            Central,
            Starting,
            Automatic
        }

        internal sealed record Settings(GemLayout Gems, int Time, int Width, int Height, int Players,
            int Cliffs, int Accessibility, int Hills, int Ore, int Fields, int Water, int Vegetation, int Cities, int Seed, MapType MapType)
        {
            public bool UsesIslands => MapType is MapType.Archipelago or MapType.Continent or MapType.TeamContinents;

            public GemLayout GetGemLayout()
            {
                if (Gems != GemLayout.Automatic)
                    return Gems;

                // MapSeedClass::Randomize sets ore to 20 times the resource preset (0..3).
                bool extreme = Ore >= 60;

                return MapType switch
                {
                    MapType.Archipelago => extreme ? GemLayout.Central : GemLayout.None,
                    MapType.TeamContinents => GemLayout.Central,
                    _ => extreme ? GemLayout.Starting : GemLayout.Central
                };
            }
        }

        private sealed class GeneratorWindow : INItializableWindow
        {
            private const int CliffsSlider = 1;
            private const int AccessibilitySlider = 2;
            private const int WaterSlider = 6;
            private readonly ScriptDependencies dependencies;
            private readonly string settingsSection;
            private readonly List<(XNATrackbar Bar, XNALabel Label, XNALabel Value)> sliders = new();
            private XNADropDown mapTypeDropDown;
            private XNADropDown gemsDropDown;
            private XNADropDown timeDropDown;
            private XNADropDown widthDropDown;
            private XNADropDown heightDropDown;
            private EditorNumberTextBox seedBox;
            private XNAPanel previewPanel;
            private XNALabel summary;
            private Texture2D previewTexture;
            private Settings previewSettings;
            private Map previewMap;

            public GeneratorWindow(ScriptDependencies dependencies) : base(dependencies.WindowManager)
            {
                this.dependencies = dependencies;
                settingsSection = "RandomMap." + dependencies.Map.LoadedTheaterName;
            }

            public override void Initialize()
            {
                Name = nameof(GeneratorWindow);
                ConfigIni = new IniFile();
                ConfigIni.SetIntValue(Name, "Width", 690);
                ConfigIni.SetIntValue(Name, "Height", 504);
                ConfigIni.SetBooleanValue(Name, "CenterByDefault", true);
                base.Initialize();

                Settings settings = ReadPreferences(UserSettings.Instance.SettingsIni);
                bool lunar = dependencies.Map.LoadedTheaterName.Equals("LUNAR", StringComparison.OrdinalIgnoreCase);
                Label(16, 12, GenerateRandomMapScript.Text("Title", "Generate Random Map") + " - " + dependencies.Map.LoadedTheaterName).FontIndex = 1;
                mapTypeDropDown = DropDown(42, GenerateRandomMapScript.Text("MapType", "Map type"),
                    new[] { GenerateRandomMapScript.Text("Archipelago", "Archipelago"), GenerateRandomMapScript.Text("Continent", "Continent"),
                        GenerateRandomMapScript.Text("TeamContinents", "Team Continents"), GenerateRandomMapScript.Text("Inland", "Inland"),
                        GenerateRandomMapScript.Text("Mountainous", "Mountainous") }, (int)(lunar ? MapType.Inland : settings.MapType));
                mapTypeDropDown.AllowDropDown = !lunar;
                mapTypeDropDown.Enabled = !lunar;
                gemsDropDown = DropDown(70, GenerateRandomMapScript.Text("Gems", "Gems"),
                    new[] { GenerateRandomMapScript.Text("OreOnly", "Ore only"), GenerateRandomMapScript.Text("Central", "Central field"),
                        GenerateRandomMapScript.Text("Starting", "Near players"), GenerateRandomMapScript.Text("Automatic", "YR automatic") },
                    (int)settings.Gems);
                timeDropDown = DropDown(98, GenerateRandomMapScript.Text("Time", "Time of day"),
                    new[] { GenerateRandomMapScript.Text("Morning", "Morning"), GenerateRandomMapScript.Text("Afternoon", "Afternoon"),
                        GenerateRandomMapScript.Text("Dusk", "Dusk"), GenerateRandomMapScript.Text("Night", "Night") }, settings.Time);
                string[] sizes = { GenerateRandomMapScript.Text("Small", "Small"), GenerateRandomMapScript.Text("Medium", "Medium"),
                    GenerateRandomMapScript.Text("Large", "Large"), GenerateRandomMapScript.Text("VeryLarge", "Very large") };
                widthDropDown = DropDown(126, GenerateRandomMapScript.Text("Width", "Map width"), sizes, settings.Width);
                heightDropDown = DropDown(154, GenerateRandomMapScript.Text("Height", "Map height"), sizes, settings.Height);

                Slider(182, GenerateRandomMapScript.Text("Players", "Players"), 2, 8, settings.Players);
                Slider(210, GenerateRandomMapScript.Text("Cliffs.v2", "Cliffs"), 0, 100, settings.Cliffs, !lunar);
                Slider(238, GenerateRandomMapScript.Text("Accessibility", "Accessibility"), 0, 100, settings.Accessibility, !lunar);
                Slider(266, GenerateRandomMapScript.Text("Hills", "Hills"), 0, 100, settings.Hills);
                Slider(294, GenerateRandomMapScript.Text("Ore", "Ore amount"), 1, 100, settings.Ore);
                Slider(322, GenerateRandomMapScript.Text("OreFields", "Ore fields"), 0, 100, settings.Fields);
                Slider(350, GenerateRandomMapScript.Text("Water", "Water"), 0, 100, settings.Water, !lunar);
                Slider(378, lunar ? GenerateRandomMapScript.Text("Craters", "Craters") : GenerateRandomMapScript.Text("Vegetation", "Vegetation"),
                    0, 100, settings.Vegetation);
                Slider(406, GenerateRandomMapScript.Text("Cities", "Cities"), 0, 100, settings.Cities, !lunar);

                Label(16, 435, GenerateRandomMapScript.Text("Seed", "Seed"));
                seedBox = new EditorNumberTextBox(WindowManager) { X = 160, Y = 431, Width = 144, Value = settings.Seed };
                AddChild(seedBox);

                UpdateMapType(false);
                mapTypeDropDown.SelectedIndexChanged += (_, _) => UpdateMapType(true);

                previewPanel = new XNAPanel(WindowManager) { X = 338, Y = 42, Width = 336, Height = 337, DrawBorders = true };
                AddChild(previewPanel);
                summary = Label(338, 394, GenerateRandomMapScript.Text("PreviewHint", "Generate a preview to inspect the layout."));
                Button(338, 458, 108, GenerateRandomMapScript.Text("Surprise", "Surprise Me"), Surprise);
                Button(454, 458, 94, GenerateRandomMapScript.Text("Preview", "Preview"), Preview);
                Button(556, 458, 118, GenerateRandomMapScript.Text("Generate", "Generate"), Confirm);
                Button(16, 458, 117, GenerateRandomMapScript.Text("Cancel", "Cancel"), Hide);
            }

            public void Open() => Show();

            private XNALabel Label(int x, int y, string value)
            {
                var label = new XNALabel(WindowManager) { X = x, Y = y, Text = value };
                AddChild(label);

                return label;
            }

            private XNADropDown DropDown(int y, string label, IEnumerable<string> options, int selected)
            {
                Label(16, y + 3, label);
                var control = new XNADropDown(WindowManager) { X = 160, Y = y, Width = 144 };
                AddChild(control);
                foreach (string option in options)
                {
                    control.AddItem(option);
                }

                control.SelectedIndex = selected;

                return control;
            }

            private void Slider(int y, string label, int min, int max, int initial, bool enabled = true)
            {
                var nameLabel = Label(16, y + 3, label);
                nameLabel.Enabled = enabled;
                var trackbar = new XNATrackbar(WindowManager)
                {
                    X = 160, Y = y, Width = 144, MinValue = min, MaxValue = max, Value = enabled ? initial : min, Enabled = enabled
                };
                AddChild(trackbar);
                var numberLabel = Label(311, y + 3, trackbar.Value.ToString());
                trackbar.ValueChanged += (_, _) => numberLabel.Text = trackbar.Value.ToString();
                sliders.Add((trackbar, nameLabel, numberLabel));
            }

            private void UpdateMapType(bool applyPreset)
            {
                var type = (MapType)mapTypeDropDown.SelectedIndex;
                bool land = type is MapType.Inland or MapType.Mountainous;

                void SetEnabled(int index, bool enabled)
                {
                    var (bar, label, value) = sliders[index];
                    bar.Enabled = label.Enabled = value.Enabled = enabled;
                }

                SetEnabled(CliffsSlider, land && mapTypeDropDown.Enabled);
                SetEnabled(AccessibilitySlider, land && mapTypeDropDown.Enabled);
                SetEnabled(WaterSlider, type != MapType.Archipelago && mapTypeDropDown.Enabled);

                if (!applyPreset)
                    return;

                // YR uses the same terrain algorithm for both land maps. Mountainous
                // presets use smaller regions and fewer connections between plateaus.
                if (land)
                {
                    sliders[CliffsSlider].Bar.Value = type == MapType.Mountainous ? 75 : 50;
                    sliders[AccessibilitySlider].Bar.Value = type == MapType.Mountainous ? 10 : 65;
                }

                if (type != MapType.Archipelago)
                {
                    sliders[WaterSlider].Bar.Value = type switch
                    {
                        MapType.Continent => 12,
                        MapType.TeamContinents => 75,
                        _ => 30
                    };
                }
            }

            private void Button(int x, int y, int width, string label, Action action)
            {
                var button = new EditorButton(WindowManager) { X = x, Y = y, Width = width, Text = label };
                button.LeftClick += (_, _) => action();
                AddChild(button);
            }

            private Settings ReadSettings()
            {
                if (!int.TryParse(seedBox.Text, out int seed) || seed < 0 || seed > 65535)
                    throw new InvalidOperationException(GenerateRandomMapScript.Text("InvalidSeed", "Enter a seed between 0 and 65535."));

                return new Settings((GemLayout)gemsDropDown.SelectedIndex, timeDropDown.SelectedIndex, widthDropDown.SelectedIndex,
                    heightDropDown.SelectedIndex, sliders[0].Bar.Value, sliders[CliffsSlider].Bar.Value, sliders[AccessibilitySlider].Bar.Value,
                    sliders[3].Bar.Value, sliders[4].Bar.Value, sliders[5].Bar.Value, sliders[WaterSlider].Bar.Value, sliders[7].Bar.Value,
                    sliders[8].Bar.Value, seed, (MapType)mapTypeDropDown.SelectedIndex);
            }

            private Settings ReadPreferences(IniFile ini)
            {
                int Read(string key, int defaultValue, int min = 0, int max = 100) =>
                    Math.Clamp(ini.GetIntValue(settingsSection, key, defaultValue), min, max);

                int seed = ini.GetIntValue(settingsSection, nameof(Settings.Seed), -1);
                if (seed < 0 || seed > 65535)
                    seed = Random.Shared.Next(65536);

                return new Settings((GemLayout)Read(nameof(Settings.Gems), (int)GemLayout.Automatic, 0, 3), Read(nameof(Settings.Time), 1, 0, 3),
                    Read(nameof(Settings.Width), 1, 0, 3), Read(nameof(Settings.Height), 1, 0, 3), Read(nameof(Settings.Players), 2, 2, 8),
                    Read(nameof(Settings.Cliffs), 50), Read(nameof(Settings.Accessibility), 65), Read(nameof(Settings.Hills), 50),
                    Read(nameof(Settings.Ore), 25, 1), Read(nameof(Settings.Fields), 35), Read(nameof(Settings.Water), 30),
                    Read(nameof(Settings.Vegetation), 50), Read(nameof(Settings.Cities), 25), seed,
                    (MapType)Read(nameof(Settings.MapType), (int)MapType.Inland, 0, (int)MapType.Mountainous));
            }

            private void RememberSettings(Settings settings)
            {
                var userSettings = UserSettings.Instance;
                IniFile ini = userSettings.SettingsIni;
                ini.SetIntValue(settingsSection, nameof(Settings.MapType), (int)settings.MapType);
                ini.SetIntValue(settingsSection, nameof(Settings.Gems), (int)settings.Gems);
                ini.SetIntValue(settingsSection, nameof(Settings.Time), settings.Time);
                ini.SetIntValue(settingsSection, nameof(Settings.Width), settings.Width);
                ini.SetIntValue(settingsSection, nameof(Settings.Height), settings.Height);
                ini.SetIntValue(settingsSection, nameof(Settings.Players), settings.Players);
                ini.SetIntValue(settingsSection, nameof(Settings.Cliffs), settings.Cliffs);
                ini.SetIntValue(settingsSection, nameof(Settings.Accessibility), settings.Accessibility);
                ini.SetIntValue(settingsSection, nameof(Settings.Hills), settings.Hills);
                ini.SetIntValue(settingsSection, nameof(Settings.Ore), settings.Ore);
                ini.SetIntValue(settingsSection, nameof(Settings.Fields), settings.Fields);
                ini.SetIntValue(settingsSection, nameof(Settings.Water), settings.Water);
                ini.SetIntValue(settingsSection, nameof(Settings.Vegetation), settings.Vegetation);
                ini.SetIntValue(settingsSection, nameof(Settings.Cities), settings.Cities);
                ini.SetIntValue(settingsSection, nameof(Settings.Seed), settings.Seed);
                _ = userSettings.SaveSettingsAsync();
            }

            private void Surprise()
            {
                Random random = Random.Shared;
                if (mapTypeDropDown.Enabled)
                    mapTypeDropDown.SelectedIndex = random.Next(5);

                gemsDropDown.SelectedIndex = random.Next(4);
                timeDropDown.SelectedIndex = random.Next(4);
                widthDropDown.SelectedIndex = random.Next(4);
                heightDropDown.SelectedIndex = random.Next(4);

                foreach (var (slider, _, _) in sliders)
                {
                    if (slider.Enabled)
                        slider.Value = random.Next(slider.MinValue, slider.MaxValue + 1);
                }

                switch ((MapType)mapTypeDropDown.SelectedIndex)
                {
                    case MapType.Continent:
                        sliders[WaterSlider].Bar.Value = random.Next(26);
                        break;
                    case MapType.TeamContinents:
                        sliders[WaterSlider].Bar.Value = random.Next(50, 101);
                        break;
                    case MapType.Mountainous:
                        sliders[CliffsSlider].Bar.Value = random.Next(50, 101);
                        sliders[AccessibilitySlider].Bar.Value = random.Next(21);
                        break;
                }

                seedBox.Value = random.Next(65536);
                Preview();
            }

            private bool PreparePreview()
            {
                try
                {
                    Settings settings = ReadSettings();
                    if (settings == previewSettings)
                        return true;

                    Map draft = new Generator(dependencies.Map, settings).Build();
                    var texture = CreatePreviewTexture(draft, WindowManager.GraphicsDevice, previewPanel.Width - 2, previewPanel.Height - 2);
                    previewTexture?.Dispose();
                    previewTexture = texture;
                    previewPanel.BackgroundTexture = texture;
                    previewMap = draft;
                    previewSettings = settings;
                    summary.Text = string.Format(GenerateRandomMapScript.Text("Summary", "{0} × {1} playable cells, {2} players"),
                        draft.LocalSize.Width, draft.LocalSize.Height, draft.Waypoints.Count);
                    RememberSettings(settings);

                    return true;
                }
                catch (Exception ex)
                {
                    Logger.Log("Random map generation failed: " + ex);
                    EditorMessageBox.Show(WindowManager, GenerateRandomMapScript.Text("Title", "Generate Random Map"), ex.Message, MessageBoxButtons.OK);

                    return false;
                }
            }

            private void Preview() => PreparePreview();

            private void Confirm()
            {
                if (!PreparePreview())
                    return;

                var prompt = EditorMessageBox.Show(WindowManager, GenerateRandomMapScript.Text("Title", "Generate Random Map"),
                    GenerateRandomMapScript.Text("Confirm", "Replace the open map's terrain, objects and waypoints with this preview? " +
                        "This clears undo history. Save a copy first if you want to keep the current layout."),
                    MessageBoxButtons.YesNo);
                prompt.YesClickedAction = _ =>
                {
                    Apply(previewMap, dependencies.Map);
                    dependencies.CursorActionTarget.MutationManager.ClearUndoAndRedoLists();
                    dependencies.CursorActionTarget.TechnoUnderCursor = null;
                    dependencies.CursorActionTarget.InvalidateMap();
                    Hide();
                };
            }

            public override void Kill()
            {
                if (previewPanel != null)
                    previewPanel.BackgroundTexture = null;

                previewTexture?.Dispose();
                previewTexture = null;
                base.Kill();
            }
        }

        private static Texture2D CreatePreviewTexture(Map draft, GraphicsDevice device, int width, int height)
        {
            Color[] pixels = CreatePreviewPixels(draft, width, height);
            var texture = new Texture2D(device, width, height);
            texture.SetData(pixels);

            return texture;
        }

        private static Color[] CreatePreviewPixels(Map draft, int width, int height)
        {
            var bounds = draft.LocalSize;
            var pixels = new Color[width * height];
            float aspect = Constants.CellSizeX / (float)Constants.CellSizeY;
            float scaleY = Math.Min(width / (bounds.Width * aspect), height / (float)bounds.Height);
            float scaleX = scaleY * aspect;
            float left = (width - bounds.Width * scaleX) / 2;
            float top = (height - bounds.Height * scaleY) / 2;
            Array.Fill(pixels, new Color(24, 29, 36));

            // Project each cell once. A level raises it by half a row on the map.
            var colors = new Color[bounds.Width, 2 * bounds.Height];
            var tileData = (ITheaterTileData)draft.TheaterInstance;
            foreach (MapTile cell in InIsometricOrder(draft))
            {
                Point2D position = PreviewPosition(cell, draft.Size.X, bounds);
                if (position.X < 0 || position.X >= bounds.Width || position.Y < 0 || position.Y >= 2 * bounds.Height)
                    continue;

                var image = tileData.GetTileImage(cell.TileIndex).GetSubTile(cell.SubTileIndex).TmpImage;
                Color color = image.RadarLeftColor.ToXnaColor();
                if (cell.Overlay?.OverlayType.Tiberium == true)
                {
                    color = cell.Overlay.OverlayType.ININame.StartsWith("GEM", StringComparison.Ordinal) ? Color.Orchid : Color.Gold;
                }
                else if (cell.Structures.Count > 0)
                {
                    color = Color.SlateGray;
                }
                else
                {
                    if (cell.TerrainObject != null)
                        color = Color.DarkOliveGreen;

                    // Retain some daylight contrast so that night layouts remain readable.
                    double ambient = draft.Lighting.Ambient + cell.Level * draft.Lighting.Level;
                    var lit = new Color((int)(color.R * ambient * draft.Lighting.Red), (int)(color.G * ambient * draft.Lighting.Green),
                        (int)(color.B * ambient * draft.Lighting.Blue));
                    color = Color.Lerp(color, lit, 0.7f);
                }

                colors[position.X, position.Y] = color;
            }

            // Extend the top of a cliff down its exposed face. The top may be above the preview.
            for (int column = 0; column < bounds.Width; column++)
            {
                int first = 0;
                while (colors[column, first] == Color.Transparent)
                    first++;

                for (int row = 0; row < first; row++)
                    colors[column, row] = colors[column, first];

                for (int row = first + 1; row < 2 * bounds.Height; row++)
                {
                    if (colors[column, row] == Color.Transparent)
                        colors[column, row] = colors[column, row - 1];
                }
            }

            for (int y = (int)Math.Ceiling(top); y < top + bounds.Height * scaleY && y < height; y++)
            {
                int row = Math.Min(2 * bounds.Height - 1, (int)((y - top) * 2 / scaleY));
                for (int x = (int)Math.Ceiling(left); x < left + bounds.Width * scaleX && x < width; x++)
                {
                    int column = Math.Min(bounds.Width - 1, (int)((x - left) / scaleX));
                    pixels[y * width + x] = colors[column, row];
                }
            }

            foreach (var waypoint in draft.Waypoints)
            {
                Point2D position = PreviewPosition(draft.GetTileOrFail(waypoint.Position), draft.Size.X, bounds);
                int x = (int)(left + (position.X + 0.5f) * scaleX);
                int y = (int)(top + (position.Y + 0.5f) * scaleY / 2);
                for (int dy = -2; dy <= 2; dy++)
                {
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        if (x + dx >= 0 && x + dx < width && y + dy >= 0 && y + dy < height)
                            pixels[(y + dy) * width + x + dx] = Color.OrangeRed;
                    }
                }
            }

            return pixels;
        }

        private static Point2D PreviewPosition(MapTile cell, int mapWidth, Rectangle bounds)
        {
            int halfRow = cell.X + cell.Y - mapWidth - 1;
            int column = cell.X - 1 - (halfRow + 1) / 2;

            return new Point2D(column - bounds.X, halfRow - cell.Level - bounds.Y * 2);
        }

        private static readonly int[] resourceFrames = { 0, 1, 3, 4, 6, 7, 8, 10, 11 };
        private const int ShoreCount = 42;
        private const int PavedRoadCount = 21;
        private const int N = 1, NE = 2, E = 4, SE = 8, S = 16, SW = 32, W = 64, NW = 128;
        private static readonly Point2D[] adjacent =
        {
            new(0, -1), new(1, -1), new(1, 0), new(1, 1), new(0, 1), new(-1, 1), new(-1, 0), new(-1, -1)
        };

        private static int NeighborMask(Point2D point, Func<Point2D, bool> predicate)
        {
            int mask = 0;
            for (int i = 0; i < adjacent.Length; i++)
            {
                if (predicate(point + adjacent[i]))
                    mask |= 1 << i;
            }

            return mask;
        }

        private static double Distance(Point2D first, Point2D second)
        {
            int x = first.X - second.X;
            int y = first.Y - second.Y;
            return Math.Sqrt(x * x + y * y);
        }

        private static IEnumerable<MapTile> InIsometricOrder(Map map)
        {
            var cells = new List<MapTile>();
            map.DoForAllValidTiles(cells.Add);
            return cells.OrderBy(cell => cell.X + cell.Y).ThenBy(cell => cell.X);
        }

        private static bool InNativeRadarArea(Point2D point, int height, RampType ramp, int width, Rectangle local)
        {
            int diagonal = point.X + point.Y;
            int top = width + 2 * local.Top;
            if (ramp != RampType.None && diagonal < top + 4 + height)
                height++;

            return diagonal > top + height &&
                diagonal <= width + 2 * (local.Bottom + 1) + height &&
                point.X - point.Y < 2 * local.Right - width &&
                point.Y - point.X < width - 2 * local.Left;
        }

        // Offsets in the theater's PavedRoadEnds set (p_end01 through p_end04).
        private enum RoadEnd
        {
            East, North, West, South
        }

        private static void PlacePavedRoadEnd(int roads, int ends, Point2D point, RoadEnd end, bool extend,
            Action<int, Point2D> placeTile)
        {
            // The RMG's optional four-cell approaches use bends in YR. Keep the same
            // footprint with three straight sections and a cap facing outwards.
            if (extend)
            {
                Point2D step = end switch
                {
                    RoadEnd.East => new Point2D(1, 0),
                    RoadEnd.North => new Point2D(0, -1),
                    RoadEnd.West => new Point2D(-1, 0),
                    _ => new Point2D(0, 1)
                };
                int straight = step.X == 0 ? roads + 1 : roads;
                for (int i = 0; i < 3; i++)
                {
                    placeTile(straight, point);
                    point += step;
                }
            }

            placeTile(ends + (int)end, point);
        }

        private static bool CanPlaceNativePavedRoad(Map map, int clearTile, Func<string, int> tileStart, Rectangle rect,
            bool overlapRoad, bool overlapRoadEnd, bool requireLevel = false, IReadOnlySet<Point2D> protectedGround = null)
        {
            if (map.GetTile(rect.Left, rect.Top) is not MapTile origin ||
                map.GetTile(rect.Right - 1, rect.Top) == null ||
                map.GetTile(rect.Left, rect.Bottom - 1) == null ||
                map.GetTile(rect.Right - 1, rect.Bottom - 1) == null)
            {
                return false;
            }

            int roads = tileStart("PavedRoads");
            int ends = tileStart("PavedRoadEnds");
            int misc = tileStart("MiscPaveTile");
            int pavement = tileStart("PaveTile");
            for (int y = rect.Top; y < rect.Bottom; y++)
            {
                for (int x = rect.Left; x < rect.Right; x++)
                {
                    MapTile cell = map.GetTile(x, y);
                    if (cell == null || requireLevel && cell.Level != origin.Level || cell.Overlay != null || cell.TerrainObject != null ||
                        cell.Structures.Count > 0 || cell.Vehicles.Count > 0 || cell.GetFirstInfantry() != null ||
                        cell.TileIndex == clearTile && protectedGround?.Contains(cell.CoordsToPoint()) == true)
                    {
                        return false;
                    }

                    int index = cell.TileIndex;
                    if (InTileSet(index, roads, PavedRoadCount))
                    {
                        if (!overlapRoad)
                            return false;
                    }
                    else if (InTileSet(index, ends, 4))
                    {
                        if (!overlapRoadEnd)
                            return false;
                    }
                    else if (index != clearTile && index != ushort.MaxValue &&
                        (uint)(index - misc) >= 14 && index != pavement)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private static bool UsesNativeOverlayLand(OverlayType overlay) =>
            overlay?.NoUseTileLandType == true || overlay?.Land == LandType.Railroad;

        private static bool InTileSet(int index, int start, int count) => start >= 0 && (uint)(index - start) < (uint)count;

        private static void FixupNativeGroundCover(Map map, MapTile cell, int family, int transition,
            int shore = -1, int waterBridge = -1)
        {
            if (transition < 0 || (cell.TileIndex != family && !InTileSet(cell.TileIndex, transition, 16)))
                return;

            Point2D point = cell.CoordsToPoint();
            int mask = 0;
            for (int face = 0; face < adjacent.Length; face += 2)
            {
                int index = map.GetTile(point + adjacent[face])?.TileIndex ?? ushort.MaxValue;
                if (index != family && !InTileSet(index, transition, 16) &&
                    !InTileSet(index, shore, ShoreCount) && !InTileSet(index, waterBridge, 2))
                {
                    mask |= 1 << (face / 2);
                }
            }

            cell.TileIndex = mask == 0 ? family : transition + mask;
        }

        private static bool CliffNotch(int mask) =>
            (mask & (N | S)) == (N | S) || (mask & (E | W)) == (E | W) ||
            (mask & (N | W | SW | NE)) == (N | W | SW | NE) ||
            (mask & (W | S | SE)) == (W | SE) || (mask & (N | W | NE)) == (W | NE) ||
            (mask & (SW | S | E)) == (SW | E) || (mask & (N | NW | E)) == (NW | E) ||
            (mask & (S | E | NE)) == (S | NE) || (mask & (NW | W | S)) == (NW | S) ||
            (mask & (N | SE | E)) == (N | SE) || (mask & (N | W | SW)) == (N | SW);

        private static int SelectCliffVariant(Point2D point, int mask, int roll, Func<Point2D, int> highMask)
        {
            if ((mask & (N | W)) == (N | W))
                return (highMask(point + adjacent[4]) & W) != 0 || (highMask(point + adjacent[2]) & N) != 0 ? 34 : roll % 3 + 9;
            if ((mask & (N | E)) == (N | E))
                return 39;
            if ((mask & (E | S)) == (E | S))
                return 33;
            if ((mask & (S | W)) == (S | W))
                return 40;

            if ((mask & E) != 0)
            {
                if ((mask & SE) != 0 && (mask & (SW | S)) == 0 && (highMask(point + adjacent[4]) & (E | S)) != (E | S))
                    return roll % 3 + 35;

                return (mask & (SE | S)) != 0 || (highMask(point + adjacent[3]) & E) != 0 || (roll & 1) == 0 ? 38 : 1;
            }

            if ((mask & W) != 0)
                return (mask & SW) == 0 || (mask & (SE | S)) != 0 || (highMask(point + adjacent[4]) & (S | W)) == (S | W) ? 18 : roll % 3 + 15;
            if ((mask & S) != 0)
            {
                if ((mask & SE) != 0 && (mask & (NE | E)) == 0 && (highMask(point + adjacent[2]) & (E | S)) != (E | S))
                    return roll % 3 + 23;

                return (mask & (E | SE)) != 0 || (highMask(point + adjacent[3]) & S) != 0 || (roll & 1) == 0 ? 26 : 21;
            }

            if ((mask & N) != 0)
                return (mask & NE) == 0 || (mask & (E | SE)) != 0 || (highMask(point + adjacent[2]) & (N | E)) == (N | E) ? 8 : roll % 3 + 5;
            if ((mask & NE) != 0)
                return 2;
            if ((mask & SE) != 0)
                return (roll & 1) + 29;
            if ((mask & SW) != 0)
                return 22;

            return roll % 3 + 12;
        }

        internal sealed class Generator
        {
            private const byte StartingLevel = 4;
            // YR uses the same range for both playable dimensions, indexed by player count minus two.
            private static readonly int[] minimumSizes = { 70, 70, 70, 80, 90, 100, 100 };
            private static readonly int[] maximumSizes = { 80, 80, 80, 90, 100, 110, 120 };
            private readonly Map source;
            private readonly Settings settings;
            private readonly GeneratorRandom random;
            private readonly IniFile config;
            private readonly IniFile rules;
            private readonly IniFile rmg;
            private readonly string environment;
            private readonly Dictionary<string, int> tileStarts = new Dictionary<string, int>();
            private readonly Map draft;
            private readonly HashSet<Point2D> protectedGround = new HashSet<Point2D>();
            private readonly ITheater theater;
            private readonly int clearTile;
            private readonly bool impassableCliffBacks;
            private readonly IReadOnlyDictionary<LandType, float> wheelCosts;

            public Generator(Map source, Settings settings)
            {
                this.source = source;
                this.settings = settings;
                random = new GeneratorRandom(settings.Seed);
                theater = source.TheaterInstance;
                CCFileManager fileManager = source.FileManager;
                config = IniFileEx.FromPathOrMix(theater.Theater.ConfigINIPath, fileManager.GameDirectory, fileManager);
                const string cliffBackKey = "CliffBackImpassability";
                rules = IniFileEx.FromPathOrMix(Constants.RulesIniPath, fileManager.GameDirectory, fileManager);
                rmg = IniFileEx.FromPathOrMix("rmgmd.ini", fileManager.GameDirectory, fileManager);
                environment = source.LoadedTheaterName.ToUpperInvariant();
                int cliffBack = rules.GetIntValue("General", cliffBackKey, 0);
                impassableCliffBacks = (source.LoadedINI?.GetIntValue("General", cliffBackKey, cliffBack) ?? cliffBack) == 2;
                wheelCosts = NativeStartZones.ReadWheelCosts(rules, source.LoadedINI);

                int width = Dimension(settings.Width);
                int height = Dimension(settings.Height);
                if (width + 4 > Constants.MaxMapWidth || height + 12 > Constants.MaxMapHeight)
                    throw new InvalidOperationException(Text("InvalidDimensions", "The selected map exceeds the editor's size limits."));

                draft = new Map
                {
                    Size = new Point2D(width + 4, height + 12),
                    LocalSize = new Rectangle(2, 5, width, height),
                    TheaterInstance = theater
                };

                clearTile = Set("ClearTile").StartTileIndex;
                if (environment == "NEWURBAN" && settings.Cities > 0)
                {
                    // "Lat Pavement" matches the parking lots. "LAT Pavement" and its transitions are red.
                    const string name = "Lat Pavement";
                    var pavement = theater.Theater.FindTileSet(name);
                    if (pavement == null || pavement.LoadedTileCount == 0)
                        throw new InvalidOperationException(string.Format(Text("MissingTileSet", "The loaded theater lacks the required {0} tile set."), name));

                    tileStarts["PaveTile"] = pavement.StartTileIndex;
                    tileStarts["ClearToPaveLat"] = -1;
                }

                draft.SetTileData(null, StartingLevel);
                if (clearTile != 0)
                    draft.DoForAllValidTiles(cell => cell.ChangeTileIndex(clearTile, 0));
            }

            private int Dimension(int size)
            {
                float fraction = size * (1.0f / 3.0f);
                int index = settings.Players - 2;

                return (int)(minimumSizes[index] * (1.0f - fraction) + maximumSizes[index] * fraction);
            }

            private TileSet ResolveTileSet(string role)
            {
                // NEWURBAN pairs its concrete CliffSet with natural slope pieces.
                if (environment == "NEWURBAN" && role == "CliffSet")
                    return theater.Theater.FindTileSet("Cliff Natural Set");

                return theater.Theater.TryGetTileSetById(config.GetIntValue("General", role, -1));
            }

            private TileSet Set(string role)
            {
                var set = ResolveTileSet(role);
                if (set == null || set.LoadedTileCount == 0)
                    throw new InvalidOperationException(string.Format(Text("MissingTileSet", "The loaded theater lacks the required {0} tile set."), role));

                return set;
            }

            // Empty sets share their start index with the next loaded set. Never treat that index
            // as a usable variant, especially for the missing waterfalls in Desert and roads on Lunar.
            private int TileStart(string role)
            {
                if (!tileStarts.TryGetValue(role, out int start))
                {
                    var set = ResolveTileSet(role);
                    start = set != null && set.LoadedTileCount > 0 ? set.StartTileIndex : -1;
                    tileStarts.Add(role, start);
                }

                return start;
            }

            // The graphical theater's GetTile picks a random variation. Use the first variation
            // consistently for both generation and the preview.
            private ITileImage CurrentTile(int index) => ((ITheaterTileData)theater).GetTileImage(index);

            public Map Build()
            {
                var regions = BuildLayout();
                var scenery = new NativeScenery(this);
                if (environment != "LUNAR")
                    scenery.PlaceTechBuildings(settings.MapType, regions);

                int minimum = rmg.GetIntValue("General", "RMGMinimumTiberium", 900);
                int maximum = rmg.GetIntValue("General", "RMGMaximumTiberium", 1050);
                int amount = minimum + (maximum - minimum) * settings.Ore / 100;
                var resources = new Resources(draft, source, random, clearTile, protectedGround);
                GemLayout layout = settings.GetGemLayout();
                foreach (StartRegion region in regions)
                    resources.Place(region, amount, layout);

                if (settings.Cities > 0 && environment != "LUNAR")
                    scenery.Place(settings.Cities);

                scenery.FinishTerrain();
                scenery.GenerateHills(settings.Hills);
                scenery.GenerateVegetation(settings.Vegetation, settings.Width, rmg.GetIntValue("General", "MaxTrees", 600));
                scenery.FinishVegetationTerrain();
                BlendResources();
                ApplyLighting();

                return draft;
            }

            private List<StartRegion> BuildLayout()
            {
                // A failed shoreline or a cramped partition must not leave partial waypoints.
                // Keep advancing the seeded generator so retries are reproducible.
                int attempts = settings.UsesIslands ? 8 : 1;
                for (int attempt = 0; attempt < attempts; attempt++)
                {
                    if (!TryBuildTerrain())
                        continue;

                    var zones = new NativeStartZones(draft, CurrentTile, impassableCliffBacks, wheelCosts, settings.UsesIslands);
                    var starts = new NativeStarts(draft, random, clearTile, zones);
                    if (starts.TryPlace(settings, protectedGround, out var regions))
                        return regions;
                }

                throw new InvalidOperationException(Text("NoStarts.v2",
                    "There is too little clear land for the requested players. Try a larger map or a different seed."));
            }

            private bool TryBuildTerrain()
            {
                if (environment == "LUNAR")
                    return true;

                LiquidWater water = null;
                if (settings.UsesIslands || settings.Water > 0)
                {
                    water = new LiquidWater(draft, random, settings.Water, environment == "DESERT", clearTile, StartingLevel, TileStart, CurrentTile);
                    if (settings.UsesIslands)
                    {
                        if (!water.TrySeedLand(settings.MapType, settings.Players))
                            return false;

                        water.GenerateBeaches();
                        return true;
                    }

                    water.Seed();
                }

                if (settings.Cliffs == 0 && water == null)
                    return true;

                var regions = new NativeRegions(draft, source, random, clearTile, Set, TileStart, CurrentTile, water);
                if (settings.Cliffs > 0)
                    regions.SplitOversizedRegions(100 - settings.Cliffs);

                regions.ExpandHighGround();
                regions.Rebuild();
                regions.Connect(settings.Accessibility);
                regions.BuildCliffTiles();
                water?.GenerateBeaches();

                return true;
            }

            private void ApplyLighting()
            {
                string prefix = environment == "SNOW" ? "Snow" : "Temperate";

                double TimeValue(string key)
                {
                    string[] values = rmg.GetStringValue("General", key, string.Empty).Split(',');
                    if (values.Length != 4 || !int.TryParse(values[settings.Time], out int value))
                        throw new InvalidOperationException($"Invalid time-of-day settings for {key} in RMGMD.INI.");

                    return value / 100.0;
                }

                draft.Lighting.Ambient = TimeValue(prefix + "AmbientLight");
                draft.Lighting.Level = TimeValue("RMGLevelLightSettings");
                draft.Lighting.Red = TimeValue(prefix + "AmbientRed");
                draft.Lighting.Green = TimeValue(prefix + "AmbientGreen");
                draft.Lighting.Blue = TimeValue(prefix + "AmbientBlue");
            }

            private static readonly Point2D[] cliffBackOffsets =
            {
                new(0, -1), new(-1, 0), new(2, 2), new(1, 1), new(-1, 1), new(1, -1)
            };

            private void BlendResources()
            {
                TiberiumType treeTiberium = source.Rules.TiberiumTypes[0];
                draft.DoForAllValidTiles(cell =>
                {
                    TiberiumType type = cell.Overlay?.OverlayType.TiberiumType;
                    if (type == null)
                        return;

                    Point2D point = cell.CoordsToPoint();
                    int count = 0;
                    foreach (Point2D offset in adjacent)
                    {
                        MapTile neighbor = draft.GetTile(point + offset);
                        TiberiumType adjacentType = neighbor?.Overlay?.OverlayType.TiberiumType;
                        if (adjacentType == null && neighbor?.TerrainObject?.TerrainType.SpawnsTiberium == true)
                            adjacentType = treeTiberium;

                        if (adjacentType == type)
                            count++;
                    }

                    cell.Overlay.FrameIndex = resourceFrames[count];
                });
            }

            private sealed class NativeScenery
            {
                private readonly Map map;
                private readonly Map source;
                private readonly GeneratorRandom random;
                private readonly string environment;
                private readonly int clearTile;
                private readonly bool impassableCliffBacks;
                private readonly Func<string, int> tileStart;
                private readonly IniFile rules;
                private readonly HashSet<Point2D> protectedGround;
                private readonly Func<int, ITileImage> currentTile;
                private readonly MapTile[] cellGrid;
                private readonly int stride;
                private readonly HashSet<Point2D> rockLand = new HashSet<Point2D>();
                private readonly Dictionary<Point2D, RampType> stampedRamps = new Dictionary<Point2D, RampType>();

                public NativeScenery(Generator generator)
                {
                    map = generator.draft;
                    source = generator.source;
                    random = generator.random;
                    environment = generator.environment;
                    clearTile = generator.clearTile;
                    impassableCliffBacks = generator.impassableCliffBacks;
                    tileStart = generator.TileStart;
                    rules = generator.rules;
                    protectedGround = generator.protectedGround;
                    currentTile = generator.CurrentTile;

                    stride = map.Size.X + map.Size.Y + 1;
                    cellGrid = new MapTile[stride * stride];
                    map.DoForAllValidTiles(cell =>
                    {
                        cellGrid[cell.X + stride * cell.Y] = cell;
                        UpdateRockLand(cell, TilePart(cell));
                    });
                }

                public void GenerateHills(int ruggedness)
                {
                    var heights = new double[cellGrid.Length];
                    int shore = tileStart("ShorePieces");
                    foreach (MapTile cell in InIsometricOrder(map))
                    {
                        bool isShore = InTileSet(cell.TileIndex, shore, ShoreCount);
                        if (!isShore && !IsCliffTile(cell))
                            continue;

                        foreach (Point2D offset in adjacent)
                        {
                            Point2D point = cell.CoordsToPoint() + offset;
                            if (map.GetTile(point) == null || !IsClear(point))
                                continue;

                            if (isShore)
                                heights[CellSlot(point)] = 0.5;
                            protectedGround.Add(point);
                            break;
                        }
                    }

                    const double volatilityScale = 0.025;
                    double minimum = ruggedness * 0.0025;
                    if (minimum >= volatilityScale)
                    {
                        double maximum = ruggedness * 0.005;
                        double step = ruggedness * 0.0001 + 0.1;
                        var volatility = new double[heights.Length];
                        for (int index = 0; index < cellGrid.Length; index++)
                        {
                            MapTile cell = cellGrid[index];
                            if (cell == null)
                                continue;

                            Point2D point = cell.CoordsToPoint();
                            int northwest = NeighborSlot(point + adjacent[7]);
                            int west = NeighborSlot(point + adjacent[6]);
                            int north = NeighborSlot(point + adjacent[0]);
                            double up = northwest >= 0 ? heights[northwest] : 0.0;
                            double trend = 0.0;
                            if (west >= 0)
                            {
                                heights[index] += heights[west];
                                volatility[index] = volatility[west];
                                trend += heights[west] - up;
                            }
                            else
                            {
                                volatility[index] = minimum;
                            }

                            if (north >= 0)
                            {
                                heights[index] += heights[north];
                                volatility[index] += volatility[north];
                                trend += heights[north] - up;
                            }
                            else
                            {
                                volatility[index] += minimum;
                            }

                            heights[index] *= 0.5;
                            volatility[index] *= 0.5;
                            if (protectedGround.Contains(point))
                            {
                                heights[index] = Math.Max(0.0, heights[index]);
                                volatility[index] = 0.0025;
                            }
                            else
                            {
                                volatility[index] += random.NativeTruncatedNormal(0, volatilityScale,
                                    -volatility[index], maximum - volatility[index]);
                                double lower = -2.0 - heights[index];
                                double upper = 2.0 - heights[index];
                                trend = Math.Clamp(Math.Sign(trend) * step, lower, upper);
                                heights[index] += random.NativeTruncatedNormal(trend, volatility[index], lower, upper);
                            }
                        }

                        for (int index = 0; index < heights.Length; index++)
                            heights[index] = (int)(heights[index] + Math.Sign(heights[index]) * 0.5);
                    }

                    var deformer = new NativeHillDeformer(map, clearTile, tileStart("RampBase"), GetRamp, CanDeform, SetRamp);
                    deformer.Apply(cellGrid.Select((cell, index) => (cell, heights[index])).Where(entry => entry.cell != null));
                }

                private int CellSlot(Point2D point) => point.X + point.Y * stride;
                private int NeighborSlot(Point2D point) => map.GetTile(point) == null ? -1 : CellSlot(point);

                // NEWURBAN's gray pavement is morphable, but city edges must stay flat.
                private bool CanDeform(MapTile cell) =>
                    cell.Overlay == null && !IsOccupied(cell) && !protectedGround.Contains(cell.CoordsToPoint()) &&
                    (environment != "NEWURBAN" || cell.TileIndex != tileStart("PaveTile")) &&
                    (cell.TileIndex == ushort.MaxValue || map.IsCellMorphable(cell));

                private void SetRamp(MapTile cell, RampType ramp) => stampedRamps[cell.CoordsToPoint()] = ramp;

                private bool IsCliffTile(MapTile cell)
                {
                    int tile = cell.TileIndex;
                    if (InTileSet(tile, tileStart("CliffSet"), 40))
                        return true;

                    return IsWaterfallCliff(cell, "WaterfallEast", 0, 4) ||
                        IsWaterfallCliff(cell, "WaterfallWest", 1, 3) ||
                        IsWaterfallCliff(cell, "WaterfallSouth", 0, 1) ||
                        IsWaterfallCliff(cell, "WaterfallNorth", 2, 3) ||
                        InTileSet(tile, tileStart("SlopeSetPieces"), 10) ||
                        InTileSet(tile, tileStart("WaterCaves"), 4) ||
                        InTileSet(tile, tileStart("BridgeSet"), 16) ||
                        InTileSet(tile, tileStart("DestroyableCliffs"), 2) ||
                        InTileSet(tile, tileStart("WaterCliffs"), 28);
                }

                private bool IsWaterfallCliff(MapTile cell, string role, int firstWaterSubtile, int secondWaterSubtile)
                {
                    int start = tileStart(role);
                    if (!InTileSet(cell.TileIndex, start, 4))
                        return false;

                    return (cell.TileIndex != start && cell.TileIndex != start + 3) ||
                        (cell.SubTileIndex != firstWaterSubtile && cell.SubTileIndex != secondWaterSubtile);
                }

                public void GenerateVegetation(int densitySetting, int widthSetting, int maxTrees)
                {
                    bool lunar = environment == "LUNAR";
                    bool snow = environment == "SNOW";
                    bool desert = environment == "DESERT";
                    double density = densitySetting * 0.01;
                    if (lunar)
                        PlaceCraters(density);

                    // In YR the General keys describe the old TS tile roles. For instance,
                    // GreenTile is beach sand in Temperate and light moon dirt in Lunar.
                    int rough = tileStart("RoughTile");
                    int sand = tileStart("SandTile");
                    int green = tileStart("GreenTile");
                    int roughMean = snow ? 20 : lunar ? 30 : random.Pick(20, 40);
                    int sandMean = snow || lunar ? 20 : random.Pick(20, 40);
                    int greenMean = snow || lunar ? 20 : random.Pick(20, 40);
                    foreach (MapTile cell in InIsometricOrder(map))
                    {
                        Point2D point = cell.CoordsToPoint();
                        if (!IsClear(point) || GetRamp(cell) != RampType.None || cell.Overlay != null ||
                            IsOccupied(cell) || protectedGround.Contains(point))
                        {
                            continue;
                        }

                        if (random.Fraction() < (snow ? 0.005 : lunar ? 0.01 : density * 0.02))
                            PlaceTilePatch(cell, rough, (int)random.NativeTruncatedNormal(roughMean, snow ? 15 : 20, 4, snow ? 60 : 80));
                        else if (!snow && !lunar && random.Fraction() < (desert ? 0.015 : 0.005))
                            PlaceTilePatch(cell, sand, (int)random.NativeTruncatedNormal(sandMean, 20, 4, 80));
                        else if (!snow && random.Fraction() < (lunar ? 0.01 : 0.005))
                            PlaceTilePatch(cell, green, (int)random.NativeTruncatedNormal(greenMean, 20, 4, 80));
                    }

                    if (!lunar)
                    {
                        int remaining = (int)((widthSetting * 0.1 + 0.7) * density * maxTrees);
                        for (int attempt = 0; remaining > 0 && attempt < 100; attempt++)
                        {
                            MapTile cell = PickClearMapCell();
                            if (cell == null || protectedGround.Contains(cell.CoordsToPoint()))
                                continue;

                            int count = (int)random.NativeTruncatedNormal(25, 10, 10, 35);
                            remaining -= PlaceForest(cell, count, random.NativeTruncatedNormal(0.2, 0.1, 0.05, 0.4));
                        }
                    }
                }

                private void PlaceCraters(double density)
                {
                    var craters = map.TheaterInstance.Theater.FindTileSet("Craters");
                    if (craters == null || craters.LoadedTileCount == 0)
                        throw new InvalidOperationException(Text("MissingCraters", "The loaded lunar theater lacks crater tiles."));

                    int count = (int)(density * map.LocalSize.Width * map.LocalSize.Height / 100);
                    for (int attempt = 0; count > 0 && attempt < 500; attempt++)
                    {
                        int tile = craters.StartTileIndex + random.Pick(0, craters.LoadedTileCount - 1);
                        Point2D point = PickMapCell().CoordsToPoint();
                        if (!CanPlaceTerrainTile(tile, point, false, true))
                            continue;

                        PlaceTile(tile, point);
                        count--;
                    }
                }

                private void ScatterRockOverlays()
                {
                    var clearRocks = LoadOverlays(source, environment == "LUNAR" ? "Lunar Rocks" : "Clear Rocks");
                    var sandRocks = environment == "LUNAR" ? clearRocks : LoadOverlays(source, "Sand Rocks");
                    int count = random.Pick(0, map.Size.X * (map.Size.Y + 4) / 100);
                    int maxAttempts = 5 * count;
                    int sandTransition = tileStart("ClearToSandLat");
                    int green = tileStart("GreenTile");
                    int greenTransition = tileStart("ClearToGreenLat");
                    for (int attempt = 0; count > 0 && attempt < maxAttempts; attempt++)
                    {
                        MapTile cell = PickMapCell();
                        Point2D point = cell.CoordsToPoint();
                        if (cell.Overlay != null || IsOccupied(cell) || protectedGround.Contains(point) || !IsInLocalRadar(point))
                            continue;

                        OverlayType[] rocks;
                        if (InTileSet(cell.TileIndex, sandTransition, 16))
                            rocks = sandRocks;
                        else if (IsClear(point) || cell.TileIndex == green || InTileSet(cell.TileIndex, greenTransition, 16))
                            rocks = clearRocks;
                        else
                            continue;

                        OverlayType type = rocks[random.Pick(0, rocks.Length - 1)];
                        cell.Overlay = new Overlay { Position = point, OverlayType = type };
                        count--;
                    }
                }

                private void PlaceVegetationTerrain(string name, MapTile cell)
                {
                    TerrainType type = source.Rules.TerrainTypes.Find(candidate => candidate.ININame == name) ??
                        throw new InvalidOperationException($"The loaded rules lack the stock terrain object {name}.");
                    map.AddTerrainObject(new TerrainObject(type, cell.CoordsToPoint()));
                    RecalculateVegetationCell(cell);
                }

                public void FinishVegetationTerrain()
                {
                    foreach (MapTile cell in InIsometricOrder(map))
                        RecalculateVegetationCell(cell);

                    // Rock selection depends on the final LAT, including its transition tiles.
                    if (environment != "SNOW")
                        ScatterRockOverlays();
                }

                private void RecalculateVegetationCell(MapTile cell)
                {
                    TmpImage part = TilePart(cell);
                    SetRamp(cell, part?.RampType ?? RampType.None);
                    if (part == null)
                    {
                        cell.ChangeTileIndex(clearTile, 0);
                    }
                    else
                    {
                        FixupVegetationLAT(cell);
                        if (part.RampType > RampType.South && cell.Overlay?.OverlayType.Tiberium == true)
                            cell.Overlay = null;
                    }

                    UpdateRockLand(cell, part);
                }

                private void FixupVegetationLAT(MapTile cell)
                {
                    FixupNativeGroundCover(map, cell, tileStart("RoughTile"), tileStart("ClearToRoughLat"));
                    FixupNativeGroundCover(map, cell, tileStart("SandTile"), tileStart("ClearToSandLat"));
                    // YR's GreenTile LAT continues into the shore and water bridge art.
                    FixupNativeGroundCover(map, cell, tileStart("GreenTile"), tileStart("ClearToGreenLat"),
                        tileStart("ShorePieces"), tileStart("WaterBridge"));
                    FixupPavementLAT(cell);

                    int rampBase = tileStart("RampBase");
                    int rampSmooth = tileStart("RampSmooth");
                    if (!InTileSet(cell.TileIndex, rampBase, 4) && !InTileSet(cell.TileIndex, rampSmooth, 12))
                        return;

                    Point2D point = cell.CoordsToPoint();
                    RampType ramp = GetRamp(cell);
                    int mask = 0;
                    if (ramp is >= RampType.West and <= RampType.South)
                    {
                        int direction = ((int)ramp + 2) % 4 * 2;
                        if (GetRamp(map.GetTile(point + adjacent[direction])) == RampType.None)
                            mask |= 1;
                        if (GetRamp(map.GetTile(point + adjacent[(direction + 4) % 8])) == RampType.None)
                            mask |= 2;
                    }

                    int rampOffset = (int)ramp - 1;
                    cell.TileIndex = mask == 0 ? rampBase + rampOffset : rampSmooth + 3 * rampOffset + mask - 1;
                }

                private readonly HashSet<Point2D> forested = new HashSet<Point2D>();
                private readonly Dictionary<Point2D, Point2D> vegetationPatchOrigins = new Dictionary<Point2D, Point2D>();

                private int PlaceForest(MapTile origin, int count, double density)
                {
                    Point2D seed = origin.CoordsToPoint();
                    var queue = new NativePriorityQueue<Point2D>();
                    forested.Add(seed);
                    queue.Add(seed, 0f);

                    int placed = 0;
                    int minTree = environment == "DESERT" ? 28 : 1;
                    int maxTree = environment == "DESERT" ? 30 : 25;
                    // Place_Forest counts trees placed and bounds the search separately.
                    int capacity = 25 * count;
                    int queued = 1;
                    while (placed < count && queued < capacity && queue.TryTake(out Point2D point))
                    {
                        MapTile cell = map.GetTileOrFail(point);
                        if (IsClear(point) && !IsOccupied(cell) && cell.Overlay == null && !IsLandRock(cell)
                            && random.Fraction() < density)
                        {
                            int tree = random.Pick(minTree, maxTree);
                            string name = "TREE" + tree.ToString("00", System.Globalization.CultureInfo.InvariantCulture);
                            PlaceVegetationTerrain(name, cell);
                            placed++;
                        }

                        foreach (Point2D offset in adjacent)
                        {
                            if (queued >= capacity)
                                break;

                            Point2D neighbor = point + offset;
                            if (map.GetTile(neighbor) == null || protectedGround.Contains(neighbor) || !forested.Add(neighbor))
                                continue;

                            // The caller marks the whole frontier, including cells left in the queue.
                            queue.Add(neighbor, VegetationSpreadScore(seed, neighbor));
                            queued++;
                        }
                    }

                    return placed;
                }

                private void PlaceTilePatch(MapTile origin, int tile, int count)
                {
                    Point2D seed = origin.CoordsToPoint();
                    var queue = new NativePriorityQueue<Point2D>();
                    vegetationPatchOrigins[seed] = seed;
                    queue.Add(seed, 0f);

                    for (int visited = 0; queue.TryTake(out Point2D point) && visited < count; visited++)
                    {
                        MapTile cell = map.GetTileOrFail(point);
                        cell.ChangeTileIndex(tile, cell.SubTileIndex);

                        foreach (Point2D offset in adjacent)
                        {
                            Point2D neighbor = point + offset;
                            MapTile next = map.GetTile(neighbor);
                            if (next == null || !IsClear(neighbor) || GetRamp(next) != RampType.None || next.Overlay != null ||
                                IsOccupied(next) || protectedGround.Contains(neighbor) ||
                                (vegetationPatchOrigins.TryGetValue(neighbor, out Point2D priorSeed) && priorSeed == seed))
                            {
                                continue;
                            }

                            // Mark the frontier, including cells that remain in the queue.
                            vegetationPatchOrigins[neighbor] = seed;
                            queue.Add(neighbor, VegetationSpreadScore(seed, neighbor));
                        }
                    }
                }

                private float VegetationSpreadScore(Point2D origin, Point2D neighbor)
                {
                    return (float)((random.NextValue() * 5.0) * (1.0 / uint.MaxValue) + Distance(origin, neighbor));
                }

                public void PlaceTechBuildings(MapType type, IReadOnlyList<StartRegion> regions)
                {
                    const string key = "NeutralTechBuildings";
                    string names = rules.GetStringValue("AI", key, string.Empty);
                    names = source.LoadedINI?.GetStringValue("AI", key, names) ?? names;
                    string[] types = names.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    if (types.Length == 0)
                        return;

                    void PlaceBuilding(StartRegion region)
                    {
                        BuildingType building = Building(types[random.Pick(0, types.Length - 1)]);
                        for (int attempt = 0; attempt < 100; attempt++)
                        {
                            Point2D? origin = region == null ? PickClearMapCell()?.CoordsToPoint() :
                                region.Cells[random.Pick(0, region.Cells.Count - 1)];
                            if (!origin.HasValue)
                                break;

                            if (TryPlaceSettlementBuilding(building, origin.Value, cell =>
                                IsClear(cell.CoordsToPoint()) && !protectedGround.Contains(cell.CoordsToPoint())) != null)
                            {
                                break;
                            }
                        }
                    }

                    if (type == MapType.Archipelago)
                    {
                        foreach (StartRegion region in regions)
                        {
                            if (region.Starts.Count == 0 && random.Fraction() < 0.5)
                                PlaceBuilding(region);
                        }

                        return;
                    }

                    if (type == MapType.TeamContinents)
                    {
                        int rounds = random.Pick(0, 2);
                        for (int i = 0; i < rounds; i++)
                        {
                            foreach (StartRegion region in regions)
                            {
                                if (region.Starts.Count > 0)
                                    PlaceBuilding(region);
                            }
                        }

                        return;
                    }

                    int count = random.Pick(0, 4);
                    for (int i = 0; i < count; i++)
                        PlaceBuilding(null);
                }

                public void Place(int cities)
                {
                    InitDirtRoads();
                    double density = cities * 0.01;
                    if (environment == "SNOW")
                        GenerateRuralAreas((int)Math.Ceiling(density * 2));
                    else
                        GenerateUrbanAreas(density);
                }

                public void FinishTerrain()
                {
                    // The engine refreshes pavement transitions after all settlements are placed.
                    foreach (MapTile cell in InIsometricOrder(map))
                        RecalculateSettlementCell(cell);
                }

                private void GenerateUrbanAreas(double density)
                {
                    int count = (int)Math.Ceiling(density * 3);
                    int placed = 0;
                    for (int attempt = 0; attempt < 10 && placed < count; attempt++)
                    {
                        if (!FindSettlementSite(point => !protectedGround.Contains(point) && AreaIsCliffFree(point) &&
                            IsInLocalRadar(point), out Point2D origin))
                        {
                            continue;
                        }

                        if (environment is not ("URBAN" or "NEWURBAN") && random.Fraction() > density)
                        {
                            if (PlaceRuralArea(origin))
                                placed++;

                            continue;
                        }

                        int mean = 2 * map.Size.X * map.Size.Y / 30;
                        int size = (int)random.NativeTruncatedNormal(mean, 300, 100, 2000);
                        List<Point2D> area = CreateUrbanArea(origin, size);
                        if (area == null)
                            continue;

                        GenerateUrbanRoads(area);
                        GenerateUrbanBuildings(area);
                        GenerateUrbanUnits(area);
                        GenerateUrbanPavement(area);
                        placed++;
                    }
                }

                private void GenerateRuralAreas(int count)
                {
                    int placed = 0;
                    for (int attempt = 0; attempt < 10 && placed < count; attempt++)
                    {
                        bool found = FindSettlementSite(point => !protectedGround.Contains(point) &&
                            CanPlacePavedRoad(new Rectangle(point.X - 4, point.Y - 4, 8, 8), false, false) &&
                            IsInLocalRadar(point), out Point2D origin);

                        if (found && PlaceRuralArea(origin))
                            placed++;
                    }
                }

                private bool PlaceRuralArea(Point2D origin)
                {
                    if (!GenerateRuralRoads(origin))
                        return false;

                    GenerateRuralBuildings(origin);
                    GenerateRuralUnits(origin);
                    return true;
                }

                private bool FindSettlementSite(Func<Point2D, bool> suitable, out Point2D origin)
                {
                    for (int attempt = 0; attempt < 20; attempt++)
                    {
                        MapTile cell = PickClearMapCell();
                        if (cell != null && suitable(cell.CoordsToPoint()))
                        {
                            origin = cell.CoordsToPoint();

                            return true;
                        }
                    }

                    origin = default;

                    return false;
                }

                private MapTile PickClearMapCell()
                {
                    for (int attempt = 0; attempt <= 200; attempt++)
                    {
                        MapTile cell = PickMapCell();
                        if (IsClear(cell.CoordsToPoint()) && cell.Overlay == null && !IsOccupied(cell))
                            return cell;
                    }

                    return null;
                }

                private MapTile PickMapCell()
                {
                    MapTile cell;
                    do
                    {
                        cell = cellGrid[random.Pick(0, cellGrid.Length - 1)];
                    }
                    while (cell == null);

                    return cell;
                }

                private bool AreaIsCliffFree(Point2D point)
                {
                    int cliff = tileStart("CliffSet");
                    int ramps = tileStart("SlopeSetPieces");
                    for (int x = point.X - 7; x < point.X + 7; x++)
                    {
                        for (int y = point.Y - 7; y < point.Y + 7; y++)
                        {
                            int index = TileAt(new Point2D(x, y));
                            if (InTileSet(index, cliff, 40) || InTileSet(index, ramps, 10))
                                return false;
                        }
                    }

                    return true;
                }

                private List<Point2D> CreateUrbanArea(Point2D origin, int size)
                {
                    if (map.GetTile(origin) == null)
                        return null;

                    int pavement = tileStart("PaveTile");
                    int misc = tileStart("MiscPaveTile");
                    var area = new List<Point2D>();
                    var visited = new HashSet<Point2D> { origin };
                    var pending = new NativePriorityQueue<Point2D>();
                    pending.Add(origin, 0f);
                    while (area.Count < size && pending.TryTake(out Point2D point))
                    {
                        MapTile cell = map.GetTileOrFail(point);
                        cell.TileIndex = pavement;
                        area.Add(point);
                        foreach (Point2D offset in adjacent)
                        {
                            Point2D neighbor = point + offset;
                            MapTile other = map.GetTile(neighbor);
                            if (other == null || !IsClear(neighbor) || other.Overlay != null ||
                                    IsOccupied(other) || other.Level != cell.Level || protectedGround.Contains(neighbor) || !visited.Add(neighbor))
                            {
                                continue;
                            }

                            int distance = Math.Max(Math.Abs(origin.X - neighbor.X), Math.Abs(origin.Y - neighbor.Y));
                            float score = (float)((random.NextValue() * 3.0) * (1.0 / uint.MaxValue) + distance);
                            pending.Add(neighbor, score);
                        }
                    }

                    Rectangle bounds = BoundingRect(area);
                    if (area.Count <= 100 || bounds.Width * bounds.Height >= area.Count * 1.6)
                    {
                        foreach (Point2D point in area)
                            map.GetTileOrFail(point).TileIndex = clearTile;

                        return null;
                    }

                    for (int index = area.Count - 1; index >= 0; index--)
                    {
                        Point2D point = area[index];
                        foreach (Point2D offset in adjacent)
                        {
                            MapTile neighbor = map.GetTile(point + offset);
                            if (neighbor == null || neighbor.TileIndex != pavement)
                            {
                                area.RemoveAt(index);
                                break;
                            }
                        }
                    }

                    if (area.Count == 0)
                        return null;

                    protectedGround.UnionWith(area);
                    int patches = area.Count / 3;
                    for (int patch = 0; patch < patches; patch++)
                    {
                        Point2D point = area[random.Pick(0, area.Count - 1)];
                        int variant = random.Pick(0, 6);
                        if (variant > 3 && !CanStampCityPavement(point, pavement))
                            continue;

                        PlaceTile(misc + variant, point);
                    }

                    return area;
                }

                private bool CanStampCityPavement(Point2D origin, int pavement)
                {
                    for (int x = 0; x < 2; x++)
                    {
                        for (int y = 0; y < 2; y++)
                        {
                            Point2D point = origin + new Point2D(x, y);
                            if (!protectedGround.Contains(point) || TileAt(point) != pavement)
                                return false;
                        }
                    }

                    return true;
                }

                private static Rectangle BoundingRect(IReadOnlyList<Point2D> points)
                {
                    int left = 999, top = 999, right = 0, bottom = 0;
                    foreach (Point2D point in points)
                    {
                        left = Math.Min(left, point.X);
                        top = Math.Min(top, point.Y);
                        right = Math.Max(right, point.X);
                        bottom = Math.Max(bottom, point.Y);
                    }

                    return new Rectangle(left, top, right - left + 1, bottom - top + 1);
                }

                private int TileAt(Point2D point) => map.GetTile(point)?.TileIndex ?? ushort.MaxValue;

                private bool IsClear(Point2D point)
                {
                    int index = TileAt(point);
                    return index == clearTile || index == ushort.MaxValue;
                }

                private static bool IsOccupied(MapTile cell) =>
                    cell.TerrainObject != null || cell.Structures.Count > 0 || cell.Vehicles.Count > 0 ||
                    cell.Aircraft.Count > 0 || cell.GetFirstInfantry() != null;

                private TmpImage TilePart(MapTile cell)
                {
                    ITileImage tile = currentTile(cell.TileIndex == ushort.MaxValue ? clearTile : cell.TileIndex);
                    return cell.SubTileIndex < tile.SubTileCount ? tile.GetSubTile(cell.SubTileIndex)?.TmpImage : null;
                }

                private RampType GetRamp(MapTile cell)
                {
                    if (cell == null)
                        return RampType.None;

                    return stampedRamps.TryGetValue(cell.CoordsToPoint(), out RampType ramp)
                        ? ramp : (TilePart(cell)?.RampType ?? RampType.None);
                }

                private bool IsInLocalRadar(Point2D point) =>
                    map.GetTile(point) is MapTile cell &&
                    InNativeRadarArea(point, cell.Level, GetRamp(cell), map.Size.X, map.LocalSize);

                private void PlaceTile(int tileIndex, Point2D origin)
                {
                    ITileImage image = currentTile(tileIndex);
                    for (int sub = 0; sub < image.SubTileCount; sub++)
                    {
                        Point2D? offset = image.GetSubTileCoordOffset(sub);
                        if (!offset.HasValue)
                            continue;

                        Point2D point = origin + offset.Value;
                        MapTile cell = map.GetTile(point);
                        if (cell == null)
                            continue;

                        TmpImage part = image.GetSubTile(sub).TmpImage;
                        cell.ChangeTileIndex(tileIndex, (byte)sub);
                        stampedRamps[point] = part.RampType;
                    }
                }

                private bool IsLandRock(MapTile cell) => rockLand.Contains(cell.CoordsToPoint());

                private void UpdateRockLand(MapTile cell, TmpImage part)
                {
                    const int cliffHeight = 4;
                    Point2D point = cell.CoordsToPoint();
                    byte terrain = part?.TerrainType ?? 0;
                    OverlayType overlay = cell.Overlay?.OverlayType;
                    bool usesOverlayLand = overlay?.NoUseTileLandType == true ||
                        overlay?.Land == MapEditorLibrary.Models.Enums.LandType.Railroad;
                    bool rock = usesOverlayLand ? overlay.Land == MapEditorLibrary.Models.Enums.LandType.Rock : terrain is 7 or 8 or 15;
                    bool clearLand = !usesOverlayLand && (terrain is 0 or 1 or 2 or 3 or 4 or 9 or 10 or 13) &&
                        overlay?.Tiberium != true;
                    if (rock || (impassableCliffBacks && clearLand &&
                        cliffBackOffsets.Any(offset => map.GetTile(point + offset)?.Level >= cell.Level + cliffHeight)))
                    {
                        rockLand.Add(point);
                    }
                    else
                    {
                        rockLand.Remove(point);
                    }
                }

                private void RecalculateSettlementCell(MapTile cell)
                {
                    TmpImage part = TilePart(cell);
                    Point2D point = cell.CoordsToPoint();
                    stampedRamps[point] = part?.RampType ?? RampType.None;
                    UpdateRockLand(cell, part);
                    FixupPavementLAT(cell);
                }

                private void FixupPavementLAT(MapTile cell)
                {
                    Point2D point = cell.CoordsToPoint();
                    int transition = tileStart("ClearToPaveLat");
                    int pavement = tileStart("PaveTile");
                    if (transition < 0 || (cell.TileIndex != pavement && !InTileSet(cell.TileIndex, transition, 16)))
                        return;

                    int misc = tileStart("MiscPaveTile");
                    int medians = tileStart("Medians");
                    int roads = tileStart("PavedRoads");
                    int mask = 0;
                    for (int face = 0; face < adjacent.Length; face += 2)
                    {
                        int index = TileAt(point + adjacent[face]);
                        if (index != pavement && !InTileSet(index, transition, 16) &&
                            !InTileSet(index, misc, 14) && !InTileSet(index, medians, 14) &&
                            !InTileSet(index, roads, PavedRoadCount))
                        {
                            mask |= 1 << (face / 2);
                        }
                    }

                    cell.TileIndex = mask == 0 ? pavement : transition + mask;
                }

                private static readonly Point2D[] urbanPavementSizes =
                {
                    new(6, 4), new(4, 6), new(4, 4), new(4, 2), new(2, 4)
                };

                public void GenerateUrbanRoads(List<Point2D> cells)
                {
                    Rectangle bounds = BoundingRect(cells);
                    int roads = tileStart("PavedRoads");
                    int ends = tileStart("PavedRoadEnds");

                    if (bounds.Height > 5)
                    {
                        var start = new Point2D(bounds.Left, bounds.Top + 2);
                        int remaining = bounds.Height - 2;
                        while (remaining > 3)
                        {
                            Point2D junction = PlanPavedRoadJunction(start, bounds, false);
                            Point2D end = PlanPavedRoad(junction, bounds, false);
                            bool placed = end != Point2D.Zero && end.X - junction.X >= 6;
                            if (placed)
                                PlaceHorizontalUrbanRoad(junction, end, roads, ends);

                            int advance = placed ? 10 : 2;
                            start.Y += advance;
                            remaining -= advance;
                        }
                    }

                    if (bounds.Width > 8)
                    {
                        int remaining = bounds.Width - 5;
                        int medians = tileStart("Medians");
                        var start = new Point2D(bounds.Left + 5, bounds.Top);
                        while (remaining > 3)
                        {
                            Point2D junction = PlanPavedRoadJunction(start, bounds, true);
                            Point2D end = PlanPavedRoad(junction, bounds, true);
                            bool placed = end != Point2D.Zero && end.Y - junction.Y >= 6;
                            if (placed)
                                PlaceVerticalUrbanRoad(junction, end, roads, ends, medians);

                            int advance = placed ? 10 : 2;
                            start.X += advance;
                            remaining -= advance;
                        }
                    }
                }

                private void PlaceHorizontalUrbanRoad(Point2D junction, Point2D end, int roads, int ends)
                {
                    bool extend = CanPlacePavedRoad(new Rectangle(junction.X - 4, junction.Y, 4, 3), false, false) && random.Pick(0, 1) != 0;
                    PlacePavedRoadEnd(roads, ends, junction, RoadEnd.West, extend, PlaceTile);

                    for (int x = junction.X + 1; x < end.X; x++)
                        PlaceTile(roads, new Point2D(x, junction.Y));

                    extend = CanPlacePavedRoad(new Rectangle(end.X, end.Y, 4, 3), false, false) && random.Pick(0, 1) != 0;
                    PlacePavedRoadEnd(roads, ends, end, RoadEnd.East, extend, PlaceTile);
                }

                private void PlaceVerticalUrbanRoad(Point2D cursor, Point2D end, int roads, int ends, int medians)
                {
                    bool inSegment = false;
                    bool initial = true;
                    bool medianPending = false;
                    bool medianFlip = false;

                    // Check the final strip for an existing road before laying a cap across it.
                    while (cursor.Y <= end.Y)
                    {
                        if (!inSegment)
                        {
                            if (end.Y - cursor.Y < 2)
                                return;

                            var junction = new Rectangle(cursor.X, cursor.Y - 3, 3, 4);
                            if (initial && CanPlacePavedRoad(junction, false, false) && random.Pick(0, 1) != 0)
                            {
                                PlacePavedRoadEnd(roads, ends, cursor, RoadEnd.North, true, PlaceTile);
                                inSegment = true;
                            }
                            else if (CanPlacePavedRoadJunction(junction, roads, medians))
                            {
                                PlaceTile(roads + 5, cursor - new Point2D(0, 3));
                                PlaceTile(roads + 1, cursor);
                                inSegment = true;
                            }
                            // Leave room for a straight section between two caps.
                            else if (CanPlacePavedRoad(new Rectangle(cursor.X, cursor.Y, 3, 3), false, false))
                            {
                                PlacePavedRoadEnd(roads, ends, cursor, RoadEnd.North, false, PlaceTile);
                                inSegment = true;
                            }
                        }
                        else if (CanPlacePavedRoad(new Rectangle(cursor.X, cursor.Y, 3, 1), false, false))
                        {
                            if (cursor.Y == end.Y)
                                break;

                            PlaceTile(roads + 1, cursor);
                            if (medianPending)
                            {
                                PlaceTile(medians + (medianFlip ? 5 : 4), cursor + new Point2D(1, 0));
                                medianFlip = false;
                            }
                        }
                        else
                        {
                            if (medianPending)
                            {
                                PlaceTile(medians + 3, cursor + new Point2D(1, -1));
                                medianPending = false;
                            }

                            if (CanPlacePavedRoadJunction(new Rectangle(cursor.X, cursor.Y, 3, 4), roads, medians))
                            {
                                if (end.Y - cursor.Y < 4)
                                {
                                    PlaceTile(roads + 7, cursor);
                                    return;
                                }

                                if (CanPlacePavedRoad(new Rectangle(cursor.X, cursor.Y + 3, 3, 2), false, false) && end.Y - cursor.Y > 5)
                                {
                                    medianPending = true;
                                    medianFlip = true;
                                }

                                PlaceTile(roads + 3, cursor);
                                if (CanPlacePavedRoad(new Rectangle(cursor.X - 1, cursor.Y, 1, 3), true, false))
                                    PlaceTile(medians + 12, cursor - new Point2D(1, 0));
                                if (CanPlacePavedRoad(new Rectangle(cursor.X + 3, cursor.Y, 1, 3), true, false))
                                    PlaceTile(medians + 12, cursor + new Point2D(3, 0));

                                cursor.Y += 2;
                            }
                            else
                            {
                                PlacePavedRoadEnd(roads, ends, cursor - new Point2D(0, 1), RoadEnd.South, false, PlaceTile);
                                var median = cursor + new Point2D(1, -2);
                                while (InTileSet(TileAt(median), medians, 14))
                                {
                                    map.GetTileOrFail(median).ChangeTileIndex(roads + 1, 1);
                                    median.Y--;
                                }

                                inSegment = false;
                            }
                        }

                        initial = false;
                        cursor.Y++;
                    }

                    if (!inSegment)
                        return;

                    if (medianPending)
                        PlaceTile(medians + 3, cursor + new Point2D(1, -1));

                    bool extend = CanPlacePavedRoad(new Rectangle(cursor.X, cursor.Y, 3, 4), false, false) && random.Pick(0, 1) != 0;
                    PlacePavedRoadEnd(roads, ends, cursor, RoadEnd.South, extend, PlaceTile);
                }

                private Point2D PlanPavedRoadJunction(Point2D start, Rectangle bounds, bool south)
                {
                    int pavement = tileStart("PaveTile");
                    Point2D step = south ? new Point2D(0, 1) : new Point2D(1, 0);
                    Point2D cursor = start;

                    while (cursor.X < bounds.Right && cursor.Y < bounds.Bottom && TileAt(cursor) != pavement)
                        cursor += step;
                    while (cursor.X < bounds.Right && cursor.Y < bounds.Bottom &&
                        !CanPlacePavedRoad(PavedRoadPlanningStrip(cursor, south), south, south))
                    {
                        cursor += step;
                    }

                    if (cursor.X >= bounds.Right || cursor.Y >= bounds.Bottom)
                        return Point2D.Zero;

                    int length = Math.Max(cursor.X - start.X, cursor.Y - start.Y);
                    if (length > 0)
                    {
                        int shorten = random.Pick(0, length);
                        for (int i = 0; i < shorten; i++)
                        {
                            Point2D back = cursor - step;
                            if (!CanPlacePavedRoad(PavedRoadPlanningStrip(back, south), false, false))
                                break;

                            cursor = back;
                        }
                    }

                    return cursor;
                }

                private Point2D PlanPavedRoad(Point2D start, Rectangle bounds, bool south)
                {
                    if (start == Point2D.Zero)
                        return Point2D.Zero;

                    Point2D step = south ? new Point2D(0, 1) : new Point2D(1, 0);
                    Point2D cursor = start;
                    while (cursor.X <= bounds.Right && cursor.Y <= bounds.Bottom &&
                        CanPlacePavedRoad(PavedRoadPlanningStrip(cursor, south), south, south))
                    {
                        cursor += step;
                    }

                    cursor -= step;
                    int length = Math.Max(cursor.X - start.X, cursor.Y - start.Y);
                    if (length > 6)
                    {
                        int shorten = random.Pick(0, 3);
                        if (south)
                            cursor.Y -= shorten;
                        else
                            cursor.X -= shorten;
                    }

                    return cursor;
                }

                private static Rectangle PavedRoadPlanningStrip(Point2D point, bool south) => south
                    ? new Rectangle(point.X - 3, point.Y, 9, 1)
                    : new Rectangle(point.X, point.Y - 3, 1, 9);

                private bool CanPlacePavedRoad(Rectangle rect, bool overlapRoad, bool overlapRoadEnd) =>
                    CanPlaceNativePavedRoad(map, clearTile, tileStart, rect, overlapRoad, overlapRoadEnd, protectedGround: protectedGround);

                private bool CanPlacePavedRoadJunction(Rectangle rect, int roads, int medians)
                {
                    if (!RoadAreaInRadar(rect))
                        return false;

                    for (int y = rect.Top; y < rect.Top + 3; y++)
                    {
                        for (int x = rect.Left; x < rect.Left + 3; x++)
                        {
                            int index = TileAt(new Point2D(x, y));
                            if (!InTileSet(index, roads, 2) && !InTileSet(index, medians, 14))
                                return false;
                        }
                    }

                    return CanPlacePavedRoad(new Rectangle(rect.Left, rect.Top + 3, 3, 1), false, false);
                }

                private bool RoadAreaInRadar(Rectangle rect) =>
                    map.GetTile(rect.Left, rect.Top) != null &&
                    map.GetTile(rect.Right - 1, rect.Top) != null &&
                    map.GetTile(rect.Left, rect.Bottom - 1) != null &&
                    map.GetTile(rect.Right - 1, rect.Bottom - 1) != null;

                public void GenerateUrbanPavement(List<Point2D> cells)
                {
                    int target = cells.Count / 50;
                    int placed = 0;
                    int pavement = tileStart("PaveTile");
                    int misc = tileStart("MiscPaveTile");
                    for (int tries = 0; tries < 10 * target && placed < target; tries++)
                    {
                        Point2D anchor = cells[random.Pick(0, cells.Count - 1)];
                        foreach (Point2D size in urbanPavementSizes)
                        {
                            var area = new Rectangle(anchor.X, anchor.Y, size.X, size.Y);
                            if (!CanPlaceMiscPavement(area, pavement, misc))
                                continue;

                            int tile = misc + 8 + random.Pick(0, 5);
                            for (int y = area.Top; y < area.Bottom; y += 2)
                            {
                                for (int x = area.Left; x < area.Right; x += 2)
                                    PlaceTile(tile, new Point2D(x, y));
                            }

                            placed++;
                            break;
                        }
                    }
                }

                private bool CanPlaceMiscPavement(Rectangle rect, int pavement, int misc)
                {
                    if (!RoadAreaInRadar(rect))
                        return false;

                    for (int y = rect.Top; y < rect.Bottom; y++)
                    {
                        for (int x = rect.Left; x < rect.Right; x++)
                        {
                            MapTile cell = map.GetTileOrFail(new Point2D(x, y));
                            if ((cell.TileIndex != pavement && !InTileSet(cell.TileIndex, misc, 8)) ||
                                cell.Overlay != null || IsOccupied(cell))
                            {
                                return false;
                            }
                        }
                    }

                    return true;
                }

                private const int DirtRoadCurveCount = 24;
                private const int DirtRoadJunctionCount = 11;
                private const int DirtRoadStraightCount = 66;
                private const int DirtRoadTileCount = DirtRoadCurveCount + DirtRoadJunctionCount + DirtRoadStraightCount;
                private const int DirtRoadSlopeCount = 8;

                private enum DirtFacing
                {
                    N, NE, E, SE, S, SW, W, NW
                }

                private readonly record struct DirtRoadLink(int X, int Y, DirtFacing Facing)
                {
                    public Point2D Offset => new Point2D(X, Y);
                }

                private static readonly DirtRoadLink[][] dirtRoadLinks =
                {
                    new DirtRoadLink[] { new(0, 0, DirtFacing.N), new(2, 0, DirtFacing.NE) }, // 0
                    new DirtRoadLink[] { new(0, 0, DirtFacing.N), new(1, 0, DirtFacing.E) }, // 1
                    new DirtRoadLink[] { new(0, 0, DirtFacing.N), new(1, 1, DirtFacing.SE) }, // 2
                    new DirtRoadLink[] { new(0, 0, DirtFacing.N), new(1, 0, DirtFacing.SW) }, // 3
                    new DirtRoadLink[] { new(0, 0, DirtFacing.N), new(0, 0, DirtFacing.W) }, // 4
                    new DirtRoadLink[] { new(1, 0, DirtFacing.N), new(1, 1, DirtFacing.NW) }, // 5
                    new DirtRoadLink[] { new(1, 0, DirtFacing.NE), new(1, 1, DirtFacing.E) }, // 6
                    new DirtRoadLink[] { new(1, 0, DirtFacing.NE), new(1, 1, DirtFacing.SE) }, // 7
                    new DirtRoadLink[] { new(1, 0, DirtFacing.NE), new(0, 1, DirtFacing.S) }, // 8
                    new DirtRoadLink[] { new(1, 0, DirtFacing.NE), new(0, 0, DirtFacing.W) }, // 9
                    new DirtRoadLink[] { new(2, 0, DirtFacing.NE), new(1, 1, DirtFacing.NW) }, // 10
                    new DirtRoadLink[] { new(2, 0, DirtFacing.NE), new(0, 0, DirtFacing.N) }, // 11
                    new DirtRoadLink[] { new(1, 0, DirtFacing.E), new(1, 2, DirtFacing.SE) }, // 12
                    new DirtRoadLink[] { new(1, 0, DirtFacing.E), new(0, 1, DirtFacing.S) }, // 13
                    new DirtRoadLink[] { new(1, 0, DirtFacing.E), new(1, 0, DirtFacing.SW) }, // 14
                    new DirtRoadLink[] { new(1, 0, DirtFacing.E), new(1, 1, DirtFacing.NW) }, // 15
                    new DirtRoadLink[] { new(2, 1, DirtFacing.SE), new(0, 1, DirtFacing.S) }, // 16
                    new DirtRoadLink[] { new(1, 1, DirtFacing.SE), new(1, 0, DirtFacing.SW) }, // 17
                    new DirtRoadLink[] { new(1, 1, DirtFacing.SE), new(0, 0, DirtFacing.W) }, // 18
                    new DirtRoadLink[] { new(1, 1, DirtFacing.S), new(1, 0, DirtFacing.SW) }, // 19
                    new DirtRoadLink[] { new(0, 1, DirtFacing.S), new(0, 0, DirtFacing.W) }, // 20
                    new DirtRoadLink[] { new(0, 1, DirtFacing.S), new(1, 1, DirtFacing.NW) }, // 21
                    new DirtRoadLink[] { new(1, 1, DirtFacing.SW), new(1, 1, DirtFacing.NW) }, // 22
                    new DirtRoadLink[] { new(0, 1, DirtFacing.W), new(1, 1, DirtFacing.NW) }, // 23
                    new DirtRoadLink[] { new(0, 0, DirtFacing.N), new(1, 0, DirtFacing.E), new(0, 1, DirtFacing.S) }, // 24
                    new DirtRoadLink[] { new(1, 0, DirtFacing.E), new(0, 1, DirtFacing.S), new(0, 0, DirtFacing.W) }, // 25
                    new DirtRoadLink[] { new(0, 0, DirtFacing.N), new(0, 1, DirtFacing.S), new(0, 0, DirtFacing.W) }, // 26
                    new DirtRoadLink[] { new(0, 0, DirtFacing.N), new(1, 0, DirtFacing.E), new(0, 0, DirtFacing.W) }, // 27
                    new DirtRoadLink[] { new(0, 0, DirtFacing.N), new(1, 0, DirtFacing.E), new(0, 1, DirtFacing.S), new(0, 0, DirtFacing.W) }, // 28
                    new DirtRoadLink[] { new(2, 0, DirtFacing.NE), new(2, 2, DirtFacing.SE), new(1, 1, DirtFacing.SW) }, // 29
                    new DirtRoadLink[] { new(1, 1, DirtFacing.NW), new(1, 1, DirtFacing.SW), new(2, 2, DirtFacing.SE) }, // 30
                    new DirtRoadLink[] { new(2, 0, DirtFacing.NE), new(1, 1, DirtFacing.NW), new(1, 1, DirtFacing.SW) }, // 31
                    new DirtRoadLink[] { new(1, 1, DirtFacing.NW), new(2, 0, DirtFacing.NE), new(2, 2, DirtFacing.SE) }, // 32
                    new DirtRoadLink[] { new(1, 1, DirtFacing.NW), new(1, 1, DirtFacing.SW), new(2, 0, DirtFacing.NE), new(2, 2, DirtFacing.SE) }, // 33
                    new DirtRoadLink[] { new(3, 0, DirtFacing.NE), new(3, 2, DirtFacing.E), new(0, 2, DirtFacing.W) }, // 34
                    new DirtRoadLink[] { new(3, 0, DirtFacing.NE), new(1, 2, DirtFacing.SW) }, // 35
                    new DirtRoadLink[] { new(3, 0, DirtFacing.NE), new(1, 2, DirtFacing.SW) }, // 36
                    new DirtRoadLink[] { new(3, 0, DirtFacing.NE), new(1, 2, DirtFacing.SW) }, // 37
                    new DirtRoadLink[] { new(3, 0, DirtFacing.NE), new(1, 2, DirtFacing.SW) }, // 38
                    new DirtRoadLink[] { new(2, 0, DirtFacing.NE), new(1, 1, DirtFacing.SW) }, // 39
                    new DirtRoadLink[] { new(1, 0, DirtFacing.NE), new(1, 0, DirtFacing.SW) }, // 40
                    new DirtRoadLink[] { new(1, 0, DirtFacing.NE), new(1, 0, DirtFacing.SW) }, // 41
                    new DirtRoadLink[] { new(1, 2, DirtFacing.SW) }, // 42
                    new DirtRoadLink[] { new(1, 1, DirtFacing.SW) }, // 43
                    new DirtRoadLink[] { new(1, 1, DirtFacing.SW) }, // 44
                    new DirtRoadLink[] { new(3, 0, DirtFacing.NE) }, // 45
                    new DirtRoadLink[] { new(2, 0, DirtFacing.NE) }, // 46
                    new DirtRoadLink[] { new(2, 0, DirtFacing.NE) }, // 47
                    new DirtRoadLink[] { new(4, 0, DirtFacing.NE), new(1, 1, DirtFacing.SW) }, // 48
                    new DirtRoadLink[] { new(2, 0, DirtFacing.NE), new(1, 3, DirtFacing.SW) }, // 49
                    Array.Empty<DirtRoadLink>(), // 50
                    new DirtRoadLink[] { new(0, 0, DirtFacing.W), new(3, 0, DirtFacing.E) }, // 51
                    new DirtRoadLink[] { new(0, 0, DirtFacing.W), new(3, 0, DirtFacing.E) }, // 52
                    new DirtRoadLink[] { new(0, 0, DirtFacing.W), new(3, 0, DirtFacing.E) }, // 53
                    new DirtRoadLink[] { new(0, 0, DirtFacing.W), new(3, 0, DirtFacing.E) }, // 54
                    new DirtRoadLink[] { new(0, 0, DirtFacing.W), new(2, 0, DirtFacing.E) }, // 55
                    new DirtRoadLink[] { new(0, 0, DirtFacing.W), new(1, 0, DirtFacing.E) }, // 56
                    new DirtRoadLink[] { new(0, 0, DirtFacing.W), new(0, 0, DirtFacing.E) }, // 57
                    new DirtRoadLink[] { new(0, 0, DirtFacing.W), new(0, 0, DirtFacing.E) }, // 58
                    new DirtRoadLink[] { new(0, 0, DirtFacing.W) }, // 59
                    new DirtRoadLink[] { new(0, 0, DirtFacing.W) }, // 60
                    new DirtRoadLink[] { new(0, 1, DirtFacing.W) }, // 61
                    new DirtRoadLink[] { new(2, 0, DirtFacing.E) }, // 62
                    new DirtRoadLink[] { new(1, 0, DirtFacing.E) }, // 63
                    new DirtRoadLink[] { new(1, 0, DirtFacing.E) }, // 64
                    new DirtRoadLink[] { new(0, 0, DirtFacing.W), new(3, 1, DirtFacing.E) }, // 65
                    new DirtRoadLink[] { new(0, 1, DirtFacing.W), new(3, 0, DirtFacing.E) }, // 66
                    Array.Empty<DirtRoadLink>(), // 67
                    new DirtRoadLink[] { new(1, 1, DirtFacing.NW), new(3, 3, DirtFacing.SE) }, // 68
                    new DirtRoadLink[] { new(1, 1, DirtFacing.NW), new(3, 3, DirtFacing.SE) }, // 69
                    new DirtRoadLink[] { new(1, 1, DirtFacing.NW), new(3, 3, DirtFacing.SE) }, // 70
                    new DirtRoadLink[] { new(1, 1, DirtFacing.NW), new(3, 3, DirtFacing.SE) }, // 71
                    new DirtRoadLink[] { new(1, 1, DirtFacing.NW), new(2, 2, DirtFacing.SE) }, // 72
                    new DirtRoadLink[] { new(1, 1, DirtFacing.NW), new(1, 1, DirtFacing.SE) }, // 73
                    new DirtRoadLink[] { new(1, 1, DirtFacing.NW), new(1, 1, DirtFacing.SE) }, // 74
                    new DirtRoadLink[] { new(1, 1, DirtFacing.NW) }, // 75
                    new DirtRoadLink[] { new(1, 1, DirtFacing.NW) }, // 76
                    new DirtRoadLink[] { new(1, 1, DirtFacing.NW) }, // 77
                    new DirtRoadLink[] { new(3, 3, DirtFacing.SE) }, // 78
                    new DirtRoadLink[] { new(1, 2, DirtFacing.SE) }, // 79
                    new DirtRoadLink[] { new(2, 2, DirtFacing.SE) }, // 80
                    new DirtRoadLink[] { new(1, 1, DirtFacing.NW), new(4, 2, DirtFacing.SE) }, // 81
                    new DirtRoadLink[] { new(1, 1, DirtFacing.NW), new(2, 4, DirtFacing.SE) }, // 82
                    Array.Empty<DirtRoadLink>(), // 83
                    new DirtRoadLink[] { new(0, 0, DirtFacing.N), new(0, 3, DirtFacing.S) }, // 84
                    new DirtRoadLink[] { new(0, 0, DirtFacing.N), new(0, 3, DirtFacing.S) }, // 85
                    new DirtRoadLink[] { new(0, 0, DirtFacing.N), new(0, 3, DirtFacing.S) }, // 86
                    new DirtRoadLink[] { new(0, 0, DirtFacing.N), new(0, 3, DirtFacing.S) }, // 87
                    new DirtRoadLink[] { new(0, 0, DirtFacing.N), new(0, 2, DirtFacing.S) }, // 88
                    new DirtRoadLink[] { new(0, 0, DirtFacing.N), new(0, 1, DirtFacing.S) }, // 89
                    new DirtRoadLink[] { new(0, 0, DirtFacing.N), new(0, 0, DirtFacing.S) }, // 90
                    new DirtRoadLink[] { new(0, 0, DirtFacing.N), new(0, 0, DirtFacing.S) }, // 91
                    new DirtRoadLink[] { new(0, 3, DirtFacing.S) }, // 92
                    new DirtRoadLink[] { new(0, 2, DirtFacing.S) }, // 93
                    new DirtRoadLink[] { new(0, 2, DirtFacing.S) }, // 94
                    new DirtRoadLink[] { new(0, 0, DirtFacing.N) }, // 95
                    new DirtRoadLink[] { new(0, 0, DirtFacing.N) }, // 96
                    new DirtRoadLink[] { new(0, 0, DirtFacing.N) }, // 97
                    new DirtRoadLink[] { new(1, 0, DirtFacing.N), new(0, 3, DirtFacing.S) }, // 98
                    new DirtRoadLink[] { new(0, 0, DirtFacing.N), new(1, 3, DirtFacing.S) }, // 99
                    Array.Empty<DirtRoadLink>(), // 100
                    new DirtRoadLink[] { new(0, 0, DirtFacing.W), new(0, 0, DirtFacing.E) }, // 101
                    new DirtRoadLink[] { new(0, 0, DirtFacing.W), new(0, 0, DirtFacing.E) }, // 102
                    new DirtRoadLink[] { new(0, 0, DirtFacing.N), new(0, 0, DirtFacing.S) }, // 103
                    new DirtRoadLink[] { new(0, 0, DirtFacing.N), new(0, 0, DirtFacing.S) }, // 104
                    new DirtRoadLink[] { new(0, 0, DirtFacing.W), new(0, 0, DirtFacing.E) }, // 105
                    new DirtRoadLink[] { new(0, 0, DirtFacing.W), new(0, 0, DirtFacing.E) }, // 106
                    new DirtRoadLink[] { new(0, 0, DirtFacing.N), new(0, 0, DirtFacing.S) }, // 107
                    new DirtRoadLink[] { new(0, 0, DirtFacing.N), new(0, 0, DirtFacing.S) }, // 108
                };

                // The order within each facing and way count determines the RNG-selected search order.
                private static readonly int[][][] dirtRoadLibrary =
                {
                    new int[][] // N
                    {
                        new int[] { 95, 96, 97 },
                        new int[] { 0, 1, 2, 3, 4, 5, 11, 84, 85, 86, 87, 88, 89, 90, 91, 98, 99 },
                        new int[] { 24, 26, 27 },
                        new int[] { 28 },
                    },
                    new int[][] // NE
                    {
                        new int[] { 45, 46, 47 },
                        new int[] { 0, 6, 7, 8, 9, 10, 11, 35, 36, 37, 38, 39, 40, 41, 48, 49 },
                        new int[] { 29, 31, 32, 34 },
                        new int[] { 33 },
                    },
                    new int[][] // E
                    {
                        new int[] { 62, 63, 64 },
                        new int[] { 1, 6, 12, 13, 14, 15, 51, 52, 53, 54, 55, 56, 57, 58, 65, 66 },
                        new int[] { 24, 25, 27, 34 },
                        new int[] { 28 },
                    },
                    new int[][] // SE
                    {
                        new int[] { 78, 79, 80 },
                        new int[] { 2, 7, 12, 16, 17, 18, 68, 69, 70, 71, 72, 73, 74, 81, 82 },
                        new int[] { 29, 30, 32 },
                        new int[] { 33 },
                    },
                    new int[][] // S
                    {
                        new int[] { 92, 93, 94 },
                        new int[] { 8, 13, 16, 19, 20, 21, 84, 85, 86, 87, 88, 89, 90, 91, 98, 99 },
                        new int[] { 24, 25, 26 },
                        new int[] { 28 },
                    },
                    new int[][] // SW
                    {
                        new int[] { 42, 43, 44 },
                        new int[] { 3, 14, 17, 19, 22, 35, 36, 37, 38, 39, 40, 41, 48, 49 },
                        new int[] { 29, 30, 31 },
                        new int[] { 33 },
                    },
                    new int[][] // W
                    {
                        new int[] { 59, 60, 61 },
                        new int[] { 4, 9, 18, 20, 23, 51, 52, 53, 54, 55, 56, 57, 58, 65, 66 },
                        new int[] { 25, 26, 27, 34 },
                        new int[] { 28 },
                    },
                    new int[][] // NW
                    {
                        new int[] { 75, 76, 77 },
                        new int[] { 5, 10, 15, 21, 22, 23, 68, 69, 70, 71, 72, 73, 74, 81, 82 },
                        new int[] { 30, 31, 32 },
                        new int[] { 33 },
                    },
                };

                private readonly record struct DirtRoadPlacement(int Tile, Point2D Origin, int BackLink);
                private readonly record struct DirtRoadNode(DirtRoadPlacement? Road, DirtRoadPlacement? Cap);

                private readonly HashSet<Point2D> dirtRoadReservations = new();
                private int dirtRoadCurveStart;
                private int dirtRoadJunctionStart;
                private int dirtRoadSlopeStart;
                private int dirtRoadRampStart = -1;
                private int dirtRoadRampSmoothStart = -1;

                private void InitDirtRoads()
                {
                    dirtRoadCurveStart = tileStart("DirtRoadCurve");
                    dirtRoadJunctionStart = tileStart("DirtRoadJunction");
                    dirtRoadSlopeStart = tileStart("DirtRoadSlopes");
                    dirtRoadRampStart = tileStart("RampBase");
                    dirtRoadRampSmoothStart = tileStart("RampSmooth");
                }

                private bool GenerateRuralRoads(Point2D origin)
                {
                    int offset = random.Pick(0, DirtRoadJunctionCount - 1);
                    int junction = -1;
                    for (int attempt = 0; attempt < DirtRoadJunctionCount; attempt++)
                    {
                        int candidate = dirtRoadJunctionStart + (offset + attempt) % DirtRoadJunctionCount;
                        if (CanPlaceTerrainTile(candidate, origin, false, false))
                        {
                            junction = candidate;
                            break;
                        }
                    }

                    if (junction == -1)
                        return false;

                    var queue = new Queue<DirtRoadNode>();
                    queue.Enqueue(new DirtRoadNode(new DirtRoadPlacement(junction, origin, -1), null));
                    var children = new List<DirtRoadNode>(4);
                    int processed = 0;
                    while (queue.Count > 0 && queue.Count < 1020)
                    {
                        DirtRoadNode node = queue.Dequeue();
                        children.Clear();
                        if (node.Road is DirtRoadPlacement road)
                        {
                            if (node.Cap is DirtRoadPlacement previousCap)
                                MarkDirtRoad(previousCap, false);

                            PlaceTile(road.Tile, road.Origin);
                            DirtRoadLink[] links = dirtRoadLinks[DirtRoadTileIndex(road.Tile)];
                            bool success = true;
                            if (links.Length > 1)
                            {
                                for (int i = 0; i < links.Length; i++)
                                {
                                    if (i == road.BackLink)
                                        continue;

                                    DirtRoadLink link = links[i];
                                    int facing = (int)link.Facing;
                                    int reverse = (facing + 4) & 7;
                                    Point2D connection = road.Origin + link.Offset + adjacent[facing];
                                    if (FindDirtRoadTile(reverse, connection, 1) is not DirtRoadPlacement cap)
                                    {
                                        success = false;
                                        break;
                                    }

                                    DirtRoadPlacement? continuation = FindDirtRoadTile(reverse, connection, 4);
                                    if (continuation is DirtRoadPlacement reservedRoad)
                                        MarkDirtRoad(reservedRoad, true);

                                    MarkDirtRoad(cap, true);
                                    children.Add(new DirtRoadNode(continuation, cap));
                                }
                            }

                            if (success)
                            {
                                foreach (DirtRoadNode child in children)
                                    queue.Enqueue(child);
                            }
                            else
                            {
                                RemoveDirtRoad(road);
                                foreach (DirtRoadNode child in children)
                                {
                                    if (child.Road is DirtRoadPlacement reservedRoad)
                                        MarkDirtRoad(reservedRoad, false);
                                    if (child.Cap is DirtRoadPlacement reservedCap)
                                        MarkDirtRoad(reservedCap, false);
                                }

                                if (node.Cap is DirtRoadPlacement cap)
                                    PlaceTile(cap.Tile, cap.Origin);
                            }
                        }
                        else if (node.Cap is DirtRoadPlacement cap)
                        {
                            PlaceTile(cap.Tile, cap.Origin);
                        }

                        processed++;
                    }

                    // At the queue limit the engine stamps the caps and leaves the reservations intact.
                    while (queue.Count != 0)
                    {
                        DirtRoadNode node = queue.Dequeue();
                        if (node.Cap is DirtRoadPlacement cap)
                            PlaceTile(cap.Tile, cap.Origin);
                    }

                    return processed > 1;
                }

                private int DirtRoadTileIndex(int tile)
                {
                    if ((uint)(tile - dirtRoadCurveStart) < DirtRoadTileCount)
                        return tile - dirtRoadCurveStart;

                    if (dirtRoadSlopeStart >= 0 && (uint)(tile - dirtRoadSlopeStart) < DirtRoadSlopeCount)
                        return tile - dirtRoadSlopeStart + DirtRoadTileCount;

                    return 0;
                }

                private DirtRoadPlacement? FindDirtRoadTile(int facing, Point2D target, int maxConnections)
                {
                    int initialConnections = maxConnections > 1
                        ? (int)random.NativeTruncatedNormal(2.0, 0.5, 2.0, maxConnections)
                        : 1;
                    int connections = initialConnections;
                    do
                    {
                        int[] tiles = dirtRoadLibrary[facing][connections - 1];
                        int start = connections == 2 && random.Fraction() < 0.7
                            ? random.Pick(7, tiles.Length - 1)
                            : random.Pick(0, tiles.Length - 1);
                        for (int i = 0; i < tiles.Length; i++)
                        {
                            int index = tiles[(start + i) % tiles.Length];
                            DirtRoadLink[] links = dirtRoadLinks[index];
                            int linkIndex = 0;
                            while ((int)links[linkIndex].Facing != facing)
                                linkIndex++;

                            Point2D origin = target - links[linkIndex].Offset;
                            int tile = dirtRoadCurveStart + index;
                            if (CanPlaceTerrainTile(tile, origin, true, true))
                                return new DirtRoadPlacement(tile, origin, linkIndex);
                        }

                        connections = connections == maxConnections ? 1 : connections + 1;
                    }
                    while (connections != initialConnections);

                    return null;
                }

                private bool CanPlaceTerrainTile(int tile, Point2D origin, bool collision, bool inMap)
                {
                    ITileImage image = currentTile(tile);
                    for (int y = 0; y < image.Height; y++)
                    {
                        for (int x = 0; x < image.Width; x++)
                        {
                            Point2D point = origin + new Point2D(x, y);
                            MapTile cell = map.GetTile(point);
                            if (cell == null)
                            {
                                if (inMap)
                                    return false;

                                continue;
                            }

                            TmpImage part = image.GetSubTile(x + y * image.Width)?.TmpImage;
                            if (part == null)
                                continue;

                            int cellTile = cell.TileIndex;
                            bool validTile = cellTile == clearTile || cellTile == ushort.MaxValue ||
                                (dirtRoadRampStart >= 0 && (uint)(cellTile - dirtRoadRampStart) < 20) ||
                                (dirtRoadRampSmoothStart >= 0 && (uint)(cellTile - dirtRoadRampSmoothStart) < 12);
                            if (!validTile || GetRamp(cell) != part.RampType || collision && dirtRoadReservations.Contains(point) ||
                                protectedGround.Contains(point) || cell.Overlay != null || IsOccupied(cell))
                            {
                                return false;
                            }
                        }
                    }

                    return true;
                }

                private IEnumerable<MapTile> DirtRoadCells(DirtRoadPlacement placement)
                {
                    ITileImage image = currentTile(placement.Tile);
                    for (int index = 0; index < image.SubTileCount; index++)
                    {
                        if (image.GetSubTile(index)?.TmpImage != null &&
                            map.GetTile(placement.Origin + new Point2D(index % image.Width, index / image.Width)) is MapTile cell)
                        {
                            yield return cell;
                        }
                    }
                }

                private void MarkDirtRoad(DirtRoadPlacement placement, bool reserved)
                {
                    foreach (MapTile cell in DirtRoadCells(placement))
                    {
                        Point2D point = cell.CoordsToPoint();
                        if (reserved)
                            dirtRoadReservations.Add(point);
                        else
                            dirtRoadReservations.Remove(point);
                    }
                }

                private void RemoveDirtRoad(DirtRoadPlacement placement)
                {
                    // The editor stores a blank cell as the clear tile. Native Remove_Tile leaves the height and Ramp.
                    foreach (MapTile cell in DirtRoadCells(placement))
                        cell.ChangeTileIndex(clearTile, 0);
                }

                private static readonly string[] urbanBuildingNames =
                {
                    "CANEWY01", "CANEWY06", "CANEWY07", "CANEWY08", "CANWY09", "CANEWY10", "CANEWY11", "CANEWY12",
                    "CANEWY13", "CANEWY14", "CANEWY15", "CANEWY16", "CANEWY17", "CANEWY18", "CANWY22", "CANWY23",
                    "CANWY24", "CANWY25", "CANWY26", "CAURB01", "CAURB02", "CAGAS01", "CAWASH03", "CAWASH04",
                    "CAWASH05", "CAWASH06", "CAWASH07", "CAWASH08", "CAWASH10", "CAPARS04", "CAPARS05",
                    "CAPARS06", "CAPARS10", "CAPARS13", "CAPARS14"
                };

                private static readonly string[] ruralBuildingNames =
                {
                    "CAHSE01", "CAHSE02", "CAHSE03", "CAHSE04", "CAHSE05", "CAHSE06", "CAHSE07",
                    "CAFARM01", "CAFARM02", "CAFARM06", "CAFRMA", "CAFRMB", "CABARN02", "CAWT01"
                };

                private static readonly string[] desertBuildingNames =
                {
                    "CAMORR01", "CAMORR02", "CAMORR03", "CAMORR04", "CAMORR05", "CAMORR06", "CAMORR07", "CAMORR08",
                    "CAMEX01", "CAMEX02", "CAMEX03", "CAMEX04", "CAMEX05"
                };

                private static readonly string[] urbanUnitNames = { "CIV1", "CIV2", "CIV3", "TAXI", "STANG", "BUS", "COP" };
                private static readonly string[] ruralUnitNames = { "CIV1", "CIV2", "CIV3", "PTRUCK", "WINI", "SUVB" };

                private BuildingType Building(string name) =>
                    source.Rules.BuildingTypes.Find(type => type.ININame == name) ??
                        throw new InvalidOperationException($"The loaded rules lack the stock building {name}.");

                private void GenerateUrbanBuildings(List<Point2D> cells)
                {
                    int count = random.Pick(cells.Count / 20, cells.Count / 10) / 2;
                    string[] names = environment == "DESERT" ? desertBuildingNames : urbanBuildingNames;
                    int pavement = tileStart("PaveTile");
                    int miscellaneousPavement = tileStart("MiscPaveTile");
                    bool OnPavement(MapTile cell) =>
                        cell.TileIndex == pavement
                        || (cell.TileIndex >= miscellaneousPavement && cell.TileIndex < miscellaneousPavement + 14);

                    int placed = 0;
                    for (int tries = 0; tries < 2 * count && placed < count; tries++)
                    {
                        BuildingType type = Building(names[random.Pick(0, names.Length - 1)]);

                        for (int attempt = 0; attempt < 60; attempt++)
                        {
                            Point2D position = cells[random.Pick(0, cells.Count - 1)];
                            Structure building = TryPlaceSettlementBuilding(type, position, OnPavement);
                            if (building == null)
                                continue;

                            placed++;
                            break;
                        }
                    }
                }

                private void GenerateUrbanUnits(List<Point2D> cells)
                {
                    GenerateSettlementUnits(urbanUnitNames, 5, () => cells[random.Pick(0, cells.Count - 1)], false);
                }

                private void GenerateRuralBuildings(Point2D center)
                {
                    int count = random.Pick(8, 12);
                    int height = map.GetTileOrFail(center).Level;
                    var names = new List<string>(environment == "DESERT" ? desertBuildingNames : ruralBuildingNames);
                    bool IsFlatClear(MapTile cell) => IsClear(cell.CoordsToPoint()) && cell.Level == height && !protectedGround.Contains(cell.CoordsToPoint());

                    int placed = 0;
                    for (int tries = 0; tries < 2 * count && placed < count && names.Count > 0; tries++)
                    {
                        int nameIndex = random.Pick(0, names.Count - 1);
                        BuildingType type = Building(names[nameIndex]);

                        for (int attempt = 0; attempt < 60; attempt++)
                        {
                            Point2D position = PickRuralCell(center, 7);
                            if (TryPlaceSettlementBuilding(type, position, IsFlatClear) == null)
                                continue;

                            placed++;
                            names.RemoveAt(nameIndex);
                            break;
                        }
                    }
                }

                private void GenerateRuralUnits(Point2D center)
                {
                    GenerateSettlementUnits(ruralUnitNames, 4, () => PickRuralCell(center, 8), true);
                }

                private Point2D PickRuralCell(Point2D center, int radius)
                {
                    // Win32 evaluates the second argument to Cell first.
                    int y = random.Pick(0, 2 * radius) - radius;
                    int x = random.Pick(0, 2 * radius) - radius;
                    return center + new Point2D(x, y);
                }

                private House SettlementNeutral()
                {
                    return source.FindHouse("Neutral") ??
                        throw new InvalidOperationException(Text("MissingNeutral", "The map lacks the stock Neutral house."));
                }

                private Structure TryPlaceSettlementBuilding(BuildingType type, Point2D position, Func<MapTile, bool> acceptsTile)
                {
                    MapTile origin = map.GetTile(position);
                    if (origin == null)
                        return null;

                    // For these stock buildings the ordinary art foundation is also the game placement footprint.
                    Point2D[] footprint = type.ArtConfig.Foundation.FoundationCells;
                    foreach (Point2D offset in footprint)
                    {
                        Point2D target = position + offset;
                        MapTile cell = map.GetTile(target);
                        if (cell == null || cell.Level != origin.Level || cell.Overlay != null || !acceptsTile(cell) ||
                            IsOccupied(cell) || IsLandRock(cell) || !IsInLocalRadar(target))
                        {
                            return null;
                        }
                    }

                    var building = new Structure(type) { Owner = SettlementNeutral(), Position = position };
                    map.PlaceBuilding(building);
                    foreach (Point2D offset in footprint)
                        RecalculateSettlementCell(map.GetTileOrFail(position + offset));
                    return building;
                }

                private void GenerateSettlementUnits(string[] names, int maxCount, Func<Point2D> pickCell, bool rural)
                {
                    int count = random.Pick(1, maxCount);
                    int placed = 0;
                    for (int tries = 0; tries < 2 * count && placed < count; tries++)
                    {
                        int nameIndex = random.Pick(0, names.Length - 1);
                        string name = names[nameIndex];
                        bool infantry = nameIndex <= 2;

                        for (int attempt = 0; attempt < 60; attempt++)
                        {
                            Point2D position = pickCell();
                            MapTile cell = map.GetTile(position);
                            if (cell == null || !IsInLocalRadar(position) || IsOccupied(cell) || cell.Overlay != null ||
                                IsLandRock(cell) || GetRamp(cell) != RampType.None || rural && (!IsClear(position) || protectedGround.Contains(position)))
                            {
                                continue;
                            }

                            byte facing = (byte)(random.Pick(0, 7) * 32);
                            House neutral = SettlementNeutral();
                            if (infantry)
                            {
                                InfantryType type = source.Rules.InfantryTypes.Find(candidate => candidate.ININame == name)
                                    ?? throw new InvalidOperationException("The map lacks the stock " + name + " infantry.");
                                var foot = new Infantry(type)
                                {
                                    Owner = neutral, Position = position, Facing = facing, SubCell = SubCell.Center,
                                    AutocreateNoRecruitable = true, AutocreateYesRecruitable = true
                                };
                                map.PlaceInfantry(foot);
                            }
                            else
                            {
                                UnitType type = source.Rules.UnitTypes.Find(candidate => candidate.ININame == name)
                                    ?? throw new InvalidOperationException("The map lacks the stock " + name + " unit.");
                                var foot = new Unit(type)
                                {
                                    Owner = neutral, Position = position, Facing = facing,
                                    AutocreateNoRecruitable = true, AutocreateYesRecruitable = true
                                };
                                map.PlaceUnit(foot);
                            }

                            RecalculateSettlementCell(cell);
                            placed++;
                            break;
                        }
                    }
                }
            }
        }

        private sealed class NativeHillDeformer
        {
            private const int MaximumHeight = 12;

            // Heights are in units of RAMP_HALF_HEIGHT. Corner order is (0,0), (1,0), (1,1), (0,1).
            private static readonly byte[,] rampCorners =
            {
                { 0, 0, 0, 0 }, // Flat
                { 0, 1, 1, 0 }, // West
                { 0, 0, 1, 1 }, // North
                { 1, 0, 0, 1 }, // East
                { 1, 1, 0, 0 }, // South
                { 0, 0, 1, 0 }, // Corner NW
                { 0, 0, 0, 1 }, // Corner NE
                { 1, 0, 0, 0 }, // Corner SE
                { 0, 1, 0, 0 }, // Corner SW
                { 0, 1, 1, 1 }, // Mid NW
                { 1, 0, 1, 1 }, // Mid NE
                { 1, 1, 0, 1 }, // Mid SE
                { 1, 1, 1, 0 }, // Mid SW
                { 0, 1, 2, 1 }, // Steep SE
                { 1, 0, 1, 2 }, // Steep SW
                { 2, 1, 0, 1 }, // Steep NW
                { 1, 2, 1, 0 }, // Steep NE
                { 0, 1, 0, 1 }, // Double up SWNE
                { 1, 0, 1, 0 }, // Double down SWNE
                { 0, 1, 0, 1 }, // Double up NWSE
                { 1, 0, 1, 0 }  // Double down NWSE
            };

            private static readonly RampType[] innerCornerRamps =
                { RampType.MidSE, RampType.MidSW, RampType.MidNW, RampType.MidNE };

            private static readonly Point2D[] cornerOffsets = CornerHeightField.CornerOffsets;

            private readonly Map map;
            private readonly int clearTile;
            private readonly int rampStart;
            private readonly Func<MapTile, RampType> getRamp;
            private readonly Func<MapTile, bool> canDeform;
            private readonly Action<MapTile, RampType> setRamp;
            private readonly int gridSize;
            private readonly DeformPoint[] points;
            private readonly List<(int Index, int Height)> undo = new();

            private struct DeformPoint
            {
                public int Height;
                public bool Rigid;
                public bool Done;
            }

            public NativeHillDeformer(Map map, int clearTile, int rampStart, Func<MapTile, RampType> getRamp,
                Func<MapTile, bool> canDeform, Action<MapTile, RampType> setRamp)
            {
                this.map = map;
                this.clearTile = clearTile;
                this.rampStart = rampStart;
                this.getRamp = getRamp;
                this.canDeform = canDeform;
                this.setRamp = setRamp;
                gridSize = map.Size.X + map.Size.Y;
                points = new DeformPoint[gridSize * gridSize];
            }

            public void Apply(IEnumerable<(MapTile Cell, double Offset)> heights)
            {
                InitializeGrid();

                foreach (var (cell, offset) in heights)
                {
                    Point2D point = cell.CoordsToPoint();
                    int x = point.X - 1;
                    int y = point.Y - 1;
                    int height = GetDeformedHeight(cell, x, y);
                    int change = (int)(cell.Level + offset - height);
                    int direction = change < 0 ? -1 : 1;
                    for (int remaining = Math.Abs(change); remaining > 0; remaining--)
                        DeformCell(x, y, direction, GetDeformableCorners(x, y, direction));
                }

                MapTile[] tiles = InIsometricOrder(map).ToArray();
                CommitGrid(tiles);
                ClearRedundantRamps(tiles);
            }

            private int Index(int x, int y) => x + y * gridSize;

            private void InitializeGrid()
            {
                // The point array covers the native square MapRect with origin (1,1), including its final corner row and column.
                for (int y = 0; y < gridSize; y++)
                {
                    for (int x = 0; x < gridSize; x++)
                    {
                        MapTile cell = map.GetTile(x + 1, y + 1);
                        MapTile north = map.GetTile(x + 1, y);
                        MapTile northwest = map.GetTile(x, y);
                        MapTile west = map.GetTile(x, y + 1);
                        MapTile source = cell ?? north ?? northwest ?? west;

                        points[Index(x, y)] = new DeformPoint
                        {
                            // Edge points use corner zero even when the height is borrowed from an adjacent cell.
                            Height = source == null ? 0 : source.Level + rampCorners[(int)getRamp(source), 0],
                            Rigid = source == null || IsRigid(north) || IsRigid(northwest) || IsRigid(west) || IsRigid(cell)
                        };
                    }
                }
            }

            private bool IsRigid(MapTile cell) => cell != null && !canDeform(cell);

            private (int Min, int Max) CornerRange(int x, int y)
            {
                int first = points[Index(x, y)].Height;
                int second = points[Index(x + 1, y)].Height;
                int third = points[Index(x + 1, y + 1)].Height;
                int fourth = points[Index(x, y + 1)].Height;

                return (Math.Min(Math.Min(first, second), Math.Min(third, fourth)),
                    Math.Max(Math.Max(first, second), Math.Max(third, fourth)));
            }

            private int GetDeformedHeight(MapTile cell, int x, int y)
            {
                return canDeform(cell) ? CornerRange(x, y).Min : cell.Level;
            }

            private int GetDeformableCorners(int x, int y, int direction)
            {
                var (minimum, maximum) = CornerRange(x, y);
                int mask = 0;
                for (int corner = 0; corner < cornerOffsets.Length; corner++)
                {
                    Point2D offset = cornerOffsets[corner];
                    DeformPoint point = points[Index(x + offset.X, y + offset.Y)];
                    if (!point.Rigid &&
                        (minimum == maximum || (direction > 0 ? point.Height < maximum : point.Height > minimum)))
                    {
                        mask |= 1 << corner;
                    }
                }

                return mask;
            }

            private void DeformCell(int x, int y, int direction, int mask)
            {
                undo.Clear();
                // The mask is in clockwise order but the deformation visits the corners row by row.
                for (int step = 0; step < cornerOffsets.Length; step++)
                {
                    int corner = step < 2 ? step : 5 - step;
                    if ((mask & (1 << corner)) == 0)
                        continue;

                    Point2D offset = cornerOffsets[corner];
                    int pointX = x + offset.X;
                    int pointY = y + offset.Y;
                    int index = Index(pointX, pointY);
                    ref DeformPoint point = ref points[index];
                    if (point.Rigid)
                    {
                        Undo();
                        return;
                    }

                    int target = point.Height + direction;
                    if (target is >= 0 and <= MaximumHeight)
                        ChangeHeight(index, target);
                    else
                        point.Done = true;

                    if (!Ripple(pointX, pointY, direction))
                    {
                        Undo();
                        return;
                    }
                }
            }

            private bool Ripple(int x, int y, int direction)
            {
                int startHeight = points[Index(x, y)].Height;
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dy == 0)
                            continue;

                        int nextX = x + dx;
                        int nextY = y + dy;
                        if ((uint)nextX >= gridSize || (uint)nextY >= gridSize)
                            return false;

                        int index = Index(nextX, nextY);
                        DeformPoint point = points[index];
                        int difference = startHeight - point.Height;
                        if (Math.Abs(difference) <= 1)
                            continue;

                        if (point.Rigid)
                            return false;

                        if (direction * difference > 0)
                            ChangeHeight(index, startHeight - direction);

                        // An already higher neighbor may still have to propagate a raise, and vice versa.
                        if (!Ripple(nextX, nextY, direction))
                            return false;
                    }
                }

                return true;
            }

            private void ChangeHeight(int index, int height)
            {
                ref DeformPoint point = ref points[index];
                undo.Add((index, point.Height));
                point.Height = height;
                point.Done = true;
            }

            private void Undo()
            {
                // Native Undo_Deform restores heights but leaves each touched point marked Done for the commit.
                for (int i = undo.Count - 1; i >= 0; i--)
                {
                    var (index, height) = undo[i];
                    points[index].Height = height;
                }

                undo.Clear();
            }

            private void CommitGrid(IEnumerable<MapTile> tiles)
            {
                foreach (MapTile cell in tiles)
                {
                    Point2D point = cell.CoordsToPoint();
                    int x = point.X - 1;
                    int y = point.Y - 1;
                    DeformPoint first = points[Index(x, y)];
                    DeformPoint second = points[Index(x + 1, y)];
                    DeformPoint third = points[Index(x + 1, y + 1)];
                    DeformPoint fourth = points[Index(x, y + 1)];

                    if (!first.Done && !second.Done && !third.Done && !fourth.Done)
                        continue;

                    var (minimum, maximum) = CornerRange(x, y);
                    if (maximum - minimum > 1 || !canDeform(cell))
                        continue;

                    cell.Level = (byte)minimum;
                    // The final two ramp records duplicate the preceding two. Native commit never chooses them.
                    for (int ramp = 0; ramp < rampCorners.GetLength(0) - 2; ramp++)
                    {
                        if (rampCorners[ramp, 0] == first.Height - minimum &&
                            rampCorners[ramp, 1] == second.Height - minimum &&
                            rampCorners[ramp, 2] == third.Height - minimum &&
                            rampCorners[ramp, 3] == fourth.Height - minimum)
                        {
                            cell.ChangeTileIndex(ramp == 0 ? clearTile : rampStart + ramp - 1, cell.SubTileIndex);
                            setRamp(cell, (RampType)ramp);
                            break;
                        }
                    }
                }
            }

            private void ClearRedundantRamps(IEnumerable<MapTile> tiles)
            {
                var group = new MapTile[4];
                foreach (MapTile cell in tiles)
                {
                    RampType ramp = getRamp(cell);
                    if (ramp != RampType.CornerNW && ramp != RampType.MidSE)
                        continue;

                    Point2D origin = cell.CoordsToPoint();
                    bool matches = true;
                    for (int i = 0; i < group.Length; i++)
                    {
                        group[i] = map.GetTile(origin + cornerOffsets[i]);
                        RampType expected = ramp == RampType.CornerNW
                            ? (RampType)((int)RampType.CornerNW + i) : innerCornerRamps[i];
                        if (group[i] == null || getRamp(group[i]) != expected)
                            matches = false;
                    }

                    if (!matches)
                        continue;

                    int step = ramp == RampType.MidSE ? 1 : 0;
                    foreach (MapTile member in group)
                    {
                        member.ChangeTileIndex(clearTile, 0);
                        setRamp(member, RampType.None);
                        member.Level = (byte)(member.Level + step);
                    }
                }
            }
        }

        private static OverlayType[] LoadOverlays(Map source, string name)
        {
            var collection = source.EditorConfig.OverlayCollections.Find(c => c.Name == name && c.IsValidForTheater(source.LoadedTheaterName));
            if (collection == null || collection.Entries.Length == 0)
                throw new InvalidOperationException($"The editor configuration lacks the {name} overlay collection.");

            return collection.Entries.Select(entry => entry.OverlayType).ToArray();
        }

        private sealed class Resources
        {
            private const int MaxGrowth = 11;
            private readonly Map map;
            private readonly GeneratorRandom random;
            private readonly int clearTile;
            private readonly IReadOnlySet<Point2D> protectedGround;
            private readonly OverlayType[] ore;
            private readonly OverlayType[] gems;
            private readonly TerrainType[] mines;

            public Resources(Map map, Map source, GeneratorRandom random, int clearTile, IReadOnlySet<Point2D> protectedGround)
            {
                this.map = map;
                this.random = random;
                this.clearTile = clearTile;
                this.protectedGround = protectedGround;

                // The editor's collections contain YR's twelve variants of each resource.
                ore = LoadOverlays(source, "Ore");
                gems = LoadOverlays(source, "Gems");
                mines = new[] { "TIBTRE01", "TIBTRE02", "TIBTRE03" }.Select(name =>
                    source.Rules.TerrainTypes.Find(type => type.ININame == name && type.SpawnsTiberium) ??
                    throw new InvalidOperationException($"The loaded rules lack the stock ore mine {name}.")).ToArray();
            }

            public void Place(StartRegion region, int amount, GemLayout layout)
            {
                var starts = region.Starts;
                var fields = region.Fields;
                if (fields.Count == 0)
                    return;

                var land = region.Cells.ToHashSet();
                Point2D central = Point2D.Zero;
                if (layout == GemLayout.Central)
                {
                    Point2D center = starts.Count == 0 ? region.Cells[random.Pick(0, region.Cells.Count - 1)] :
                        new Point2D((int)starts.Average(point => point.X), (int)starts.Average(point => point.Y));
                    central = fields.MinBy(site => Distance(site, center));
                }

                int fieldAmount = (int)(Math.Max(0.5, starts.Count) * amount) / fields.Count;
                foreach (Point2D site in fields)
                {
                    int budget = (int)(fieldAmount + random.NativeTruncatedNormal(0, 50, -100, 100));
                    GrowPatch(site, budget, site == central, land);
                }

                if (starts.Count == 0)
                    return;

                // Only distances to shared fields on this landmass affect the starting bonus.
                double[] distances = starts.Select(start => fields.Average(site => Distance(start, site))).ToArray();
                double closest = distances.Min();
                for (int player = 0; player < starts.Count; player++)
                {
                    int budget = (int)((distances[player] - closest) * 15.0) + 500;
                    GrowPatch(starts[player], budget, layout == GemLayout.Starting, land);
                }
            }

            private void GrowPatch(Point2D seed, int budget, bool useGems, IReadOnlySet<Point2D> land)
            {
                var overlays = useGems ? gems : ore;
                var queue = new NativePriorityQueue<Point2D>();
                var visited = new HashSet<Point2D> { seed };
                queue.Add(seed, 0);
                Point2D origin = seed;
                bool started = false;

                // Like Create_Tiberium_Patch, allow up to ten attempts per patch.
                // A beach can split the clear ground within one passable land region.
                int attempts = 1;
                while (budget > 0)
                {
                    if (!queue.TryTake(out Point2D point))
                    {
                        if (attempts++ >= 10)
                            break;

                        Point2D? nextSeed = land.Where(CanSeed).Select(p => (Point2D?)p).MinBy(p => Distance(seed, p.Value));
                        if (!nextSeed.HasValue)
                            break;

                        point = nextSeed.Value;
                        started = false;
                    }

                    MapTile cell = map.GetTileOrFail(point);
                    if (!protectedGround.Contains(point) && cell.Structures.Count == 0 && cell.TerrainObject == null)
                    {
                        if (!started && cell.Overlay == null)
                        {
                            // Walk out of the protected base first, then spread from a single point.
                            origin = point;
                            started = true;
                            queue.Clear();
                            visited.Clear();
                            visited.Add(point);
                            if (!useGems)
                                map.AddTerrainObject(new TerrainObject(mines[random.Pick(0, mines.Length - 1)], point));
                        }

                        if (cell.TerrainObject == null && started)
                        {
                            if (cell.Overlay == null)
                            {
                                cell.Overlay = new Overlay { Position = point, OverlayType = overlays[random.Pick(0, overlays.Length - 1)] };
                                budget--;
                            }
                            else if (cell.Overlay.OverlayType.Tiberium && cell.Overlay.FrameIndex < MaxGrowth)
                            {
                                cell.Overlay.FrameIndex++;
                                budget--;
                            }
                        }
                    }

                    foreach (Point2D offset in adjacent)
                    {
                        Point2D neighbor = point + offset;
                        MapTile next = map.GetTile(neighbor);
                        if (!land.Contains(neighbor) || next.TileIndex != clearTile || next.Structures.Count != 0 || next.TerrainObject != null)
                        {
                            continue;
                        }

                        if (next.Overlay == null)
                        {
                            if (!visited.Add(neighbor))
                                continue;
                        }
                        else if (!next.Overlay.OverlayType.Tiberium || next.Overlay.FrameIndex >= MaxGrowth || !started && !visited.Add(neighbor))
                        {
                            continue;
                        }

                        queue.Add(neighbor, (float)(random.Fraction() * 5 + Distance(origin, neighbor)));
                    }
                }

                bool CanSeed(Point2D point)
                {
                    MapTile cell = map.GetTileOrFail(point);

                    return cell.TileIndex == clearTile && !protectedGround.Contains(point) && cell.Structures.Count == 0 &&
                        cell.TerrainObject == null && cell.Overlay == null;
                }
            }
        }

        private sealed class StartRegion
        {
            public int ClearCellCount { get; set; }
            public List<Point2D> Cells { get; } = new();
            public List<Point2D> Starts { get; } = new();
            public List<Point2D> Fields { get; } = new();
        }

        private sealed class NativeStarts
        {
            private const int BaseSize = 6;
            // Each resource cell can hold 12 growth stages. Allow for a starting
            // patch, the player's share of fields, mines and distance bonuses.
            private const int ResourceSpace = 150;
            private readonly Map map;
            private readonly GeneratorRandom random;
            private readonly int clearTile;
            private readonly NativeStartZones zones;

            public NativeStarts(Map map, GeneratorRandom random, int clearTile, NativeStartZones zones)
            {
                this.map = map;
                this.random = random;
                this.clearTile = clearTile;
                this.zones = zones;
            }

            public bool TryPlace(Settings settings, HashSet<Point2D> protectedGround, out List<StartRegion> regions)
            {
                // Generate_Starting_Points rounds the cumulative share of land to keep
                // the total exact even when several small islands receive no players.
                regions = FindRegions().OrderByDescending(region => region.Cells.Count).ToList();
                int total = regions.Sum(region => region.Cells.Count);
                int running = 0;
                int assigned = 0;
                foreach (StartRegion region in regions)
                {
                    running += region.Cells.Count;
                    int count = (int)((double)running / total * settings.Players + 0.5) - assigned;
                    PickSites(region, count, settings.Players, settings.Fields);
                    if (region.Starts.Count != count || count > 0 && region.Fields.Count == 0)
                        return false;

                    if (region.ClearCellCount < count * (BaseSize * BaseSize + ResourceSpace))
                        return false;

                    assigned += count;
                }

                if (assigned != settings.Players || settings.MapType == MapType.TeamContinents && regions.Count(region => region.Starts.Count > 0) != 2)
                    return false;

                foreach (StartRegion region in regions)
                {
                    if (region.Starts.Count == 0)
                        continue;

                    ReserveStarts(region, protectedGround);
                    foreach (Point2D start in region.Starts)
                        map.AddWaypoint(new Waypoint { Identifier = map.Waypoints.Count, Position = start });
                }

                return true;
            }

            private IEnumerable<StartRegion> FindRegions()
            {
                // Islands share an amphibious movement zone, but only passable land
                // connects cells within an individual starting region.
                int minimum = Math.Max(400, (int)(map.LocalSize.Width * map.LocalSize.Height * 0.03));
                var visited = new HashSet<Point2D>();
                var pending = new Stack<Point2D>();
                foreach (MapTile cell in InIsometricOrder(map))
                {
                    Point2D point = cell.CoordsToPoint();
                    if (!zones.IsEligibleLand(point) || !visited.Add(point))
                        continue;

                    var region = new StartRegion();
                    pending.Push(point);
                    while (pending.TryPop(out Point2D current))
                    {
                        region.Cells.Add(current);
                        if (map.GetTileOrFail(current).TileIndex == clearTile)
                            region.ClearCellCount++;

                        foreach (Point2D offset in adjacent)
                        {
                            Point2D neighbor = current + offset;
                            if (zones.IsEligibleLand(neighbor) && visited.Add(neighbor))
                                pending.Push(neighbor);
                        }
                    }

                    if (region.Cells.Count >= minimum)
                        yield return region;
                }
            }

            private void PickSites(StartRegion region, int count, int players, int fields)
            {
                int target = count * 15 + random.Pick(0, 2);
                var candidates = new List<Point2D>(target);
                for (int attempt = 0; attempt < 300 && candidates.Count < target; attempt++)
                {
                    Point2D candidate = region.Cells[random.Pick(0, region.Cells.Count - 1)];
                    if (CanPlaceStart(candidate) && !candidates.Contains(candidate))
                        candidates.Add(candidate);
                }

                // A narrow island may have very few valid footprints. Exhaust the
                // remaining candidates before giving up on a requested waypoint.
                if (candidates.Count < 2 * count)
                {
                    foreach (Point2D point in region.Cells)
                    {
                        if (CanPlaceStart(point) && !candidates.Contains(point))
                            candidates.Add(point);

                        if (candidates.Count >= target)
                            break;
                    }
                }

                if (candidates.Count < count || candidates.Count == 0)
                    return;

                int size = count == 0 ? candidates.Count : (int)((fields * 0.01 * 12 / players + 2) * count);
                var layout = Spread(candidates, Math.Min(size, candidates.Count));
                region.Starts.AddRange(layout.Take(count));
                region.Fields.AddRange(layout.Skip(count));
            }

            private static List<Point2D> Spread(List<Point2D> candidates, int size)
            {
                int firstIndex = 0;
                double farthest = -1.0;
                for (int first = 0; first < candidates.Count - 1; first++)
                {
                    for (int second = first + 1; second < candidates.Count; second++)
                    {
                        double score = Distance(candidates[first], candidates[second]);
                        if (score > farthest)
                        {
                            firstIndex = first;
                            farthest = score;
                        }
                    }
                }

                var layout = new List<Point2D>(size) { candidates[firstIndex] };
                while (layout.Count < size)
                {
                    Point2D best = default;
                    double bestScore = -1.0;
                    foreach (Point2D candidate in candidates)
                    {
                        double score = layout.Min(cell => Distance(candidate, cell));
                        if (score > bestScore)
                        {
                            best = candidate;
                            bestScore = score;
                        }
                    }

                    layout.Add(best);
                }

                return layout;
            }

            private bool CanPlaceStart(Point2D point)
            {
                var footprint = new Rectangle(point.X - BaseSize / 2, point.Y - BaseSize / 2, BaseSize, BaseSize);
                for (int y = footprint.Top; y < footprint.Bottom; y++)
                {
                    for (int x = footprint.Left; x < footprint.Right; x++)
                    {
                        MapTile cell = map.GetTile(x, y);
                        if (cell == null || cell.TileIndex != clearTile || cell.Overlay != null || cell.Structures.Count != 0)
                            return false;
                    }
                }

                Rectangle local = map.LocalSize;
                Rectangle bounds = new Rectangle(local.X + 4, local.Y + 4, local.Width - 8, local.Height - 8);
                int height = map.GetTileOrFail(point).Level;
                return InNativeRadarArea(point, height, RampType.None, map.Size.X, bounds);
            }

            private void ReserveStarts(StartRegion region, HashSet<Point2D> protectedCells)
            {
                // A passable beach can link two clear areas that resource growth cannot
                // cross. Keep room for local ore even on the smaller side of a peninsula.
                int limit = Math.Clamp(region.ClearCellCount / region.Starts.Count - ResourceSpace, BaseSize * BaseSize, 400);
                foreach (Point2D start in region.Starts)
                {
                    for (int y = -BaseSize / 2; y < BaseSize / 2; y++)
                    {
                        for (int x = -BaseSize / 2; x < BaseSize / 2; x++)
                            protectedCells.Add(start + new Point2D(x, y));
                    }

                    var visited = new HashSet<Point2D> { start };
                    var queue = new NativePriorityQueue<Point2D>();
                    queue.Add(start, 0f);
                    var nearby = new List<Point2D>();
                    while (nearby.Count < limit + ResourceSpace && queue.TryTake(out Point2D point))
                    {
                        nearby.Add(point);
                        foreach (Point2D direction in adjacent)
                        {
                            Point2D neighbor = point + direction;
                            if (zones.IsEligibleLand(neighbor) && map.GetTileOrFail(neighbor).TileIndex == clearTile && visited.Add(neighbor))
                                queue.Add(neighbor, (float)Distance(neighbor, start));
                        }
                    }

                    protectedCells.UnionWith(nearby.Take(Math.Max(0, nearby.Count - ResourceSpace)));
                }
            }
        }

        private sealed class NativeStartZones
        {
            private const int OutsideZone = 0xFFFF;
            private static readonly LandType[] landByTerrainType =
            {
                LandType.Clear, LandType.Ice, LandType.Ice, LandType.Ice, LandType.Ice, LandType.Tunnel, LandType.Railroad, LandType.Rock,
                LandType.Rock, LandType.Water, LandType.Beach, LandType.Road, LandType.Road, LandType.Clear, LandType.Rough, LandType.Rock
            };

            private static readonly Point2D[] cliffBackOffsets =
            {
                new Point2D(0, -1), new Point2D(-1, 0), new Point2D(2, 2),
                new Point2D(1, 1), new Point2D(-1, 1), new Point2D(1, -1)
            };

            private enum Passability : byte
            {
                Outside,
                Land,
                Water,
                Impassable,
                Crushable,
                Blocked,
                PartiallyBlocked
            }

            private readonly int stride;
            private readonly int[] rawZones;
            private readonly int[] movementZones;
            private readonly int bestZone;

            public NativeStartZones(Map map, Func<int, ITileImage> currentTile, bool impassableCliffBacks,
                IReadOnlyDictionary<LandType, float> wheelCosts, bool amphibious)
            {
                stride = map.Size.X + map.Size.Y + 1;
                rawZones = new int[stride * stride];
                var height = new byte[rawZones.Length];
                var passability = new Passability[rawZones.Length];

                Rectangle local = map.LocalSize;
                int width = map.Size.X;
                bool arctic = map.LoadedTheaterName.Equals("SNOW", StringComparison.OrdinalIgnoreCase);
                map.DoForAllValidTiles(cell =>
                {
                    Point2D point = cell.CoordsToPoint();
                    int index = Index(point);
                    height[index] = cell.Level;
                    var (ramp, terrainType) = ReadTileAttributes(cell, currentTile);
                    if (!InNativeRadarArea(point, cell.Level, ramp, width, local))
                        return;

                    // Recalc_Attributes uses the original tile part even when Fixup_LAT changes its tile ID.
                    LandType land = landByTerrainType[terrainType];
                    OverlayType overlay = cell.Overlay?.OverlayType;
                    bool usesOverlayLand = UsesNativeOverlayLand(overlay);
                    if (usesOverlayLand)
                        land = overlay.Land;

                    if (impassableCliffBacks &&
                        (usesOverlayLand || land is LandType.Clear or LandType.Ice or LandType.Water or LandType.Beach) &&
                        cliffBackOffsets.Any(offset => map.GetTile(point + offset)?.Level >= cell.Level + 4))
                    {
                        land = LandType.Rock;
                    }

                    passability[index] = ClassifyPassability(cell, land, overlay, wheelCosts, arctic);
                });

                var rawZonePassability = new List<Passability> { Passability.Outside };
                var adjacency = new HashSet<(int First, int Second)>();
                int largestRawZone = 0;
                int largestSpan = -1;
                int cellIndex = 0;
                while (cellIndex < rawZones.Length)
                {
                    Passability pass = passability[cellIndex];
                    if (pass == Passability.Outside || rawZones[cellIndex] != 0)
                    {
                        cellIndex++;
                        continue;
                    }

                    int zone = rawZonePassability.Count;
                    int span = FillZone(cellIndex, zone, pass, passability, height, adjacency, out int skip);
                    if (pass == Passability.Land && span > largestSpan)
                    {
                        largestRawZone = zone;
                        largestSpan = span;
                    }

                    rawZonePassability.Add(pass);
                    cellIndex += skip;
                }

                movementZones = StitchLandZones(rawZonePassability, adjacency, amphibious);
                bestZone = movementZones[largestRawZone];
            }

            public bool IsEligibleLand(Point2D point)
            {
                if (point.X < 0 || point.Y < 0 || point.X >= stride || point.Y >= stride)
                    return false;

                return bestZone != OutsideZone && movementZones[rawZones[Index(point)]] == bestZone;
            }

            private int Index(Point2D point) => point.X + point.Y * stride;

            private static (RampType Ramp, byte TerrainType) ReadTileAttributes(MapTile cell, Func<int, ITileImage> currentTile)
            {
                ITileImage tile = currentTile(cell.TileIndex);
                TmpImage image = cell.SubTileIndex < tile.SubTileCount ? tile.GetSubTile(cell.SubTileIndex)?.TmpImage : null;

                return image != null ? (image.RampType, image.TerrainType) : (RampType.None, (byte)0);
            }

            private static Passability ClassifyPassability(MapTile cell, LandType land, OverlayType overlay,
                IReadOnlyDictionary<LandType, float> wheelCosts, bool arctic)
            {
                if (overlay != null)
                {
                    if (overlay.Crushable)
                        return Passability.Crushable;
                    if (overlay.Wall)
                        return Passability.Blocked;
                    if (wheelCosts[overlay.Land] == 0)
                        return Passability.Impassable;
                }

                if (land is LandType.Water or LandType.Beach)
                    return Passability.Water;
                if (wheelCosts[land] <= 0.01)
                    return Passability.Impassable;

                TerrainType terrain = cell.TerrainObject?.TerrainType;
                if (terrain == null)
                    return Passability.Land;

                TerrainOccupation occupied = arctic ? terrain.SnowOccupationBits : terrain.TemperateOccupationBits;
                const TerrainOccupation full = TerrainOccupation.East | TerrainOccupation.West | TerrainOccupation.South;
                return occupied == full ? Passability.Blocked : Passability.PartiallyBlocked;
            }

            public static IReadOnlyDictionary<LandType, float> ReadWheelCosts(IniFile rules, IniFile mapIni) =>
                Enum.GetValues<LandType>().ToDictionary(land => land,
                    land => ReadWheelCost(mapIni, land.ToString(), ReadWheelCost(rules, land.ToString(), 0)));

            private static float ReadWheelCost(IniFile ini, string land, float fallback)
            {
                string text = ini?.GetStringValue(land, "Wheel", "");
                if (string.IsNullOrWhiteSpace(text))
                    return fallback;

                int percent = text.IndexOf('%');
                string number = percent >= 0 ? text.Substring(0, percent) : text;
                if (!float.TryParse(number, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float cost))
                {
                    return fallback;
                }

                return (float)Math.Min(percent >= 0 ? cost / 100.0 : cost, 1.0);
            }

            private int FillZone(int index, int zone, Passability pass, Passability[] passability, byte[] height,
                HashSet<(int First, int Second)> adjacency, out int skip)
            {
                int lastAdjacentZone = 0;
                int filled = 0;
                int diagonalStride = stride + 1;
                var pending = new Stack<SpanFrame>();

                void RecordAdjacency(int neighbor, int otherHeight)
                {
                    int other = rawZones[neighbor];
                    if (other == 0 || other == zone || other == lastAdjacentZone ||
                        (pass != Passability.Impassable && Math.Abs(height[neighbor] - otherHeight) >= 2))
                    {
                        return;
                    }

                    adjacency.Add((other, zone));
                    lastAdjacentZone = other;
                }

                SpanFrame ExpandSpan(int origin, out int advance)
                {
                    int currentHeight = height[origin];
                    int left = origin;
                    while (passability[left] == pass && Math.Abs(height[left] - currentHeight) < 2)
                    {
                        rawZones[left] = zone;
                        currentHeight = height[left];
                        left--;
                    }

                    RecordAdjacency(left, currentHeight);

                    // Native Zone_Span carries the leftmost height into the rightward scan.
                    int right = origin;
                    while (passability[right] == pass && Math.Abs(height[right] - currentHeight) < 4)
                    {
                        rawZones[right] = zone;
                        currentHeight = height[right];
                        right++;
                    }

                    RecordAdjacency(right, currentHeight);
                    filled += right - left - 1;
                    advance = right - origin - 1;
                    left++;
                    right--;

                    return new SpanFrame
                    {
                        Upper = left - diagonalStride,
                        UpperEnd = right - stride + 1,
                        Lower = left + stride - 1,
                        LowerEnd = right + diagonalStride
                    };
                }

                SpanFrame frame = ExpandSpan(index, out skip);
                while (true)
                {
                    bool upper = frame.Upper <= frame.UpperEnd;
                    if (!upper && frame.Lower > frame.LowerEnd)
                    {
                        if (pending.Count == 0)
                            return filled;

                        frame = pending.Pop();
                        continue;
                    }

                    int neighbor = upper ? frame.Upper : frame.Lower;
                    int rowEnd = upper ? frame.UpperEnd : frame.LowerEnd;
                    int adjacent = (upper ? neighbor + stride : neighbor - stride) +
                        (neighbor < rowEnd - 1 ? 1 : neighbor == rowEnd - 1 ? 0 : -1);
                    int advance = 1;
                    if (rawZones[neighbor] != 0)
                    {
                        RecordAdjacency(neighbor, height[adjacent]);
                    }
                    else if (passability[neighbor] == pass && Math.Abs(height[neighbor] - height[adjacent]) < 2)
                    {
                        SpanFrame child = ExpandSpan(neighbor, out advance);
                        frame.Move(upper, advance);
                        pending.Push(frame);
                        frame = child;
                        continue;
                    }

                    frame.Move(upper, advance);
                }
            }

            private struct SpanFrame
            {
                public int Upper;
                public int UpperEnd;
                public int Lower;
                public int LowerEnd;

                public void Move(bool upper, int advance)
                {
                    if (upper)
                        Upper += advance;
                    else
                        Lower += advance;
                }
            }

            private static int[] StitchLandZones(List<Passability> passability, HashSet<(int First, int Second)> adjacency, bool amphibious)
            {
                bool CanTravel(Passability pass) => pass == Passability.Land || amphibious && pass == Passability.Water;

                var representatives = new int[passability.Count];
                for (int zone = 1; zone < representatives.Length; zone++)
                    representatives[zone] = zone;

                int Root(int zone)
                {
                    while (zone != representatives[zone])
                    {
                        representatives[zone] = representatives[representatives[zone]];
                        zone = representatives[zone];
                    }

                    return zone;
                }

                foreach (var (first, second) in adjacency)
                {
                    if (!CanTravel(passability[first]) || !CanTravel(passability[second]))
                        continue;

                    int left = Root(first);
                    int right = Root(second);
                    if (left != right)
                        representatives[Math.Max(left, right)] = Math.Min(left, right);
                }

                // Use water to establish reachability, then exclude it from the land flood fill.
                var result = new int[representatives.Length];
                for (int zone = 0; zone < result.Length; zone++)
                    result[zone] = passability[zone] == Passability.Land ? Root(zone) : OutsideZone;

                return result;
            }
        }

        private sealed class NativeRegions
        {
            private const int OriginalSide = -2;
            private const int NewSide = -3;
            private const int CliffHeight = 4;

            private sealed class Region
            {
                public readonly int Id;
                public readonly List<Point2D> Cells = new List<Point2D>();
                public int Height;
                public int WaterCellCount;
                public bool ContainsWater => WaterCellCount > 0;
                public bool Unsplittable;
                public bool Discarded;

                public Region(int id, int height)
                {
                    Id = id;
                    Height = height;
                }
            }

            private readonly Map map;
            private readonly Map source;
            private readonly GeneratorRandom random;
            private readonly int clearTile;
            private readonly Func<string, TileSet> tileset;
            private readonly Func<string, int> tileStart;
            private readonly Func<int, ITileImage> currentTile;
            private readonly List<Point2D> grid = new List<Point2D>();
            private readonly List<Region> regions = new List<Region>();
            private readonly Dictionary<Point2D, int> owners = new Dictionary<Point2D, int>();
            private readonly LiquidWater liquid;
            private readonly Point2D[] mapOrder;
            private int slopePiecesStart;
            private int rampStart;
            private int nextId;
            private int? cliffTilesStart;

            public NativeRegions(Map map, Map source, GeneratorRandom random, int clearTile, Func<string, TileSet> tileset,
                Func<string, int> tileStart, Func<int, ITileImage> currentTile, LiquidWater liquid)
            {
                this.map = map;
                this.source = source;
                this.random = random;
                this.clearTile = clearTile;
                this.tileset = tileset;
                this.tileStart = tileStart;
                this.currentTile = currentTile;
                this.liquid = liquid;
                map.DoForAllValidTiles(cell => grid.Add(cell.CoordsToPoint()));
                mapOrder = InIsometricOrder(map).Select(cell => cell.CoordsToPoint()).ToArray();
                if (liquid == null)
                {
                    var initial = new Region(nextId++, CliffHeight);
                    regions.Add(initial);
                    foreach (Point2D point in grid)
                        owners.Add(point, initial.Id);
                }
                else
                {
                    InitializeWetRegions();
                }

                // Make_Ice_Regions fills the cell lists in descending order of the native grid.
                for (int i = grid.Count - 1; i >= 0; i--)
                {
                    int owner = owners[grid[i]];
                    if (owner >= 0)
                        regions[owner].Cells.Add(grid[i]);
                }
            }

            private void ResetOwnership()
            {
                regions.Clear();
                nextId = 0;
                foreach (Point2D point in grid)
                    owners[point] = -1;
            }

            private void InitializeWetRegions()
            {
                ResetOwnership();
                var spread = new Dictionary<Point2D, int>();
                foreach (Point2D point in grid)
                {
                    if (owners[point] == -1 && liquid.IsWaterTile(map.GetTileOrFail(point)))
                        CreateRegion(point, spread);
                }

                foreach (Region region in regions)
                {
                    GrowWaterMargin(region);
                    ClaimExpandableGround(region);
                }

                CreateRemainingRegions(spread);
            }

            private void GrowWaterMargin(Region region)
            {
                IEnumerable<Point2D> border = Border(region.Id).ToArray();
                int rings = region.WaterCellCount > 8000 ? 5 : 4;
                for (int ring = 0; ring < rings; ring++)
                {
                    var next = new List<Point2D>();
                    foreach (Point2D point in border)
                    {
                        foreach (Point2D offset in adjacent)
                        {
                            Point2D neighbor = point + offset;
                            MapTile cell = map.GetTile(neighbor);
                            if (cell == null || cell.Level != region.Height)
                                continue;

                            int owner = owners[neighbor];
                            if (owner == -1 && IsCliffPassClear(cell))
                            {
                                owners[neighbor] = region.Id;
                                next.Add(neighbor);
                            }
                            else if (owner != region.Id)
                            {
                                return;
                            }
                        }
                    }

                    border = next;
                }
            }

            private void ClaimExpandableGround(Region region)
            {
                var pending = new Stack<Point2D>(Border(region.Id));
                while (pending.TryPop(out Point2D point))
                {
                    foreach (Point2D offset in adjacent)
                    {
                        Point2D neighbor = point + offset;
                        if (liquid.Expandable.Contains(neighbor) && owners[neighbor] == -1)
                        {
                            owners[neighbor] = region.Id;
                            pending.Push(neighbor);
                        }
                    }
                }
            }

            private IEnumerable<Point2D> Border(int id) =>
                mapOrder.Where(point => owners[point] == id && adjacent.Any(offset =>
                    owners.TryGetValue(point + offset, out int other) && other != id));

            public void SplitOversizedRegions(int regionSize)
            {
                double limit = (regionSize * 0.005 + 0.05) * map.LocalSize.Width * map.LocalSize.Height;
                int threshold = (int)(limit + limit);
                while (true)
                {
                    Region oversized = null;
                    foreach (Region region in regions)
                    {
                        if (region.Unsplittable || region.ContainsWater)
                            continue;
                        if (region.Cells.Count > threshold)
                        {
                            oversized = region;
                            break;
                        }

                        region.Unsplittable = true;
                    }

                    if (oversized == null)
                        return;

                    Split(oversized);
                }
            }

            private void Split(Region original)
            {
                foreach (Point2D point in original.Cells)
                    owners[point] = OriginalSide;

                int count = random.Pick(original.Cells.Count / 8, original.Cells.Count / 3);
                Point2D origin = original.Cells[random.Pick(0, original.Cells.Count - 1)];
                double angle = random.NextValue() * (2 * Math.PI / uint.MaxValue);
                var queued = new HashSet<Point2D> { origin };
                var queue = new NativePriorityQueue<Point2D>();
                queue.Add(origin, 0);
                for (int cells = 0; queue.TryTake(out Point2D point) && cells < count; cells++)
                {
                    owners[point] = NewSide;
                    for (int i = 0; i < adjacent.Length; i += 2)
                    {
                        Point2D neighbor = point + adjacent[i];
                        if (owners.TryGetValue(neighbor, out int owner) && owner == OriginalSide &&
                            IsCliffPassClear(map.GetTileOrFail(neighbor)) && queued.Add(neighbor))
                            queue.Add(neighbor, (float)AngleScore(origin, neighbor, angle));
                    }

                    angle += random.SampleNormal() * (22.5 * Math.PI / 180);
                }

                // The native loop has already fetched one extra cell before the frontier is assigned.
                while (queue.TryTake(out Point2D remaining))
                    owners[remaining] = NewSide;

                var replacements = new List<Region>();
                for (int i = original.Cells.Count - 1; i >= 0; i--)
                {
                    Point2D point = original.Cells[i];
                    int side = owners[point];
                    if (side == OriginalSide || side == NewSide)
                        replacements.Add(CollectRegion(point, side, original.Height));
                }

                for (int i = replacements.Count - 1; i >= 0; i--)
                    AssignHeight(replacements[i]);

                regions.RemoveAll(region => region == original || region.Discarded);
            }

            private double AngleScore(Point2D origin, Point2D neighbor, double referenceAngle)
            {
                int dx = neighbor.X - origin.X;
                int dy = neighbor.Y - origin.Y;
                double angle = dx != 0 ? Math.Atan(-(double)dy / dx) : Math.PI / 2;
                if (dx < 0)
                    angle += Math.PI;

                double difference = Math.Abs(angle - referenceAngle);
                while (difference >= 2 * Math.PI)
                    difference -= 2 * Math.PI;
                if (difference > Math.PI)
                    difference = 2 * Math.PI - difference;

                return random.Fraction() * 2.5 + 0.15 * Distance(origin, neighbor) + 1.5 * difference;
            }

            private Region CollectRegion(Point2D origin, int side, int height)
            {
                var region = new Region(nextId++, height);
                regions.Add(region);
                var open = new Stack<Point2D>();
                open.Push(origin);
                owners[origin] = region.Id;
                region.Cells.Add(origin);
                while (open.TryPop(out Point2D point))
                {
                    foreach (Point2D offset in adjacent)
                    {
                        Point2D neighbor = point + offset;
                        if (owners.TryGetValue(neighbor, out int owner) && owner == side)
                        {
                            region.Cells.Add(neighbor);
                            owners[neighbor] = region.Id;
                            open.Push(neighbor);
                        }
                    }
                }

                return region;
            }

            private void AssignHeight(Region region)
            {
                var neighbors = new HashSet<int>();
                foreach (Point2D point in region.Cells)
                {
                    foreach (Point2D offset in adjacent)
                    {
                        if (owners.TryGetValue(point + offset, out int owner) && owner != region.Id)
                            neighbors.Add(owner);
                    }
                }

                // Live regions are kept in ascending ID order, which breaks ties when merging.
                Region largest = null;
                int low = -1;
                int high = -1;
                foreach (Region other in regions)
                {
                    if (!neighbors.Contains(other.Id) || other.Discarded)
                        continue;
                    if (!other.ContainsWater && (largest == null || largest.Cells.Count < other.Cells.Count))
                        largest = other;
                    low = low == -1 ? other.Height : Math.Min(low, other.Height);
                    high = Math.Max(high, other.Height);
                }

                if (region.Cells.Count <= 100)
                {
                    if (largest != null)
                    {
                        for (int i = region.Cells.Count - 1; i >= 0; i--)
                        {
                            Point2D point = region.Cells[i];
                            largest.Cells.Add(point);
                            owners[point] = largest.Id;
                            map.GetTileOrFail(point).Level = (byte)(map.GetTileOrFail(point).Level + largest.Height - region.Height);
                        }

                        region.Discarded = true;
                    }

                    return;
                }

                var heights = new List<int>(2);
                switch (high - low)
                {
                    case 0:
                        if (low >= CliffHeight)
                            heights.Add(low - CliffHeight);
                        if (high <= 7)
                            heights.Add(high + CliffHeight);
                        break;
                    case CliffHeight:
                        heights.Add(high);
                        heights.Add(low);
                        break;
                    case 2 * CliffHeight:
                        heights.Add((high + low) / 2);
                        break;
                }

                int height = heights[random.Pick(0, heights.Count - 1)];
                foreach (Point2D point in region.Cells)
                {
                    MapTile cell = map.GetTileOrFail(point);
                    cell.Level = (byte)(cell.Level + height - region.Height);
                }

                region.Height = height;
            }

            public void ExpandHighGround()
            {
                var pending = new Stack<MapTile>();
                foreach (MapTile origin in InIsometricOrder(map))
                {
                    pending.Push(origin);
                    while (pending.TryPop(out MapTile cell))
                    {
                        Point2D point = cell.CoordsToPoint();
                        int mask = HighGroundMask(cell);
                        if (!ShouldExpand(point, mask))
                            continue;

                        cell.Level += CliffHeight;
                        owners[point] = -1;
                        for (int i = adjacent.Length - 1; i >= 0; i--)
                        {
                            if (map.GetTile(point + adjacent[i]) is MapTile neighbor)
                                pending.Push(neighbor);
                        }
                    }
                }
            }

            public void BuildCliffTiles()
            {
                int cliffStart = tileset("CliffSet").StartTileIndex;
                cliffTilesStart = cliffStart;
                FixupCliffCorners();
                ExpandHighGround();

                Func<Point2D, int> maskAt = point => HighGroundMask(map.GetTile(point));

                foreach (MapTile cell in InIsometricOrder(map))
                {
                    if (!IsCliffPassClear(cell))
                        continue;

                    // The native loop rolls before it checks for high ground, even on a flat cell.
                    int roll = random.Pick(0, 5);
                    int mask = HighGroundMask(cell);
                    if (mask == 0)
                        continue;

                    Point2D origin = cell.CoordsToPoint();
                    int variant = SelectCliffVariant(origin, mask, roll, maskAt);
                    int index = cliffStart + variant - 1;
                    StampCliffPassTile(currentTile(index), origin, cell.Level);
                }

                FixupCliffEdges(cliffStart);
            }

            private void FixupCliffCorners()
            {
                foreach (Point2D point in mapOrder)
                {
                    MapTile cell = map.GetTileOrFail(point);
                    int mask = HighGroundMask(cell);
                    if (mask == (NW | N | NE) || mask == (SE | S | SW))
                    {
                        if (HighGroundMask(map.GetTile(point + adjacent[3])) != mask)
                            continue;

                        Point2D side = point + adjacent[(mask & N) != 0 ? 2 : 6];
                        MapTile neighbor = map.GetTile(side);
                        if (neighbor != null && neighbor.Level >= CliffHeight && IsCliffPassClear(neighbor) && random.Pick(0, 1) == 0)
                        {
                            neighbor.Level -= CliffHeight;
                            owners[side] = owners[point];
                        }
                    }
                    else if (mask == (SW | W | NW) && IsCliffPassClear(cell) &&
                        HighGroundMask(map.GetTile(point + adjacent[5])) == mask &&
                        HighGroundMask(map.GetTile(point + adjacent[1])) == mask)
                    {
                        cell.Level += CliffHeight;
                        owners[point] = owners[point + adjacent[6]];
                    }
                }
            }

            private void FixupCliffEdges(int cliffStart)
            {
                foreach (Point2D point in mapOrder)
                {
                    MapTile cell = map.GetTileOrFail(point);
                    int variant = cell.TileIndex - cliffStart;
                    int first = variant switch
                    {
                        >= 4 and <= 6 => 4,
                        >= 8 and <= 10 => 8,
                        >= 11 and <= 13 => 11,
                        >= 14 and <= 16 => 14,
                        >= 22 and <= 24 => 22,
                        28 or 29 => 28,
                        >= 34 and <= 36 => 34,
                        _ => -1
                    };
                    if (first < 0)
                        continue;

                    // A falling subtile index marks the start of another copy of the same cliff.
                    for (int face = 4; face >= 2; face -= 2)
                    {
                        MapTile next = map.GetTile(point + adjacent[face]);
                        if (next == null || next.TileIndex != cell.TileIndex || next.SubTileIndex >= cell.SubTileIndex)
                            continue;

                        int replacement = first == 28 ? 0 : random.Pick(0, 1);
                        if (first + replacement >= variant)
                            replacement++;

                        ITileImage tile = currentTile(next.TileIndex);
                        Point2D origin = next.CoordsToPoint() - tile.GetSubTileCoordOffset(next.SubTileIndex).Value;
                        for (int i = 0; i < tile.SubTileCount; i++)
                        {
                            if (tile.GetSubTileCoordOffset(i) is not Point2D offset)
                                continue;

                            // At a clipped edge, leave adjoining ramps and other footprints alone.
                            MapTile part = map.GetTile(origin + offset);
                            if (part != null && part.TileIndex == cell.TileIndex && part.SubTileIndex == i)
                                part.ChangeTileIndex(cliffStart + first + replacement, (byte)i);
                        }
                    }
                }
            }

            private bool IsCliffPassClear(MapTile cell) => cell.TileIndex == clearTile || cell.TileIndex == ushort.MaxValue;

            private void StampCliffPassTile(ITileImage tile, Point2D origin, int baseHeight)
            {
                const int cliffOwner = -1;

                for (int index = 0; index < tile.SubTileCount; index++)
                {
                    Point2D? offset = tile.GetSubTileCoordOffset(index);
                    if (!offset.HasValue)
                        continue;

                    Point2D point = origin + offset.Value;
                    MapTile cell = map.GetTile(point);
                    if (cell == null)
                        continue;

                    if (!IsCliffPassClear(cell))
                    {
                        // A collision with an already stamped cliff ends this footprint without rolling it back.
                        if (owners[point] == cliffOwner)
                            return;

                        continue;
                    }

                    owners[point] = cliffOwner;
                    cell.ChangeTileIndex(tile.TileID, (byte)index);
                    cell.Level = (byte)(baseHeight + tile.GetSubTile(index).TmpImage.Height);
                }
            }

            private bool ShouldExpand(Point2D point, int mask)
            {
                if (CliffNotch(mask) ||
                    (mask & (SW | NE)) == (SW | NE) &&
                    ((mask & (S | E)) != (S | E) || (mask & (N | NW | W)) != 0) &&
                    ((mask & (N | W)) != (N | W) || (mask & (S | SE | E)) != 0) ||
                    (mask & (NW | SE)) == (NW | SE) &&
                    ((mask & (W | S)) != (W | S) || (mask & (N | E | NE)) != 0) &&
                    ((mask & (N | E)) != (N | E) || (mask & (W | SW | S)) != 0))
                {
                    return true;
                }

                for (int i = 0; i < adjacent.Length; i += 2)
                {
                    int opposite = (i + 4) % adjacent.Length;
                    if ((mask & (1 << i)) != 0 &&
                        (HighGroundMask(map.GetTile(point + adjacent[opposite])) & (1 << opposite)) != 0)
                    {
                        return true;
                    }
                }

                return false;
            }

            private int HighGroundMask(MapTile cell)
            {
                if (cell == null)
                    return 0;

                Point2D point = cell.CoordsToPoint();
                int mask = 0;
                for (int i = 0; i < adjacent.Length; i++)
                {
                    MapTile neighbor = map.GetTile(point + adjacent[i]);
                    if (neighbor?.Level == cell.Level + CliffHeight && !IsCliffTile(neighbor))
                        mask |= 1 << i;
                }

                return mask;
            }

            private bool IsCliffTile(MapTile cell) =>
                liquid?.IsWaterfallCliff(cell.TileIndex, cell.SubTileIndex) == true ||
                cliffTilesStart.HasValue && ((uint)(cell.TileIndex - cliffTilesStart.Value) < 40 ||
                    (uint)(cell.TileIndex - slopePiecesStart) < 10);

            public void Rebuild()
            {
                ResetOwnership();
                CreateRemainingRegions(new Dictionary<Point2D, int>());
            }

            private void CreateRemainingRegions(Dictionary<Point2D, int> spread)
            {
                foreach (Point2D origin in grid)
                {
                    if (owners[origin] == -1)
                        CreateRegion(origin, spread);
                }
            }

            private void CreateRegion(Point2D origin, Dictionary<Point2D, int> spread)
            {
                const int unassigned = -1;
                int id = nextId;
                MapTile start = map.GetTileOrFail(origin);
                byte height = start.Level;
                bool wet = liquid?.IsWaterTile(start) == true;
                var region = new List<Point2D>();
                var open = new Stack<Point2D>();
                open.Push(origin);
                while (open.TryPop(out Point2D point))
                {
                    spread[point] = id;
                    owners[point] = id;
                    region.Add(point);
                    foreach (Point2D offset in adjacent)
                    {
                        Point2D neighbor = point + offset;
                        if (owners.TryGetValue(neighbor, out int owner) && owner == unassigned &&
                            spread.GetValueOrDefault(neighbor, unassigned) != id)
                        {
                            spread[neighbor] = id;
                            MapTile cell = map.GetTileOrFail(neighbor);
                            if (cell.Level == height && (liquid?.IsWaterTile(cell) == true) == wet)
                                open.Push(neighbor);
                        }
                    }
                }

                if (!wet && region.Count < 75 && MergeSmallRegion(origin, region, id, height))
                    return;

                regions.Add(new Region(nextId++, height) { WaterCellCount = wet ? region.Count : 0 });
            }

            private bool MergeSmallRegion(Point2D origin, List<Point2D> region, int id, byte height)
            {
                MapTile neighbor;
                if (id == 0)
                {
                    var border = region.Where(point => adjacent.Any(offset =>
                        owners.TryGetValue(point + offset, out int owner) && owner != id))
                        .OrderBy(point => point.Y).ThenBy(point => point.X).ToArray();
                    Point2D pick = border[random.Pick(0, border.Length - 1)];
                    neighbor = adjacent.Select(offset => map.GetTile(pick + offset))
                        .FirstOrDefault(tile => tile != null && tile.Level != height && liquid?.IsWaterTile(tile) != true);
                }
                else
                {
                    neighbor = map.GetTile(origin + adjacent[6]) ?? map.GetTile(origin + adjacent[0]);
                }

                if (neighbor == null)
                    return false;

                int newOwner = id == 0 ? -1 : owners[neighbor.CoordsToPoint()];
                foreach (Point2D point in region)
                {
                    MapTile cell = map.GetTileOrFail(point);
                    cell.ChangeTileIndex(clearTile, 0);
                    cell.Level = neighbor.Level;
                    owners[point] = newOwner;
                }

                return true;
            }

            public void Connect(int accessibility)
            {
                slopePiecesStart = tileset("SlopeSetPieces").StartTileIndex;
                rampStart = tileset("RampBase").StartTileIndex;
                cliffTilesStart = tileset("CliffSet").StartTileIndex;
                var neighbors = new SortedSet<int>[regions.Count];
                var counts = new int[regions.Count];
                for (int id = 0; id < neighbors.Length; id++)
                    neighbors[id] = new SortedSet<int>();

                foreach (Point2D point in grid)
                {
                    int id = owners[point];
                    if (id < 0)
                        continue;

                    counts[id]++;
                    foreach (Point2D offset in adjacent)
                    {
                        if (owners.TryGetValue(point + offset, out int other) && other >= 0 && other != id)
                            neighbors[id].Add(other);
                    }
                }

                // Neighbor lists and counts are fixed before the ramps and bridges edit ownership.
                for (int id = 0; id < neighbors.Length; id++)
                {
                    if (regions[id].ContainsWater)
                    {
                        ConnectBridgeNeighbors(id, neighbors, counts);
                        continue;
                    }

                    foreach (int other in neighbors[id])
                    {
                        if (other <= id || regions[id].Height == regions[other].Height)
                            continue;

                        int target = random.Pick(0, 100) < accessibility ? 1 + random.Pick(1, 2) : 1;
                        bool otherIsHigher = regions[other].Height > regions[id].Height;
                        int upper = otherIsHigher ? other : id;
                        int lower = otherIsHigher ? id : other;
                        Point2D[] border = Border(upper).ToArray();
                        int placed = 0;

                        for (int attempt = 0; attempt < 100 && placed < target; attempt++)
                        {
                            Point2D point = border[random.Pick(0, border.Length - 1)];
                            if (InNativeLocalRadar(point) && ConnectRamp(point, upper, lower, attempt / 100.0f))
                                placed++;
                        }
                    }
                }
            }

            private void ConnectBridgeNeighbors(int water, IReadOnlyList<SortedSet<int>> neighbors, IReadOnlyList<int> counts)
            {
                int[] eligible = neighbors[water].Where(id => (neighbors[id].Count > 1 || counts[id] > 50) &&
                    regions[id].Height == regions[water].Height).ToArray();
                for (int i = 0; i < eligible.Length - 1; i++)
                {
                    for (int j = i + 1; j < eligible.Length; j++)
                    {
                        if (!regions[eligible[j]].ContainsWater)
                            ConnectBridge(water, eligible[i], eligible[j]);
                    }
                }
            }

            private void ConnectBridge(int water, int first, int second)
            {
                int stride = map.Size.X + map.Size.Y + 1;
                for (int attempt = 0; attempt < 200; attempt++)
                {
                    Point2D point;
                    do
                    {
                        int index = random.Pick(0, stride * stride - 1);
                        point = new Point2D(index % stride, index / stride);
                    }
                    while (!owners.TryGetValue(point, out int owner) || owner != water);

                    Rectangle? vertical = FindBridgeSpan(point, first, second, false);
                    Rectangle? horizontal = FindBridgeSpan(point, first, second, true);
                    bool eastWest = horizontal.HasValue && (!vertical.HasValue || horizontal.Value.Width <= vertical.Value.Height);
                    Rectangle? chosen = eastWest ? horizontal : vertical;
                    if (!chosen.HasValue)
                        continue;

                    Rectangle bridge = chosen.Value;
                    int length = eastWest ? bridge.Width : bridge.Height;
                    // The span includes both end cells. The native length test measures their separation.
                    if (length - 1 < attempt / 25 + 8 && IsBridgeAllowed(bridge))
                    {
                        PlaceBridge(bridge, eastWest);
                        return;
                    }
                }
            }

            private Rectangle? FindBridgeSpan(Point2D origin, int first, int second, bool eastWest)
            {
                Rectangle start = eastWest ? new Rectangle(origin.X, origin.Y - 1, 1, 3) : new Rectangle(origin.X - 1, origin.Y, 3, 1);
                Rectangle near = start;
                Rectangle far = start;
                if (!FindBridgeBank(ref near, eastWest, -1))
                    return null;

                Rectangle approach = eastWest ? new Rectangle(near.X - 3, near.Y, 3, 3) : new Rectangle(near.X, near.Y - 3, 3, 3);
                if (!BridgeRoadFits(approach) || !FindBridgeBank(ref far, eastWest, 1))
                    return null;

                approach = eastWest ? new Rectangle(far.X + 1, far.Y, 3, 3) : new Rectangle(far.X, far.Y + 1, 3, 3);
                if (!BridgeRoadFits(approach))
                    return null;

                int nearOwner = owners[new Point2D(near.X, near.Y)];
                int farOwner = owners[new Point2D(far.X, far.Y)];
                if ((nearOwner != first || farOwner != second) && (nearOwner != second || farOwner != first))
                    return null;

                return eastWest ? new Rectangle(near.X, near.Y, far.X - near.X + 1, 3) :
                    new Rectangle(near.X, near.Y, 3, far.Y - near.Y + 1);
            }

            private bool FindBridgeBank(ref Rectangle strip, bool eastWest, int step)
            {
                while (!BridgeRoadFits(strip))
                {
                    strip.Offset(eastWest ? step : 0, eastWest ? 0 : step);
                    var first = new Point2D(strip.X, strip.Y);
                    var last = new Point2D(strip.Right - 1, strip.Bottom - 1);
                    if (!InNativeLocalRadar(first) || !InNativeLocalRadar(last) ||
                        IsCliffTile(map.GetTileOrFail(first)) || IsCliffTile(map.GetTileOrFail(last)))
                    {
                        return false;
                    }
                }

                return true;
            }

            private bool BridgeRoadFits(Rectangle rect, bool requireLevel = false) =>
                CanPlaceNativePavedRoad(map, clearTile, tileStart, rect, false, false, requireLevel);

            private bool IsBridgeAllowed(Rectangle bridge)
            {
                int height = map.GetTile(bridge.X, bridge.Y).Level;
                // The terrain check includes one extra row and column beyond the painted deck.
                var envelope = new Rectangle(bridge.X, bridge.Y, bridge.Width + 1, bridge.Height + 1);
                foreach (Point2D point in RampArea(envelope))
                {
                    MapTile cell = map.GetTile(point);
                    if (cell == null || cell.Overlay != null || cell.Level != height ||
                        !(IsCliffPassClear(cell) || liquid.IsWaterTile(cell)))
                    {
                        return false;
                    }
                }

                return true;
            }

            private void PlaceBridge(Rectangle bridge, bool eastWest)
            {
                foreach (Point2D point in RampArea(bridge))
                {
                    int variant = eastWest
                        ? point.X == bridge.Left ? 21 : point.X == bridge.Right - 1 ? 19 : 1 + point.X % 4
                        : point.Y == bridge.Top ? 23 : point.Y == bridge.Bottom - 1 ? 25 : 10 + point.Y % 4;
                    string name = "LOBRDG" + variant.ToString("D2", System.Globalization.CultureInfo.InvariantCulture);
                    OverlayType type = source.Rules.OverlayTypes.Find(overlay => overlay.ININame == name) ??
                        throw new InvalidOperationException($"The loaded rules lack the stock bridge overlay {name}.");
                    map.GetTileOrFail(point).Overlay = new Overlay
                    {
                        Position = point,
                        OverlayType = type,
                        FrameIndex = eastWest ? point.Y - bridge.Y : point.X - bridge.X
                    };
                }

                int roads = tileStart("PavedRoads");
                int ends = tileStart("PavedRoadEnds");
                int x = bridge.X;
                int y = bridge.Y;
                int right = bridge.Right;
                int bottom = bridge.Bottom;
                if (eastWest)
                {
                    bool longEnd = BridgeRoadFits(new Rectangle(right, y - 2, 6, 6), true) && random.Pick(0, 1) != 0;
                    PlacePavedRoadEnd(roads, ends, new Point2D(right, y), RoadEnd.East, longEnd, StampBridgeApproach);
                    longEnd = BridgeRoadFits(new Rectangle(x - 6, y - 2, 6, 6), true) && random.Pick(0, 1) != 0;
                    PlacePavedRoadEnd(roads, ends, new Point2D(x - 1, y), RoadEnd.West, longEnd, StampBridgeApproach);
                    if (!PlaceBridgeHut(new Rectangle(x, y - 1, 2, 5)))
                        PlaceBridgeHut(new Rectangle(x - 1, y - 2, 3, 7));
                    if (!PlaceBridgeHut(new Rectangle(right - 2, y - 1, 2, 5)))
                        PlaceBridgeHut(new Rectangle(right - 2, y - 2, 3, 7));
                }
                else
                {
                    bool longEnd = BridgeRoadFits(new Rectangle(x - 2, y - 6, 7, 6), true) && random.Pick(0, 1) != 0;
                    PlacePavedRoadEnd(roads, ends, new Point2D(x, y - 1), RoadEnd.North, longEnd, StampBridgeApproach);
                    longEnd = BridgeRoadFits(new Rectangle(x - 2, bottom, 7, 6), true) && random.Pick(0, 1) != 0;
                    PlacePavedRoadEnd(roads, ends, new Point2D(x, bottom), RoadEnd.South, longEnd, StampBridgeApproach);
                    if (!PlaceBridgeHut(new Rectangle(x - 1, y, 5, 2)))
                        PlaceBridgeHut(new Rectangle(x - 2, y - 1, 7, 3));
                    if (!PlaceBridgeHut(new Rectangle(x - 1, bottom - 2, 5, 2)))
                        PlaceBridgeHut(new Rectangle(x - 2, bottom - 2, 7, 3));
                }
            }

            private void StampBridgeApproach(int index, Point2D origin)
            {
                ITileImage image = currentTile(index);
                for (int i = 0; i < image.SubTileCount; i++)
                {
                    if (image.GetSubTile(i)?.TmpImage != null &&
                        map.GetTile(origin + new Point2D(i % image.Width, i / image.Width)) is MapTile cell)
                    {
                        cell.ChangeTileIndex(index, (byte)i);
                        owners[cell.CoordsToPoint()] = -1;
                    }
                }
            }

            private bool PlaceBridgeHut(Rectangle area)
            {
                var search = new Rectangle(area.X, area.Y, area.Width + 1, area.Height + 1);
                foreach (Point2D position in RampArea(search))
                {
                    MapTile cell = map.GetTile(position);
                    if (cell == null || !IsCliffPassClear(cell) || cell.Overlay != null ||
                        cell.Structures.Count > 0 || cell.TerrainObject != null)
                    {
                        continue;
                    }

                    BuildingType type = source.Rules.BuildingTypes.Find(building => building.ININame == "CABHUT") ??
                        throw new InvalidOperationException("The loaded rules lack the stock bridge repair hut.");
                    House neutral = source.FindHouse("Neutral") ??
                        throw new InvalidOperationException(Text("MissingNeutral", "The map lacks the stock Neutral house."));
                    map.PlaceBuilding(new Structure(type) { Position = position, Owner = neutral });
                    return true;
                }

                return false;
            }

            private bool InNativeLocalRadar(Point2D point)
            {
                MapTile cell = map.GetTile(point);
                if (cell == null)
                    return false;

                Rectangle local = map.LocalSize;
                int width = map.Size.X;
                int diagonal = point.X + point.Y;
                int height = cell.Level;
                if (diagonal < width + 2 * local.Top + 4 + height &&
                    !IsCliffPassClear(cell) && currentTile(cell.TileIndex).GetSubTile(cell.SubTileIndex).TmpImage.RampType != RampType.None)
                {
                    height++;
                }

                return diagonal > width + 2 * local.Top + height &&
                    diagonal <= width + 2 * (local.Bottom + 1) + height &&
                    point.X - point.Y < 2 * local.Right - width &&
                    point.Y - point.X < width - 2 * local.Left;
            }

            private bool OwnsRampPatch(Point2D center, int region, int minimum)
            {
                int count = 0;
                foreach (Point2D point in RampArea(new Rectangle(center.X - 2, center.Y - 2, 5, 5)))
                {
                    if (owners.TryGetValue(point, out int owner) && owner == region && ++count >= minimum)
                        return true;
                }

                return false;
            }

            private bool ConnectRamp(Point2D point, int upper, int lower, float threshold)
            {
                // Relax the required share of each 5x5 sample as the search progresses.
                int minimum = (int)(10.0 * (1.0f - threshold) + 5.0);
                if (!OwnsRampPatch(point, upper, minimum))
                    return false;

                int mask = 0;
                for (int i = 0; i < adjacent.Length; i++)
                {
                    Point2D direction = adjacent[i];
                    if (OwnsRampPatch(point + new Point2D(5 * direction.X, 5 * direction.Y), upper, minimum))
                        mask |= 1 << i;
                }

                if (mask == 255)
                    return false;

                bool Has(int direction) => (mask & direction) != 0;
                bool Contains(int directions) => (mask & directions) == directions;
                bool IsClear(int directions) => (mask & directions) == 0;

                if (Contains(N | E) && IsClear(S | SW | W) &&
                    BuildCornerRampSW(point + new Point2D(-1, Has(NW) ? -4 : -5),
                        point + new Point2D(Has(SE) ? 4 : 5, 1), upper, lower))
                {
                    return true;
                }

                if (Contains(E | S) && IsClear(NE | SW) &&
                    BuildCornerRampNW(point + new Point2D(5, -1), point + new Point2D(-1, 5), upper, lower))
                {
                    return true;
                }

                if (Contains(S | W) && IsClear(N | NE | E) &&
                    BuildCornerRampNE(point + new Point2D(1, Has(SE) ? 4 : 5),
                        point + new Point2D(Has(NW) ? -6 : -5, -1), upper, lower))
                {
                    return true;
                }

                // This mask also calls the native NE builder.
                if (Contains(N | W) && IsClear(E | SE | S) &&
                    BuildCornerRampNE(point + new Point2D(Has(SW) ? -4 : -5, 1),
                        point + new Point2D(1, Has(NE) ? -4 : -5), upper, lower))
                {
                    return true;
                }

                int yShift = (Has(N) ? 1 : 0) - (Has(S) ? 1 : 0);
                if (IsClear(SW | W | NW) && Has(N | S) &&
                    BuildWestRamp(point + new Point2D(-1 + random.Pick(0, 1), -4 + yShift),
                        point + new Point2D(-1 + random.Pick(0, 1), 4 + yShift), upper, lower))
                {
                    return true;
                }

                if (IsClear(NE | E | SE) && Has(N | S) &&
                    BuildEastRamp(point + new Point2D(random.Pick(0, 1), 4 + yShift),
                        point + new Point2D(random.Pick(0, 1), -4 + yShift), upper, lower))
                {
                    return true;
                }

                int xShift = (Has(W) ? 1 : 0) - (Has(E) ? 1 : 0);
                if (IsClear(N | NE | NW) && Has(E | W) &&
                    BuildNorthRamp(point + new Point2D(4 + xShift, -1 + random.Pick(0, 1)),
                        point + new Point2D(-4 + xShift, -1 + random.Pick(0, 1)), upper, lower))
                {
                    return true;
                }

                if (IsClear(SE | S | SW) && Has(E | W) &&
                    BuildSouthRamp(point + new Point2D(-4 + xShift, random.Pick(0, 1)),
                        point + new Point2D(4 + xShift, random.Pick(0, 1)), upper, lower))
                {
                    return true;
                }

                return threshold > 0.5f && (
                    IsClear(S) && BuildSouthRamp(point + new Point2D(-4, 1), point + new Point2D(4, 1), upper, lower) ||
                    IsClear(E) && BuildEastRamp(point + new Point2D(1, 4), point + new Point2D(1, -4), upper, lower) ||
                    IsClear(S) && BuildNorthRamp(point + new Point2D(4, -1), point + new Point2D(-4, -1), upper, lower) ||
                    IsClear(W) && BuildWestRamp(point + new Point2D(-1, -4), point + new Point2D(-1, 4), upper, lower));
            }

            private static IEnumerable<Point2D> RampArea(Rectangle rect)
            {
                for (int y = rect.Top; y < rect.Bottom; y++)
                {
                    for (int x = rect.Left; x < rect.Right; x++)
                        yield return new Point2D(x, y);
                }
            }

            private bool IsRampAreaClear(Rectangle rect, int upperRegion, int lowerRegion)
            {
                if (!InNativeLocalRadar(new Point2D(rect.Left, rect.Top)) ||
                    !InNativeLocalRadar(new Point2D(rect.Right - 1, rect.Top)) ||
                    !InNativeLocalRadar(new Point2D(rect.Left, rect.Bottom - 1)) ||
                    !InNativeLocalRadar(new Point2D(rect.Right - 1, rect.Bottom - 1)))
                {
                    return false;
                }

                return RampArea(rect).All(point => owners.TryGetValue(point, out int owner) &&
                    (owner == upperRegion || owner == lowerRegion) && map.GetTileOrFail(point).TileIndex == clearTile);
            }

            private void FlattenRampArea(Rectangle rect, int region)
            {
                foreach (Point2D point in RampArea(rect))
                {
                    if (map.GetTile(point) is MapTile cell)
                    {
                        cell.Level = (byte)regions[region].Height;
                        owners[point] = region;
                    }
                }
            }

            private void PlaceSlopePiece(int variantOffset, Point2D origin, int region, int height)
            {
                ITileImage piece = currentTile(slopePiecesStart + variantOffset);
                for (int index = 0; index < piece.SubTileCount; index++)
                {
                    if (piece.GetSubTileCoordOffset(index) is not Point2D offset)
                        continue;

                    Point2D point = origin + offset;
                    if (map.GetTile(point) is MapTile cell)
                    {
                        cell.ChangeTileIndex(piece.TileID, (byte)index);
                        cell.Level = (byte)(height + piece.GetSubTile(index).TmpImage.Height - CliffHeight);
                        owners[point] = region;
                    }
                }
            }

            private void PlaceRampTile(Point2D point, int rampType, int height, int? region = null)
            {
                if (map.GetTile(point) is not MapTile cell)
                    return;

                cell.ChangeTileIndex(rampStart + rampType - 1, 0);
                cell.Level = (byte)height;
                if (region.HasValue)
                    owners[point] = region.Value;
            }

            private bool BuildSouthRamp(Point2D first, Point2D second, int upperRegion, int lowerRegion)
            {
                int dx = second.X - first.X;
                int dy = second.Y - first.Y;
                int drift = Math.Abs(dy);
                var rect = new Rectangle(first.X - 5, Math.Min(first.Y, second.Y) - 3, dx + 9, drift + 11);
                if (!IsRampAreaClear(rect, upperRegion, lowerRegion) || drift > dx - 5)
                    return false;

                int half = (dx + 1) / 2 + 3;
                FlattenRampArea(new Rectangle(rect.X, first.Y + 1, half + 2, rect.Height - first.Y + rect.Y + 1), lowerRegion);
                FlattenRampArea(new Rectangle(second.X - (dx + 1) / 2, second.Y + 1, half + 2, rect.Height - second.Y + rect.Y + 1), lowerRegion);
                FlattenRampArea(new Rectangle(rect.X + 4, rect.Y + 2, half - 2, first.Y - rect.Y - 1), upperRegion);
                FlattenRampArea(new Rectangle(second.X - half + 2, rect.Y + 2, half - 1, second.Y - rect.Y - 1), upperRegion);

                int height = regions[upperRegion].Height;
                PlaceSlopePiece(0, first, lowerRegion, height);
                PlaceSlopePiece(1, second - new Point2D(2, 0), lowerRegion, height);

                var origin = new Point2D(first.X + 3, first.Y);
                var tail = new Point2D(0, 0);
                if (dy != 0)
                {
                    int jogAtStart = random.Pick(0, 1);
                    bool down = dy > 0;
                    var bias = new Point2D(0, down ? 0 : -1);
                    if (jogAtStart == 1)
                        tail = new Point2D(drift, dy);
                    else
                        bias.X = dx - drift - 5;

                    ReadOnlySpan<int> jogRamps = stackalloc int[] { 11, 15, 15, 15, 7, 12, 16, 16, 16, 8 };
                    for (int offset = 0; offset < drift; offset++)
                    {
                        for (int row = 0; row < 5; row++)
                        {
                            var point = origin + new Point2D(offset, row + (down ? offset : -offset)) + bias;
                            PlaceRampTile(point, jogRamps[(down ? 5 : 0) + row], height - Math.Min(row + 1, 4));
                        }
                    }
                }

                for (int x = 0; x < dx - drift - 5; x++)
                {
                    for (int row = 0; row < 4; row++)
                        PlaceRampTile(origin + new Point2D(x, row) + tail, 4, height - row - 1, lowerRegion);
                }

                return true;
            }

            private bool BuildEastRamp(Point2D first, Point2D second, int upperRegion, int lowerRegion)
            {
                int dx = second.X - first.X;
                int dy = first.Y - second.Y;
                int drift = Math.Abs(dx);
                var rect = new Rectangle(Math.Min(first.X, second.X) - 3, second.Y - 4, drift + 11, dy + 9);
                if (!IsRampAreaClear(rect, upperRegion, lowerRegion) || drift > dy - 5)
                    return false;

                int center = (dy + 1) / 2;
                int half = center + 2;
                FlattenRampArea(new Rectangle(first.X + 1, first.Y - center, 7, half + 3), lowerRegion);
                FlattenRampArea(new Rectangle(second.X + 1, rect.Y, 7, half + 2), lowerRegion);
                FlattenRampArea(new Rectangle(rect.X + 2, first.Y - center, first.X - rect.X - 1, center + 1), upperRegion);
                FlattenRampArea(new Rectangle(rect.X + 2, second.Y, second.X - rect.X - 1, center), upperRegion);

                int height = regions[upperRegion].Height;
                PlaceSlopePiece(2, first - new Point2D(0, 2), lowerRegion, height);
                PlaceSlopePiece(3, second, lowerRegion, height);

                var origin = new Point2D(first.X, first.Y - 3);
                var tail = new Point2D(0, 0);
                if (dx != 0)
                {
                    int jogAtStart = random.Pick(0, 1);
                    bool right = dx > 0;
                    var bias = new Point2D(right ? 0 : -1, 0);
                    if (jogAtStart == 1)
                        tail = new Point2D(dx, -drift);
                    else
                        bias.Y = -(short)(dy - drift - 5);

                    ReadOnlySpan<int> jogRamps = stackalloc int[] { 10, 14, 14, 14, 6, 11, 15, 15, 15, 7 };
                    for (int offset = 0; offset < drift; offset++)
                    {
                        for (int row = 0; row < 5; row++)
                        {
                            var point = origin + new Point2D(row + (right ? offset : -offset), -offset) + bias;
                            PlaceRampTile(point, jogRamps[(right ? 5 : 0) + row], height - Math.Min(row + 1, 4));
                        }
                    }
                }

                for (int y = 0; y < dy - drift - 5; y++)
                {
                    for (int row = 0; row < 4; row++)
                        PlaceRampTile(origin + new Point2D(row, -y) + tail, 3, height - row - 1, lowerRegion);
                }

                return true;
            }

            private bool BuildNorthRamp(Point2D first, Point2D second, int upperRegion, int lowerRegion)
            {
                int dx = first.X - second.X;
                int dy = second.Y - first.Y;
                int drift = Math.Abs(dy);
                var rect = new Rectangle(second.X - 4, Math.Min(first.Y, second.Y) - 7, dx + 8, drift + 11);
                if (!IsRampAreaClear(rect, upperRegion, lowerRegion) || drift > dx - 5)
                    return false;

                int half = (dx + 1) / 2 + 3;
                FlattenRampArea(new Rectangle(rect.X, rect.Y, half + 2, second.Y - rect.Y), lowerRegion);
                FlattenRampArea(new Rectangle(first.X - half + 2, rect.Y, half + 3, first.Y - rect.Y), lowerRegion);
                FlattenRampArea(new Rectangle(second.X, second.Y, half - 2, rect.Height + rect.Y - second.Y - 2), upperRegion);
                FlattenRampArea(new Rectangle(first.X - half + 2, first.Y, half - 1, rect.Height + rect.Y - first.Y - 2), upperRegion);

                int height = regions[upperRegion].Height;
                PlaceSlopePiece(4, second - new Point2D(0, 3), lowerRegion, height);
                PlaceSlopePiece(5, first - new Point2D(2, 3), lowerRegion, height);
                PlaceSlopePiece(6, first - new Point2D(1, 1), lowerRegion, height);

                var origin = new Point2D(second.X + 3, second.Y);
                var tail = new Point2D(0, 0);
                if (dy != 0)
                {
                    int jogAtStart = random.Pick(0, 1);
                    bool down = dy > 0;
                    var bias = new Point2D(0, down ? 0 : 1);
                    if (jogAtStart == 1)
                        tail = new Point2D(drift, -dy);
                    else
                        bias.X = dx - drift - 5;

                    ReadOnlySpan<int> jogRamps = stackalloc int[] { 10, 14, 14, 14, 6, 9, 13, 13, 13, 5 };
                    for (int offset = 0; offset < drift; offset++)
                    {
                        for (int row = 0; row < 5; row++)
                        {
                            var point = origin + new Point2D(offset, -row + (down ? -offset : offset)) + bias;
                            PlaceRampTile(point, jogRamps[(down ? 5 : 0) + row], height - Math.Min(row + 1, 4));
                        }
                    }
                }

                for (int x = 0; x < dx - drift - 5; x++)
                {
                    for (int row = 0; row < 4; row++)
                        PlaceRampTile(origin + new Point2D(x, -row) + tail, 2, height - row - 1, lowerRegion);
                }

                return true;
            }

            private bool BuildWestRamp(Point2D first, Point2D second, int upperRegion, int lowerRegion)
            {
                int dx = second.X - first.X;
                int dy = second.Y - first.Y;
                int drift = Math.Abs(dx);
                var rect = new Rectangle(Math.Min(first.X, second.X) - 7, first.Y - 4, drift + 11, dy + 9);
                if (!IsRampAreaClear(rect, upperRegion, lowerRegion) || drift > dy - 5)
                    return false;

                int half = (dy + 1) / 2 + 2;
                FlattenRampArea(new Rectangle(rect.X, rect.Y, first.X - rect.X, half + 2), lowerRegion);
                FlattenRampArea(new Rectangle(rect.X, second.Y - half + 3, second.X - rect.X, half + 2), lowerRegion);
                FlattenRampArea(new Rectangle(first.X, first.Y, rect.X + rect.Width - first.X - 1, half - 1), upperRegion);
                FlattenRampArea(new Rectangle(second.X, second.Y - half + 3, rect.X + rect.Width - second.X - 1, half - 2), upperRegion);

                int height = regions[upperRegion].Height;
                PlaceSlopePiece(7, first - new Point2D(3, 0), lowerRegion, height);
                PlaceSlopePiece(8, second - new Point2D(3, 2), lowerRegion, height);
                PlaceSlopePiece(9, second - new Point2D(1, 1), lowerRegion, height);

                var origin = new Point2D(first.X, first.Y + 3);
                var tail = new Point2D(0, 0);
                if (dx != 0)
                {
                    int jogAtStart = random.Pick(0, 1);
                    bool right = dx > 0;
                    var bias = new Point2D(right ? 1 : 0, 0);
                    if (jogAtStart == 1)
                        tail = new Point2D(dx, drift);
                    else
                        bias.Y = dy - drift - 5;

                    ReadOnlySpan<int> jogRamps = stackalloc int[] { 9, 13, 13, 13, 5, 12, 16, 16, 16, 8 };
                    for (int offset = 0; offset < drift; offset++)
                    {
                        for (int row = 0; row < 5; row++)
                        {
                            var point = origin + new Point2D(-row + (right ? offset : -offset), offset) + bias;
                            PlaceRampTile(point, jogRamps[(right ? 5 : 0) + row], height - Math.Min(row + 1, 4));
                        }
                    }
                }

                for (int y = 0; y < dy - drift - 5; y++)
                {
                    for (int row = 0; row < 4; row++)
                        PlaceRampTile(origin + new Point2D(-row, y) + tail, 1, height - row - 1, lowerRegion);
                }

                return true;
            }

            private bool BuildCornerRampNE(Point2D first, Point2D second, int upperRegion, int lowerRegion)
            {
                int dx = first.X - second.X;
                int dy = first.Y - second.Y;

                if (dx < 3 || dy < 3)
                    return false;

                var bounds = new Rectangle(second.X - 2, second.Y - 7, dx + 10, dy + 10);
                if (!IsRampAreaClear(bounds, upperRegion, lowerRegion))
                    return false;

                FlattenRampArea(new Rectangle(bounds.X, bounds.Y, bounds.Width, 7), lowerRegion);
                FlattenRampArea(new Rectangle(first.X + 1, bounds.Y, 7, bounds.Height), lowerRegion);
                FlattenRampArea(new Rectangle(second.X, second.Y, 1, 2), upperRegion);
                FlattenRampArea(new Rectangle(first.X - 1, first.Y, 2, 1), upperRegion);
                FlattenRampArea(new Rectangle(second.X + 1, second.Y + 1, dx - 1, dy - 1), upperRegion);

                int height = regions[upperRegion].Height;
                PlaceSlopePiece(2, first - new Point2D(0, 2), lowerRegion, height);
                PlaceSlopePiece(4, second - new Point2D(0, 3), lowerRegion, height);

                for (int step = 0; step < 4; step++)
                    PlaceRampTile(new Point2D(first.X + step, second.Y - step), 6, height - step - 1);

                for (int column = 0; column < 4; column++)
                {
                    for (int row = 0; row < dy + column - 3; row++)
                        PlaceRampTile(new Point2D(first.X + column, first.Y - row - 3), 3, height - column - 1);
                }

                for (int row = 0; row < 4; row++)
                {
                    for (int column = 0; column < dx + row - 3; column++)
                        PlaceRampTile(new Point2D(second.X + column + 3, second.Y - row), 2, height - row - 1);
                }

                return true;
            }

            private bool BuildCornerRampNW(Point2D first, Point2D second, int upperRegion, int lowerRegion)
            {
                // The native parameter order for this corner is cell2, cell1.
                int dx = first.X - second.X;
                int dy = second.Y - first.Y;

                if (dx < 3 || dy < 3)
                    return false;

                var bounds = new Rectangle(second.X - 7, first.Y - 7, dx + 10, dy + 10);
                if (!IsRampAreaClear(bounds, upperRegion, lowerRegion))
                    return false;

                FlattenRampArea(new Rectangle(bounds.X, bounds.Y, bounds.Width, 7), lowerRegion);
                FlattenRampArea(new Rectangle(bounds.X, bounds.Y, 7, bounds.Height), lowerRegion);
                FlattenRampArea(new Rectangle(first.X, first.Y, 1, 2), upperRegion);
                FlattenRampArea(new Rectangle(second.X, second.Y, 2, 1), upperRegion);
                FlattenRampArea(new Rectangle(second.X + 1, first.Y + 1, dx - 1, dy - 1), upperRegion);

                int height = regions[upperRegion].Height;
                PlaceSlopePiece(5, first - new Point2D(2, 3), lowerRegion, height);
                PlaceSlopePiece(6, first - new Point2D(1, 1), lowerRegion, height);
                PlaceSlopePiece(8, second - new Point2D(3, 2), lowerRegion, height);
                PlaceSlopePiece(9, second - new Point2D(1, 1), lowerRegion, height);

                for (int step = 0; step < 4; step++)
                    PlaceRampTile(new Point2D(second.X - step, first.Y - step), 5, height - step - 1);

                for (int row = 0; row < 4; row++)
                {
                    for (int column = 0; column < dx + row - 3; column++)
                        PlaceRampTile(first - new Point2D(column + 3, row), 2, height - row - 1);
                }

                for (int column = 0; column < 4; column++)
                {
                    for (int row = 0; row < dy + column - 3; row++)
                        PlaceRampTile(second - new Point2D(column, row + 3), 1, height - column - 1);
                }

                return true;
            }

            private bool BuildCornerRampSW(Point2D first, Point2D second, int upperRegion, int lowerRegion)
            {
                int dx = second.X - first.X;
                int dy = second.Y - first.Y;

                if (dx < 3 || dy < 3)
                    return false;

                var bounds = new Rectangle(first.X - 7, first.Y - 4, dx + 10, dy + 10);
                if (!IsRampAreaClear(bounds, upperRegion, lowerRegion))
                    return false;

                FlattenRampArea(new Rectangle(bounds.X, bounds.Y, 7, bounds.Height), lowerRegion);
                FlattenRampArea(new Rectangle(bounds.X, second.Y + 1, bounds.Width, 7), lowerRegion);
                FlattenRampArea(new Rectangle(first.X, first.Y, 2, 1), upperRegion);
                FlattenRampArea(new Rectangle(second.X, second.Y - 1, 1, 2), upperRegion);
                FlattenRampArea(new Rectangle(first.X + 1, first.Y + 1, dx - 1, dy - 1), upperRegion);

                int height = regions[upperRegion].Height;
                PlaceSlopePiece(7, first - new Point2D(3, 0), lowerRegion, height);
                PlaceSlopePiece(1, second - new Point2D(2, 0), lowerRegion, height);

                for (int step = 0; step < 4; step++)
                    PlaceRampTile(new Point2D(first.X - step, second.Y + step), 8, height - step - 1);

                for (int column = 0; column < 4; column++)
                {
                    for (int row = 0; row < dy + column - 3; row++)
                        PlaceRampTile(new Point2D(first.X - column, first.Y + row + 3), 1, height - column - 1);
                }

                for (int row = 0; row < 4; row++)
                {
                    for (int column = 0; column < dx + row - 3; column++)
                        PlaceRampTile(new Point2D(second.X - column - 3, second.Y + row), 4, height - row - 1);
                }

                return true;
            }
        }

        private sealed class LiquidWater
        {
            private const int WaterCount = 14;
            private static readonly int[] shoreGroups =
            {
                0, 0, 0, 1, 2, 3, 4, 4, 5, 5, 5, 6, 7, 8, 9, 9, 10, 10, 10, 11, 12,
                13, 14, 14, 15, 15, 15, 16, 17, 18, 19, 19, 20, 20, 21, 21, 22, 22, 23, 23, 24, 25
            };
            private static readonly int[] shoreFacings =
            {
                4, 4, 4, 4, 4, 4, 3, 3, 2, 2, 2, 2, 2, 2, 1, 1, 0, 0, 0, 0, 0,
                0, 7, 7, 6, 6, 6, 6, 6, 6, 5, 5, 3, 3, 1, 1, 7, 7, 5, 5, 4, 4
            };
            private static readonly Point2D[] shoreOffsets =
            {
                new(0, -1), new(0, -1), new(0, -1), new(0, -1), new(0, -2), new(-1, -2), new(-1, -1), new(-1, -1),
                new(-1, 0), new(-1, 0), new(-1, 0), new(-1, 0), new(-2, -1), new(-2, 0), new(-1, 0), new(-1, 0),
                new(0, 0), new(0, 0), new(0, 0), new(0, 0), new(0, 0), new(-1, 0), new(0, 0), new(0, 0),
                new(0, 0), new(0, 0), new(0, 0), new(0, 0), new(0, -1), new(0, 0), new(0, -1), new(0, -1),
                new(-1, -1), new(-1, -1), new(-1, 0), new(-1, 0), new(0, 0), new(0, 0), new(0, -1), new(0, -1),
                new(0, 0), new(0, 0)
            };

            private readonly Map map;
            private readonly GeneratorRandom random;
            private readonly bool desert;
            private readonly int waterAmount;
            private readonly int budget;
            private readonly bool waterfalls;
            private readonly int clearTile;
            private readonly int waterStart;
            private readonly int shoreStart;
            private readonly int beachTile;
            private readonly int[] waterfallStarts;
            private readonly Func<int, ITileImage> tileImage;
            private readonly MapTile[] cells;
            private readonly MapTile[] rowOrder;
            private readonly int stride;
            private readonly int[] regions;
            private readonly int[] waterMasks;
            private readonly HashSet<Point2D> expandable = new HashSet<Point2D>();
            private byte groundLevel;
            private int workingRegion;
            private int seededWater;

            public LiquidWater(Map map, GeneratorRandom random, int waterAmount, bool desert, int clearTile,
                byte groundLevel, Func<string, int> tileStart, Func<int, ITileImage> tileImage)
            {
                this.map = map;
                this.random = random;
                this.clearTile = clearTile;
                this.groundLevel = groundLevel;
                this.tileImage = tileImage;
                this.desert = desert;
                this.waterAmount = waterAmount;
                waterStart = tileStart("WaterSet");
                shoreStart = tileStart("ShorePieces");
                beachTile = tileStart("GreenTile");
                if (waterStart < 0 || shoreStart < 0 || beachTile < 0 || tileStart("ClearToGreenLat") < 0)
                    throw new InvalidOperationException("The loaded theater lacks the stock water, shoreline or beach tiles.");

                waterfallStarts = new[] { tileStart("WaterfallNorth"), tileStart("WaterfallEast"), tileStart("WaterfallSouth"), tileStart("WaterfallWest") };
                waterfalls = waterfallStarts.All(start => start >= 0) && random.Fraction() < 0.25;
                budget = (int)(0.008 * map.LocalSize.Width * map.LocalSize.Height * waterAmount + 100);
                cells = InIsometricOrder(map).ToArray();
                rowOrder = cells.OrderBy(cell => cell.Y).ThenBy(cell => cell.X).ToArray();
                stride = map.Size.X + map.Size.Y + 1;
                regions = new int[stride * stride];
                waterMasks = new int[regions.Length];
            }

            public void Seed()
            {
                workingRegion++;
                if (!desert && waterAmount > 20)
                {
                    for (int attempt = 0; attempt < 10; attempt++)
                    {
                        if (SeedRiver())
                        {
                            workingRegion++;
                            break;
                        }
                    }
                }

                for (int attempt = 0; attempt < 10; attempt++)
                {
                    if (SeedLake())
                        break;
                }

                VaryWaterTiles();
            }

            public bool TrySeedLand(MapType type, int players)
            {
                foreach (MapTile cell in cells)
                {
                    cell.ChangeTileIndex(waterStart, 0);
                    cell.Level = groundLevel;
                }

                workingRegion = 1;
                var spreads = new int[regions.Length];
                Rectangle area = map.LocalSize;
                if (type == MapType.Archipelago)
                {
                    int count = players + random.Pick(1, Math.Max(2, players / 2));
                    foreach (Rectangle bounds in Partition(area, count))
                    {
                        int size = (int)((random.Fraction() * 0.05 + 0.45) * bounds.Width * bounds.Height * 2);
                        Point2D center = CenterOf(bounds);
                        for (int attempt = 0; attempt < 10; attempt++)
                        {
                            if (SpreadLand(size, bounds, center, center, false, spreads) > 0)
                                break;
                        }
                    }
                }
                else if (type == MapType.Continent)
                {
                    area.Inflate(-1, -1);
                    int middle = map.Size.X / 2 + map.Size.Y / 2;
                    GrowContinent(area, new Point2D(middle + 1, middle), false, spreads);
                }
                else
                {
                    Rectangle first = area;
                    Rectangle second = area;
                    if (random.Fraction() < 0.5)
                    {
                        first.Width = second.Width = area.Width / 2 - 1;
                        second.X += area.Width / 2 + 1;
                    }
                    else
                    {
                        first.Height = second.Height = area.Height / 2 - 1;
                        second.Y += area.Height / 2 + 1;
                    }

                    GrowContinent(first, CenterOf(first), true, spreads);
                    GrowContinent(second, CenterOf(second), true, spreads);
                }

                // Fill isolated holes before the final two shoreline passes.
                foreach (MapTile cell in cells)
                {
                    if (!IsWater(cell))
                        continue;

                    Point2D point = cell.CoordsToPoint();
                    int face = 0;
                    while (face < adjacent.Length && map.GetTile(point + adjacent[face]) is MapTile neighbor && IsClear(neighbor))
                        face += 2;

                    if (face == adjacent.Length)
                        cell.ChangeTileIndex(clearTile, 0);
                }

                Array.Clear(regions);
                workingRegion = 0;
                if (!BuildShores())
                    return false;

                VaryWaterTiles();
                return true;
            }

            // Partition_Rect picks an orientation and centers incomplete rows.
            private IEnumerable<Rectangle> Partition(Rectangle area, int count)
            {
                int root = (int)Math.Sqrt(count);
                int columns = root * root == count ? root : root + 1;
                int rows = columns * root >= count ? root : columns;
                bool vertical = random.Fraction() < 0.5;
                int width = area.Width / (vertical ? rows : columns);
                int height = area.Height / (vertical ? columns : rows);
                int[] lengths = Enumerable.Repeat(columns, rows).ToArray();
                var open = Enumerable.Range(0, rows).ToList();
                for (int i = 0; i < rows * columns - count; i++)
                {
                    int pick = random.Pick(0, open.Count - 1);
                    lengths[open[pick]] = root;
                    open.RemoveAt(pick);
                }

                for (int row = 0; row < rows; row++)
                {
                    for (int column = 0; column < lengths[row]; column++)
                    {
                        int x = area.X + (vertical ? row : column) * width;
                        int y = area.Y + (vertical ? column : row) * height;
                        if (lengths[row] < columns)
                        {
                            if (vertical)
                                y += height / 2;
                            else
                                x += width / 2;
                        }

                        yield return new Rectangle(x + 2, y + 2, width - 4, height - 4);
                    }
                }
            }

            private Point2D CenterOf(Rectangle bounds) =>
                new Point2D(bounds.X + bounds.Width / 2 + bounds.Y + bounds.Height / 2 + 1,
                    map.Size.X - bounds.X - bounds.Width / 2 + bounds.Y + bounds.Height / 2);

            // The partition is in radar coordinates. Test the cell center in its inscribed ellipse.
            private bool InEllipse(Point2D cell, Rectangle bounds)
            {
                double x = (double)(cell.X - cell.Y + map.Size.X - 1 - 2 * bounds.X - bounds.Width) / bounds.Width;
                double y = (double)(cell.X + cell.Y - map.Size.X - 1 - 2 * bounds.Y - bounds.Height) / bounds.Height;

                return x * x + y * y < 1;
            }

            private void GrowContinent(Rectangle bounds, Point2D center, bool team, int[] spreads)
            {
                // Both halves use a fraction of the full map's cell count.
                int total = 2 * map.Size.X * (map.Size.Y + 4);
                double target = (team ? 0.20 : 0.50) - waterAmount * 0.0005;
                int chunk = (int)(total * (team ? 0.06 : 0.03) * target);
                double xScale = team && bounds.Height > bounds.Width ? 1.2 * bounds.Height / bounds.Width : 1;
                double yScale = team && bounds.Height <= bounds.Width ? 1.2 * bounds.Width / bounds.Height : 1;
                Point2D seed = center;
                int placed = 0;
                for (int attempt = 0; attempt < 100 && placed < target * total; attempt++)
                {
                    int size = Math.Min((int)(target * total - placed), chunk);
                    placed += SpreadLand(size, bounds, seed, center, true, spreads);
                    int nearest = int.MaxValue;
                    foreach (MapTile cell in team ? rowOrder : cells)
                    {
                        Point2D point = cell.CoordsToPoint();
                        if (spreads[Slot(point)] != 0 || !IsWater(cell) || !InEllipse(point, bounds))
                            continue;

                        int distance = (int)(Math.Abs(point.X - center.X) * xScale + Math.Abs(point.Y - center.Y) * yScale);
                        if (distance < nearest)
                        {
                            nearest = distance;
                            seed = point;
                        }
                    }

                    if (nearest == int.MaxValue)
                        break;
                }
            }

            private int SpreadLand(int size, Rectangle bounds, Point2D seed, Point2D center, bool weighted, int[] spreads)
            {
                size = Math.Max(size, 400);
                int id = workingRegion;
                double drift = weighted ? 0.75 : 0.25;
                double x = seed.X;
                double y = seed.Y;
                double weightX = bounds.Width > bounds.Height ? 1 : 1.2 * bounds.Height / bounds.Width;
                double weightY = bounds.Width > bounds.Height ? 1.2 * bounds.Width / bounds.Height : 1;
                var queue = new NativePriorityQueue<Point2D>();
                spreads[Slot(seed)] = id;
                queue.Add(seed, 0f);

                int placed = 0;
                // The native loop extracts the next node before checking its growth limit.
                while (queue.TryTake(out Point2D point) && placed < size)
                {
                    regions[Slot(point)] = id;
                    map.GetTileOrFail(point).ChangeTileIndex(clearTile, 0);
                    var movingSeed = new Point2D((int)(x + 0.5), (int)(y + 0.5));
                    for (int face = 0; face < adjacent.Length; face += 2)
                    {
                        Point2D next = point + adjacent[face];
                        int slot = Slot(next);
                        if (spreads[slot] == id || regions[slot] != 0 || !IsWater(map.GetTile(next)) || !InEllipse(next, bounds))
                            continue;

                        double score;
                        if (weighted)
                        {
                            int u = Math.Abs(((next.X - next.Y) >> 1) - ((center.X - center.Y) >> 1));
                            int v = Math.Abs(((next.X + next.Y) >> 1) - ((center.X + center.Y) >> 1));
                            int steps = Math.Max(Math.Abs(movingSeed.X - next.X), Math.Abs(movingSeed.Y - next.Y));
                            score = u + v == 0 ? 0 : (u * weightX + v * weightY) * steps / Math.Sqrt(u * u + v * v);
                        }
                        else
                        {
                            score = Distance(movingSeed, next) + 5 * random.Fraction();
                        }

                        spreads[slot] = id;
                        queue.Add(next, (float)score);
                    }

                    x += random.SampleNormal() * drift;
                    y += random.SampleNormal() * drift;
                    placed++;
                }

                while (queue.TryTake(out Point2D point))
                {
                    map.GetTileOrFail(point).ChangeTileIndex(clearTile, 0);
                    regions[Slot(point)] = id;
                    placed++;
                }

                // Validate each chunk with temporary shores. A bad chunk goes back to sea.
                bool success = BuildShores(true);
                foreach (MapTile cell in cells)
                {
                    int slot = Slot(cell.CoordsToPoint());
                    if (InTileSet(cell.TileIndex, shoreStart, ShoreCount))
                        cell.ChangeTileIndex(clearTile, 0);

                    if (!success && regions[slot] == id)
                    {
                        cell.ChangeTileIndex(waterStart, 0);
                        regions[slot] = 0;
                    }
                }

                workingRegion++;
                return success ? placed : 0;
            }

            public IReadOnlySet<Point2D> Expandable => expandable;

            public bool IsWaterTile(MapTile cell) =>
                IsWater(cell) || InTileSet(cell.TileIndex, shoreStart, ShoreCount) || IsWaterfall(cell.TileIndex);

            private int Slot(Point2D point) => point.X + point.Y * stride;

            private bool IsClear(MapTile cell) => cell.TileIndex == clearTile || cell.TileIndex == ushort.MaxValue;
            private bool IsWater(MapTile cell) => cell != null && InTileSet(cell.TileIndex, waterStart, WaterCount);
            private bool IsWaterfall(int tile) => waterfallStarts.Any(start => InTileSet(tile, start, 4));

            private void PaintWater(MapTile cell)
            {
                cell.ChangeTileIndex(waterStart, 0);
                regions[Slot(cell.CoordsToPoint())] = workingRegion;
            }

            private void VaryWaterTiles()
            {
                // Assemble whole 2x2 images where they fit. The remaining water uses 1x1 tiles.
                bool Unpainted(MapTile tile) => tile != null && tile.TileIndex == waterStart && tile.SubTileIndex == 0;

                foreach (MapTile cell in cells)
                {
                    if (!Unpainted(cell))
                        continue;

                    Point2D point = cell.CoordsToPoint();
                    MapTile east = map.GetTile(point + adjacent[2]);
                    MapTile south = map.GetTile(point + adjacent[4]);
                    MapTile southeast = map.GetTile(point + adjacent[3]);
                    if (Unpainted(east) && Unpainted(south) && Unpainted(southeast) &&
                        east.Level == cell.Level && south.Level == cell.Level && southeast.Level == cell.Level &&
                        random.Pick(1, 10) != 1)
                    {
                        // YR gives each plain tile 40 chances and each rocky tile one.
                        int pick = random.Pick(0, 241);
                        int tile = waterStart + (pick < 240 ? pick / 40 : 247 - pick);
                        cell.ChangeTileIndex(tile, 0);
                        east.ChangeTileIndex(tile, 1);
                        south.ChangeTileIndex(tile, 2);
                        southeast.ChangeTileIndex(tile, 3);
                    }
                    else
                    {
                        cell.ChangeTileIndex(waterStart + 8 + random.Pick(0, 200) / 40, 0);
                    }
                }
            }

            private bool SeedRiver(Point2D? origin = null, double angle = 0.0)
            {
                Point2D seed;
                if (origin.HasValue)
                {
                    seed = origin.Value;
                }
                else
                {
                    int direction = random.Pick(0, 3);
                    int x = random.Pick(0, map.Size.X - 1);
                    int y = random.Pick(0, map.Size.Y - 1);
                    var corner = new Point2D(1, map.Size.X);
                    var farCorner = new Point2D(map.Size.X + map.Size.Y - 1, map.Size.Y);
                    seed = direction switch
                    {
                        0 => corner + new Point2D(x, -x),
                        1 => farCorner - new Point2D(y, y),
                        2 => farCorner - new Point2D(x, -x),
                        _ => corner + new Point2D(y, y)
                    };
                    double heading = Radians(315) - direction * (Math.PI / 2);

                    angle = random.NativeTruncatedNormal(heading, Radians(30), heading - Math.PI / 4, heading + Math.PI / 4);
                }

                if (map.GetTile(seed) == null)
                    return false;

                double width = random.Pick(1, (int)Math.Max(1.0, waterAmount * 0.07));
                int half = (int)width / 2;
                double minWidth = width - half;
                double maxWidth = width + half;
                int length = random.Pick(35, 125);
                double headingNow = angle;
                double xCenter = seed.X + 0.5;
                double yCenter = seed.Y + 0.5;
                bool success = true;
                bool branched = origin.HasValue;
                bool hasWaterfall = false;
                double stop = 1.0;
                int steps = 0;

                while (map.GetTile((int)xCenter, (int)yCenter) != null && success)
                {
                    double stepX = Math.Sin(headingNow);
                    double stepY = Math.Cos(headingNow);
                    int span = (int)(width + 0.5);
                    double offsetX = (span - 1) * stepX * 0.5;
                    double offsetY = (span - 1) * stepY * 0.5;
                    double x = xCenter - offsetX;
                    double y = yCenter - offsetY;
                    bool sameX = true;
                    bool sameY = true;
                    for (int i = 0; i < span; i++)
                    {
                        var point = new Point2D((int)x, (int)y);
                        if (map.GetTile(point) is MapTile cell)
                        {
                            int region = regions[Slot(point)];
                            if (region == workingRegion || (region == 0 && IsClear(cell)))
                                PaintWater(cell);
                            else
                                success = false;
                        }

                        sameX &= (int)x == (int)(x + stepX);
                        sameY &= (int)y == (int)(y + stepY);
                        x += stepX;
                        y += stepY;
                    }

                    bool xRun = sameX && Math.Abs(stepY) > Math.Abs(stepX);
                    bool yRun = sameY && Math.Abs(stepY) <= Math.Abs(stepX);
                    if (waterfalls && !branched && !hasWaterfall && (xRun || yRun) && steps > length &&
                        Math.Abs((int)(headingNow - angle)) < Math.PI / 4)
                    {
                        int direction = xRun ? (stepY > 0 ? 2 : 6) : (stepX > 0 ? 0 : 4);
                        var first = new Point2D((int)(xCenter - offsetX), (int)(yCenter - offsetY));
                        var last = new Point2D((int)(x - stepX), (int)(y - stepY));
                        if (TryWaterfall(first, last, direction))
                        {
                            Point2D jump = adjacent[direction];
                            xCenter += jump.X * 12;
                            yCenter += jump.Y * 12;
                            workingRegion++;
                            hasWaterfall = true;
                        }
                    }

                    xCenter += stepY;
                    yCenter -= stepX;
                    if (random.Fraction() < 0.01 && success && !branched && !hasWaterfall)
                    {
                        branched = true;
                        double branch = random.NativeTruncatedNormal(headingNow + Math.PI / 2, Radians(30),
                            headingNow + Radians(30), headingNow + Radians(150));
                        success = SeedRiver(new Point2D((int)x, (int)y), branch);
                    }

                    if (steps > 5)
                    {
                        headingNow += random.NativeTruncatedNormal(0, Radians(18),
                            angle - Math.PI / 2 - headingNow, angle + Math.PI / 2 - headingNow);
                    }

                    if (half > 0)
                        width += random.NativeTruncatedNormal(0, 0.5, minWidth - width, maxWidth - width);

                    stop = random.Fraction();
                    steps++;
                    if (stop < 0.005)
                        break;
                }

                success &= steps >= 40;
                var end = new Point2D((int)xCenter, (int)yCenter);
                if (success && stop < 0.005 && map.GetTile(end) != null)
                    success = SeedLake(end);

                if (!origin.HasValue && success)
                    success = BuildShores();

                if (!origin.HasValue && success)
                {
                    if (!hasWaterfall && groundLevel == 4 && random.Fraction() < 0.7)
                    {
                        success = GrowWaterRegion(0.01f, null, seed, true) && GrowRegion(6);
                        if (success)
                        {
                            foreach (MapTile cell in cells)
                            {
                                if (regions[Slot(cell.CoordsToPoint())] != workingRegion)
                                    cell.Level += 4;
                            }

                            groundLevel += 4;
                        }
                    }
                    else
                    {
                        success = GrowRegion(2, raiseLand: hasWaterfall);
                    }
                }

                if (success)
                {
                    seededWater += steps;
                    return true;
                }

                ClearRegion(workingRegion);
                if (hasWaterfall)
                    ClearRegion(workingRegion - 1);

                return false;
            }

            private bool SeedLake(Point2D? origin = null)
            {
                int remaining = budget - seededWater;
                if (remaining <= 75)
                    return false;

                bool[] interior = origin.HasValue ? null : LakeInterior();
                Point2D seed = origin ?? default;
                if (!origin.HasValue)
                {
                    for (int attempt = 1; ; attempt++)
                    {
                        int x = random.Pick(0, map.Size.X - 1);
                        int y = random.Pick(0, map.Size.Y - 1);
                        seed = new Point2D(1 + x + y, map.Size.X - x + y);
                        if (attempt == 200)
                            return false;

                        int index = Slot(seed);
                        if (interior[index] && regions[index] == 0 && IsClear(map.GetTileOrFail(seed)))
                            break;
                    }
                }

                int target = (int)random.NativeTruncatedNormal(remaining / 3, remaining / 6, 75.0, remaining);
                var queue = new NativePriorityQueue<Point2D>();
                var seen = new HashSet<Point2D> { seed };
                queue.Add(seed, 0);
                int painted = 0;
                bool success = true;
                while (queue.TryTake(out Point2D point) && success && painted < target)
                {
                    PaintWater(map.GetTileOrFail(point));
                    for (int direction = 0; direction < adjacent.Length; direction += 2)
                    {
                        Point2D next = point + adjacent[direction];
                        MapTile neighbor = map.GetTile(next);
                        if (neighbor == null)
                            continue;

                        int slot = Slot(next);
                        int region = regions[slot];
                        if (region != 0)
                        {
                            success &= region == workingRegion;
                        }
                        else if ((interior == null || interior[slot]) && IsClear(neighbor) && seen.Add(next))
                        {
                            queue.Add(next, SpreadScore(seed, next, painted));
                        }
                    }

                    painted++;
                }

                // The spread loop fetches one extra node before checking its quota.
                while (queue.TryTake(out Point2D point) && success)
                {
                    int slot = Slot(point);
                    MapTile cell = map.GetTileOrFail(point);
                    if (regions[slot] == 0 && (interior == null || interior[slot]) && IsClear(cell))
                        PaintWater(cell);
                    else
                        success = false;

                    painted++;
                }

                success &= painted > 75 && painted > target / 4;
                if (!origin.HasValue && success)
                    success = BuildShores() && GrowRegion(1);

                if (success)
                    seededWater += painted;
                else
                    ClearRegion(workingRegion);

                return success;
            }

            private bool[] LakeInterior()
            {
                var border = RegionBorder(0);
                for (int ring = 0; ring < 2; ring++)
                {
                    foreach (Point2D point in border)
                    {
                        regions[Slot(point)] = -2;
                        Flatten(point);
                    }

                    if (ring == 0)
                    {
                        border = border.AsEnumerable().Reverse().SelectMany(point => adjacent.Select(offset => point + offset))
                            .Where(point => map.GetTile(point) != null && regions[Slot(point)] == 0).Distinct().ToList();
                    }
                }

                var interior = new bool[regions.Length];
                foreach (MapTile cell in cells)
                {
                    int slot = Slot(cell.CoordsToPoint());
                    interior[slot] = regions[slot] == 0 || regions[slot] == workingRegion;
                    if (regions[slot] == -2)
                        regions[slot] = 0;
                }

                return interior;
            }

            private void ClearRegion(int id)
            {
                foreach (MapTile cell in cells)
                {
                    Point2D point = cell.CoordsToPoint();
                    int slot = Slot(point);
                    if (regions[slot] != id)
                        continue;

                    regions[slot] = 0;
                    expandable.Remove(point);
                    Flatten(point);
                }
            }

            private void Flatten(Point2D point)
            {
                MapTile cell = map.GetTileOrFail(point);
                cell.ChangeTileIndex(clearTile, 0);
                cell.Level = groundLevel;
            }

            private List<Point2D> RegionBorder(int id)
            {
                return rowOrder.Select(cell => cell.CoordsToPoint()).Where(point => regions[Slot(point)] == id &&
                    adjacent.Any(offset => map.GetTile(point + offset) != null && regions[Slot(point + offset)] != id)).ToList();
            }

            private bool GrowRegion(int rings, Rectangle? bounds = null, bool raiseLand = false)
            {
                List<Point2D> border = RegionBorder(workingRegion);
                for (int ring = 0; ring < rings; ring++)
                {
                    var nextBorder = new List<Point2D>();
                    foreach (Point2D point in border)
                    {
                        foreach (Point2D offset in adjacent)
                        {
                            Point2D next = point + offset;
                            MapTile cell = map.GetTile(next);
                            if (cell == null || !InBounds(next, bounds))
                                continue;

                            int slot = Slot(next);
                            int region = regions[slot];
                            bool reclaim = raiseLand && region == workingRegion - 1;
                            if ((region == 0 || reclaim) && (IsClear(cell) || (reclaim && (IsWater(cell) ||
                                InTileSet(cell.TileIndex, shoreStart, ShoreCount) || IsWaterfall(cell.TileIndex)))))
                            {
                                regions[slot] = workingRegion;
                                if (raiseLand && IsClear(cell))
                                    cell.Level = groundLevel;

                                nextBorder.Add(next);
                            }
                            else if (region != workingRegion)
                            {
                                return false;
                            }
                        }
                    }

                    border = nextBorder;
                }

                return true;
            }

            private bool GrowWaterRegion(float spreadScale, Rectangle? bounds, Point2D origin, bool claimFrontier)
            {
                // A cut at the far edge points the spread back into the retained half of the map.
                double angle = 0.0;
                if (bounds.HasValue)
                {
                    Rectangle rect = bounds.Value;
                    if (rect.X == 0 && rect.Width != NativeMapExtent)
                        angle = Math.PI;
                    if (rect.Y != 0)
                        angle = 3 * Math.PI / 2;
                    else if (rect.Height != NativeMapExtent)
                        angle = Math.PI / 2;
                }

                List<Point2D> border = RegionBorder(workingRegion);
                var queue = new NativePriorityQueue<Point2D>();
                foreach (Point2D seed in border)
                {
                    if (InBounds(seed, bounds))
                        queue.Add(seed, AngleScore(origin, seed, angle));
                }

                int count = (int)(1.0f / ((float)(1.0 / Math.Max(1.0, Math.Log(border.Count))) * spreadScale) * 0.5f);
                count += random.Pick(0, count / 2);
                var marked = new HashSet<Point2D>();
                bool success = true;
                for (int i = 0; queue.TryTake(out Point2D point) && success && i < count; i++)
                {
                    int slot = Slot(point);
                    if (regions[slot] == 0 && IsClear(map.GetTileOrFail(point)))
                    {
                        expandable.Add(point);
                        regions[slot] = workingRegion;
                    }

                    for (int direction = 0; direction < adjacent.Length; direction += 2)
                    {
                        Point2D next = point + adjacent[direction];
                        MapTile neighbor = map.GetTile(next);
                        if (neighbor == null)
                            continue;

                        int otherRegion = regions[Slot(next)];
                        if (otherRegion == 0)
                        {
                            if (InBounds(next, bounds) && IsClear(neighbor) && marked.Add(next))
                                queue.Add(next, AngleScore(origin, next, angle));
                        }
                        else if (otherRegion != workingRegion)
                        {
                            success = false;
                        }
                    }

                    angle += random.SampleNormal() * (Math.PI / 4);
                }

                while (claimFrontier && success && queue.TryTake(out Point2D next))
                {
                    int slot = Slot(next);
                    if (regions[slot] == 0)
                        regions[slot] = workingRegion;
                    else
                        success = regions[slot] == workingRegion;
                }

                return success;
            }

            private static bool InBounds(Point2D point, Rectangle? bounds) =>
                bounds == null || bounds.Value.Contains(point.X, point.Y);

            private static double Radians(double degrees) => degrees * Math.PI / 180.0;

            private float SpreadScore(Point2D origin, Point2D point, int step) =>
                10f * (float)random.Fraction() + (float)Distance(origin, point) * 0.5f - step * 0.02f;

            private float AngleScore(Point2D origin, Point2D point, double angle)
            {
                int dx = point.X - origin.X;
                int dy = point.Y - origin.Y;
                double heading = dx == 0 ? Math.PI / 2 : Math.Atan(-(double)dy / dx);
                if (dx < 0)
                    heading += Math.PI;

                double difference = Math.Abs(heading - angle);
                while (difference >= Math.PI * 2)
                    difference -= Math.PI * 2;
                if (difference > Math.PI)
                    difference = Math.PI * 2 - difference;

                return (float)(random.Fraction() * 2.0 + 1.5 * difference);
            }

            private static IEnumerable<Point2D> RectangleCells(Rectangle rectangle)
            {
                for (int y = rectangle.Top; y < rectangle.Bottom; y++)
                {
                    for (int x = rectangle.Left; x < rectangle.Right; x++)
                        yield return new Point2D(x, y);
                }
            }

            public void GenerateBeaches()
            {
                // Both banks must be in place before painting a river with a waterfall.
                // Keep the banks clear for the bridge approaches until the spans are fixed.
                foreach (MapTile cell in cells)
                {
                    if (!InTileSet(cell.TileIndex, shoreStart, ShoreCount))
                        continue;

                    Point2D point = cell.CoordsToPoint();
                    foreach (Point2D offset in adjacent)
                    {
                        MapTile neighbor = map.GetTile(point + offset);
                        if (neighbor != null && IsClear(neighbor))
                            neighbor.ChangeTileIndex(beachTile, 0);
                    }
                }

                ScatterBeachTiles();
            }

            private void ScatterBeachTiles()
            {
                var candidates = new List<MapTile>();

                // Keep one entry per exposed edge, as in Scatter_Green_Tiles.
                void AddNeighbors(MapTile cell)
                {
                    Point2D point = cell.CoordsToPoint();
                    for (int face = 0; face < adjacent.Length; face += 2)
                    {
                        MapTile neighbor = map.GetTile(point + adjacent[face]);
                        if (neighbor != null && IsClear(neighbor))
                            candidates.Add(neighbor);
                    }
                }

                foreach (MapTile cell in cells)
                {
                    if (cell.TileIndex == beachTile)
                        AddNeighbors(cell);
                }

                int passes = Math.Min(candidates.Count / 3, 1000);
                for (int i = 0; i < passes; i++)
                {
                    int index = random.Pick(0, candidates.Count - 1);
                    MapTile cell = candidates[index];
                    candidates.RemoveAt(index);
                    cell.ChangeTileIndex(beachTile, 0);
                    AddNeighbors(cell);
                }
            }

            private bool BuildShores(bool flatHeight = false)
            {
                Array.Fill(waterMasks, -1);
                foreach (MapTile cell in cells)
                {
                    if (!ExpandWater(cell, flatHeight))
                        return false;
                }

                foreach (MapTile cell in cells)
                    PruneWater(cell, flatHeight);

                for (int pass = 1; pass <= 2; pass++)
                {
                    foreach (MapTile cell in cells)
                    {
                        if (!PlaceShore(cell, pass, flatHeight))
                            return false;
                    }
                }

                return true;
            }

            private int WaterMask(MapTile cell, int control)
            {
                if (cell == null || (control == 0 && !IsClear(cell)) || (control == 1 && IsWater(cell)))
                    return 0;

                Point2D point = cell.CoordsToPoint();
                int mask = waterMasks[Slot(point)];

                if (mask >= 0)
                    return mask;

                mask = 0;
                for (int face = 0; face < adjacent.Length; face++)
                {
                    if (IsWater(map.GetTile(point + adjacent[face])))
                        mask |= 1 << face;
                }

                return mask;
            }

            private bool ExpandWater(MapTile cell, bool flatHeight)
            {
                Point2D point = cell.CoordsToPoint();
                int slot = Slot(point);
                waterMasks[slot] = WaterMask(cell, 2);
                int mask = WaterMask(cell, 0);
                if (mask == 0)
                    return true;

                bool expand = mask is (NE | E | S) or (E | S | SW) ||
                    Has(mask, W | N) && (mask & (NE | SW)) == 0 ||
                    Has(mask, E | N) && (mask & (SE | NW)) == 0 ||
                    Has(mask, E | S) && (mask & (NE | SW)) == 0 ||
                    Has(mask, S | W) && (mask & (SE | NW)) == 0;

                for (int direction = 0; direction < adjacent.Length; direction += 2)
                {
                    if ((mask & (1 << ((direction + 4) % 8))) == 0)
                        continue;

                    Point2D offset = adjacent[direction];
                    int first = WaterMask(map.GetTile(point + offset), 0);
                    int second = WaterMask(map.GetTile(point + offset + offset), 0);
                    expand |= ((first | second) & (1 << direction)) != 0;
                }

                if (!expand && !Has(mask, N | S) && !Has(mask, E | W))
                    return true;

                if (!flatHeight && regions[slot] > 0 && regions[slot] != workingRegion)
                    return false;

                cell.ChangeTileIndex(waterStart, 0);
                regions[slot] = flatHeight ? 0 : workingRegion;
                foreach (Point2D offset in adjacent)
                {
                    Point2D next = point + offset;
                    if (map.GetTile(next) is MapTile neighbor)
                    {
                        waterMasks[Slot(next)] = -1;
                        ExpandWater(neighbor, flatHeight);
                    }
                }

                return true;
            }

            private void PruneWater(MapTile cell, bool flatHeight)
            {
                if (!InTileSet(cell.TileIndex, waterStart, WaterCount - 2))
                    return;

                int mask = WaterMask(cell, 2);
                if (mask is not ((N | NE | E | SE | NW) or (SE | S | SW | W | NW) or
                    (N | NE | SW | W | NW) or (NE | E | SE | S | SW) or
                    (N | E | SE | NW) or (SE | S | W | NW) or (N | NE | SW | W) or (NE | E | S | SW)))
                {
                    return;
                }

                cell.ChangeTileIndex(clearTile, 0);
                Point2D point = cell.CoordsToPoint();
                if (flatHeight)
                    regions[Slot(point)] = workingRegion;

                foreach (Point2D offset in adjacent)
                {
                    Point2D next = point + offset;
                    if (map.GetTile(next) is MapTile neighbor)
                    {
                        waterMasks[Slot(next)] = -1;
                        waterMasks[Slot(next)] = WaterMask(neighbor, 2);
                    }
                }
            }

            private static bool Has(int mask, int sides) => (mask & sides) == sides;

            private bool PlaceShore(MapTile cell, int pass, bool flatHeight)
            {
                // Every cell consumes a draw, including cells outside the shoreline.
                int variant = random.Pick(0, 5);
                int mask = WaterMask(cell, pass - 1);
                if (mask == 0)
                    return true;

                Point2D point = cell.CoordsToPoint();
                int index = pass == 1 ? StraightShore(point, mask, variant) : CornerShore(mask, variant);
                if (index == 0)
                    return true;

                int first = pass == 1 ? clearTile : shoreStart;
                int last = pass == 1 ? clearTile : shoreStart + ShoreCount - 1;

                return StampShoreOrWaterfall(shoreStart + index - 1, point + shoreOffsets[index - 1], cell.Level, first, last, flatHeight);
            }

            private int StraightShore(Point2D point, int mask, int variant)
            {
                if ((mask & E) != 0)
                {
                    int run = ShoreRun(point, adjacent[2], adjacent[4]);
                    return ((run & 1) != 0 && (mask & N) == 0) || (mask & SE) == 0 || (mask & (S | SW)) != 0
                        ? 12 : variant % 3 + 9;
                }

                if ((mask & W) != 0)
                {
                    int run = ShoreRun(point, adjacent[6], adjacent[4]);
                    return ((run & 1) != 0 && (mask & N) == 0) || (mask & SW) == 0 || (mask & (SE | S)) != 0
                        ? 28 : variant % 3 + 25;
                }

                if ((mask & S) != 0)
                {
                    int run = ShoreRun(point, adjacent[4], adjacent[2]);
                    return (run & 1) != 0 || (mask & SE) == 0 || (mask & (NE | E)) != 0 ? 4 : variant % 3 + 1;
                }

                if ((mask & N) != 0)
                {
                    int run = ShoreRun(point, adjacent[0], adjacent[2]);
                    return (run & 1) != 0 || (mask & NE) == 0 || (mask & (E | SE)) != 0 ? 20 : variant % 3 + 17;
                }

                if ((mask & NE) != 0)
                    return (variant & 1) + 35;
                if ((mask & SE) != 0)
                    return (variant & 1) + 33;
                if ((mask & SW) != 0)
                    return (variant & 1) + 39;

                return (mask & NW) != 0 ? (variant & 1) + 37 : 0;
            }

            private int ShoreRun(Point2D point, Point2D across, Point2D along)
            {
                int run = 1;
                for (Point2D next = point + along; !IsWater(map.GetTile(next)) && IsWater(map.GetTile(next + across)); next += along)
                    run++;

                return run;
            }

            private static int CornerShore(int mask, int variant)
            {
                if (Has(mask, N | W))
                    return Has(mask, NE | SW) ? (variant & 1) + 23 : (mask & NE) != 0 ? 21 : 30;
                if (Has(mask, N | E))
                    return Has(mask, NW | SE) ? (variant & 1) + 15 : (mask & SE) != 0 ? 14 : 22;
                if (Has(mask, S | E))
                    return Has(mask, NE | SW) ? (variant & 1) + 7 : (mask & NE) != 0 ? 13 : 6;
                if (Has(mask, W | S))
                    return Has(mask, NW | SE) ? (variant & 1) + 31 : (mask & SE) != 0 ? 5 : 29;

                return 0;
            }

            private bool StampShoreOrWaterfall(int index, Point2D origin, int height, int first, int last, bool flatHeight = false)
            {
                ITileImage tile = tileImage(index);
                int pendingShore = index - shoreStart;
                for (int sub = 0; sub < tile.Width * tile.Height; sub++)
                {
                    var point = origin + new Point2D(sub % tile.Width, sub / tile.Width);
                    MapTile cell = map.GetTile(point);
                    TmpImage part = tile.GetSubTile(sub)?.TmpImage;
                    if (cell == null || part == null)
                        continue;

                    int slot = Slot(point);
                    int id = flatHeight ? workingRegion : regions[slot];
                    int existingShore = cell.TileIndex - shoreStart;
                    bool bothShore = (uint)existingShore < ShoreCount && (uint)pendingShore < ShoreCount;
                    if (id > 0 && id != workingRegion)
                    {
                        if (!IsClear(cell))
                            return bothShore && shoreGroups[existingShore] == shoreGroups[pendingShore];

                        regions[slot] = workingRegion;
                    }
                    else if (id == workingRegion)
                    {
                        if (bothShore && Math.Abs(shoreFacings[existingShore] - shoreFacings[pendingShore]) is >= 3 and <= 5)
                            return false;
                    }
                    else if (IsClear(cell))
                    {
                        regions[slot] = workingRegion;
                    }
                    else
                    {
                        return false;
                    }

                    if (IsClear(cell) || cell.TileIndex >= first && cell.TileIndex <= last)
                    {
                        cell.ChangeTileIndex(index, (byte)sub);
                        cell.Level = (byte)(height + part.Height);
                    }
                    else
                    {
                        // A blocked subtile ends the placement. Only shore and cliff clashes fail the pass.
                        return !((uint)existingShore < ShoreCount && IsWaterfallCliff(index, sub) ||
                            (uint)pendingShore < ShoreCount && IsWaterfallCliff(cell.TileIndex, cell.SubTileIndex));
                    }
                }

                return true;
            }

            public bool IsWaterfallCliff(int tile, int subtile)
            {
                for (int direction = 0; direction < waterfallStarts.Length; direction++)
                {
                    int start = waterfallStarts[direction];
                    if (!InTileSet(tile, start, 4))
                        continue;

                    if (tile == start + 1 || tile == start + 2)
                        return true;

                    return direction switch
                    {
                        0 => subtile is not (2 or 3),
                        1 => subtile is not (0 or 4),
                        2 => subtile is not (0 or 1),
                        _ => subtile is not (1 or 3)
                    };
                }

                return false;
            }

            private const int NativeMapExtent = 512;

            private bool TryWaterfall(Point2D first, Point2D last, int direction)
            {
                Rectangle approach;
                Rectangle inlet;
                Rectangle spillway;
                Rectangle bounds;
                Point2D center;
                int span;

                switch (direction)
                {
                    case 0:
                        span = last.X - first.X + 1;
                        approach = new Rectangle(first.X - 2, first.Y - 12, span + 4, 12);
                        inlet = new Rectangle(first.X, first.Y - 4, span, 4);
                        spillway = new Rectangle(first.X, first.Y - 12, span, 8);
                        bounds = new Rectangle(0, inlet.Y, NativeMapExtent, NativeMapExtent - inlet.Y);
                        center = new Point2D(first.X, inlet.Y);
                        break;
                    case 4:
                        span = first.X - last.X + 1;
                        approach = new Rectangle(last.X - 2, last.Y + 1, span + 4, 12);
                        inlet = new Rectangle(last.X, last.Y + 1, span, 4);
                        spillway = new Rectangle(last.X, last.Y + 5, span, 8);
                        bounds = new Rectangle(0, 0, NativeMapExtent, spillway.Y - 1);
                        center = new Point2D(last.X, last.Y + 1);
                        break;
                    case 2:
                        span = last.Y - first.Y + 1;
                        approach = new Rectangle(first.X + 1, first.Y - 2, 12, span + 4);
                        inlet = new Rectangle(first.X + 1, first.Y, 4, span);
                        spillway = new Rectangle(first.X + 5, first.Y, 8, span);
                        bounds = new Rectangle(0, 0, spillway.X - 1, NativeMapExtent);
                        center = new Point2D(first.X + 5, first.Y);
                        break;
                    default:
                        span = first.Y - last.Y + 1;
                        approach = new Rectangle(last.X - 12, last.Y - 2, 12, span + 4);
                        inlet = new Rectangle(last.X - 4, last.Y, 4, span);
                        spillway = new Rectangle(last.X - 12, last.Y, 8, span);
                        bounds = new Rectangle(inlet.X, 0, NativeMapExtent - inlet.X, NativeMapExtent);
                        center = new Point2D(inlet.X, last.Y);
                        break;
                }

                foreach (Point2D point in RectangleCells(approach))
                {
                    if (map.GetTile(point) is MapTile cell && (regions[Slot(point)] != 0 || !IsClear(cell)))
                        return false;
                }

                PaintRectangle(inlet);
                if (!GrowWaterRegion(0.003f, bounds, center, false) || !BuildShores() || !GrowRegion(2, bounds))
                    return false;

                foreach (MapTile cell in cells)
                {
                    if (regions[Slot(cell.CoordsToPoint())] == workingRegion)
                        cell.Level += 4;
                }

                PaintRectangle(spillway);
                StampWaterfall(inlet, spillway, direction);

                return true;
            }

            private void PaintRectangle(Rectangle rect)
            {
                foreach (Point2D point in RectangleCells(rect))
                {
                    if (map.GetTile(point) is MapTile cell)
                        PaintWater(cell);
                }
            }

            private void StampWaterfall(Rectangle inlet, Rectangle patch, int direction)
            {
                int start = waterfallStarts[direction / 2];
                if (start < 0)
                    throw new InvalidOperationException("The loaded theater lacks the stock waterfall tiles.");

                Point2D origin;
                Point2D tail;
                Point2D heightSample;
                Point2D firstCorner;
                Point2D secondCorner;
                Point2D along;
                int count;
                bool shifted;
                switch (direction)
                {
                    case 2:
                        origin = new Point2D(patch.X, patch.Bottom);
                        tail = origin - new Point2D(0, patch.Height + 2);
                        heightSample = origin + new Point2D(2, 0);
                        firstCorner = origin + new Point2D(0, 2);
                        secondCorner = origin - new Point2D(0, patch.Height + 3);
                        along = new Point2D(0, -1);
                        count = patch.Height;
                        shifted = false;
                        break;
                    case 6:
                        origin = new Point2D(inlet.X - 2, patch.Bottom);
                        tail = origin - new Point2D(0, patch.Height + 2);
                        heightSample = origin - new Point2D(2, 0);
                        firstCorner = origin + new Point2D(1, 2);
                        secondCorner = origin + new Point2D(1, -patch.Height - 3);
                        along = new Point2D(0, -1);
                        count = patch.Height;
                        shifted = true;
                        break;
                    case 4:
                        origin = new Point2D(patch.X - 2, patch.Y);
                        tail = origin + new Point2D(patch.Width + 2, 0);
                        heightSample = origin + new Point2D(0, 2);
                        firstCorner = origin - new Point2D(1, 0);
                        secondCorner = origin + new Point2D(patch.Width + 4, 0);
                        along = new Point2D(1, 0);
                        count = patch.Width;
                        shifted = false;
                        break;
                    default:
                        origin = new Point2D(inlet.X - 2, inlet.Y - 2);
                        tail = origin + new Point2D(patch.Width + 2, 0);
                        heightSample = origin - new Point2D(0, 2);
                        firstCorner = origin + new Point2D(-1, 1);
                        secondCorner = origin + new Point2D(patch.Width + 4, 1);
                        along = new Point2D(1, 0);
                        count = patch.Width;
                        shifted = true;
                        break;
                }

                int level = map.GetTile(heightSample)?.Level ?? 0;
                StampShoreOrWaterfall(start, origin, level, clearTile, ushort.MaxValue);
                StampShoreOrWaterfall(start + 3, tail, level, clearTile, ushort.MaxValue);

                if (direction == 6)
                {
                    ClearWaterfallCell(origin - new Point2D(0, 1));
                    ClearWaterfallCell(origin + new Point2D(0, patch.Width + 2));
                    LowerStrip(origin, along, count + 2);
                }
                else if (direction == 0)
                {
                    ClearWaterfallCell(origin + new Point2D(1, 0));
                    ClearWaterfallCell(tail);
                    LowerStrip(origin + along, along, count + 2);
                }

                RaiseWaterfallCorner(firstCorner);
                RaiseWaterfallCorner(secondCorner);

                bool vertical = along.Y != 0;
                for (int placed = 0; placed < count;)
                {
                    int segments = (count - placed) % 2 == 0 ? 2 : 1;
                    int distance = placed + (vertical ? segments : 2);
                    Point2D anchor = origin + new Point2D(along.X * distance, along.Y * distance);
                    if (shifted)
                        anchor += vertical ? new Point2D(1, 0) : new Point2D(0, 1);

                    StampShoreOrWaterfall(start + segments, anchor, level, clearTile, ushort.MaxValue);
                    placed += segments;
                }
            }

            private void ClearWaterfallCell(Point2D point)
            {
                if (map.GetTile(point) is MapTile cell)
                    cell.TileIndex = clearTile;
            }

            private void LowerStrip(Point2D point, Point2D direction, int length)
            {
                for (int i = 0; i < length; i++, point += direction)
                {
                    if (map.GetTile(point) is MapTile cell)
                        cell.Level -= 4;
                }
            }

            private void RaiseWaterfallCorner(Point2D point)
            {
                if (map.GetTile(point) is MapTile cell)
                {
                    cell.ChangeTileIndex(clearTile, 0);
                    cell.Level += 4;
                    regions[Slot(point)] = workingRegion;
                }
            }
        }

        private sealed class NativePriorityQueue<T>
        {
            // OpenTS uses a binary heap with single-precision scores and no secondary key.
            private readonly List<(T Item, float Score)> heap = new List<(T, float)>();

            public void Clear() => heap.Clear();

            public void Add(T item, float score)
            {
                int index = heap.Count;
                heap.Add(default);
                while (index > 0)
                {
                    int parent = (index - 1) / 2;
                    if (heap[parent].Score <= score)
                        break;

                    heap[index] = heap[parent];
                    index = parent;
                }

                heap[index] = (item, score);
            }

            public bool TryTake(out T item)
            {
                if (heap.Count == 0)
                {
                    item = default;
                    return false;
                }

                item = heap[0].Item;
                heap[0] = heap[^1];
                heap.RemoveAt(heap.Count - 1);
                int index = 0;
                while (true)
                {
                    int left = index * 2 + 1;
                    int right = left + 1;
                    int next = left < heap.Count && heap[left].Score < heap[index].Score ? left : index;
                    if (right < heap.Count && heap[right].Score < heap[next].Score)
                        next = right;

                    if (next == index)
                        return true;

                    (heap[index], heap[next]) = (heap[next], heap[index]);
                    index = next;
                }
            }
        }

        // Random2Class and the Random3Class initialization rounds used by TS.
        private sealed class GeneratorRandom
        {
            private static readonly uint[] mix1 = { 0xbaa96887, 0x1e17d32c, 0x03bcdc3c, 0x0f33d1b2 };
            private static readonly uint[] mix2 = { 0x4b0f3b58, 0xe874f0c3, 0x6955c5a6, 0x55a7ca46 };
            private readonly uint[] table = new uint[250];
            private int index1;
            private int index2 = 103;
            private double? spare;

            public GeneratorRandom(int seed)
            {
                for (int i = 0; i < table.Length; i++)
                {
                    int low = seed;
                    int high = i;
                    for (int round = 0; round < mix1.Length; round++)
                    {
                        int mixed = high ^ unchecked((int)mix1[round]);
                        int partLow = mixed & 0xffff;
                        int partHigh = mixed >> 16;
                        int product = unchecked(partLow * partLow + ~(partHigh * partHigh));
                        product = (product >> 16) | (product << 16);
                        int nextHigh = low ^ unchecked((product ^ (int)mix2[round]) + partLow * partHigh);
                        low = high;
                        high = nextHigh;
                    }

                    table[i] = unchecked((uint)high);
                }
            }

            public uint NextValue()
            {
                uint value = table[index1] ^= table[index2];
                index1 = (index1 + 1) % table.Length;
                index2 = (index2 + 1) % table.Length;

                return value;
            }

            public double Fraction() => NextValue() * (1.0 / uint.MaxValue);

            public int Pick(int min, int max)
            {
                int result;
                do
                {
                    result = min + (int)((max - min + 1) * Fraction());
                }
                while (result > max);

                return result;
            }

            public double SampleNormal()
            {
                if (spare.HasValue)
                {
                    double next = spare.Value;
                    spare = null;

                    return next;
                }

                double u;
                double v;
                double radius;
                do
                {
                    u = Fraction() * 2 - 1;
                    v = Fraction() * 2 - 1;
                    radius = u * u + v * v;
                }
                while (radius is <= 0 or >= 1);

                double scale = Math.Sqrt(-2 * Math.Log(radius) / radius);
                spare = v * scale;

                return u * scale;
            }

            public double NativeTruncatedNormal(double mean, double scale, double min, double max)
            {
                if (min == max)
                    return min;

                if (mean - scale > max || mean + scale < min)
                {
                    scale = (max - min) * 0.5;
                    mean = min + scale;
                }

                double value;
                do
                {
                    value = mean + scale * SampleNormal();
                }
                while (value < min || value > max);

                return value;
            }
        }

        internal static void Apply(Map draft, Map map)
        {
            foreach (var structure in map.Structures.ToArray())
                map.RemoveBuilding(structure);
            foreach (var unit in map.Units.ToArray())
                map.RemoveUnit(unit);
            foreach (var aircraft in map.Aircraft.ToArray())
                map.RemoveAircraft(aircraft);
            foreach (var infantry in map.Infantry.ToArray())
                map.RemoveInfantry(infantry);
            foreach (var terrain in map.TerrainObjects.ToArray())
                map.RemoveTerrainObject(terrain);
            foreach (var waypoint in map.Waypoints.ToArray())
                map.RemoveWaypoint(waypoint);
            foreach (var cellTag in map.CellTags.ToArray())
                map.RemoveCellTagFrom(cellTag.Position);
            foreach (var house in map.GetHouses())
                house.BaseNodes.Clear();

            map.GraphicalBaseNodes.Clear();
            map.Tubes.Clear();
            if (map.Size != draft.Size)
                map.Resize(draft.Size, 0, 0);

            map.LocalSize = draft.LocalSize;
            map.DoForAllValidTiles(cell =>
            {
                MapTile source = draft.GetTile(cell.CoordsToPoint());
                cell.ChangeTileIndex(source?.TileIndex ?? 0, source?.SubTileIndex ?? 0);
                cell.Level = source?.Level ?? 4;
                cell.IceGrowth = source?.IceGrowth ?? 0;
                cell.Overlay = source?.Overlay;
                cell.Smudge = null;
            });

            foreach (var waypoint in draft.Waypoints)
                map.AddWaypoint(new Waypoint { Position = waypoint.Position, Identifier = waypoint.Identifier });
            foreach (var terrain in draft.TerrainObjects)
                map.AddTerrainObject(new TerrainObject(terrain.TerrainType, terrain.Position));
            foreach (var structure in draft.Structures)
            {
                map.PlaceBuilding(new Structure(structure.ObjectType)
                {
                    Position = structure.Position, Owner = structure.Owner, HP = structure.HP, Facing = structure.Facing
                });
            }

            foreach (Unit unit in draft.Units)
                map.PlaceUnit((Unit)unit.Clone());
            foreach (Infantry infantry in draft.Infantry)
                map.PlaceInfantry((Infantry)infantry.Clone());

            map.Basic.MinPlayer = 2;
            map.Basic.MaxPlayer = draft.Waypoints.Count;
            map.Basic.MultiplayerOnly = true;
            map.Lighting.Ambient = draft.Lighting.Ambient;
            map.Lighting.Level = draft.Lighting.Level;
            map.Lighting.Ground = 0;
            map.Lighting.Red = draft.Lighting.Red;
            map.Lighting.Green = draft.Lighting.Green;
            map.Lighting.Blue = draft.Lighting.Blue;
            map.Lighting.RefreshLightingColors();
        }
    }
}
