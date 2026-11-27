using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Grasshopper;
using Grasshopper.GUI.Canvas;
using Grasshopper.Kernel;

namespace QuickShelf
{
    /// <summary>
    /// Single home for every QuickShelf setting and command. The old
    /// settings, wire, label and snap dialogs were separate windows with
    /// overlapping options; this modeless panel groups them into one
    /// navigation rail so nothing has to be hunted down in menus.
    /// </summary>
    public sealed class ControlPanelForm : Form
    {
        private const int SectionFavourites = 0;
        private const int SectionWires = 1;
        private const int SectionTools = 2;
        private const int SectionSnap = 3;
        private const int SectionNames = 4;
        private const int SectionViewport = 5;
        private const int SectionShortcuts = 6;
        private const int SectionAbout = 7;

        private static ControlPanelForm _open;
        private bool _loading = true;
        private bool _applying;
        private bool _confirmed;
        private readonly Panel _host;
        private readonly List<Button> _nav = new List<Button>();
        private readonly List<Panel> _pages = new List<Panel>();
        private int _section;

        private CheckBox _palette;
        private CheckBox _doubleShift;
        private CheckBox _singleClick;
        private CheckBox _connect;
        private CheckBox _closeOnClick;
        private CheckBox _sections;
        private CheckBox _showNames;
        private CheckBox _autoTile;
        private CheckBox _pairedIcons;
        private CheckBox _paletteSearch;
        private CheckBox _autoPaletteTabs;
        private NumericUpDown _width;
        private NumericUpDown _height;
        private NumericUpDown _tile;
        private TextBox _sectionPrefix;

        private CheckBox _draw;
        private CheckBox _wireCut;
        private ComboBox _variant;
        private ComboBox _wireStyle;
        private ComboBox _portScope;
        private NumericUpDown _portReach;
        private WirePreview _preview;

        private NumericUpDown _layoutX;
        private NumericUpDown _layoutY;

        private SnapOptionsPanel _snapPanel;

        private CheckBox _showNativeNames;
        private CheckBox _useNicknames;
        private CheckBox _largeGroups;
        private CheckBox _keepNameSpacing;
        private NumericUpDown _groupSize;
        private NumericUpDown _groupZoom;
        private NumericUpDown _nameSpacing;

        private CheckBox _commandBar;
        private ComboBox _commandBarPlacement;
        private NumericUpDown _commandBarHeight;
        private Button _viewportToggle;

        private readonly Dictionary<string, ShortcutBox> _boxes =
            new Dictionary<string, ShortcutBox>(StringComparer.OrdinalIgnoreCase);

        internal static bool IsOpen => _open != null && !_open.IsDisposed;

        public static void ShowEditor(int section = SectionFavourites)
        {
            var owner = Instances.DocumentEditor;
            if (owner != null && owner.IsDisposed) owner = null;
            if (_open != null && !_open.IsDisposed)
            {
                _open.SelectSection(section);
                WindowLayering.Show(_open);
                return;
            }

            var form = new ControlPanelForm();
            _open = form;
            form.FormClosed += (s, e) =>
            {
                if (_open == form) _open = null;
            };
            form.SelectSection(section);
            try
            {
                if (owner != null) form.Show(owner);
                else form.Show();
            }
            catch
            {
                if (form.IsDisposed) throw;
                form.Show();
            }
            WindowLayering.Raise(form);
        }

        private ControlPanelForm()
        {
            var settings = SettingsStore.Current;

            Text = "QuickShelf 控制面板";
            FormBorderStyle = FormBorderStyle.Sizable;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            TopMost = true;
            ClientSize = new Size(980, 700);
            MinimumSize = new Size(900, 620);
            BackColor = Brand.Paper;
            Font = new Font("Segoe UI", 9.75f);
            AutoScaleMode = AutoScaleMode.Dpi;
            KeyPreview = true;

            Controls.Add(new Label
            {
                Text = "QuickShelf 控制面板",
                Font = new Font("Segoe UI Semibold", 14f),
                ForeColor = Brand.Ink,
                AutoSize = true,
                Location = new Point(20, 12)
            });
            Controls.Add(new Label
            {
                Text = "所有设置集中在这里，修改后立即生效 · v" +
                       QuickShelfInfo.VersionText,
                ForeColor = Brand.Grey,
                AutoSize = true,
                Location = new Point(22, 38)
            });

            var rail = new Panel
            {
                Location = new Point(16, 62),
                Size = new Size(182, 576),
                BackColor = Brand.Paper,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom |
                         AnchorStyles.Left
            };
            Controls.Add(rail);

            _host = new Panel
            {
                Location = new Point(206, 62),
                Size = new Size(758, 576),
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom |
                         AnchorStyles.Left | AnchorStyles.Right
            };
            Controls.Add(_host);

            string[] sections =
            {
                "收藏与面板", "连线与线型", "画布工具", "吸附设置",
                "名称与图标", "Rhino 视口", "快捷键", "关于"
            };
            for (int i = 0; i < sections.Length; i++)
            {
                int index = i;
                var button = new Button
                {
                    Text = "  " + sections[i],
                    TextAlign = ContentAlignment.MiddleLeft,
                    FlatStyle = FlatStyle.Flat,
                    Location = new Point(0, 6 + i * 40),
                    Size = new Size(182, 36),
                    BackColor = Brand.Paper,
                    ForeColor = Brand.Ink,
                    Font = new Font("Segoe UI", 9.75f),
                    Cursor = Cursors.Hand
                };
                button.FlatAppearance.BorderSize = 0;
                button.MouseEnter += (s, e) =>
                {
                    if (index != _section) button.BackColor = Brand.Hover;
                };
                button.MouseLeave += (s, e) =>
                {
                    if (index != _section) button.BackColor = Brand.Paper;
                };
                button.Click += (s, e) => SelectSection(index);
                rail.Controls.Add(button);
                _nav.Add(button);
            }

            AddPage(BuildFavourites());
            AddPage(BuildWires());
            AddPage(BuildTools());
            AddPage(BuildSnap());
            AddPage(BuildNames());
            AddPage(BuildViewport());
            AddPage(BuildShortcuts());
            AddPage(BuildAbout());

            var reset = new Button
            {
                Text = "恢复默认",
                Location = new Point(20, 650),
                Size = new Size(104, 32),
                FlatStyle = FlatStyle.System,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left
            };
            reset.Click += (s, e) => ResetDefaults();
            Controls.Add(reset);

            var apply = new Button
            {
                Text = "应用",
                Location = new Point(786, 650),
                Size = new Size(84, 32),
                FlatStyle = FlatStyle.System,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right
            };
            apply.Click += (s, e) =>
            {
                if (!SaveShortcuts()) return;
                ApplyLive();
                Host.Toast("控制面板设置已应用。");
            };
            Controls.Add(apply);

            var close = new Button
            {
                Text = "关闭",
                Location = new Point(878, 650),
                Size = new Size(84, 32),
                FlatStyle = FlatStyle.System,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right
            };
            close.Click += (s, e) =>
            {
                if (!SaveShortcuts()) return;
                _confirmed = true;
                Close();
            };
            Controls.Add(close);
            CancelButton = close;

            HookLive();
            _loading = false;
            SyncPreview();
            SyncNameEnabled();
            RefreshViewportButton();
            SelectSection(SectionFavourites);
            Shown += (s, e) =>
            {
                if (_section >= 0 && _section < _nav.Count)
                    _nav[_section].Focus();
            };

            FormClosing += (s, e) =>
            {
                if (_loading) return;
                if (!_confirmed && !SaveShortcuts())
                {
                    e.Cancel = true;
                    return;
                }
                ApplyLive();
            };
        }

        private void AddPage(Panel page)
        {
            page.Visible = false;
            _host.Controls.Add(page);
            _pages.Add(page);
        }

        private void SelectSection(int section)
        {
            if (_pages.Count == 0) return;
            _section = Math.Max(0, Math.Min(section, _pages.Count - 1));
            for (int i = 0; i < _pages.Count; i++)
                _pages[i].Visible = i == _section;
            for (int i = 0; i < _nav.Count; i++)
            {
                bool selected = i == _section;
                _nav[i].BackColor = selected ? Brand.CoralSoft : Brand.Paper;
                _nav[i].Font = new Font("Segoe UI", 9.75f,
                    selected ? FontStyle.Bold : FontStyle.Regular);
            }
            if (_section == SectionViewport) RefreshViewportButton();
        }

        // ----------------------------------------------------------------
        // 收藏与面板
        // ----------------------------------------------------------------
        private Panel BuildFavourites()
        {
            var settings = SettingsStore.Current;
            var page = Page();
            int x = 20;
            int y = 14;

            Heading(page, "收藏与面板", x, y);
            Caption(page, "常用操作", x, y + 30);
            var actions = ActionGrid(page, x, y + 50, 700,
                ("打开收藏栏", () => PaletteForm.OpenBrowse(Instances.ActiveCanvas)),
                ("编辑资料库", Commands.EditLibrary),
                ("拾取单电池为收藏", Commands.BatchCaptureSelection),
            ("拾取电池为收藏组", () => Commands.SaveSelection(true)),
                ("删除重复收藏", Commands.RemoveDuplicateFavorites),
                ("配置归档", Commands.OpenConfiguration),
                ("重新载入资料库", Commands.ReloadLibrary));
            y = actions.Bottom + 18;

            Caption(page, "收藏栏行为", x, y);
            y += 24;
            _palette = Check(page, "连线松开时弹出收藏栏", x, y,
                settings.EnablePalette);
            _sections = Check(page, "显示分区标题", x + 356, y,
                settings.ShowSections);
            y += 26;
            _doubleShift = Check(page, "双击 Shift 打开", x, y,
                settings.OpenOnDoubleShift);
            _showNames = Check(page, "显示图标名称", x + 356, y,
                settings.ShowTileNames);
            y += 26;
            _singleClick = Check(page, "单击端口后打开", x, y,
                settings.SingleClickWiring);
            _autoTile = Check(page, "图标格自动适应", x + 356, y,
                settings.AutoTileSize);
            y += 26;
            _connect = Check(page, "插入后自动连线", x, y,
                settings.ConnectAfterInsert);
            _pairedIcons = Check(page, "显示左右双图标", x + 356, y,
                settings.EnablePairedIcons);
            y += 26;
            _closeOnClick = Check(page, "点击画布时关闭", x, y,
                settings.CloseOnCanvasClick);
            y += 26;
            _paletteSearch = Check(page, "显示收藏栏搜索框", x, y,
                settings.ShowPaletteSearch);
            _autoPaletteTabs = Check(page, "收藏栏显示分区页签", x + 356, y,
                settings.AutoPaletteSectionTabs);
            y += 34;

            Caption(page, "面板尺寸与检索", x, y);
            y += 24;
            LabelAt(page, "面板宽度", x, y + 4);
            _width = Number(page, x + 78, y, 76, 280, 900,
                settings.PaletteWidth);
            LabelAt(page, "面板高度", x + 178, y + 4);
            _height = Number(page, x + 256, y, 76, 220, 900,
                settings.PaletteHeight);
            LabelAt(page, "图标格", x + 356, y + 4);
            _tile = Number(page, x + 420, y, 72, 16, 160, settings.TileSize);
            y += 34;
            LabelAt(page, "分区检索符号", x, y + 4);
            _sectionPrefix = TextField(page, x + 96, y, 70,
                settings.SectionSearchPrefix);
            Caption(page, "如 #Data；填一个空格也能作符号", x + 176, y + 4);
            y += 38;

            Hint(page,
                "面板图标按宽度自动换行，超出高度时向下滚动；" +
                "双击 Shift 与上方开关共用同一个手势。\n" +
                "收藏栏页签对应资料库分区，可在页签上右键编辑或新增分区。",
                x, y, 700);
            return page;
        }

        // ----------------------------------------------------------------
        // 连线与线型
        // ----------------------------------------------------------------
        private Panel BuildWires()
        {
            var settings = SettingsStore.Current;
            var page = Page();
            int x = 20;
            int y = 14;

            Heading(page, "连线与线型", x, y);
            _draw = Check(page,
                "分段连线（关闭时使用 Grasshopper 原生曲线）",
                x, y + 34, settings.DrawSegmentedWires);
            _preview = new WirePreview
            {
                Location = new Point(x, y + 62),
                Size = new Size(700, 100),
                Anchor = AnchorStyles.Top | AnchorStyles.Left
            };
            page.Controls.Add(_preview);
            y += 174;

            Caption(page, "连线形状", x, y);
            _variant = new ComboBox
            {
                Location = new Point(x, y + 22),
                Width = 260,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = Font,
                BackColor = Color.White
            };
            _variant.Items.Add("自适应三段连线");
            _variant.Items.Add("正交三段连线");
            _variant.SelectedIndex = settings.WireVariant == 0 ? 1 : 0;
            page.Controls.Add(_variant);
            Caption(page,
                "自适应：先水平引出再斜线连接；正交：水平与垂直折线。",
                x + 278, y + 26);
            y += 62;

            Caption(page, "线宽（粗线 / 细线 / 无线）", x, y);
            _wireStyle = new ComboBox
            {
                Location = new Point(x, y + 22),
                Width = 120,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = Font,
                BackColor = Color.White
            };
            _wireStyle.Items.Add("粗线");
            _wireStyle.Items.Add("细线");
            _wireStyle.Items.Add("无线");
            _wireStyle.SelectedIndex = Math.Max(0,
                Math.Min(2, settings.WireStyle));
            page.Controls.Add(_wireStyle);

            _portScope = new ComboBox
            {
                Location = new Point(x + 132, y + 22),
                Width = 140,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = Font,
                BackColor = Color.White
            };
            _portScope.Items.Add("输入端口");
            _portScope.Items.Add("输出端口");
            _portScope.Items.Add("输入与输出");
            _portScope.Items.Add("所选电池之间");
            _portScope.SelectedIndex = 2;
            page.Controls.Add(_portScope);

            var applyPorts = new Button
            {
                Text = "应用到所选",
                Location = new Point(x + 286, y + 20),
                Size = new Size(110, 30),
                FlatStyle = FlatStyle.System
            };
            applyPorts.Click += (s, e) =>
                Commands.SetWireStyleForPorts(
                    (WirePortScope)Math.Max(0,
                        Math.Min(3, _portScope.SelectedIndex)),
                    (WireStyle)Math.Max(0,
                        Math.Min(2, _wireStyle.SelectedIndex)));
            page.Controls.Add(applyPorts);

            var clearPorts = new Button
            {
                Text = "清除端口样式",
                Location = new Point(x + 406, y + 20),
                Size = new Size(118, 30),
                FlatStyle = FlatStyle.System
            };
            clearPorts.Click += (s, e) => Commands.ClearWireStylePorts();
            page.Controls.Add(clearPorts);
            y += 66;

            Caption(page, "快捷操作", x, y);
            var actions = ActionGrid(page, x, y + 22, 700,
                ("循环切换线型", Commands.CycleWireStyle),
                ("所选恢复默认", Commands.ClearWireStyleSelection),
                ("连线诊断", Commands.ShowWireDiagnostics));
            y = actions.Bottom + 14;

            LabelAt(page, "双击端口保护范围 (px)", x, y + 4);
            _portReach = Number(page, x + 158, y, 80, 0, 80,
                settings.PortReach);
            Caption(page,
                "端口附近双击交给 Grasshopper 原生交互；0 表示关闭，推荐 20。",
                x + 254, y + 4);
            y += 38;

            _wireCut = Check(page, "Ctrl + 左键拖动剪断连线", x, y,
                settings.EnableWireCut);
            y += 30;

            Hint(page,
                "线宽写入端口自身，随 .gh 文件保存；无线状态下端口显示圆点，" +
                "选中电池时出现细提示线。\n" +
                "快捷键：" +
                ShortcutCatalog.Display(ShortcutCatalog.WireStyleThick) + " 粗 · " +
                ShortcutCatalog.Display(ShortcutCatalog.WireStyleThin) + " 细 · " +
                ShortcutCatalog.Display(ShortcutCatalog.WireStyleNone) + " 无 · " +
                ShortcutCatalog.Display(ShortcutCatalog.CycleWireStyle) + " 循环。",
                x, y, 700);
            return page;
        }

        // ----------------------------------------------------------------
        // 画布工具
        // ----------------------------------------------------------------
        private Panel BuildTools()
        {
            var settings = SettingsStore.Current;
            var page = Page();
            int x = 20;
            int y = 14;

            Heading(page, "画布工具", x, y);
            Caption(page, "选择、连接与整理", x, y + 30);
            var actions = ActionGrid(page, x, y + 50, 700,
                ("连接所选", Commands.ConnectSelection),
                ("复制所选", Commands.CopySelection),
                ("整理水平间距", Commands.TidySpacing),
                ("将重叠加入组", Commands.GroupOverlapping),
                ("快速定位", () => QuickFindForm.ShowFor(Instances.ActiveCanvas)),
                ("插入中继器", () => CanvasTools.InsertRelays()),
                ("在上游插入参数", () => CanvasTools.AddParams(true)),
                ("在下游插入参数", () => CanvasTools.AddParams(false)),
                ("移除参数并接通", () => CanvasTools.RemoveParams()),
                ("选择同类对象", CanvasTools.SelectSameType),
                ("选择相连对象", CanvasTools.SelectConnected),
                ("编组所选", CanvasTools.GroupSelected),
                ("停用 / 启用所选", CanvasTools.ToggleLockSelected));
            y = actions.Bottom + 18;

            Caption(page, "对齐与分布", x, y);
            var align = ActionGrid(page, x, y + 22, 700,
                ("左对齐", () => CanvasTools.Align(AlignMode.Left)),
                ("水平居中", () => CanvasTools.Align(AlignMode.CenterHorizontal)),
                ("右对齐", () => CanvasTools.Align(AlignMode.Right)),
                ("顶端对齐", () => CanvasTools.Align(AlignMode.Top)),
                ("垂直居中", () => CanvasTools.Align(AlignMode.CenterVertical)),
                ("底端对齐", () => CanvasTools.Align(AlignMode.Bottom)),
                ("水平等间距", () => CanvasTools.Align(AlignMode.DistributeHorizontal)),
                ("垂直等间距", () => CanvasTools.Align(AlignMode.DistributeVertical)));
            y = align.Bottom + 18;

            Caption(page, "自动排列（按连线拓扑分列）", x, y);
            var arrange = ActionGrid(page, x, y + 22, 700,
                ("上方 · 组内排列", () => CanvasTools.Arrange(ArrangeMode.AlignTop, true)),
                ("上方 · 组内不排列", () => CanvasTools.Arrange(ArrangeMode.AlignTop, false)),
                ("中间 · 组内排列", () => CanvasTools.Arrange(ArrangeMode.AlignMiddle, true)),
                ("中间 · 组内不排列", () => CanvasTools.Arrange(ArrangeMode.AlignMiddle, false)),
                ("下方 · 组内排列", () => CanvasTools.Arrange(ArrangeMode.AlignBottom, true)),
                ("下方 · 组内不排列", () => CanvasTools.Arrange(ArrangeMode.AlignBottom, false)),
                ("输入 · 组内排列", () => CanvasTools.Arrange(ArrangeMode.AlignInput, true)),
                ("输入 · 组内不排列", () => CanvasTools.Arrange(ArrangeMode.AlignInput, false)));
            y = arrange.Bottom + 14;

            LabelAt(page, "自动排列间距", x, y + 4);
            LabelAt(page, "X", x + 100, y + 4);
            _layoutX = Number(page, x + 118, y, 72, 4, 400,
                settings.LayoutXSpacing);
            LabelAt(page, "Y", x + 202, y + 4);
            _layoutY = Number(page, x + 220, y, 72, 4, 400,
                settings.LayoutYSpacing);
            y += 38;

            Caption(page, "图标显示（作用于所选电池）", x, y);
            ActionGrid(page, x, y + 22, 700,
                ("按应用程序", () => CanvasTools.SetIconDisplay(
                    GH_IconDisplayMode.application)),
                ("图标", () => CanvasTools.SetIconDisplay(GH_IconDisplayMode.icon)),
                ("名称", () => CanvasTools.SetIconDisplay(GH_IconDisplayMode.name)),
                ("循环切换", CanvasTools.CycleIconDisplay));
            return page;
        }

        // ----------------------------------------------------------------
        // 吸附设置
        // ----------------------------------------------------------------
        private Panel BuildSnap()
        {
            var page = Page();
            page.AutoScroll = false;
            page.Padding = new Padding(0);
            _snapPanel = new SnapOptionsPanel { Dock = DockStyle.Fill };
            _snapPanel.LoadFrom(SettingsStore.Current);
            _snapPanel.Changed += (s, e) => ApplyLive();
            page.Controls.Add(_snapPanel);
            return page;
        }

        // ----------------------------------------------------------------
        // 名称与图标
        // ----------------------------------------------------------------
        private Panel BuildNames()
        {
            var settings = SettingsStore.Current;
            var page = Page();
            int x = 20;
            int y = 14;

            Heading(page, "名称与图标", x, y);
            _showNativeNames = Check(page, "在电池上方显示组件名称",
                x, y + 34, settings.ShowNativeComponentNames);
            _useNicknames = Check(page, "使用昵称（否则显示完整组件名称）",
                x + 22, y + 60, settings.UseNativeNicknames);
            Caption(page, "原生 Grasshopper 字体 · 随画布缩放",
                x + 22, y + 86);
            y += 120;

            _largeGroups = Check(page, "缩小画布时放大编组标题",
                x, y, settings.LargeGroupTitlesWhenZoomedOut);
            y += 28;
            LabelAt(page, "编组标题大小 (px)", x + 22, y + 4);
            _groupSize = Number(page, x + 158, y, 80, 10, 96,
                settings.GroupTitleSize);
            LabelAt(page, "低于此缩放比例显示 (%)", x + 262, y + 4);
            _groupZoom = Number(page, x + 438, y, 80, 5, 200,
                settings.GroupZoomThreshold);
            y += 36;
            Caption(page,
                "编组标题使用屏幕像素大小，只在画布缩放到设定比例以下时放大。",
                x, y);
            y += 34;

            PanelRule(page, x, y, 700);
            y += 16;

            Caption(page, "显示全名", x, y);
            y += 24;
            _keepNameSpacing = Check(page, "显示全名时保持间距",
                x, y, settings.ShowFullNamesKeepSpacing);
            y += 28;
            LabelAt(page, "电池之间的间距 (px)", x + 22, y + 4);
            _nameSpacing = Number(page, x + 178, y, 80, 4, 400,
                settings.NameSpacing);
            y += 40;
            Hint(page,
                "组件名称开关也在画布顶部工具栏中（左键开关 / 右键打开本面板）。" +
                "「显示全名并保持间距」用于「整理水平间距」命令。",
                x, y, 700);
            return page;
        }

        // ----------------------------------------------------------------
        // Rhino 视口
        // ----------------------------------------------------------------
        private Panel BuildViewport()
        {
            var settings = SettingsStore.Current;
            var page = Page();
            int x = 20;
            int y = 14;

            Heading(page, "Rhino 视口", x, y);
            Caption(page, "与画布并排的实时视口和嵌入式指令栏", x, y + 30);
            y += 56;

            _viewportToggle = new Button
            {
                Text = "打开 Rhino 视口",
                Location = new Point(x, y),
                Size = new Size(150, 32),
                FlatStyle = FlatStyle.System
            };
            _viewportToggle.Click += (s, e) =>
            {
                RhinoTools.ToggleRhinoViewport();
                RefreshViewportButton();
            };
            page.Controls.Add(_viewportToggle);
            Caption(page,
                "快捷键 " + ShortcutCatalog.Display(ShortcutCatalog.ShowRhinoViewport),
                x + 164, y + 7);
            y += 46;

            var pick = new Button
            {
                Text = "拾取 Rhino 物件",
                Location = new Point(x, y),
                Size = new Size(150, 32),
                FlatStyle = FlatStyle.System
            };
            pick.Click += (s, e) => RhinoTools.PickObjects();
            page.Controls.Add(pick);
            Caption(page,
                "快捷键 " + ShortcutCatalog.Display(ShortcutCatalog.PickObject) +
                " · 所选物件整体放进一个电池",
                x + 164, y + 7);
            y += 50;

            PanelRule(page, x, y, 700);
            y += 16;

            Caption(page, "视口内嵌指令栏", x, y);
            y += 24;
            _commandBar = Check(page, "在 Rhino 视口中显示指令栏",
                x, y, settings.ShowRhinoCommandBar);
            y += 28;
            LabelAt(page, "位置", x + 22, y + 4);
            _commandBarPlacement = new ComboBox
            {
                Location = new Point(x + 76, y),
                Width = 120,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = Font,
                BackColor = Color.White
            };
            _commandBarPlacement.Items.AddRange(new object[]
            {
                "视口上方", "视口下方"
            });
            _commandBarPlacement.SelectedIndex =
                settings.RhinoCommandBarPlacement == 1 ? 1 : 0;
            page.Controls.Add(_commandBarPlacement);
            LabelAt(page, "高度", x + 216, y + 4);
            _commandBarHeight = Number(page, x + 260, y, 80,
                RhinoCommandBar.MinimumHeight, 620,
                settings.RhinoCommandBarHeight);
            y += 40;

            Hint(page,
                "指令栏与 Rhino 命令窗口同源：可执行命令、查看历史、点选提示选项；" +
                "拖动分隔条也能调整高度。\n" +
                "顶部工具栏的视口图标左键开关，指令栏图标左键开关 / 右键切换上下位置。",
                x, y, 700);
            return page;
        }

        // ----------------------------------------------------------------
        // 快捷键
        // ----------------------------------------------------------------
        private Panel BuildShortcuts()
        {
            var page = Page();
            int x = 20;
            int y = 14;

            Heading(page, "快捷键", x, y);
            Caption(page,
                "单击输入框后按下按键（支持单个字母 / 数字）；Delete 清除；双击 Shift 设为面板手势。",
                x, y + 30);
            Caption(page,
                "单字母快捷键只在 Grasshopper 画布获得焦点时生效，不会抢 Rhino 命令行输入。",
                x, y + 48);

            int row = 0;
            foreach (var command in ShortcutCatalog.All)
            {
                int top = 84 + row * 38;
                LabelAt(page, command.Label, x + 4, top + 6);

                var box = new ShortcutBox(ShortcutCatalog.Get(command.Id))
                {
                    Location = new Point(x + 250, top),
                    Width = 220,
                    Font = Font
                };
                page.Controls.Add(box);
                _boxes[command.Id] = box;

                var clear = new Button
                {
                    Text = "清除",
                    Location = new Point(x + 482, top - 1),
                    Size = new Size(58, 27),
                    FlatStyle = FlatStyle.System,
                    Font = Font
                };
                clear.Click += (s, e) => box.SetBinding("");
                page.Controls.Add(clear);

                var reset = new Button
                {
                    Text = "默认",
                    Location = new Point(x + 546, top - 1),
                    Size = new Size(58, 27),
                    FlatStyle = FlatStyle.System,
                    Font = Font
                };
                reset.Click += (s, e) => box.SetBinding(command.Default);
                page.Controls.Add(reset);
                row++;
            }

            page.AutoScrollMinSize = new Size(0, 92 + row * 38);
            return page;
        }

        // ----------------------------------------------------------------
        // 关于
        // ----------------------------------------------------------------
        private Panel BuildAbout()
        {
            var page = Page();
            int x = 20;
            int y = 14;

            Heading(page, "关于 QuickShelf", x, y);
            Caption(page, "版本 " + QuickShelfInfo.VersionText +
                          " · 收藏夹、配方、快速连线与画布整理", x, y + 32);
            y += 70;

            Hint(page,
                "拖出一根线后在空白处松开即可打开收藏栏；" +
                ShortcutCatalog.Display(ShortcutCatalog.Palette) +
                " 可在鼠标位置呼出。\n" +
                "右键收藏栏空白处可把所选电池拾取为独立收藏。\n" +
                "画布顶部工具栏集中了收藏栏、连线开关、线型循环、吸附、视口、" +
                "指令栏与组件名称图标。\n" +
                "配置归档可把资料库、面板尺寸、快捷键和外观设置导出到另一台电脑。",
                x, y, 700);
            y += 110;

            Caption(page, "数据目录", x, y);
            y += 22;
            var path = new TextBox
            {
                Text = AppPaths.Root,
                ReadOnly = true,
                Location = new Point(x, y),
                Width = 560,
                BackColor = Brand.Paper,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Font
            };
            page.Controls.Add(path);
            y += 40;

            var open = new Button
            {
                Text = "打开数据目录",
                Location = new Point(x, y),
                Size = new Size(120, 30),
                FlatStyle = FlatStyle.System
            };
            open.Click += (s, e) =>
            {
                try { Process.Start("explorer.exe", AppPaths.Root); }
                catch (Exception error) { Host.Toast("无法打开目录：" + error.Message); }
            };
            page.Controls.Add(open);

            var reload = new Button
            {
                Text = "重新载入资料库",
                Location = new Point(x + 130, y),
                Size = new Size(120, 30),
                FlatStyle = FlatStyle.System
            };
            reload.Click += (s, e) => Commands.ReloadLibrary();
            page.Controls.Add(reload);
            return page;
        }

        // ----------------------------------------------------------------
        // 实时应用
        // ----------------------------------------------------------------
        private void HookLive()
        {
            _width.ValueChanged += (s, e) => ApplyLive();
            _height.ValueChanged += (s, e) => ApplyLive();
            _tile.ValueChanged += (s, e) => ApplyLive();
            _sectionPrefix.TextChanged += (s, e) => ApplyLive();
            _palette.CheckedChanged += (s, e) => ApplyLive();
            _doubleShift.CheckedChanged += (s, e) => ApplyLive();
            _singleClick.CheckedChanged += (s, e) => ApplyLive();
            _connect.CheckedChanged += (s, e) => ApplyLive();
            _closeOnClick.CheckedChanged += (s, e) => ApplyLive();
            _sections.CheckedChanged += (s, e) => ApplyLive();
            _showNames.CheckedChanged += (s, e) => ApplyLive();
            _autoTile.CheckedChanged += (s, e) => ApplyLive();
            _pairedIcons.CheckedChanged += (s, e) => ApplyLive();
            _paletteSearch.CheckedChanged += (s, e) => ApplyLive();
            _autoPaletteTabs.CheckedChanged += (s, e) => ApplyLive();

            _draw.CheckedChanged += (s, e) =>
            {
                SyncPreview();
                ApplyLive();
            };
            _variant.SelectedIndexChanged += (s, e) =>
            {
                SyncPreview();
                ApplyLive();
            };
            _wireStyle.SelectedIndexChanged += (s, e) =>
            {
                SyncPreview();
                ApplyLive();
            };
            _portReach.ValueChanged += (s, e) => ApplyLive();
            _wireCut.CheckedChanged += (s, e) => ApplyLive();

            _layoutX.ValueChanged += (s, e) => ApplyLive();
            _layoutY.ValueChanged += (s, e) => ApplyLive();

            _showNativeNames.CheckedChanged += (s, e) =>
            {
                SyncNameEnabled();
                ApplyLive();
            };
            _useNicknames.CheckedChanged += (s, e) => ApplyLive();
            _largeGroups.CheckedChanged += (s, e) =>
            {
                SyncNameEnabled();
                ApplyLive();
            };
            _groupSize.ValueChanged += (s, e) => ApplyLive();
            _groupZoom.ValueChanged += (s, e) => ApplyLive();
            _keepNameSpacing.CheckedChanged += (s, e) =>
            {
                SyncNameEnabled();
                ApplyLive();
            };
            _nameSpacing.ValueChanged += (s, e) => ApplyLive();

            _commandBar.CheckedChanged += (s, e) => ApplyLive();
            _commandBarPlacement.SelectedIndexChanged += (s, e) => ApplyLive();
            _commandBarHeight.ValueChanged += (s, e) => ApplyLive();
        }

        private void SyncPreview()
        {
            if (_preview == null) return;
            _preview.Orthogonal = _variant.SelectedIndex == 1;
            _preview.Style = (WireStyle)Math.Max(0,
                Math.Min(2, _wireStyle.SelectedIndex));
            _preview.Segmented = _draw.Checked;
            _preview.Active = _draw.Checked;
            _preview.Invalidate();
        }

        private void SyncNameEnabled()
        {
            if (_useNicknames != null) _useNicknames.Enabled = _showNativeNames.Checked;
            if (_groupSize != null) _groupSize.Enabled = _largeGroups.Checked;
            if (_groupZoom != null) _groupZoom.Enabled = _largeGroups.Checked;
            if (_nameSpacing != null)
                _nameSpacing.Enabled = _keepNameSpacing.Checked;
        }

        private void RefreshViewportButton()
        {
            if (_viewportToggle == null || _viewportToggle.IsDisposed) return;
            bool open = RhinoViewportPane.IsOpen;
            _viewportToggle.Text = open ? "关闭 Rhino 视口" : "打开 Rhino 视口";
        }

        private void ApplyLive()
        {
            if (_loading || _applying) return;
            _applying = true;
            try
            {
                var settings = SettingsStore.Current;
                settings.EnablePalette = _palette.Checked;
                settings.OpenOnDoubleShift = _doubleShift.Checked;
                settings.SingleClickWiring = _singleClick.Checked;
                settings.ConnectAfterInsert = _connect.Checked;
                settings.CloseOnCanvasClick = _closeOnClick.Checked;
                settings.ShowSections = _sections.Checked;
                settings.ShowTileNames = _showNames.Checked;
                settings.AutoTileSize = _autoTile.Checked;
                settings.EnablePairedIcons = _pairedIcons.Checked;
                settings.ShowPaletteSearch = _paletteSearch.Checked;
                settings.AutoPaletteSectionTabs = _autoPaletteTabs.Checked;
                settings.PaletteWidth = (int)_width.Value;
                settings.PaletteHeight = (int)_height.Value;
                settings.TileSize = (int)_tile.Value;
                settings.SectionSearchPrefix = NormalizePrefix(
                    _sectionPrefix.Text);

                bool segmented = _draw.Checked;
                if (settings.DrawSegmentedWires != segmented)
                    WireRenderer.RestoreAllNativeDisplays();
                settings.DrawSegmentedWires = segmented;
                settings.WireVariant = _variant.SelectedIndex == 1 ? 0 : 1;
                settings.WireStyle = Math.Max(0,
                    Math.Min(2, _wireStyle.SelectedIndex));
                settings.PortReach = (int)_portReach.Value;
                settings.EnableWireCut = _wireCut.Checked;

                settings.LayoutXSpacing = (int)_layoutX.Value;
                settings.LayoutYSpacing = (int)_layoutY.Value;

                settings.ShowNativeComponentNames = _showNativeNames.Checked;
                settings.UseNativeNicknames = _useNicknames.Checked;
                settings.LargeGroupTitlesWhenZoomedOut = _largeGroups.Checked;
                settings.GroupTitleSize = (int)_groupSize.Value;
                settings.GroupZoomThreshold = (int)_groupZoom.Value;
                settings.ShowFullNamesKeepSpacing = _keepNameSpacing.Checked;
                settings.NameSpacing = (int)_nameSpacing.Value;

                settings.ShowRhinoCommandBar = _commandBar.Checked;
                settings.RhinoCommandBarPlacement =
                    _commandBarPlacement.SelectedIndex == 1 ? 1 : 0;
                settings.RhinoCommandBarHeight = (int)_commandBarHeight.Value;

                _snapPanel?.ApplyTo(settings);

                SettingsStore.Save();
                PaletteForm.ApplyLiveSettings();
                PaletteForm.RefreshCurrent();
                RhinoViewportPane.RefreshCommandBarLayout();
                Host.RefreshMenu();
                Commands.InvalidateActiveCanvas();
            }
            finally
            {
                _applying = false;
            }
        }

        private bool SaveShortcuts()
        {
            var bindings = new List<KeyValuePair<string, string>>();
            foreach (var pair in _boxes)
                bindings.Add(new KeyValuePair<string, string>(
                    pair.Key, pair.Value.Binding));

            if (TryFindShortcutConflict(bindings, out string binding,
                    out string first, out string second))
            {
                MessageBox.Show(this,
                    "快捷键「" + binding + "」同时分配给了「" +
                    LabelOf(first) + "」和「" + LabelOf(second) +
                    "」，请先修改其中一个。",
                    "QuickShelf", MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                SelectSection(SectionShortcuts);
                if (_boxes.TryGetValue(second, out ShortcutBox box))
                    box.Focus();
                return false;
            }

            var settings = SettingsStore.Current;
            if (settings.Shortcuts == null)
                settings.Shortcuts = ShortcutCatalog.CreateDefaults();
            foreach (var pair in _boxes)
                settings.Shortcuts[pair.Key] =
                    ShortcutCatalog.Normalize(pair.Value.Binding);
            SettingsStore.Save();
            Host.RefreshMenu();
            return true;
        }

        /// <summary>
        /// Returns the first duplicated binding in display order. Kept
        /// separate from the message box so the smoke harness can verify
        /// conflict handling without a modal dialog.
        /// </summary>
        internal static bool TryFindShortcutConflict(
            IEnumerable<KeyValuePair<string, string>> bindings,
            out string binding, out string first, out string second)
        {
            binding = null;
            first = null;
            second = null;
            if (bindings == null) return false;

            var used = new Dictionary<string, string>(
                StringComparer.OrdinalIgnoreCase);
            foreach (var pair in bindings)
            {
                string value = ShortcutCatalog.Normalize(pair.Value);
                if (string.IsNullOrEmpty(value)) continue;
                if (used.TryGetValue(value, out string other))
                {
                    binding = value;
                    first = other;
                    second = pair.Key;
                    return true;
                }
                used[value] = pair.Key;
            }
            return false;
        }

        private static string LabelOf(string id)
        {
            foreach (var command in ShortcutCatalog.All)
            {
                if (string.Equals(command.Id, id,
                        StringComparison.OrdinalIgnoreCase))
                    return command.Label;
            }
            return id;
        }

        private void ResetDefaults()
        {
            var defaults = new AppSettings();
            _loading = true;
            try
            {
                _palette.Checked = defaults.EnablePalette;
                _doubleShift.Checked = defaults.OpenOnDoubleShift;
                _singleClick.Checked = defaults.SingleClickWiring;
                _connect.Checked = defaults.ConnectAfterInsert;
                _closeOnClick.Checked = defaults.CloseOnCanvasClick;
                _sections.Checked = defaults.ShowSections;
                _showNames.Checked = defaults.ShowTileNames;
                _autoTile.Checked = defaults.AutoTileSize;
                _pairedIcons.Checked = defaults.EnablePairedIcons;
                _paletteSearch.Checked = defaults.ShowPaletteSearch;
                _autoPaletteTabs.Checked = defaults.AutoPaletteSectionTabs;
                _width.Value = defaults.PaletteWidth;
                _height.Value = defaults.PaletteHeight;
                _tile.Value = defaults.TileSize;
                _sectionPrefix.Text = defaults.SectionSearchPrefix;

                _draw.Checked = defaults.DrawSegmentedWires;
                _variant.SelectedIndex = defaults.WireVariant == 0 ? 1 : 0;
                _wireStyle.SelectedIndex = defaults.WireStyle;
                _portReach.Value = defaults.PortReach;
                _wireCut.Checked = defaults.EnableWireCut;
                _portScope.SelectedIndex = 2;

                _layoutX.Value = defaults.LayoutXSpacing;
                _layoutY.Value = defaults.LayoutYSpacing;

                _showNativeNames.Checked = defaults.ShowNativeComponentNames;
                _useNicknames.Checked = defaults.UseNativeNicknames;
                _largeGroups.Checked = defaults.LargeGroupTitlesWhenZoomedOut;
                _groupSize.Value = defaults.GroupTitleSize;
                _groupZoom.Value = defaults.GroupZoomThreshold;
                _keepNameSpacing.Checked = defaults.ShowFullNamesKeepSpacing;
                _nameSpacing.Value = defaults.NameSpacing;

                _commandBar.Checked = defaults.ShowRhinoCommandBar;
                _commandBarPlacement.SelectedIndex =
                    defaults.RhinoCommandBarPlacement == 1 ? 1 : 0;
                _commandBarHeight.Value = defaults.RhinoCommandBarHeight;

                _snapPanel?.LoadFrom(defaults);
                foreach (var command in ShortcutCatalog.All)
                    _boxes[command.Id].SetBinding(command.Default);
            }
            finally
            {
                _loading = false;
            }
            SyncPreview();
            SyncNameEnabled();
            ApplyLive();
            Host.Toast("已恢复默认设置。");
        }

        // ----------------------------------------------------------------
        // 布局辅助
        // ----------------------------------------------------------------
        private static Panel Page()
        {
            return new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                AutoScrollMinSize = new Size(700, 0),
                BackColor = Color.White,
                Padding = new Padding(0)
            };
        }

        private static Label Heading(Control parent, string text, int x, int y)
        {
            var label = new Label
            {
                Text = text,
                Font = new Font("Segoe UI Semibold", 12.5f),
                ForeColor = Brand.Ink,
                AutoSize = true,
                Location = new Point(x, y)
            };
            parent.Controls.Add(label);
            return label;
        }

        private static Label Caption(Control parent, string text, int x, int y)
        {
            var label = new Label
            {
                Text = text,
                ForeColor = Brand.Grey,
                AutoSize = true,
                Location = new Point(x, y)
            };
            parent.Controls.Add(label);
            return label;
        }

        private static Label LabelAt(Control parent, string text, int x, int y)
        {
            var label = new Label
            {
                Text = text,
                ForeColor = Brand.Ink,
                AutoSize = true,
                Location = new Point(x, y)
            };
            parent.Controls.Add(label);
            return label;
        }

        private static Label Hint(Control parent, string text, int x, int y,
            int width)
        {
            var label = new Label
            {
                Text = text,
                ForeColor = Brand.Grey,
                AutoSize = true,
                MaximumSize = new Size(width, 0),
                Location = new Point(x, y)
            };
            parent.Controls.Add(label);
            return label;
        }

        private static void PanelRule(Control parent, int x, int y, int width)
        {
            parent.Controls.Add(new Panel
            {
                Location = new Point(x, y),
                Size = new Size(width, 1),
                BackColor = Brand.Line
            });
        }

        private static CheckBox Check(Control parent, string text, int x, int y,
            bool value)
        {
            var box = new CheckBox
            {
                Text = text,
                Location = new Point(x, y),
                AutoSize = true,
                Checked = value,
                ForeColor = Brand.Ink
            };
            parent.Controls.Add(box);
            return box;
        }

        private static NumericUpDown Number(Control parent, int x, int y,
            int width, int min, int max, int value)
        {
            var box = new NumericUpDown
            {
                Location = new Point(x, y),
                Width = width,
                Minimum = min,
                Maximum = max,
                Value = Math.Max(min, Math.Min(max, value)),
                Font = new Font("Segoe UI", 9.75f),
                BorderStyle = BorderStyle.FixedSingle
            };
            parent.Controls.Add(box);
            return box;
        }

        private static TextBox TextField(Control parent, int x, int y,
            int width, string value)
        {
            var box = new TextBox
            {
                Location = new Point(x, y),
                Width = width,
                MaxLength = 12,
                Text = string.IsNullOrEmpty(value) ? "#" : value
            };
            parent.Controls.Add(box);
            return box;
        }

        private static FlowLayoutPanel ActionGrid(Control parent, int x, int y,
            int width, params (string Text, Action Run)[] items)
        {
            const int itemWidth = 148;
            const int itemHeight = 30;
            const int gap = 6;
            int columns = Math.Max(1, (width + gap) / (itemWidth + gap));
            int rows = (items.Length + columns - 1) / columns;
            var flow = new FlowLayoutPanel
            {
                Location = new Point(x, y),
                Size = new Size(width, rows * (itemHeight + gap)),
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                BackColor = Color.Transparent,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            foreach (var item in items)
            {
                var button = new Button
                {
                    Text = item.Text,
                    Size = new Size(itemWidth, itemHeight),
                    FlatStyle = FlatStyle.System,
                    Margin = new Padding(0, 0, gap, gap)
                };
                button.Click += (s, e) => item.Run();
                flow.Controls.Add(button);
            }
            parent.Controls.Add(flow);
            return flow;
        }

        /// <summary>
        /// Keeps a single space as a valid prefix; only null/empty falls back
        /// to the default '#'.
        /// </summary>
        private static string NormalizePrefix(string text)
        {
            if (string.IsNullOrEmpty(text)) return "#";
            return text.Length > 1 ? text.Trim() : text;
        }
    }
}
