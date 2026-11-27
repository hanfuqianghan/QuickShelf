using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace QuickShelf
{
    public sealed class ShortcutCommand
    {
        public string Id { get; }
        public string Label { get; }
        public string Default { get; }

        public ShortcutCommand(string id, string label, string defaultValue)
        {
            Id = id;
            Label = label;
            Default = defaultValue;
        }
    }

    public static class ShortcutCatalog
    {
        public const string Palette = "palette";
        public const string Library = "library";
        public const string Save = "save";
        public const string SaveGroup = "saveGroup";
        public const string Connect = "connect";
        public const string Copy = "copy";
        public const string Tidy = "tidy";
        public const string GroupOverlap = "groupOverlap";
        public const string ToggleNames = "toggleNames";
        public const string ToggleAutoTile = "toggleAutoTile";
        public const string TogglePalette = "togglePalette";
        public const string ToggleWireCut = "toggleWireCut";
        public const string ToggleFullNames = "toggleFullNames";
        public const string WireStyleThick = "wireStyleThick";
        public const string WireStyleThin = "wireStyleThin";
        public const string WireStyleNone = "wireStyleNone";
        public const string CycleWireStyle = "cycleWireStyle";
        public const string ReloadLibrary = "reloadLibrary";
        public const string Settings = "settings";
        public const string QuickFind = "quickFind";
        public const string PickObject = "pickObject";
        public const string ShowRhinoViewport = "showRhinoViewport";
        public const string ToggleRhinoCommandBar = "toggleRhinoCommandBar";
        public const string ToggleRhinoCommandBarPlacement =
            "toggleRhinoCommandBarPlacement";
        public const string CycleIconDisplay = "cycleIconDisplay";
        public const string AlignLeft = "alignLeft";
        public const string AlignCenter = "alignCenter";
        public const string AlignRight = "alignRight";
        public const string AlignTop = "alignTop";
        public const string AlignMiddle = "alignMiddle";
        public const string AlignBottom = "alignBottom";
        public const string DistributeHorizontal = "distributeHorizontal";
        public const string DistributeVertical = "distributeVertical";
        public const string ArrangeTopInGroup = "arrangeTopInGroup";
        public const string ArrangeTopFree = "arrangeTopFree";
        public const string ArrangeMiddleInGroup = "arrangeMiddleInGroup";
        public const string ArrangeMiddleFree = "arrangeMiddleFree";
        public const string ArrangeBottomInGroup = "arrangeBottomInGroup";
        public const string ArrangeBottomFree = "arrangeBottomFree";
        public const string ArrangeInputInGroup = "arrangeInputInGroup";
        public const string ArrangeInputFree = "arrangeInputFree";
        public const string InsertRelay = "insertRelay";
        public const string AddParamUpstream = "addParamUpstream";
        public const string AddParamDownstream = "addParamDownstream";
        public const string RemoveParam = "removeParam";
        public const string SelectSameType = "selectSameType";
        public const string SelectConnected = "selectConnected";
        public const string GroupSelected = "groupSelected";
        public const string ToggleLock = "toggleLock";
        public const string TogglePaletteSearch = "togglePaletteSearch";

        public static readonly ShortcutCommand[] All =
        {
            new ShortcutCommand(Palette, "打开收藏栏", "Ctrl+Shift+P"),
            new ShortcutCommand(Library, "编辑资料库", "Ctrl+Shift+B"),
            new ShortcutCommand(Save, "保存所选为收藏", "Ctrl+Shift+A"),
            new ShortcutCommand(SaveGroup, "拾取电池为收藏组", "Ctrl+Shift+Z"),
            new ShortcutCommand(Connect, "连接所选", "Ctrl+Alt+W"),
            new ShortcutCommand(Copy, "复制所选", "Alt+Q"),
            new ShortcutCommand(Tidy, "整理水平间距", "Alt+T"),
            new ShortcutCommand(GroupOverlap, "将重叠物件加入组", "Ctrl+Alt+J"),
            new ShortcutCommand(ToggleNames, "显示/隐藏图标名称", "Ctrl+Shift+N"),
            new ShortcutCommand(ToggleAutoTile, "切换图标格自动适应", "Ctrl+Shift+M"),
            new ShortcutCommand(TogglePalette, "连线松开时弹出收藏栏", "Ctrl+Shift+O"),
            new ShortcutCommand(ToggleWireCut, "启用/停用剪线", "Ctrl+Shift+X"),
            new ShortcutCommand(ToggleFullNames, "显示全名并保持间距", "Ctrl+Shift+U"),
            new ShortcutCommand(WireStyleThick, "连线样式：粗线", "Alt+1"),
            new ShortcutCommand(WireStyleThin, "连线样式：细线", "Alt+2"),
            new ShortcutCommand(WireStyleNone, "连线样式：无线", "Alt+3"),
            new ShortcutCommand(CycleWireStyle, "连线样式：循环切换", "Alt+4"),
            new ShortcutCommand(ReloadLibrary, "重新载入资料库", "Ctrl+Shift+R"),
            new ShortcutCommand(Settings, "打开控制面板", "Ctrl+Shift+,"),
            new ShortcutCommand(QuickFind, "快速定位", "Ctrl+Shift+F"),
            new ShortcutCommand(PickObject, "拾取 Rhino 物件", "Alt+W"),
            new ShortcutCommand(ShowRhinoViewport, "打开 Rhino 视口", "Ctrl+Alt+V"),
            new ShortcutCommand(ToggleRhinoCommandBar, "切换 Rhino 视口指令栏", "Ctrl+Alt+K"),
            new ShortcutCommand(ToggleRhinoCommandBarPlacement,
                "指令栏放到视口上方 / 下方", "Ctrl+Alt+P"),
            new ShortcutCommand(CycleIconDisplay, "循环切换图标显示", "Alt+G"),
            new ShortcutCommand(AlignLeft, "左对齐", "Ctrl+Alt+1"),
            new ShortcutCommand(AlignCenter, "水平居中", "Ctrl+Alt+2"),
            new ShortcutCommand(AlignRight, "右对齐", "Ctrl+Alt+3"),
            new ShortcutCommand(AlignTop, "顶端对齐", "Ctrl+Alt+4"),
            new ShortcutCommand(AlignMiddle, "垂直居中", "Ctrl+Alt+5"),
            new ShortcutCommand(AlignBottom, "底端对齐", "Ctrl+Alt+6"),
            new ShortcutCommand(DistributeHorizontal, "水平等间距", "Ctrl+Alt+7"),
            new ShortcutCommand(DistributeVertical, "垂直等间距", "Ctrl+Alt+8"),
            new ShortcutCommand(ArrangeTopInGroup, "自动排列：上方 · 组内排列", "Ctrl+Shift+1"),
            new ShortcutCommand(ArrangeTopFree, "自动排列：上方 · 组内不排列", "Ctrl+Shift+2"),
            new ShortcutCommand(ArrangeMiddleInGroup, "自动排列：中间 · 组内排列", "Ctrl+Shift+3"),
            new ShortcutCommand(ArrangeMiddleFree, "自动排列：中间 · 组内不排列", "Ctrl+Shift+4"),
            new ShortcutCommand(ArrangeBottomInGroup, "自动排列：下方 · 组内排列", "Ctrl+Shift+5"),
            new ShortcutCommand(ArrangeBottomFree, "自动排列：下方 · 组内不排列", "Ctrl+Shift+6"),
            new ShortcutCommand(ArrangeInputInGroup, "自动排列：输入 · 组内排列", "Ctrl+Shift+7"),
            new ShortcutCommand(ArrangeInputFree, "自动排列：输入 · 组内不排列", "Ctrl+Shift+8"),
            new ShortcutCommand(InsertRelay, "插入中继器", "Ctrl+Alt+R"),
            new ShortcutCommand(AddParamUpstream, "在上游插入参数", "Ctrl+Alt+I"),
            new ShortcutCommand(AddParamDownstream, "在下游插入参数", "Ctrl+Alt+O"),
            new ShortcutCommand(RemoveParam, "移除参数并接通", "Ctrl+Alt+B"),
            new ShortcutCommand(SelectSameType, "选择同类对象", "Ctrl+Alt+A"),
            new ShortcutCommand(SelectConnected, "选择相连对象", "Ctrl+Alt+C"),
            new ShortcutCommand(GroupSelected, "编组所选对象", "Ctrl+Alt+G"),
            new ShortcutCommand(ToggleLock, "停用/启用所选", "Ctrl+Alt+D"),
            new ShortcutCommand(TogglePaletteSearch,
                "开关收藏栏搜索框", "Ctrl+Shift+Y")
        };

        public static Dictionary<string, string> CreateDefaults()
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var command in All) values[command.Id] = command.Default;
            return values;
        }

        public static void Ensure(AppSettings settings)
        {
            if (settings == null) return;
            if (settings.Shortcuts == null)
                settings.Shortcuts = CreateDefaults();
            foreach (var command in All)
            {
                if (!settings.Shortcuts.ContainsKey(command.Id))
                    settings.Shortcuts[command.Id] = command.Default;
            }
        }

        public static string DefaultFor(string id)
        {
            var command = All.FirstOrDefault(c =>
                string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase));
            return command?.Default ?? "";
        }

        public static string Get(string id)
        {
            var settings = SettingsStore.Current;
            if (settings.Shortcuts != null &&
                settings.Shortcuts.TryGetValue(id, out var value))
                return Normalize(value);
            return DefaultFor(id);
        }

        public static void Set(string id, string value)
        {
            var settings = SettingsStore.Current;
            if (settings.Shortcuts == null)
                settings.Shortcuts = CreateDefaults();
            settings.Shortcuts[id] = Normalize(value);
        }

        public static void ResetAll(AppSettings settings)
        {
            if (settings == null) return;
            settings.Shortcuts = CreateDefaults();
        }

        public static string Display(string id)
        {
            string value = Get(id);
            return string.Equals(value, "Shift+Shift", StringComparison.OrdinalIgnoreCase)
                ? "Shift Shift"
                : value;
        }

        public static string Normalize(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            text = text.Trim();
            if (text.Replace(" ", "").Equals("Shift+Shift", StringComparison.OrdinalIgnoreCase) ||
                text.Replace(" ", "").Equals("ShiftShift", StringComparison.OrdinalIgnoreCase))
                return "Shift+Shift";
            if (TryParse(text, out var keys))
                return Format(keys);
            return "";
        }

        public static string Format(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if (key == Keys.None || key == Keys.ControlKey || key == Keys.ShiftKey ||
                key == Keys.Menu || key == Keys.LWin || key == Keys.RWin)
                return "";

            var parts = new List<string>();
            if ((keyData & Keys.Control) == Keys.Control) parts.Add("Ctrl");
            if ((keyData & Keys.Alt) == Keys.Alt) parts.Add("Alt");
            if ((keyData & Keys.Shift) == Keys.Shift) parts.Add("Shift");
            parts.Add(KeyName(key));
            return string.Join("+", parts);
        }

        public static bool TryHandle(KeyEventArgs e, out string commandId)
        {
            commandId = null;
            foreach (var command in All)
            {
                if (!Matches(Get(command.Id), e)) continue;
                commandId = command.Id;
                return true;
            }
            return false;
        }

        public static bool Matches(string binding, KeyEventArgs e)
        {
            binding = Normalize(binding);
            if (string.IsNullOrEmpty(binding) ||
                string.Equals(binding, "Shift+Shift", StringComparison.OrdinalIgnoreCase))
                return false;
            if (!TryParse(binding, out var keys)) return false;

            if (e.KeyCode != (keys & Keys.KeyCode)) return false;
            if (((keys & Keys.Control) == Keys.Control) != e.Control) return false;
            if (((keys & Keys.Alt) == Keys.Alt) != e.Alt) return false;
            if (((keys & Keys.Shift) == Keys.Shift) != e.Shift) return false;
            return true;
        }

        /// <summary>
        /// Matches a raw key state (key code plus modifier flags) against the
        /// configured bindings. Used by the keyboard hook, which sees the
        /// message before Windows turns Alt+key into a menu accelerator.
        /// </summary>
        public static bool TryMatch(Keys keyData, out string commandId)
        {
            commandId = null;
            Keys key = keyData & Keys.KeyCode;
            if (key == Keys.None) return false;
            bool control = (keyData & Keys.Control) == Keys.Control;
            bool alt = (keyData & Keys.Alt) == Keys.Alt;
            bool shift = (keyData & Keys.Shift) == Keys.Shift;

            foreach (var command in All)
            {
                string binding = Get(command.Id);
                if (string.IsNullOrEmpty(binding) ||
                    string.Equals(binding, "Shift+Shift", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!TryParse(binding, out var keys)) continue;
                if ((keys & Keys.KeyCode) != key) continue;
                if (((keys & Keys.Control) == Keys.Control) != control) continue;
                if (((keys & Keys.Alt) == Keys.Alt) != alt) continue;
                if (((keys & Keys.Shift) == Keys.Shift) != shift) continue;
                commandId = command.Id;
                return true;
            }
            return false;
        }

        public static bool TryParse(string text, out Keys keys)
        {
            keys = Keys.None;
            if (string.IsNullOrWhiteSpace(text)) return false;
            var tokens = text.Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(t => t.Trim()).Where(t => t.Length > 0).ToList();
            if (tokens.Count == 0) return false;

            Keys modifiers = Keys.None;
            for (int i = 0; i < tokens.Count - 1; i++)
            {
                string token = tokens[i].ToLowerInvariant();
                if (token == "ctrl" || token == "control") modifiers |= Keys.Control;
                else if (token == "alt" || token == "menu") modifiers |= Keys.Alt;
                else if (token == "shift") modifiers |= Keys.Shift;
                else return false;
            }

            string keyToken = tokens[tokens.Count - 1];
            Keys key;
            if (!TryParseKey(keyToken, out key)) return false;
            if ((key & Keys.KeyCode) == Keys.None) return false;
            keys = key | modifiers;
            return true;
        }

        private static bool TryParseKey(string token, out Keys key)
        {
            token = token.Trim();
            string lower = token.ToLowerInvariant();
            if (lower.Length == 1)
            {
                char c = char.ToUpperInvariant(lower[0]);
                if (c >= 'A' && c <= 'Z')
                {
                    key = (Keys)Enum.Parse(typeof(Keys), c.ToString());
                    return true;
                }
                if (c >= '0' && c <= '9')
                {
                    key = (Keys)Enum.Parse(typeof(Keys), "D" + c);
                    return true;
                }
            }

            switch (lower)
            {
                case "esc":
                case "escape": key = Keys.Escape; return true;
                case "enter":
                case "return": key = Keys.Return; return true;
                case "space": key = Keys.Space; return true;
                case "del":
                case "delete": key = Keys.Delete; return true;
                case "ins":
                case "insert": key = Keys.Insert; return true;
                case "plus": key = Keys.Oemplus; return true;
                case "minus": key = Keys.OemMinus; return true;
                case "comma": key = Keys.Oemcomma; return true;
                case "period": key = Keys.OemPeriod; return true;
                case ",": key = Keys.Oemcomma; return true;
                case ".": key = Keys.OemPeriod; return true;
                case "-": key = Keys.OemMinus; return true;
                case "=": key = Keys.Oemplus; return true;
            }

            if (Enum.TryParse(token, true, out key)) return true;
            return false;
        }

        private static string KeyName(Keys key)
        {
            if (key >= Keys.D0 && key <= Keys.D9)
                return ((int)(key - Keys.D0)).ToString();
            switch (key)
            {
                case Keys.Return: return "Enter";
                case Keys.Escape: return "Esc";
                case Keys.Space: return "Space";
                case Keys.Delete: return "Delete";
                case Keys.Insert: return "Insert";
                case Keys.Oemcomma: return ",";
                case Keys.OemPeriod: return ".";
                case Keys.OemMinus: return "-";
                case Keys.Oemplus: return "Plus";
                default: return key.ToString();
            }
        }
    }
}
