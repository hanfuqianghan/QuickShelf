using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using Grasshopper;
using Grasshopper.GUI;
using Grasshopper.GUI.Canvas;
using Grasshopper.Kernel;
using Rhino;

namespace QuickShelf
{
    public static class Host
    {
        private static Timer _timer;
        // Weak keys so closed documents do not keep old canvases alive.
        private static readonly ConditionalWeakTable<GH_Canvas, object> Attached =
            new ConditionalWeakTable<GH_Canvas, object>();
        private static readonly object AttachedToken = new object();
        private static ToolStripMenuItem _menu;
        private static ToolStripMenuItem _toggleRelease;
        private static ToolStripMenuItem _toggleCut;
        private static ToolStripMenuItem _toggleNames;
        private static ToolStripMenuItem _toggleAutoTile;
        private static ToolStripMenuItem _toggleNativeNames;
        private static ToolStripMenuItem _toggleWires;
        private static ToolStripMenuItem _wireThick;
        private static ToolStripMenuItem _wireThin;
        private static ToolStripMenuItem _wireNone;
        private static ToolStripMenuItem _togglePairs;
        private static ToolStripMenuItem _toggleSnap;
        private static ToolStripMenuItem _spacingX;
        private static ToolStripMenuItem _spacingY;
        private static ToolStripMenuItem _viewportItem;
        private static ToolStripMenuItem _commandBarItem;
        private static ToolStripMenuItem _commandBarPlacementItem;
        private static ToolStripButton _paletteButton;
        private static ToolStripButton _pickButton;
        private static ToolStripButton _snapButton;
        private static ToolStripButton _viewportButton;
        private static ToolStripButton _commandBarButton;
        private static ToolStripButton _namesButton;
        private static ToolStripButton _wireStyleButton;
        private static ToolStripButton _segmentedButton;

        public static bool Ready { get; private set; }

        public static void Initialize()
        {
            if (_timer != null) return;
            _timer = new Timer { Interval = 600 };
            _timer.Tick += (sender, args) =>
            {
                try { Tick(); }
                catch { }
            };
            _timer.Start();

            RhinoViewportPane.OpenStateChanged += (sender, args) =>
                RefreshViewportState();
        }

        private static void Tick()
        {
            var editor = Instances.DocumentEditor;
            var canvas = Instances.ActiveCanvas;

            if (editor == null || canvas == null)
            {
                Ready = false;
                return;
            }

            Ready = true;

            // Alt combinations never reach the canvas KeyDown handler: Rhino's
            // menu bar claims WM_SYSKEYDOWN first. The hook has to be created
            // on the UI thread, so it is installed here rather than in
            // Initialize.
            if (!KeyHook.Installed) KeyHook.Install();

            // Only drop disposed canvases. A canvas without a document is
            // still alive; re-attaching it duplicated every keyboard handler.
            if (canvas.IsDisposed) return;

            if (!Attached.TryGetValue(canvas, out _))
            {
                CanvasHook.Attach(canvas);
                Attached.Add(canvas, AttachedToken);
            }

            SyncViewportToolbar(editor);

            if (_menu == null || _menu.IsDisposed || _menu.Owner == null)
                InstallMenu(editor);

            InstallToolbar(editor);
        }

        /// <summary>
        /// Keeps the viewport's File/Edit/View + projection row at the front of
        /// the canvas toolbar, and removes it again when the pane closes.
        /// </summary>
        private static void SyncViewportToolbar(GH_DocumentEditor editor)
        {
            try
            {
                var toolbar = CanvasToolbar(editor);
                if (toolbar == null) return;
                // Keep Grasshopper's own toolbar renderer and theme; the
                // viewport group is simply inserted at the front of the row.
                RhinoViewportPane.SyncToolbar(toolbar);
            }
            catch
            {
            }
        }

        internal static void SyncViewportToolbarNow()
        {
            var editor = Instances.DocumentEditor;
            if (editor == null) return;
            SyncViewportToolbar(editor);
        }

        private static void InstallToolbar(GH_DocumentEditor editor)
        {
            var toolbar = CanvasToolbar(editor);
            if (toolbar == null) return;

            if (_paletteButton != null && !_paletteButton.IsDisposed &&
                ReferenceEquals(_paletteButton.Owner, toolbar) &&
                _pickButton != null && !_pickButton.IsDisposed &&
                ReferenceEquals(_pickButton.Owner, toolbar) &&
                _snapButton != null && !_snapButton.IsDisposed &&
                ReferenceEquals(_snapButton.Owner, toolbar) &&
                _viewportButton != null && !_viewportButton.IsDisposed &&
                ReferenceEquals(_viewportButton.Owner, toolbar) &&
                _commandBarButton != null && !_commandBarButton.IsDisposed &&
                ReferenceEquals(_commandBarButton.Owner, toolbar) &&
                _namesButton != null && !_namesButton.IsDisposed &&
                ReferenceEquals(_namesButton.Owner, toolbar) &&
                _wireStyleButton != null && !_wireStyleButton.IsDisposed &&
                ReferenceEquals(_wireStyleButton.Owner, toolbar) &&
                _segmentedButton != null && !_segmentedButton.IsDisposed &&
                ReferenceEquals(_segmentedButton.Owner, toolbar))
            {
                RefreshViewportState();
                RefreshSnapState();
                RefreshWireState();
                RefreshNameState();
                RefreshPickState();
                return;
            }

            foreach (var item in toolbar.Items.OfType<ToolStripItem>()
                         .Where(entry =>
                             string.Equals(entry.Tag as string,
                                 "QuickShelfPalette", StringComparison.Ordinal) ||
                             string.Equals(entry.Tag as string,
                                 "QuickShelfPick", StringComparison.Ordinal) ||
                             string.Equals(entry.Tag as string,
                                 "QuickShelfSnap", StringComparison.Ordinal) ||
                             string.Equals(entry.Tag as string,
                                 "QuickShelfViewport", StringComparison.Ordinal) ||
                             string.Equals(entry.Tag as string,
                                 "QuickShelfCommandBar", StringComparison.Ordinal) ||
                             string.Equals(entry.Tag as string,
                                 "QuickShelfNames", StringComparison.Ordinal) ||
                             string.Equals(entry.Tag as string,
                                 "QuickShelfWireStyle", StringComparison.Ordinal) ||
                             string.Equals(entry.Tag as string,
                                 "QuickShelfSegmented", StringComparison.Ordinal))
                         .ToList())
                toolbar.Items.Remove(item);

            var paletteButton = new ToolStripButton
            {
                Tag = "QuickShelfPalette",
                Image = Brand.PaletteIcon,
                ImageTransparentColor = Color.Transparent,
                DisplayStyle = ToolStripItemDisplayStyle.Image,
                AutoToolTip = false
            };
            paletteButton.Click += (sender, args) =>
                PaletteForm.OpenBrowse(Instances.ActiveCanvas);
            toolbar.Items.Add(paletteButton);
            _paletteButton = paletteButton;

            // These two live right next to the favourites icon: the toolbar
            // clips its tail on narrow canvases, and a wire control that is
            // scrolled out of view is the same as a missing feature.
            var wireStyle = new ToolStripButton
            {
                Tag = "QuickShelfWireStyle",
                Image = Brand.WireStyleIcon,
                ImageTransparentColor = Color.Transparent,
                DisplayStyle = ToolStripItemDisplayStyle.Image,
                AutoToolTip = false
            };
            wireStyle.MouseDown += (sender, args) =>
            {
                if (args.Button == MouseButtons.Right)
                    ControlPanelForm.ShowEditor(1);
                else if (args.Button == MouseButtons.Left)
                    Commands.CycleWireStyle();
            };
            toolbar.Items.Insert(toolbar.Items.IndexOf(paletteButton) + 1,
                wireStyle);
            _wireStyleButton = wireStyle;

            var segmented = new ToolStripButton
            {
                Tag = "QuickShelfSegmented",
                Image = Brand.SegmentedWireIcon,
                ImageTransparentColor = Color.Transparent,
                DisplayStyle = ToolStripItemDisplayStyle.Image,
                AutoToolTip = false
            };
            segmented.Click += (sender, args) =>
                Commands.ToggleSegmentedWires();
            toolbar.Items.Insert(toolbar.Items.IndexOf(wireStyle) + 1,
                segmented);
            _segmentedButton = segmented;

            var snapButton = new ToolStripButton
            {
                Tag = "QuickShelfSnap",
                Image = Brand.SnapIcon,
                ImageTransparentColor = Color.Transparent,
                DisplayStyle = ToolStripItemDisplayStyle.Image,
                AutoToolTip = false,
                CheckOnClick = false
            };
            snapButton.MouseDown += (sender, args) =>
            {
                if (args.Button == MouseButtons.Right)
                    ControlPanelForm.ShowEditor(3);
                else if (args.Button == MouseButtons.Left)
                    ToggleSnapping();
            };
            toolbar.Items.Add(snapButton);
            _snapButton = snapButton;

            var button = new ToolStripButton
            {
                Tag = "QuickShelfViewport",
                Image = Brand.ViewportIcon,
                ImageTransparentColor = Color.Transparent,
                DisplayStyle = ToolStripItemDisplayStyle.Image,
                AutoToolTip = false
            };
            button.Click += (sender, args) => RhinoTools.ToggleRhinoViewport();
            toolbar.Items.Add(button);
            _viewportButton = button;

            // Sits right beside the viewport button: left click shows or hides
            // the embedded command bar, right click flips it above / below the
            // viewport.
            var commandBarButton = new ToolStripButton
            {
                Tag = "QuickShelfCommandBar",
                Image = Brand.CommandBarIcon,
                ImageTransparentColor = Color.Transparent,
                DisplayStyle = ToolStripItemDisplayStyle.Image,
                AutoToolTip = false
            };
            commandBarButton.MouseDown += (sender, args) =>
            {
                if (args.Button == MouseButtons.Right)
                    RhinoViewportPane.ToggleCommandBarPlacement();
                else if (args.Button == MouseButtons.Left)
                    RhinoViewportPane.ToggleCommandBar();
            };
            toolbar.Items.Insert(toolbar.Items.IndexOf(button) + 1,
                commandBarButton);
            _commandBarButton = commandBarButton;

            // Component-name labels sit next to the command-bar toggle so the
            // whole "canvas text" family lives in one place.
            var namesButton = new ToolStripButton
            {
                Tag = "QuickShelfNames",
                Image = Brand.ComponentNameIcon,
                ImageTransparentColor = Color.Transparent,
                DisplayStyle = ToolStripItemDisplayStyle.Image,
                AutoToolTip = false
            };
            namesButton.MouseDown += (sender, args) =>
            {
                if (args.Button == MouseButtons.Right)
                    ControlPanelForm.ShowEditor(4);
                else if (args.Button == MouseButtons.Left)
                    ToggleComponentNames();
            };
            toolbar.Items.Insert(toolbar.Items.IndexOf(commandBarButton) + 1,
                namesButton);
            _namesButton = namesButton;

            // Pick the selected components into the shelf: left click saves
            // the selection as individual favourites, right click stores it
            // as a group. Lives right after the component-name toggle so the
            // whole "pick what you see" family stays in one place.
            var pickButton = new ToolStripButton
            {
                Tag = "QuickShelfPick",
                Image = Brand.PickCaptureIcon,
                ImageTransparentColor = Color.Transparent,
                DisplayStyle = ToolStripItemDisplayStyle.Image,
                AutoToolTip = false
            };
            pickButton.MouseDown += (sender, args) =>
            {
                if (args.Button == MouseButtons.Right)
                    Commands.SaveSelection(true);
                else if (args.Button == MouseButtons.Left)
                    Commands.BatchCaptureSelection();
            };
            toolbar.Items.Insert(toolbar.Items.IndexOf(namesButton) + 1,
                pickButton);
            _pickButton = pickButton;

            RefreshViewportState();
            RefreshSnapState();
            RefreshWireState();
            RefreshNameState();
            RefreshPickState();
        }

        /// <summary>
        /// Flips the "release a wire to open the palette" master switch and
        /// keeps the menu check mark, the settings dialog and the toolbar
        /// icon in step.
        /// </summary>
        internal static void ToggleReleasePalette()
        {
            var settings = SettingsStore.Current;
            settings.EnablePalette = !settings.EnablePalette;
            SettingsStore.Save();
            RefreshMenu();
            Commands.InvalidateActiveCanvas();
            Toast(settings.EnablePalette
                ? "连线松开时弹出收藏栏：已开启。"
                : "连线松开时弹出收藏栏：已关闭。");
        }

        private static void RefreshPickState()
        {
            if (_pickButton == null || _pickButton.IsDisposed) return;
            _pickButton.ToolTipText =
                "拾取单电池为收藏 · 左键拾取所选电池 / 右键存为收藏组";
        }

        private static ToolStrip CanvasToolbar(GH_DocumentEditor editor)
        {
            if (editor == null) return null;
            try
            {
                var property = typeof(GH_DocumentEditor).GetProperty(
                    "CanvasToolbar",
                    BindingFlags.Instance | BindingFlags.Public |
                    BindingFlags.NonPublic);
                return property?.GetValue(editor, null) as ToolStrip;
            }
            catch
            {
                return null;
            }
        }

        internal static void RefreshViewportState()
        {
            if (_viewportButton != null && !_viewportButton.IsDisposed)
            {
                bool open = RhinoViewportPane.IsOpen;
                _viewportButton.Checked = open;
                _viewportButton.ToolTipText = (open ? "关闭" : "打开") +
                    " Rhino 视口 (" +
                    ShortcutCatalog.Display(ShortcutCatalog.ShowRhinoViewport) +
                    ")";
            }
            if (_commandBarButton != null && !_commandBarButton.IsDisposed)
            {
                bool paneOpen = RhinoViewportPane.IsOpen;
                bool visible = RhinoViewportPane.IsCommandBarVisible;
                bool below = SettingsStore.Current.RhinoCommandBarPlacement == 1;
                _commandBarButton.Checked = visible;
                _commandBarButton.Enabled = true;
                _commandBarButton.ToolTipText =
                    (visible ? "隐藏" : "显示") + " Rhino 指令栏 · " +
                    (below ? "视口下方" : "视口上方") +
                    " · 左键开关 / 右键换位置 (" +
                    ShortcutCatalog.Display(
                        ShortcutCatalog.ToggleRhinoCommandBar) + " / " +
                    ShortcutCatalog.Display(
                        ShortcutCatalog.ToggleRhinoCommandBarPlacement) + ")" +
                    (paneOpen ? "" : " · 左键会先打开视口");
            }
            if (_paletteButton != null && !_paletteButton.IsDisposed)
            {
                _paletteButton.ToolTipText = "打开收藏栏 (" +
                    ShortcutCatalog.Display(ShortcutCatalog.Palette) + ")";
            }
            if (_viewportItem != null && !_viewportItem.IsDisposed)
            {
                _viewportItem.Text = RhinoViewportPane.IsOpen
                    ? "关闭 Rhino 视口"
                    : "打开 Rhino 视口";
            }
            if (_commandBarItem != null && !_commandBarItem.IsDisposed)
            {
                _commandBarItem.Text = RhinoViewportPane.IsCommandBarVisible
                    ? "隐藏 Rhino 指令栏"
                    : "显示 Rhino 指令栏";
            }
            if (_commandBarPlacementItem != null &&
                !_commandBarPlacementItem.IsDisposed)
            {
                _commandBarPlacementItem.Text =
                    SettingsStore.Current.RhinoCommandBarPlacement == 1
                        ? "指令栏位置：视口下方"
                        : "指令栏位置：视口上方";
            }
        }

        private static void RefreshSnapState()
        {
            bool enabled = SettingsStore.Current.EnableSnapping;
            if (_snapButton != null && !_snapButton.IsDisposed)
            {
                _snapButton.Checked = enabled;
                _snapButton.ToolTipText = enabled
                    ? "电池吸附：已开启 · 左键关闭 / 右键设置"
                    : "电池吸附：已关闭 · 左键开启 / 右键设置";
            }
        }

        internal static void RefreshWireState()
        {
            var settings = SettingsStore.Current;
            bool segmented = settings.DrawSegmentedWires;
            if (_segmentedButton != null && !_segmentedButton.IsDisposed)
            {
                _segmentedButton.Checked = segmented;
                if (segmented)
                {
                    long painted = WireRenderer.LastPassPainted;
                    _segmentedButton.ToolTipText = painted > 0
                        ? "连线样式：分段连线已开启（上帧绘制 " + painted +
                          " 条）· 左键切换为原生曲线"
                        : "连线样式：分段连线已开启 · 左键切换为原生曲线";
                }
                else
                {
                    _segmentedButton.ToolTipText =
                        "连线样式：原生曲线 · 左键开启分段连线";
                }
            }

            if (_wireStyleButton != null && !_wireStyleButton.IsDisposed)
            {
                WireStyle style = Commands.CurrentSelectionStyle();
                bool hasSelection = (Instances.ActiveCanvas?.Document?
                    .SelectedObjects()?.Count ?? 0) > 0;
                _wireStyleButton.ToolTipText =
                    "连线样式：" + Commands.WireStyleName(style) +
                    (hasSelection ? "（所选电池）" : "（未选择电池）") +
                    " · 左键循环 / 右键设置 · " +
                    ShortcutCatalog.Display(ShortcutCatalog.CycleWireStyle);
                _wireStyleButton.Checked = style == WireStyle.None;
                Bitmap icon = Brand.WireStyleIconFor(style);
                if (!ReferenceEquals(_wireStyleButton.Image, icon))
                    _wireStyleButton.Image = icon;
            }
        }

        private static void ToggleSnapping()
        {
            var settings = SettingsStore.Current;
            settings.EnableSnapping = !settings.EnableSnapping;
            SettingsStore.Save();
            RefreshMenu();
            Commands.InvalidateActiveCanvas();
            Host.Toast(settings.EnableSnapping
                ? "电池吸附已开启。"
                : "电池吸附已关闭。");
        }

        internal static void ToggleComponentNames()
        {
            var settings = SettingsStore.Current;
            settings.ShowNativeComponentNames =
                !settings.ShowNativeComponentNames;
            SettingsStore.Save();
            RefreshMenu();
            RefreshNameState();
            Commands.InvalidateActiveCanvas();
            Host.Toast(settings.ShowNativeComponentNames
                ? "已在电池上方显示组件名称。"
                : "已隐藏组件名称。");
        }

        private static void RefreshNameState()
        {
            if (_namesButton == null || _namesButton.IsDisposed) return;
            var settings = SettingsStore.Current;
            bool on = settings.ShowNativeComponentNames;
            _namesButton.Checked = on;
            _namesButton.ToolTipText = (on
                    ? "组件名称：已显示"
                    : "组件名称：已隐藏") +
                (settings.UseNativeNicknames ? "（昵称）" : "（全名）") +
                " · 左键开关 / 右键设置";
        }

        private static void InstallMenu(GH_DocumentEditor editor)
        {
            MenuStrip strip = editor.MainMenuStrip;
            if (strip == null)
            {
                strip = editor.Controls.OfType<MenuStrip>().FirstOrDefault();
            }
            if (strip == null) return;
            var existing = strip.Items.OfType<ToolStripMenuItem>()
                .FirstOrDefault(i => i.Text == "QuickShelf");
            if (existing != null)
            {
                _menu = existing;
                return;
            }

            var menu = new ToolStripMenuItem("QuickShelf") { Image = Brand.Icon };
            menu.DropDownOpening += (s, e) => RefreshMenu();

            Add(menu, "打开收藏栏", ShortcutCatalog.Palette,
                (s, e) => PaletteForm.OpenBrowse(Instances.ActiveCanvas));
            menu.DropDownItems.Add(new ToolStripSeparator());
            Add(menu, "编辑资料库…", ShortcutCatalog.Library,
                (s, e) => Commands.EditLibrary());
            Add(menu, "保存所选为收藏…", ShortcutCatalog.Save,
                (s, e) => Commands.SaveSelection());
            Add(menu, "拾取电池为收藏组…", ShortcutCatalog.SaveGroup,
                (s, e) => Commands.SaveSelection(true));
            Add(menu, "拾取单电池为收藏…", null,
                (s, e) => Commands.BatchCaptureSelection());
            Add(menu, "删除重复收藏", null,
                (s, e) => Commands.RemoveDuplicateFavorites());
            Add(menu, "配置归档…", null,
                (s, e) => Commands.OpenConfiguration());
            Add(menu, "连接所选", ShortcutCatalog.Connect,
                (s, e) => Commands.ConnectSelection());
            Add(menu, "复制所选", ShortcutCatalog.Copy,
                (s, e) => Commands.CopySelection());
            Add(menu, "整理水平间距", ShortcutCatalog.Tidy,
                (s, e) => Commands.TidySpacing());
            var arrange = Sub(menu, "自动排列");
            var above = Sub(arrange, "对齐上方");
            Add(above, "组内排列", ShortcutCatalog.ArrangeTopInGroup,
                (s, e) => CanvasTools.Arrange(ArrangeMode.AlignTop, true));
            Add(above, "组内不排列", ShortcutCatalog.ArrangeTopFree,
                (s, e) => CanvasTools.Arrange(ArrangeMode.AlignTop, false));
            var middle = Sub(arrange, "对齐中间");
            Add(middle, "组内排列", ShortcutCatalog.ArrangeMiddleInGroup,
                (s, e) => CanvasTools.Arrange(ArrangeMode.AlignMiddle, true));
            Add(middle, "组内不排列", ShortcutCatalog.ArrangeMiddleFree,
                (s, e) => CanvasTools.Arrange(ArrangeMode.AlignMiddle, false));
            var below = Sub(arrange, "对齐下方");
            Add(below, "组内排列", ShortcutCatalog.ArrangeBottomInGroup,
                (s, e) => CanvasTools.Arrange(ArrangeMode.AlignBottom, true));
            Add(below, "组内不排列", ShortcutCatalog.ArrangeBottomFree,
                (s, e) => CanvasTools.Arrange(ArrangeMode.AlignBottom, false));
            var input = Sub(arrange, "对齐输入");
            Add(input, "组内排列", ShortcutCatalog.ArrangeInputInGroup,
                (s, e) => CanvasTools.Arrange(ArrangeMode.AlignInput, true));
            Add(input, "组内不排列", ShortcutCatalog.ArrangeInputFree,
                (s, e) => CanvasTools.Arrange(ArrangeMode.AlignInput, false));
            arrange.DropDownItems.Add(new ToolStripSeparator());
            _spacingX = Add(arrange, "", null, (s, e) => EditSpacing(true));
            _spacingY = Add(arrange, "", null, (s, e) => EditSpacing(false));

            var align = Sub(menu, "对齐与分布");
            Add(align, "左对齐", ShortcutCatalog.AlignLeft,
                (s, e) => CanvasTools.Align(AlignMode.Left));
            Add(align, "水平居中", ShortcutCatalog.AlignCenter,
                (s, e) => CanvasTools.Align(AlignMode.CenterHorizontal));
            Add(align, "右对齐", ShortcutCatalog.AlignRight,
                (s, e) => CanvasTools.Align(AlignMode.Right));
            Add(align, "顶端对齐", ShortcutCatalog.AlignTop,
                (s, e) => CanvasTools.Align(AlignMode.Top));
            Add(align, "垂直居中", ShortcutCatalog.AlignMiddle,
                (s, e) => CanvasTools.Align(AlignMode.CenterVertical));
            Add(align, "底端对齐", ShortcutCatalog.AlignBottom,
                (s, e) => CanvasTools.Align(AlignMode.Bottom));
            align.DropDownItems.Add(new ToolStripSeparator());
            Add(align, "水平等间距", ShortcutCatalog.DistributeHorizontal,
                (s, e) => CanvasTools.Align(AlignMode.DistributeHorizontal));
            Add(align, "垂直等间距", ShortcutCatalog.DistributeVertical,
                (s, e) => CanvasTools.Align(AlignMode.DistributeVertical));

            var tools = Sub(menu, "画布工具");
            Add(tools, "快速定位…", ShortcutCatalog.QuickFind,
                (s, e) => QuickFindForm.ShowFor(Instances.ActiveCanvas));
            Add(tools, "插入中继器", ShortcutCatalog.InsertRelay,
                (s, e) => CanvasTools.InsertRelays());
            tools.DropDownItems.Add(new ToolStripSeparator());
            Add(tools, "在上游插入参数", ShortcutCatalog.AddParamUpstream,
                (s, e) => CanvasTools.AddParams(true));
            Add(tools, "在下游插入参数", ShortcutCatalog.AddParamDownstream,
                (s, e) => CanvasTools.AddParams(false));
            Add(tools, "移除参数并接通", ShortcutCatalog.RemoveParam,
                (s, e) => CanvasTools.RemoveParams());
            tools.DropDownItems.Add(new ToolStripSeparator());
            Add(tools, "选择同类对象", ShortcutCatalog.SelectSameType,
                (s, e) => CanvasTools.SelectSameType());
            Add(tools, "选择相连对象", ShortcutCatalog.SelectConnected,
                (s, e) => CanvasTools.SelectConnected());
            Add(tools, "编组所选…", ShortcutCatalog.GroupSelected,
                (s, e) => CanvasTools.GroupSelected());
            Add(tools, "停用/启用所选", ShortcutCatalog.ToggleLock,
                (s, e) => CanvasTools.ToggleLockSelected());

            Add(menu, "拾取 Rhino 物件…", ShortcutCatalog.PickObject,
                (s, e) => RhinoTools.PickObjects());
            _viewportItem = Add(menu, "打开 Rhino 视口",
                ShortcutCatalog.ShowRhinoViewport,
                (s, e) => RhinoTools.ToggleRhinoViewport());
            _commandBarItem = Add(menu, "显示 Rhino 指令栏",
                ShortcutCatalog.ToggleRhinoCommandBar,
                (s, e) => RhinoViewportPane.ToggleCommandBar());
            _commandBarPlacementItem = Add(menu, "指令栏位置：视口上方",
                ShortcutCatalog.ToggleRhinoCommandBarPlacement,
                (s, e) => RhinoViewportPane.ToggleCommandBarPlacement());
            var icons = Sub(menu, "图标显示");
            Add(icons, "按应用程序", null,
                (s, e) => CanvasTools.SetIconDisplay(GH_IconDisplayMode.application));
            Add(icons, "图标", null,
                (s, e) => CanvasTools.SetIconDisplay(GH_IconDisplayMode.icon));
            Add(icons, "名称", null,
                (s, e) => CanvasTools.SetIconDisplay(GH_IconDisplayMode.name));
            Add(icons, "循环切换", ShortcutCatalog.CycleIconDisplay,
                (s, e) => CanvasTools.CycleIconDisplay());

            Add(menu, "将重叠物件加入组", ShortcutCatalog.GroupOverlap,
                (s, e) => Commands.GroupOverlapping());

            menu.DropDownItems.Add(new ToolStripSeparator());
            _toggleRelease = new ToolStripMenuItem("松开连线时启用")
            {
                CheckOnClick = true,
                Checked = SettingsStore.Current.EnablePalette,
                Tag = ShortcutCatalog.TogglePalette,
                ShortcutKeyDisplayString = ShortcutCatalog.Display(
                    ShortcutCatalog.TogglePalette)
            };
            _toggleRelease.Click += (s, e) =>
            {
                SettingsStore.Current.EnablePalette = _toggleRelease.Checked;
                SettingsStore.Save();
            };
            menu.DropDownItems.Add(_toggleRelease);

            _toggleCut = new ToolStripMenuItem("剪断连线 · Ctrl + 左键拖动")
            {
                CheckOnClick = true,
                Checked = SettingsStore.Current.EnableWireCut,
                Tag = ShortcutCatalog.ToggleWireCut,
                ShortcutKeyDisplayString = ShortcutCatalog.Display(ShortcutCatalog.ToggleWireCut)
            };
            _toggleCut.Click += (s, e) =>
            {
                SettingsStore.Current.EnableWireCut = _toggleCut.Checked;
                SettingsStore.Save();
            };
            menu.DropDownItems.Add(_toggleCut);

            _toggleNames = new ToolStripMenuItem("显示图标名称")
            {
                CheckOnClick = true,
                Checked = SettingsStore.Current.ShowTileNames,
                Tag = ShortcutCatalog.ToggleNames,
                ShortcutKeyDisplayString = ShortcutCatalog.Display(ShortcutCatalog.ToggleNames)
            };
            _toggleNames.Click += (s, e) =>
            {
                SettingsStore.Current.ShowTileNames = _toggleNames.Checked;
                SettingsStore.Save();
                PaletteForm.RefreshCurrent();
            };
            menu.DropDownItems.Add(_toggleNames);

            _toggleAutoTile = new ToolStripMenuItem("图标格自动适应")
            {
                CheckOnClick = true,
                Checked = SettingsStore.Current.AutoTileSize,
                Tag = ShortcutCatalog.ToggleAutoTile,
                ShortcutKeyDisplayString = ShortcutCatalog.Display(ShortcutCatalog.ToggleAutoTile)
            };
            _toggleAutoTile.Click += (s, e) =>
            {
                SettingsStore.Current.AutoTileSize = _toggleAutoTile.Checked;
                SettingsStore.Save();
                PaletteForm.RefreshCurrent();
            };
            menu.DropDownItems.Add(_toggleAutoTile);

            Add(menu, "显示全名并保持间距", ShortcutCatalog.ToggleFullNames,
                (s, e) => CanvasTools.ToggleFullNames());

            _toggleNativeNames = new ToolStripMenuItem("显示组件名称")
            {
                CheckOnClick = true,
                Checked = SettingsStore.Current.ShowNativeComponentNames
            };
            _toggleNativeNames.Click += (s, e) =>
            {
                SettingsStore.Current.ShowNativeComponentNames =
                    _toggleNativeNames.Checked;
                SettingsStore.Save();
                RefreshNameState();
                Commands.InvalidateActiveCanvas();
            };
            menu.DropDownItems.Add(_toggleNativeNames);

            _toggleWires = new ToolStripMenuItem("连线样式")
            {
                CheckOnClick = true,
                Checked = SettingsStore.Current.DrawSegmentedWires
            };
            _toggleWires.Click += (s, e) =>
            {
                SettingsStore.Current.DrawSegmentedWires = _toggleWires.Checked;
                WireRenderer.RestoreAllNativeDisplays();
                SettingsStore.Save();
                RefreshWireState();
                Commands.InvalidateActiveCanvas();
            };
            menu.DropDownItems.Add(_toggleWires);

            var wireStyle = Sub(menu, "连线粗细");
            _wireThick = Add(wireStyle, "粗线", ShortcutCatalog.WireStyleThick,
                (s, e) => Commands.SetWireStyle(WireStyle.Thick));
            _wireThin = Add(wireStyle, "细线", ShortcutCatalog.WireStyleThin,
                (s, e) => Commands.SetWireStyle(WireStyle.Thin));
            _wireNone = Add(wireStyle, "无线", ShortcutCatalog.WireStyleNone,
                (s, e) => Commands.SetWireStyle(WireStyle.None));
            Add(wireStyle, "循环切换", ShortcutCatalog.CycleWireStyle,
                (s, e) => Commands.CycleWireStyle());
            Add(wireStyle, "所选恢复默认", null,
                (s, e) => Commands.ClearWireStyleSelection());

            // TravelingLight style port scopes. Each entry applies the width
            // picked in the wire style menu to that end of the selected
            // batteries only.
            var ports = Sub(menu, "端口范围（参照 TravelingLight）");
            Add(ports, "输入端口 · 粗线", null, (s, e) =>
                Commands.SetWireStyleForPorts(WirePortScope.Input, WireStyle.Thick));
            Add(ports, "输入端口 · 细线", null, (s, e) =>
                Commands.SetWireStyleForPorts(WirePortScope.Input, WireStyle.Thin));
            Add(ports, "输入端口 · 无线", null, (s, e) =>
                Commands.SetWireStyleForPorts(WirePortScope.Input, WireStyle.None));
            ports.DropDownItems.Add(new ToolStripSeparator());
            Add(ports, "输出端口 · 粗线", null, (s, e) =>
                Commands.SetWireStyleForPorts(WirePortScope.Output, WireStyle.Thick));
            Add(ports, "输出端口 · 细线", null, (s, e) =>
                Commands.SetWireStyleForPorts(WirePortScope.Output, WireStyle.Thin));
            Add(ports, "输出端口 · 无线", null, (s, e) =>
                Commands.SetWireStyleForPorts(WirePortScope.Output, WireStyle.None));
            ports.DropDownItems.Add(new ToolStripSeparator());
            Add(ports, "所选电池之间 · 无线", null, (s, e) =>
                Commands.SetWireStyleForPorts(WirePortScope.Between, WireStyle.None));
            Add(ports, "清除端口样式", null,
                (s, e) => Commands.ClearWireStylePorts());

            _toggleSnap = new ToolStripMenuItem("电池吸附总开关")
            {
                CheckOnClick = true,
                Checked = SettingsStore.Current.EnableSnapping
            };
            _toggleSnap.Click += (s, e) =>
            {
                SettingsStore.Current.EnableSnapping = _toggleSnap.Checked;
                SettingsStore.Save();
                RefreshMenu();
                Commands.InvalidateActiveCanvas();
            };
            menu.DropDownItems.Add(_toggleSnap);

            _togglePairs = new ToolStripMenuItem("收藏显示左右双图标")
            {
                CheckOnClick = true,
                Checked = SettingsStore.Current.EnablePairedIcons
            };
            _togglePairs.Click += (s, e) =>
            {
                SettingsStore.Current.EnablePairedIcons = _togglePairs.Checked;
                SettingsStore.Save();
                PaletteForm.RefreshCurrent();
            };
            menu.DropDownItems.Add(_togglePairs);
            Add(menu, "重新载入资料库", ShortcutCatalog.ReloadLibrary,
                (s, e) => Commands.ReloadLibrary());

            menu.DropDownItems.Add(new ToolStripSeparator());
            Add(menu, "控制面板…", ShortcutCatalog.Settings,
                (s, e) => ControlPanelForm.ShowEditor(0));
            Add(menu, "连线诊断…", null,
                (s, e) => Commands.ShowWireDiagnostics());
            Add(menu, "关于 / 帮助", null, (s, e) => ShowAbout());
            ReorganizeMenu(menu);

            int helpIndex = strip.Items.IndexOf(
                strip.Items.OfType<ToolStripMenuItem>()
                    .FirstOrDefault(i => i.Text != null && i.Text.Replace("&", "").Trim()
                        .Equals("Help", StringComparison.OrdinalIgnoreCase)));

            if (helpIndex >= 0) strip.Items.Insert(helpIndex, menu);
            else strip.Items.Add(menu);

            _menu = menu;
            RefreshMenu();
        }

        private static void ReorganizeMenu(ToolStripMenuItem menu)
        {
            var source = menu.DropDownItems.OfType<ToolStripItem>().ToList();
            menu.DropDownItems.Clear();

            ToolStripItem Find(string text)
            {
                return source.FirstOrDefault(item =>
                    !(item is ToolStripSeparator) &&
                    string.Equals(item.Text, text, StringComparison.Ordinal));
            }

            void AddQuick(string text, Bitmap image)
            {
                var item = Find(text);
                if (item == null) return;
                item.Image = image;
                menu.DropDownItems.Add(item);
            }

            // The five function tabs were removed on request; every command
            // they contained still lives in the control panel, the canvas
            // toolbar and the shortcut catalog. The settings entries follow
            // the configuration archive directly.
            AddQuick("打开收藏栏", Brand.PaletteIcon);
            AddQuick("编辑资料库…", Brand.LibraryAddIcon);
            AddQuick("配置归档…", Brand.ConfigIcon);
            AddQuick("控制面板…", Brand.SettingsIcon);
            AddQuick("关于 / 帮助", null);
        }

        private static ToolStripMenuItem Add(ToolStripMenuItem menu, string text,
            string shortcutId, EventHandler handler)
        {
            var item = new ToolStripMenuItem(text);
            if (handler != null) item.Click += handler;
            if (!string.IsNullOrEmpty(shortcutId))
            {
                item.Tag = shortcutId;
                item.ShortcutKeyDisplayString = ShortcutCatalog.Display(shortcutId);
            }
            menu.DropDownItems.Add(item);
            return item;
        }

        private static ToolStripMenuItem Sub(ToolStripMenuItem menu, string text)
        {
            var item = new ToolStripMenuItem(text);
            menu.DropDownItems.Add(item);
            return item;
        }

        public static void RefreshMenu()
        {
            if (_menu != null)
                RefreshShortcuts(_menu.DropDownItems);
            RefreshViewportState();

            if (_toggleRelease != null)
                _toggleRelease.Checked = SettingsStore.Current.EnablePalette;
            if (_toggleCut != null)
                _toggleCut.Checked = SettingsStore.Current.EnableWireCut;
            if (_toggleNames != null)
                _toggleNames.Checked = SettingsStore.Current.ShowTileNames;
            if (_toggleAutoTile != null)
                _toggleAutoTile.Checked = SettingsStore.Current.AutoTileSize;
            if (_toggleNativeNames != null)
                _toggleNativeNames.Checked =
                    SettingsStore.Current.ShowNativeComponentNames;
            if (_toggleWires != null)
                _toggleWires.Checked = SettingsStore.Current.DrawSegmentedWires;
            int wireStyle = (int)Commands.CurrentSelectionStyle();
            if (_wireThick != null)
                _wireThick.Checked = wireStyle == (int)WireStyle.Thick;
            if (_wireThin != null)
                _wireThin.Checked = wireStyle == (int)WireStyle.Thin;
            if (_wireNone != null)
                _wireNone.Checked = wireStyle == (int)WireStyle.None;
            if (_togglePairs != null)
                _togglePairs.Checked = SettingsStore.Current.EnablePairedIcons;
            if (_toggleSnap != null)
                _toggleSnap.Checked = SettingsStore.Current.EnableSnapping;
            if (_spacingX != null)
                _spacingX.Text = "X间距: " + SettingsStore.Current.LayoutXSpacing;
            if (_spacingY != null)
                _spacingY.Text = "Y间距: " + SettingsStore.Current.LayoutYSpacing;
            RefreshSnapState();
            RefreshWireState();
            RefreshNameState();
            RefreshPickState();
        }

        private static void RefreshShortcuts(ToolStripItemCollection items)
        {
            foreach (ToolStripItem entry in items)
            {
                if (!(entry is ToolStripMenuItem item)) continue;
                if (item.Tag is string id && !string.IsNullOrEmpty(id))
                    item.ShortcutKeyDisplayString = ShortcutCatalog.Display(id);
                if (item.HasDropDownItems) RefreshShortcuts(item.DropDownItems);
            }
        }

        private static void ShowAbout()
        {
            MessageBox.Show(
                "QuickShelf " + QuickShelfInfo.VersionText + "\n\n" +
                "收藏夹、配方与快速连线，适用于 Rhino 9。\n\n" +
                "拖出一根线后在空白处松开即可打开组件面板。\n" +
                "面板默认只显示图标，按面板大小自动排布；右下角可拖动改变面板大小。\n" +
                "在面板空白处右键可把画布上所选电池批量拾取为独立收藏；" +
                "库编辑器支持紧凑图标网格、多选、搜索和从库批量添加电池。\n" +
                "配置归档可把资料库、面板、快捷键和外观设置导出到另一台电脑。\n\n" +
                "组件名称：顶部工具栏的「组件名称」图标开关，\n" +
                "右键可切换昵称/全名；编组标题在缩小画布时同样放大显示。\n" +
                "保存收藏时可替换左右图标并设置首选输入/输出。\n\n" +
                "画布工具：快速定位、对齐/分布、批量插入中继器、\n" +
                "自动排列、边框/中心吸附、图标显示、上/下游参数、\n" +
                "移除参数并接通、选择同类/相连、停用/启用。\n" +
                "Alt+W 拾取 Rhino 物件；Ctrl+Alt+V 或顶部工具栏图标打开/关闭并排 Rhino 视口。\n" +
                "连线样式、电池名称/编组标签和吸附选项可在 QuickShelf 菜单中打开。\n\n" +
                "拾取电池：工具栏组件名称图标右侧的拾取图标，\n" +
                "左键拾取所选电池为单个收藏，右键存为收藏组；\n" +
                "连线松开时弹出收藏栏可用 Ctrl+Shift+O 切换。\n\n" +
                "连线样式：Alt+1 粗线，Alt+2 细线，Alt+3 无线，Alt+4 循环切换；\n" +
                "先选中电池再按快捷键只修改所选，未选中时修改默认样式。\n" +
                "画布顶部工具栏也有循环切换与分段连线开关图标。\n\n" +
                "所有快捷键都可以在「自定义快捷键」中修改。\n\n" +
                "数据保存在：\n" + AppPaths.Root,
                "QuickShelf",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private static void EditSpacing(bool horizontal)
        {
            var settings = SettingsStore.Current;
            int current = horizontal ? settings.LayoutXSpacing : settings.LayoutYSpacing;
            string value = Prompt.Text(Instances.DocumentEditor,
                horizontal ? "X 间距" : "Y 间距",
                "自动排列间距（4–400）", current.ToString());
            if (value == null) return;
            if (!int.TryParse(value.Trim(), out int parsed) ||
                parsed < 4 || parsed > 400)
            {
                MessageBox.Show(Instances.DocumentEditor,
                    "请输入 4–400 之间的整数。", "QuickShelf",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (horizontal) settings.LayoutXSpacing = parsed;
            else settings.LayoutYSpacing = parsed;
            SettingsStore.Save();
            RefreshMenu();
        }

        public static void Toast(string message)
        {
            try { RhinoApp.WriteLine("QuickShelf: " + message); }
            catch { }
        }

        public static void RefreshCanvas(GH_Canvas canvas)
        {
            if (canvas == null) return;
            try
            {
                canvas.Invalidate();
                canvas.Document?.NewSolution(false);
            }
            catch
            {
            }
        }
    }
}
