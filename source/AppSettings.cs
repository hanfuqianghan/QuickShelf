using System;
using System.Collections.Generic;
using System.IO;

namespace QuickShelf
{
    public enum WireStyle
    {
        Thick = 0,
        Thin = 1,
        None = 2
    }

    /// <summary>
    /// Which end of a wire a style applies to. Mirrors TravelingLight's four
    /// port scopes so a battery can have thick incoming and thin outgoing
    /// wires at the same time.
    /// </summary>
    public enum WirePortScope
    {
        Input = 0,
        Output = 1,
        InputAndOutput = 2,
        Between = 3
    }

    public sealed class AppSettings
    {
        public int SettingsVersion { get; set; }
        public bool EnablePalette { get; set; } = true;
        public bool OpenOnDoubleShift { get; set; } = true;
        public bool SingleClickWiring { get; set; } = true;
        public bool ConnectAfterInsert { get; set; } = true;
        public bool CloseOnCanvasClick { get; set; } = true;
        public bool EnableWireCut { get; set; } = true;
        public int PaletteWidth { get; set; } = 480;
        public int PaletteHeight { get; set; } = 440;
        public int TileSize { get; set; } = 72;
        public int LibraryTileSize { get; set; } = 68;
        public bool LibraryShowNames { get; set; } = true;
        public bool ShowTileNames { get; set; } = false;
        public bool AutoTileSize { get; set; } = true;
        public bool ShowSections { get; set; } = true;
        public bool SortByFrequency { get; set; } = true;
        public string SectionSearchPrefix { get; set; } = "#";
        public bool EnablePairedIcons { get; set; } = true;
        public bool EnableSnapping { get; set; } = true;
        public bool EnableCanvasSnap { get; set; } = true;
        public bool SnapToEdges { get; set; } = true;
        public bool SnapToCenters { get; set; } = true;
        public bool ShowSnapGuides { get; set; } = true;
        public int SnapRadius { get; set; } = 8;
        public bool SnapCellsEnabled { get; set; } = true;
        public int SnapCellSearchRadius { get; set; } = 5000;
        public int SnapEdgeStrength { get; set; } = 15;
        public int SnapCenterStrength { get; set; } = 5;
        public bool SnapWiresEnabled { get; set; } = true;
        public int SnapWireStrength { get; set; } = 45;
        public bool SnapGroupsEnabled { get; set; } = true;
        public int SnapGroupSearchRadius { get; set; } = 600;
        public bool SnapGroupEdgesEnabled { get; set; } = true;
        public int SnapGroupEdgeStrength { get; set; } = 15;
        public bool SnapGroupCentersEnabled { get; set; } = true;
        public int SnapGroupCenterStrength { get; set; } = 5;
        public int SnapEdgeGuideColor { get; set; } = unchecked((int)0xFF20A44B);
        public int SnapCenterGuideColor { get; set; } = unchecked((int)0xFFFF00FF);
        public int SnapWireGuideColor { get; set; } = unchecked((int)0xFFFF0000);
        public int SnapGroupEdgeGuideColor { get; set; } = unchecked((int)0xFF20A44B);
        public int SnapGroupCenterGuideColor { get; set; } = unchecked((int)0xFFFF00FF);
        public float SnapEdgeGuideWidth { get; set; } = 2f;
        public float SnapCenterGuideWidth { get; set; } = 2f;
        public float SnapWireGuideWidth { get; set; } = 2f;
        public float SnapGroupEdgeGuideWidth { get; set; } = 2f;
        public float SnapGroupCenterGuideWidth { get; set; } = 2f;
        public bool SnapEdgeGuideDashed { get; set; }
        public bool SnapCenterGuideDashed { get; set; } = true;
        public bool SnapWireGuideDashed { get; set; } = true;
        public bool SnapGroupEdgeGuideDashed { get; set; }
        public bool SnapGroupCenterGuideDashed { get; set; } = true;
        // 0 = solid, 1 = dashed, 2 = dotted. Mirrors Polymita's guide styles.
        public int SnapEdgeGuideStyle { get; set; }
        public int SnapCenterGuideStyle { get; set; } = 1;
        public int SnapWireGuideStyle { get; set; } = 1;
        public int SnapGroupEdgeGuideStyle { get; set; }
        public int SnapGroupCenterGuideStyle { get; set; } = 1;
        public bool SnapGroupsAsUnit { get; set; } = true;
        public bool ShowFullNamesKeepSpacing { get; set; }
        public int NameSpacing { get; set; } = 40;
        public bool DrawSegmentedWires { get; set; } = true;
        public int WireVariant { get; set; } = 1;
        public int WireStyle { get; set; } = (int)QuickShelf.WireStyle.Thick;
        public int PortReach { get; set; } = 20;
        public bool ShowNativeComponentNames { get; set; } = true;
        public bool UseNativeNicknames { get; set; }
        public bool LargeGroupTitlesWhenZoomedOut { get; set; }
        public int GroupTitleSize { get; set; } = 26;
        public int GroupZoomThreshold { get; set; } = 65;
        public int LayoutXSpacing { get; set; } = 60;
        public int LayoutYSpacing { get; set; } = 30;
        // Gap between palette tiles, in pixels. Both are slider driven from
        // the library editor so a dense palette can be packed tighter.
        public int PaletteGapX { get; set; } = 4;
        public int PaletteGapY { get; set; } = 4;
        public bool ShowHiddenSections { get; set; }
        /// <summary>Hover magnification in percent (100 = none).</summary>
        public int HoverZoom { get; set; } = 120;
        /// <summary>Whether the embedded Rhino command strip is visible.</summary>
        public bool ShowRhinoCommandBar { get; set; } = true;
        /// <summary>0 = above the embedded viewport, 1 = below it.</summary>
        public int RhinoCommandBarPlacement { get; set; }
        /// <summary>Height of the embedded command strip, in pixels.</summary>
        public int RhinoCommandBarHeight { get; set; } = 164;
        public string LastSection { get; set; } = "";
        /// <summary>Whether the favourites palette shows its search box.</summary>
        public bool ShowPaletteSearch { get; set; } = true;
        /// <summary>Automatically split the palette into port-type tabs when a wire is dragged.</summary>
        public bool AutoPaletteSectionTabs { get; set; } = true;
        /// <summary>Last palette section selected by the user.</summary>
        public string PaletteSection { get; set; } = "";
        public Dictionary<string, string> Shortcuts { get; set; } = ShortcutCatalog.CreateDefaults();
    }

    public static class AppPaths
    {
        public static string Root
        {
            get
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string dir = Path.Combine(appData, "Grasshopper", "QuickShelf");
                try { Directory.CreateDirectory(dir); } catch { }
                return dir;
            }
        }

        public static string LibraryFile => Path.Combine(Root, "library.json");
        public static string SettingsFile => Path.Combine(Root, "settings.json");
    }

    public static class SettingsStore
    {
        private static AppSettings _current;

        public static AppSettings Current
        {
            get
            {
                if (_current == null) _current = Load();
                return _current;
            }
        }

        private static AppSettings Load()
        {
            try
            {
                if (File.Exists(AppPaths.SettingsFile))
                {
                    string json = File.ReadAllText(AppPaths.SettingsFile);
                    var loaded = JsonCodec.Deserialize<AppSettings>(json);
                    if (loaded != null)
                    {
                        ShortcutCatalog.Ensure(loaded);
                        Migrate(loaded);
                        return loaded;
                    }
                }
            }
            catch
            {
            }
            var settings = new AppSettings();
            ShortcutCatalog.Ensure(settings);
            Migrate(settings);
            return settings;
        }

        private static void Migrate(AppSettings settings)
        {
            if (settings == null) return;
            if (settings.Shortcuts == null)
                settings.Shortcuts = ShortcutCatalog.CreateDefaults();

            if (settings.SettingsVersion < 2)
            {
                if (settings.Shortcuts.TryGetValue(ShortcutCatalog.Connect,
                        out string connect) &&
                    string.Equals(ShortcutCatalog.Normalize(connect), "Alt+W",
                        StringComparison.OrdinalIgnoreCase))
                    settings.Shortcuts[ShortcutCatalog.Connect] = "Ctrl+Alt+W";
                if (settings.Shortcuts.TryGetValue(ShortcutCatalog.GroupOverlap,
                        out string overlap) &&
                    string.Equals(ShortcutCatalog.Normalize(overlap), "Alt+G",
                        StringComparison.OrdinalIgnoreCase))
                    settings.Shortcuts[ShortcutCatalog.GroupOverlap] = "Ctrl+Alt+J";
                settings.Shortcuts.Remove("editLabel");
                settings.SettingsVersion = 2;
            }
            if (settings.SettingsVersion < 3)
                settings.SettingsVersion = 3;
            if (settings.SettingsVersion < 4)
            {
                if (settings.WireStyle < (int)WireStyle.Thick ||
                    settings.WireStyle > (int)WireStyle.None)
                    settings.WireStyle = (int)WireStyle.Thick;
                settings.SettingsVersion = 4;
            }
            if (settings.SettingsVersion < 5)
            {
                settings.LibraryTileSize = Math.Max(24,
                    Math.Min(120, settings.LibraryTileSize));
                settings.SettingsVersion = 5;
            }
            if (settings.SettingsVersion < 6)
            {
                if (settings.Shortcuts.TryGetValue(ShortcutCatalog.Palette,
                        out string palette) &&
                    string.Equals(ShortcutCatalog.Normalize(palette),
                        "Shift+Shift", StringComparison.OrdinalIgnoreCase))
                    settings.Shortcuts[ShortcutCatalog.Palette] =
                        "Ctrl+Shift+P";
                settings.SettingsVersion = 6;
            }
            if (settings.SettingsVersion < 7)
            {
                settings.SectionSearchPrefix =
                    string.IsNullOrWhiteSpace(settings.SectionSearchPrefix)
                        ? "#"
                        : settings.SectionSearchPrefix.Trim();
                settings.SettingsVersion = 7;
            }
            if (settings.SettingsVersion < 8)
            {
                settings.EnableSnapping = settings.EnableCanvasSnap ||
                                          settings.SnapGroupsEnabled ||
                                          settings.SnapWiresEnabled;
                settings.SettingsVersion = 8;
            }
            if (settings.SettingsVersion < 9)
            {
                // The dashed flags predate the three state guide style. Keep
                // the user's existing choice, then let the integer style win.
                settings.SnapEdgeGuideStyle = settings.SnapEdgeGuideDashed ? 1 : 0;
                settings.SnapCenterGuideStyle =
                    settings.SnapCenterGuideDashed ? 1 : 0;
                settings.SnapWireGuideStyle = settings.SnapWireGuideDashed ? 1 : 0;
                settings.SnapGroupEdgeGuideStyle =
                    settings.SnapGroupEdgeGuideDashed ? 1 : 0;
                settings.SnapGroupCenterGuideStyle =
                    settings.SnapGroupCenterGuideDashed ? 1 : 0;
                settings.SettingsVersion = 9;
            }
            if (settings.SettingsVersion < 10)
            {
                settings.PaletteGapX = ClampGap(settings.PaletteGapX);
                settings.PaletteGapY = ClampGap(settings.PaletteGapY);
                settings.SettingsVersion = 10;
            }
            if (settings.SettingsVersion < 11)
            {
                // A space is a legitimate section prefix, so only null/empty
                // falls back to the default.
                settings.SectionSearchPrefix =
                    string.IsNullOrEmpty(settings.SectionSearchPrefix)
                        ? "#"
                        : settings.SectionSearchPrefix;
                settings.SettingsVersion = 11;
            }
            if (settings.SettingsVersion < 12)
            {
                settings.HoverZoom = ClampHoverZoom(settings.HoverZoom);
                settings.SettingsVersion = 12;
            }
            if (settings.SettingsVersion < 13)
            {
                settings.RhinoCommandBarPlacement =
                    settings.RhinoCommandBarPlacement == 1 ? 1 : 0;
                settings.SettingsVersion = 13;
            }
            if (settings.SettingsVersion < 14)
            {
                // "Show hidden sections" used to be persisted. Once it was
                // ticked, every hidden section came back on the next Rhino
                // start, so hiding a section in the library editor looked
                // like it did nothing. Revealing is session-only now.
                settings.ShowHiddenSections = false;
                settings.SettingsVersion = 14;
            }
            if (settings.SettingsVersion < 15)
            {
                // The palette search box can now be toggled from the control
                // panel and by a shortcut while the mouse hovers the palette.
                // Older files simply keep the default (visible).
                settings.ShowPaletteSearch = true;
                settings.SettingsVersion = 15;
            }
            if (settings.SettingsVersion < 16)
            {
                settings.AutoPaletteSectionTabs = true;
                settings.SettingsVersion = 16;
            }
            if (settings.SettingsVersion < 17)
            {
                settings.PaletteSection = "";
                settings.SettingsVersion = 17;
            }
            // Older files can still carry a true value written by the
            // previous builds; always normalise it away on load.
            settings.ShowHiddenSections = false;
            settings.SnapEdgeGuideStyle =
                ClampGuideStyle(settings.SnapEdgeGuideStyle);
            settings.SnapCenterGuideStyle =
                ClampGuideStyle(settings.SnapCenterGuideStyle);
            settings.SnapWireGuideStyle =
                ClampGuideStyle(settings.SnapWireGuideStyle);
            settings.SnapGroupEdgeGuideStyle =
                ClampGuideStyle(settings.SnapGroupEdgeGuideStyle);
            settings.SnapGroupCenterGuideStyle =
                ClampGuideStyle(settings.SnapGroupCenterGuideStyle);
            settings.LibraryTileSize = Math.Max(24,
                Math.Min(120, settings.LibraryTileSize));
            settings.PaletteGapX = ClampGap(settings.PaletteGapX);
            settings.PaletteGapY = ClampGap(settings.PaletteGapY);
            settings.HoverZoom = ClampHoverZoom(settings.HoverZoom);
            settings.RhinoCommandBarPlacement =
                settings.RhinoCommandBarPlacement == 1 ? 1 : 0;
            settings.RhinoCommandBarHeight =
                ClampCommandBarHeight(settings.RhinoCommandBarHeight);
            ShortcutCatalog.Ensure(settings);
        }

        private static int ClampCommandBarHeight(int value)
        {
            if (value <= 0) return RhinoCommandBar.PreferredHeight;
            return Math.Max(RhinoCommandBar.MinimumHeight,
                Math.Min(620, value));
        }

        private static int ClampHoverZoom(int value)
        {
            return value < 100 || value > 200 ? 120 : value;
        }

        private static int ClampGap(int value)
        {
            return value < -24 || value > 24 ? 4 : value;
        }

        private static int ClampGuideStyle(int value)
        {
            return value < 0 || value > 2 ? 0 : value;
        }

        public static void Replace(AppSettings settings)
        {
            if (settings == null) return;
            ShortcutCatalog.Ensure(settings);
            Migrate(settings);
            _current = settings;
            Save();
        }

        public static void Save()
        {
            try
            {
                File.WriteAllText(AppPaths.SettingsFile,
                    JsonCodec.Serialize(Current));
            }
            catch
            {
            }
        }
    }
}
