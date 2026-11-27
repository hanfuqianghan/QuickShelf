using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Grasshopper;
using Grasshopper.Kernel;

namespace QuickShelf
{
    public sealed class LibraryForm : Form
    {
        private static LibraryForm _current;

        private ShelfLibrary _draft;
        private readonly LibraryList _list;
        private readonly CueTextBox _search;
        private readonly ToolTip _tooltip = new ToolTip
        {
            AutoPopDelay = 8000,
            InitialDelay = 350,
            ReshowDelay = 100,
            ShowAlways = true
        };
        private Button _namesButton;
        private Label _densityLabel;
        private TrackBar _densitySlider;
        private TrackBar _paletteSizeSlider;
        private Label _paletteSizeLabel;
        private TrackBar _gapXSlider;
        private Label _gapXLabel;
        private TrackBar _gapYSlider;
        private Label _gapYLabel;
        private TrackBar _hoverSlider;
        private Label _hoverLabel;
        private Label _hoverName;
        private bool _syncingSliders;
        private bool _saved;

        public static bool IsOpen =>
            _current != null && !_current.IsDisposed;

        internal static IWin32Window Current => IsOpen ? _current : null;

        public static void ShowEditor()
        {
            if (_current != null && !_current.IsDisposed)
            {
                // The picker hides this window while a port is being chosen.
                // Activate alone would leave it invisible, so the editor could
                // never be opened again from the menu or a shortcut.
                CanvasHook.CancelPortPick();
                WindowLayering.Show(_current);
                return;
            }

            var owner = Instances.DocumentEditor;
            _current = new LibraryForm();
            _current.FormClosed += (s, e) => _current = null;
            if (owner != null) _current.Show(owner);
            else _current.Show();
            WindowLayering.Raise(_current);
        }

        public static void RefreshCurrent(bool markSaved = false)
        {
            if (_current == null || _current.IsDisposed) return;
            try
            {
                _current._draft = LibraryStore.ImportJson(
                    LibraryStore.ExportJson(LibraryStore.Library));
                _current._saved = markSaved;
                _current.RefreshAll();
            }
            catch
            {
            }
        }

        public static int RemoveDuplicatesInOpenEditor()
        {
            if (!IsOpen) return -1;
            var result = LibraryMaintenance.RemoveDuplicates(
                _current._draft);
            if (result.Removed > 0)
            {
                LibraryStore.Save(_current._draft);
                _current._saved = true;
                _current.RefreshAll();
            }
            return result.Removed;
        }

        private LibraryForm()
        {
            _draft = LibraryStore.ImportJson(LibraryStore.ExportJson(LibraryStore.Library));

            Text = "QuickShelf · 编辑资料库";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1060, 700);
            MinimumSize = new Size(940, 600);
            BackColor = Brand.Paper;
            Font = new Font("Segoe UI", 9.75f);
            AutoScaleMode = AutoScaleMode.Dpi;
            ShowInTaskbar = false;
            // Keep this as a normal sibling tool window. A topmost editor also
            // sits above its own modal dialogs, menus and drop-downs in some
            // hosts, which made those small popups appear to be missing.
            // WindowLayering raises it explicitly whenever it is opened or
            // restored after a canvas pick instead.
            TopMost = false;
            KeyPreview = true;

            Controls.Add(new PictureBox
            {
                Image = Brand.PaletteIcon,
                Location = new Point(20, 18),
                Size = new Size(24, 24),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent
            });

            Controls.Add(new Label
            {
                Text = "你的资料库，按你的方式",
                Font = new Font("Segoe UI Semibold", 16f),
                ForeColor = Brand.Ink,
                AutoSize = true,
                Location = new Point(52, 12)
            });

            Controls.Add(new Label
            {
                Text = "紧凑图标网格 · 拖动排序 · Ctrl / Shift 多选 · 拾取",
                ForeColor = Brand.Grey,
                AutoSize = true,
                Location = new Point(54, 46)
            });

            // Two fixed rows of four groups. A wrapping flow panel pushed
            // the spacing sliders past the right edge once the window was
            // narrowed, so the grid does the layout instead.
            var toolbar = new TableLayoutPanel
            {
                Location = new Point(20, 72),
                Size = new Size(1020, 112),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                ColumnCount = 4,
                RowCount = 2,
                BackColor = Brand.Paper,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
            toolbar.RowStyles.Add(new RowStyle(SizeType.Absolute, 56f));
            toolbar.RowStyles.Add(new RowStyle(SizeType.Absolute, 56f));
            Controls.Add(toolbar);

            var favouritesGroup = ToolGroup("收藏",
                ToolButton(Brand.SectionIcon, "新建分区",
                    (s, e) => AddSection()),
                ToolButton(Brand.LibraryAddIcon,
                    "从 Grasshopper 库添加电池（可多选）",
                    (s, e) => AddComponent()),
                ToolButton(Brand.CaptureIcon, "捕获当前选择为一条收藏",
                    (s, e) => AddSelection()),
                ToolButton(Brand.GroupIcon,
                    "保存为收藏组（整组作为一条收藏，保留组内连线）",
                    (s, e) => AddSelectionGroup()),
                ToolButton(Brand.BatchCaptureIcon,
                    "拾取单电池为收藏（每个电池独立收藏）",
                    (s, e) => BatchAddSelection()));
            toolbar.Controls.Add(favouritesGroup, 0, 0);

            var organiseGroup = ToolGroup("整理",
                ToolButton(Brand.RenameIcon, "重命名",
                    (s, e) => Rename()),
                ToolButton(Brand.MoveUpIcon, "上移",
                    (s, e) => MoveUpOrSection(-1)),
                ToolButton(Brand.MoveDownIcon, "下移",
                    (s, e) => MoveUpOrSection(1)),
                ToolButton(Brand.MoveIcon, "移动到其它分区",
                    (s, e) => MoveToSection()),
                ToolButton(Brand.DuplicateIcon,
                    "一键删除重复收藏（全资料库核对，保留第一条）",
                    (s, e) => RemoveDuplicates()),
                ToolButton(Brand.DeleteIcon, "删除",
                    (s, e) => DeleteSelected()));
            toolbar.Controls.Add(organiseGroup, 1, 0);

            var configGroup = ToolGroup("配置",
                ToolButton(Brand.ConfigIcon,
                    "配置归档：导入 / 导出完整配置",
                    (s, e) => OpenConfiguration()),
                ToolButton(Brand.ImportIcon, "仅导入资料库",
                    (s, e) => ImportLibrary()),
                ToolButton(Brand.ExportIcon, "仅导出资料库",
                    (s, e) => ExportLibrary()));
            toolbar.Controls.Add(configGroup, 2, 0);

            _namesButton = ToolButton(Brand.NamesIcon,
                "显示 / 隐藏图标名称", (s, e) => ToggleNames());
            _densityLabel = new Label
            {
                Text = "68",
                Size = new Size(26, 30),
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Brand.Grey,
                Font = new Font("Segoe UI", 8.5f),
                Margin = new Padding(1, 0, 1, 0)
            };
            _densitySlider = new TrackBar
            {
                Minimum = LibraryMinTileSize,
                Maximum = 120,
                SmallChange = 1,
                LargeChange = 8,
                Value = ClampTile(SettingsStore.Current.LibraryTileSize),
                Size = new Size(108, 30),
                AutoSize = false,
                Margin = new Padding(2, 0, 2, 0),
                BackColor = Brand.Paper,
                TickStyle = TickStyle.None
            };
            _densitySlider.ValueChanged += (s, e) =>
            {
                if (_syncingSliders) return;
                SetDensity(_densitySlider.Value);
            };
            var densityGroup = ToolGroup("图标密度",
                _namesButton,
                _densitySlider,
                _densityLabel);
            toolbar.Controls.Add(densityGroup, 3, 0);

            _paletteSizeLabel = new Label
            {
                Text = "72",
                Size = new Size(26, 30),
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Brand.Grey,
                Font = new Font("Segoe UI", 8.5f),
                Margin = new Padding(1, 0, 1, 0)
            };
            _paletteSizeSlider = new TrackBar
            {
                Minimum = 16,
                Maximum = 160,
                SmallChange = 1,
                LargeChange = 8,
                Value = ClampPaletteSize(SettingsStore.Current.TileSize),
                Size = new Size(108, 30),
                AutoSize = false,
                Margin = new Padding(2, 0, 2, 0),
                BackColor = Brand.Paper,
                TickStyle = TickStyle.None
            };
            _paletteSizeSlider.ValueChanged += (s, e) =>
            {
                if (_syncingSliders) return;
                ChangePaletteIconSize(_paletteSizeSlider.Value);
            };
            var paletteSizeGroup = ToolGroup("收藏栏图标",
                _paletteSizeSlider,
                _paletteSizeLabel);
            toolbar.Controls.Add(paletteSizeGroup, 0, 1);

            _gapXLabel = new Label
            {
                Text = "4",
                Size = new Size(22, 30),
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Brand.Grey,
                Font = new Font("Segoe UI", 8.5f),
                Margin = new Padding(1, 0, 1, 0)
            };
            _gapXSlider = new TrackBar
            {
                Minimum = -24,
                Maximum = 24,
                SmallChange = 1,
                LargeChange = 4,
                Value = ClampGap(SettingsStore.Current.PaletteGapX),
                Size = new Size(64, 30),
                AutoSize = false,
                Margin = new Padding(2, 0, 2, 0),
                BackColor = Brand.Paper,
                TickStyle = TickStyle.None
            };
            _gapXSlider.ValueChanged += (s, e) =>
            {
                if (_syncingSliders) return;
                SetPaletteGap(horizontal: true, _gapXSlider.Value);
            };

            _gapYLabel = new Label
            {
                Text = "4",
                Size = new Size(22, 30),
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Brand.Grey,
                Font = new Font("Segoe UI", 8.5f),
                Margin = new Padding(1, 0, 1, 0)
            };
            _gapYSlider = new TrackBar
            {
                Minimum = -24,
                Maximum = 24,
                SmallChange = 1,
                LargeChange = 4,
                Value = ClampGap(SettingsStore.Current.PaletteGapY),
                Size = new Size(64, 30),
                AutoSize = false,
                Margin = new Padding(2, 0, 2, 0),
                BackColor = Brand.Paper,
                TickStyle = TickStyle.None
            };
            _gapYSlider.ValueChanged += (s, e) =>
            {
                if (_syncingSliders) return;
                SetPaletteGap(horizontal: false, _gapYSlider.Value);
            };
            var gapGroup = ToolGroup("收藏栏间距",
                new Label
                {
                    Text = "横",
                    Size = new Size(12, 30),
                    TextAlign = ContentAlignment.MiddleCenter,
                    ForeColor = Brand.Grey,
                    Font = new Font("Segoe UI", 8f),
                    Margin = new Padding(0, 0, 0, 0)
                },
                _gapXSlider,
                _gapXLabel,
                new Label
                {
                    Text = "纵",
                    Size = new Size(12, 30),
                    TextAlign = ContentAlignment.MiddleCenter,
                    ForeColor = Brand.Grey,
                    Font = new Font("Segoe UI", 8f),
                    Margin = new Padding(4, 0, 0, 0)
                },
                _gapYSlider,
                _gapYLabel);
            toolbar.Controls.Add(gapGroup, 1, 1);

            _hoverLabel = new Label
            {
                Text = "120%",
                Size = new Size(40, 30),
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Brand.Grey,
                Font = new Font("Segoe UI", 8.5f),
                Margin = new Padding(1, 0, 1, 0)
            };
            _hoverSlider = new TrackBar
            {
                Minimum = 100,
                Maximum = 200,
                SmallChange = 5,
                LargeChange = 20,
                Value = ClampHoverZoom(SettingsStore.Current.HoverZoom),
                Size = new Size(160, 30),
                AutoSize = false,
                Margin = new Padding(2, 0, 2, 0),
                BackColor = Brand.Paper,
                TickStyle = TickStyle.None
            };
            _hoverSlider.ValueChanged += (s, e) =>
            {
                if (_syncingSliders) return;
                SetHoverZoom(_hoverSlider.Value);
            };
            var hoverGroup = ToolGroup("悬停放大",
                _hoverSlider,
                _hoverLabel);
            toolbar.Controls.Add(hoverGroup, 2, 1);
            toolbar.SetColumnSpan(hoverGroup, 2);

            _search = new CueTextBox
            {
                Placeholder = PrefixHint(),
                Location = new Point(20, 190),
                Width = 1020,
                Height = 28,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                Font = new Font("Segoe UI", 10f),
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Color.White
            };
            _search.TextChanged += (s, e) => _list.SetQuery(_search.Text);
            Controls.Add(_search);

            var frame = new Panel
            {
                Location = new Point(20, 226),
                Size = new Size(1020, 404),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom |
                         AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Brand.Line,
                Padding = new Padding(1)
            };
            Controls.Add(frame);

            _list = new LibraryList
            {
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 9.25f)
            };
            _list.SelectionChanged += (s, e) => UpdateStatus();
            _list.ItemActivated += item =>
            {
                _list.SelectItem(item);
                ShowProperties(item);
            };
            _list.ItemMoved += MoveItem;
            _list.ItemCopied += CopyItem;
            _list.SectionMoved += MoveSectionTo;
            _list.ItemDropped += DropItemOnCanvas;
            _list.ItemMenuRequested += ShowItemMenu;
            _list.HoverChanged += ShowName;
            frame.Controls.Add(_list);
            _list.SetDisplay(SettingsStore.Current.LibraryTileSize,
                SettingsStore.Current.LibraryShowNames);

            // Hovering or selecting a battery names it, so a dense icon grid
            // stays readable without turning every caption back on.
            _hoverName = new Label
            {
                Text = "",
                ForeColor = Brand.Ink,
                Font = new Font("Segoe UI Semibold", 10f),
                BackColor = Brand.Paper,
                AutoSize = false,
                Size = new Size(790, 20),
                Location = new Point(20, 632),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                Visible = false
            };
            Controls.Add(_hoverName);

            var properties = BottomButton("属性…", 20, (s, e) => ShowProperties(null));
            properties.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            Controls.Add(properties);

            var update = BottomButton("从所选更新", 120, (s, e) => UpdateFromSelection());
            update.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            Controls.Add(update);

            var save = BottomButton("保存", 852, (s, e) => SaveAndStay());
            save.Size = new Size(86, 30);
            save.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            save.BackColor = Brand.Coral;
            save.ForeColor = Color.White;
            save.FlatStyle = FlatStyle.Flat;
            save.FlatAppearance.BorderSize = 0;
            save.UseVisualStyleBackColor = false;
            Controls.Add(save);

            var close = BottomButton("关闭", 948, (s, e) => Close());
            close.Size = new Size(86, 30);
            close.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            Controls.Add(close);

            KeyDown += OnFormKeyDown;
            UpdateDisplayControls();
            RefreshAll();
        }

        /// <summary>
        /// Search hint that also explains the space prefix, which is easy to
        /// mistake for an empty box.
        /// </summary>
        private static string PrefixHint()
        {
            string prefix = SettingsStore.Current.SectionSearchPrefix ?? "";
            if (string.IsNullOrEmpty(prefix))
                return "按名称、备注或分区搜索收藏…";
            if (prefix.Length == 1 && prefix[0] == ' ')
                return "按名称搜索；空格 + 分区名检索整个分区";
            return "按名称搜索；输入 " + prefix.Trim() + "分区名检索整个分区";
        }

        private static Panel ToolGroup(string title, params Control[] controls)
        {
            int width = 2;
            foreach (var control in controls)
                width += control.Width + control.Margin.Horizontal;
            var panel = new Panel
            {
                Size = new Size(width, 54),
                Margin = new Padding(0, 0, 8, 0),
                BackColor = Brand.Paper
            };
            panel.Controls.Add(new Label
            {
                Text = title,
                Location = new Point(2, 0),
                AutoSize = true,
                ForeColor = Brand.Ink,
                Font = new Font("Segoe UI Semibold", 8.2f)
            });
            var row = new FlowLayoutPanel
            {
                Location = new Point(0, 17),
                Size = new Size(width, 34),
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                BackColor = Brand.Paper,
                Margin = Padding.Empty
            };
            foreach (var control in controls) row.Controls.Add(control);
            panel.Controls.Add(row);
            return panel;
        }

        private Button ToolButton(Bitmap image, string tip, EventHandler handler)
        {
            var button = new Button
            {
                Size = new Size(30, 28),
                Margin = new Padding(0, 0, 2, 0),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                Image = image,
                UseVisualStyleBackColor = false,
                Cursor = Cursors.Hand,
                TabStop = true
            };
            button.FlatAppearance.BorderColor = Brand.Line;
            button.FlatAppearance.BorderSize = 1;
            button.Click += handler;
            _tooltip.SetToolTip(button, tip);
            return button;
        }

        private void UpdateDisplayControls()
        {
            var settings = SettingsStore.Current;
            if (_densityLabel != null)
                _densityLabel.Text = settings.LibraryTileSize.ToString();
            _syncingSliders = true;
            try
            {
                if (_densitySlider != null)
                {
                    int value = ClampTile(settings.LibraryTileSize);
                    if (_densitySlider.Value != value)
                        _densitySlider.Value = value;
                }
                if (_paletteSizeSlider != null)
                {
                    int value = ClampPaletteSize(settings.TileSize);
                    if (_paletteSizeSlider.Value != value)
                        _paletteSizeSlider.Value = value;
                }
                if (_gapXSlider != null)
                {
                    int value = ClampGap(settings.PaletteGapX);
                    if (_gapXSlider.Value != value) _gapXSlider.Value = value;
                }
                if (_gapYSlider != null)
                {
                    int value = ClampGap(settings.PaletteGapY);
                    if (_gapYSlider.Value != value) _gapYSlider.Value = value;
                }
                if (_hoverSlider != null)
                {
                    int value = ClampHoverZoom(settings.HoverZoom);
                    if (_hoverSlider.Value != value) _hoverSlider.Value = value;
                }
            }
            finally
            {
                _syncingSliders = false;
            }
            if (_paletteSizeLabel != null)
                _paletteSizeLabel.Text = settings.TileSize.ToString();
            if (_gapXLabel != null)
                _gapXLabel.Text = ClampGap(settings.PaletteGapX).ToString();
            if (_gapYLabel != null)
                _gapYLabel.Text = ClampGap(settings.PaletteGapY).ToString();
            if (_hoverLabel != null)
                _hoverLabel.Text = ClampHoverZoom(settings.HoverZoom) + "%";
            if (_namesButton != null)
            {
                _namesButton.BackColor = settings.LibraryShowNames
                    ? Brand.CoralSoft
                    : Color.White;
                _namesButton.FlatAppearance.BorderColor =
                    settings.LibraryShowNames ? Brand.Coral : Brand.Line;
            }
        }

        private void ToggleNames()
        {
            var settings = SettingsStore.Current;
            settings.LibraryShowNames = !settings.LibraryShowNames;
            SettingsStore.Save();
            _list.SetDisplay(settings.LibraryTileSize,
                settings.LibraryShowNames);
            UpdateDisplayControls();
        }

        private void SetDensity(int size)
        {
            var settings = SettingsStore.Current;
            size = ClampTile(size);
            if (size == settings.LibraryTileSize) return;
            settings.LibraryTileSize = size;
            SettingsStore.Save();
            _list.SetDisplay(size, settings.LibraryShowNames);
            UpdateDisplayControls();
        }

        private void ChangePaletteIconSize(int size)
        {
            var settings = SettingsStore.Current;
            size = ClampPaletteSize(size);
            if (size == settings.TileSize) return;
            // PaletteForm.SetIconSize already stores the value and relayouts
            // the open palette. Writing the setting first made its
            // "unchanged" guard fire, so the palette never refreshed.
            PaletteForm.SetIconSize(size);
            UpdateDisplayControls();
        }

        private void SetPaletteGap(bool horizontal, int value)
        {
            var settings = SettingsStore.Current;
            value = ClampGap(value);
            int current = horizontal ? settings.PaletteGapX : settings.PaletteGapY;
            if (value == current)
            {
                UpdateDisplayControls();
                return;
            }
            if (horizontal) settings.PaletteGapX = value;
            else settings.PaletteGapY = value;
            SettingsStore.Save();
            PaletteForm.ApplyLiveSettings();
            UpdateDisplayControls();
        }

        private void SetHoverZoom(int percent)
        {
            var settings = SettingsStore.Current;
            percent = ClampHoverZoom(percent);
            if (percent == settings.HoverZoom)
            {
                UpdateDisplayControls();
                return;
            }
            settings.HoverZoom = percent;
            SettingsStore.Save();
            PaletteForm.RefreshCurrent();
            UpdateDisplayControls();
        }

        internal const int LibraryMinTileSize = 24;

        private static int ClampTile(int value)
        {
            return Math.Max(LibraryMinTileSize, Math.Min(120, value));
        }

        private static int ClampPaletteSize(int value)
        {
            return Math.Max(16, Math.Min(160, value));
        }

        private static int ClampGap(int value)
        {
            return Math.Max(-24, Math.Min(24, value));
        }

        private static int ClampHoverZoom(int value)
        {
            return Math.Max(100, Math.Min(200, value));
        }

        private static Button BottomButton(string text, int x, EventHandler handler)
        {
            var button = new Button
            {
                Text = text,
                Location = new Point(x, 654),
                Size = new Size(94, 30),
                FlatStyle = FlatStyle.System,
                Font = new Font("Segoe UI", 9f)
            };
            button.Click += handler;
            return button;
        }

        private void RefreshAll(ShelfItem selected = null)
        {
            _list.SetDisplay(SettingsStore.Current.LibraryTileSize,
                SettingsStore.Current.LibraryShowNames);
            _list.SetLibrary(_draft, _search.Text);
            if (selected != null) _list.SelectItem(selected);
            UpdateDisplayControls();
            UpdateStatus();
            PaletteForm.RefreshTabsFromLibrary();
        }

        private void UpdateStatus()
        {
            int count = _list.SelectionCount;
            if (count > 0)
            {
                Text = $"QuickShelf · 编辑资料库 — 已选择 {count} 项";
                ShowName(count == 1 ? _list.SelectedItems[0] : null);
                return;
            }
            string section = _list.SelectedSection;
            Text = string.IsNullOrEmpty(section)
                ? "QuickShelf · 编辑资料库"
                : $"QuickShelf · 编辑资料库 — 分区：{section}";
        }

        /// <summary>
        /// Names the battery under the cursor, falling back to the single
        /// selected item so the label also acts as a selection readout.
        /// </summary>
        private void ShowName(ShelfItem item)
        {
            if (_hoverName == null || _hoverName.IsDisposed) return;
            if (item == null && _list.SelectionCount == 1)
                item = _list.SelectedItems[0];

            string text;
            if (item == null)
            {
                text = "";
            }
            else
            {
                text = item.Name ?? "";
                if (item.IsGroup) text += "（收藏组）";
                string section = string.IsNullOrEmpty(item.Section)
                    ? "Favourites"
                    : item.Section;
                text += "   ·   " + section;
                string detail = item.Objects.Count > 0
                    ? item.Objects.Count + " 个电池"
                    : null;
                if (!string.IsNullOrWhiteSpace(detail)) text += "   ·   " + detail;
            }
            _hoverName.Visible = !string.IsNullOrEmpty(text);
            if (!string.Equals(_hoverName.Text, text, StringComparison.Ordinal))
                _hoverName.Text = text;
        }

        private string CurrentSection =>
            _list.SelectedSection ??
            _draft.Sections.FirstOrDefault() ??
            "Favourites";

        private void AddSection()
        {
            string name = Prompt.Text(this, "新建分区", "分区名称", "");
            if (string.IsNullOrWhiteSpace(name)) return;
            name = name.Trim();
            if (_draft.Sections.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                MessageBox.Show(this, "同名分区已存在。", "QuickShelf");
                return;
            }
            _draft.Sections.Add(name);
            RefreshAll();
            _list.SelectSection(name);
        }

        private void RenameSection()
        {
            string oldName = _list.SelectedSection;
            if (string.IsNullOrEmpty(oldName)) return;
            string name = Prompt.Text(this, "重命名分区", "分区名称", oldName);
            if (string.IsNullOrWhiteSpace(name)) return;
            name = name.Trim();
            if (name == oldName) return;
            if (_draft.Sections.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                MessageBox.Show(this, "同名分区已存在。", "QuickShelf");
                return;
            }

            int index = _draft.Sections.IndexOf(oldName);
            _draft.Sections[index] = name;
            foreach (var item in _draft.Items)
                if (string.Equals(item.Section, oldName, StringComparison.OrdinalIgnoreCase))
                    item.Section = name;
            RefreshAll();
            _list.SelectSection(name);
        }

        private void Rename()
        {
            if (_list.SelectionCount == 1)
                RenameItem();
            else if (_list.SelectionCount == 0)
                RenameSection();
            else
                MessageBox.Show(this, "请选择一个收藏或一个分区。", "QuickShelf");
        }

        private void RenameItem()
        {
            var item = _list.SelectedItems.FirstOrDefault();
            if (item == null) return;
            string name = Prompt.Text(this, "重命名收藏", "名称", item.Name);
            if (string.IsNullOrWhiteSpace(name)) return;
            item.Name = name.Trim();
            RefreshAll(item);
        }

        private void DeleteSelected()
        {
            if (_list.SelectionCount > 0)
            {
                DeleteItems();
                return;
            }
            if (!string.IsNullOrEmpty(_list.SelectedSection))
                DeleteSection();
        }

        private void DeleteSection()
        {
            string name = _list.SelectedSection;
            if (string.IsNullOrEmpty(name)) return;
            var items = _draft.InSection(name).ToList();
            if (items.Count > 0)
            {
                var result = MessageBox.Show(this,
                    $"分区「{name}」中有 {items.Count} 个收藏。\n\n" +
                    "是：移动到第一个其它分区\n否：同时删除这些收藏\n取消：不删除",
                    "QuickShelf", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (result == DialogResult.Cancel) return;
                if (result == DialogResult.No)
                {
                    foreach (var item in items) _draft.Items.Remove(item);
                }
                else
                {
                    string fallback = _draft.Sections.FirstOrDefault(s =>
                        !string.Equals(s, name, StringComparison.OrdinalIgnoreCase)) ?? "Favourites";
                    if (!_draft.Sections.Contains(fallback, StringComparer.OrdinalIgnoreCase))
                        _draft.Sections.Add(fallback);
                    foreach (var item in items) item.Section = fallback;
                }
            }
            _draft.Sections.Remove(name);
            RefreshAll();
        }

        private void MoveUpOrSection(int delta)
        {
            if (_list.SelectionCount > 0)
                MoveSelectedItems(delta);
            else
                MoveSection(delta);
        }

        private void MoveSection(int delta)
        {
            string name = _list.SelectedSection;
            if (string.IsNullOrEmpty(name)) return;
            int index = _draft.Sections.IndexOf(name);
            int target = index + delta;
            if (index < 0 || target < 0 || target >= _draft.Sections.Count) return;
            _draft.Sections.RemoveAt(index);
            _draft.Sections.Insert(target, name);
            RefreshAll();
            _list.SelectSection(name);
        }

        private void MoveSectionTo(string name, int index)
        {
            if (string.IsNullOrEmpty(name)) return;
            int from = _draft.Sections.IndexOf(name);
            if (from < 0) return;
            // index is an insertion point: 0..Count, where Count means "after
            // the last section".
            index = Math.Max(0, Math.Min(_draft.Sections.Count, index));
            if (index == from || index == from + 1) return;
            _draft.Sections.RemoveAt(from);
            if (index > from) index--;
            _draft.Sections.Insert(Math.Max(0, Math.Min(index,
                _draft.Sections.Count)), name);
            RefreshAll();
            _list.SelectSection(name);
        }

        /// <summary>
        /// Tile dragged out of the editor and released over the Grasshopper
        /// canvas: insert it right there.
        /// </summary>
        private void DropItemOnCanvas(ShelfItem item, Point screenPoint)
        {
            if (item == null) return;
            var canvas = Instances.ActiveCanvas;
            if (canvas == null || canvas.Document == null) return;

            Point client = canvas.PointToClient(screenPoint);
            if (!canvas.ClientRectangle.Contains(client)) return;
            PointF point;
            try
            {
                point = canvas.Viewport.UnprojectPoint(
                    new PointF(client.X, client.Y));
            }
            catch
            {
                point = canvas.CursorCanvasPosition;
            }

            try { LibraryStore.Save(_draft); } catch { }
            _saved = true;
            Commands.InsertItem(item, canvas, point, null, false);
        }

        private void MoveSelectedItems(int delta)
        {
            var selected = _list.SelectedItems.ToList();
            if (selected.Count == 0) return;
            if (delta < 0)
            {
                foreach (var item in selected)
                {
                    var siblings = _draft.InSection(SectionOf(item)).ToList();
                    int index = siblings.IndexOf(item);
                    if (index <= 0) continue;
                    var other = siblings[index - 1];
                    if (selected.Contains(other)) continue;
                    SwapItems(item, other);
                }
            }
            else
            {
                foreach (var item in Enumerable.Reverse(selected))
                {
                    var siblings = _draft.InSection(SectionOf(item)).ToList();
                    int index = siblings.IndexOf(item);
                    if (index < 0 || index >= siblings.Count - 1) continue;
                    var other = siblings[index + 1];
                    if (selected.Contains(other)) continue;
                    SwapItems(item, other);
                }
            }
            RefreshAll();
        }

        private void SwapItems(ShelfItem first, ShelfItem second)
        {
            int a = _draft.Items.IndexOf(first);
            int b = _draft.Items.IndexOf(second);
            if (a < 0 || b < 0) return;
            _draft.Items[a] = second;
            _draft.Items[b] = first;
        }

        private void MoveToSection()
        {
            var selected = _list.SelectedItems.ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show(this, "请先选择要移动的收藏。", "QuickShelf");
                return;
            }
            string section = Prompt.Section(this, _draft, SectionOf(selected[0]));
            if (string.IsNullOrWhiteSpace(section)) return;
            section = section.Trim();
            if (!_draft.Sections.Contains(section, StringComparer.OrdinalIgnoreCase))
                _draft.Sections.Add(section);
            foreach (var item in selected) item.Section = section;
            RefreshAll(selected[0]);
        }

        private void DeleteItems()
        {
            var selected = _list.SelectedItems.ToList();
            if (selected.Count == 0) return;
            if (MessageBox.Show(this, $"删除 {selected.Count} 个收藏？", "QuickShelf",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            foreach (var item in selected) _draft.Items.Remove(item);
            RefreshAll();
        }

        private void RemoveDuplicates()
        {
            var result = LibraryMaintenance.RemoveDuplicates(_draft);
            if (result.Removed == 0)
            {
                Host.Toast("没有发现重复收藏。");
                return;
            }

            RefreshAll();
            Host.Toast("已删除 " + result.Removed +
                " 条重复收藏，全资料库保留第一条。");
        }

        private void AddSelection()
        {
            var canvas = Instances.ActiveCanvas;
            var selection = canvas?.Document?.SelectedObjects();
            if (selection == null || selection.Count == 0)
            {
                MessageBox.Show(this, "请先在 Grasshopper 画布上选择组件。", "QuickShelf");
                return;
            }

            CaptureForm.ShowFor(selection, this, false, item =>
            {
                if (item == null)
                {
                    MessageBox.Show(this, "所选内容不包含可保存的组件。", "QuickShelf");
                    return;
                }
                item.Name = ShelfLibrary.UniqueName(_draft.Items, item.Name);
                if (!_draft.Sections.Contains(item.Section, StringComparer.OrdinalIgnoreCase))
                    _draft.Sections.Add(item.Section);
                _draft.Items.Add(item);
                RefreshAll(item);
            });
        }

        /// <summary>
        /// "Save as group": one library entry that holds the whole selection
        /// plus its internal wiring, without asking for a per-part icon split.
        /// </summary>
        private void AddSelectionGroup()
        {
            var selection = Instances.ActiveCanvas?.Document?.SelectedObjects();
            if (selection == null || selection.Count == 0)
            {
                MessageBox.Show(this,
                    "请先在 Grasshopper 画布上选择要保存为收藏组的电池。",
                    "QuickShelf");
                return;
            }

            CaptureForm.ShowFor(selection, this, true, item =>
            {
                if (item == null || item.Objects.Count == 0)
                {
                    MessageBox.Show(this, "所选内容不包含可保存的组件。",
                        "QuickShelf");
                    return;
                }
                item.Name = ShelfLibrary.UniqueName(_draft.Items, item.Name);
                if (!_draft.Sections.Contains(item.Section,
                        StringComparer.OrdinalIgnoreCase))
                    _draft.Sections.Add(item.Section);
                _draft.Items.Add(item);
                RefreshAll(item);
                Host.Toast("已保存收藏组「" + item.Name + "」，共 " +
                           item.Objects.Count + " 个组件。");
            });
        }

        private void BatchAddSelection()
        {
            var selection = Instances.ActiveCanvas?.Document?.SelectedObjects();
            if (selection == null || selection.Count == 0)
            {
                MessageBox.Show(this,
                    "请先在 Grasshopper 画布上选择要拾取的电池。",
                    "QuickShelf");
                return;
            }

            using (var form = new BatchCaptureForm(selection, _draft))
            {
                if (form.ShowDialog(this) != DialogResult.OK) return;
                var saved = BatchCapture.Capture(_draft, form.Entries,
                    form.DestinationSection, form.KeepSettings);
                if (saved.Count == 0)
                {
                    MessageBox.Show(this, "所选内容不包含可保存的电池。",
                        "QuickShelf");
                    return;
                }
                RefreshAll(saved[saved.Count - 1]);
                Host.Toast("已拾取 " + saved.Count + " 个独立收藏。");
            }
        }

        private void AddComponent()
        {
            using (var picker = new ComponentPickerForm())
            {
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                var proxies = picker.SelectedProxies;
                if (proxies.Count == 0) return;
                string section = CurrentSection;
                if (!_draft.Sections.Contains(section,
                        StringComparer.OrdinalIgnoreCase))
                    _draft.Sections.Add(section);

                int added = 0;
                string lastError = null;
                ShelfItem last = null;
                foreach (var proxy in proxies)
                {
                    try
                    {
                        var obj = proxy.CreateInstance();
                        if (obj == null)
                            throw new InvalidOperationException("无法创建电池。");
                        if (obj.Attributes == null) obj.CreateAttributes();
                        var item = Recipe.Capture(
                            proxy.Desc?.Name ?? "Favourite", section,
                            new[] { obj }, true);
                        if (item == null || item.Objects.Count == 0)
                            throw new InvalidOperationException("无法读取电池。");
                        item.Name = ShelfLibrary.UniqueName(_draft.Items,
                            item.Name);
                        _draft.Items.Add(item);
                        last = item;
                        added++;
                    }
                    catch (Exception ex)
                    {
                        lastError = ex.Message;
                    }
                }

                if (added > 0) RefreshAll(last);
                if (lastError != null)
                {
                    MessageBox.Show(this,
                        "已添加 " + added + " 个电池。" +
                        (string.IsNullOrEmpty(lastError)
                            ? ""
                            : "\n最后一个失败原因：" + lastError),
                        "QuickShelf", MessageBoxButtons.OK,
                        added > 0
                            ? MessageBoxIcon.Information
                            : MessageBoxIcon.Error);
                }
            }
        }

        private void OpenConfiguration()
        {
            using (var form = new ConfigurationForm(_draft,
                       SettingsStore.Current))
            {
                if (form.ShowDialog(this) != DialogResult.OK ||
                    form.ImportedBundle == null)
                    return;

                string backup = ConfigurationBundle.BackUpCurrent();
                var bundle = form.ImportedBundle;
                SettingsStore.Replace(bundle.Settings);
                _draft = bundle.Library;
                LibraryStore.Save(_draft);
                _saved = true;
                RefreshAll();
                Host.RefreshMenu();
                Commands.InvalidateActiveCanvas();
                Host.Toast("完整配置已导入。" +
                    (string.IsNullOrEmpty(backup)
                        ? ""
                        : " 原配置已备份到 " + backup));
            }
        }

        private void ShowProperties(ShelfItem item)
        {
            item = item ?? _list.SelectedItems.FirstOrDefault();
            if (item == null)
            {
                if (!string.IsNullOrEmpty(_list.SelectedSection))
                    RenameSection();
                else
                    MessageBox.Show(this, "请先选择一个收藏。", "QuickShelf");
                return;
            }
            if (_list.SelectionCount > 1 && _list.SelectedItems.Contains(item))
            {
                MessageBox.Show(this, "一次只能编辑一个收藏的属性。", "QuickShelf");
                return;
            }

            ItemPropertiesForm.ShowFor(item, _draft, saved =>
            {
                if (!_draft.Sections.Contains(saved.Section,
                        StringComparer.OrdinalIgnoreCase))
                    _draft.Sections.Add(saved.Section);
                // The draft now differs from disk again, so closing the
                // editor has to write it out.
                _saved = false;
                RefreshAll(saved);
            });
        }

        private void UpdateFromSelection()
        {
            var item = _list.SelectedItems.FirstOrDefault();
            if (item == null || _list.SelectionCount != 1)
            {
                MessageBox.Show(this, "请选择一个收藏，再在画布上选择要替换成的组件。", "QuickShelf");
                return;
            }
            var selection = Instances.ActiveCanvas?.Document?.SelectedObjects();
            if (selection == null || selection.Count == 0)
            {
                MessageBox.Show(this, "请先在 Grasshopper 画布上选择组件。", "QuickShelf");
                return;
            }

            var updated = Recipe.Capture(item.Name, item.Section, selection, true);
            if (updated == null || updated.Objects.Count == 0)
            {
                MessageBox.Show(this, "所选内容不包含可保存的组件。", "QuickShelf");
                return;
            }
            item.Objects = updated.Objects;
            item.Wires = updated.Wires;
            item.Icon = updated.Icon;
            item.PortIndex = updated.PortIndex;
            item.IsInput = updated.IsInput;
            item.ClearPreferredPorts();
            item.Used = DateTime.Now;
            RefreshAll(item);
        }

        private void ShowOperations(Control anchor)
        {
            var menu = new ContextMenuStrip { Font = Font };
            int count = _list.SelectionCount;
            menu.Items.Add(MenuItem("属性…", count == 1, () => ShowProperties(null)));
            menu.Items.Add(MenuItem("从所选更新", count == 1, UpdateFromSelection));
            menu.Items.Add(MenuItem("重命名", count == 1, RenameItem));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(MenuItem("移动到…", count > 0, MoveToSection));
            menu.Items.Add(MenuItem("上移", count > 0, () => MoveSelectedItems(-1)));
            menu.Items.Add(MenuItem("下移", count > 0, () => MoveSelectedItems(1)));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(MenuItem("删除重复收藏", true, RemoveDuplicates));
            menu.Items.Add(MenuItem("删除", count > 0, DeleteItems));
            menu.Show(anchor, new Point(0, anchor.Height));
        }

        private void ShowItemMenu(ShelfItem item, Point screen)
        {
            if (!_list.SelectedItems.Contains(item) || _list.SelectionCount > 1)
                _list.SelectItem(item);
            var menu = new ContextMenuStrip { Font = Font };
            menu.Items.Add(MenuItem("属性…", true, () => ShowProperties(item)));
            menu.Items.Add(MenuItem("从所选更新", true, UpdateFromSelection));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(MenuItem("移动到…", true, MoveToSection));
            menu.Items.Add(MenuItem("上移", true, () => MoveSelectedItems(-1)));
            menu.Items.Add(MenuItem("下移", true, () => MoveSelectedItems(1)));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(MenuItem("删除重复收藏", true, RemoveDuplicates));
            menu.Items.Add(MenuItem("删除", true, DeleteItems));
            menu.Show(screen);
        }

        private static ToolStripMenuItem MenuItem(string text, bool enabled, Action action)
        {
            var item = new ToolStripMenuItem(text) { Enabled = enabled };
            item.Click += (s, e) => action();
            return item;
        }

        private void MoveItem(ShelfItem item, string section, int index)
        {
            if (item == null) return;
            string oldSection = SectionOf(item);
            section = string.IsNullOrEmpty(section) ? "Favourites" : section;
            var before = _draft.InSection(oldSection).ToList();
            int oldIndex = before.IndexOf(item);
            if (string.Equals(oldSection, section, StringComparison.OrdinalIgnoreCase))
            {
                if (index > oldIndex) index--;
                if (index == oldIndex) return;
            }

            _draft.Items.Remove(item);
            item.Section = section;
            if (!_draft.Sections.Contains(section, StringComparer.OrdinalIgnoreCase))
                _draft.Sections.Add(section);

            var after = _draft.InSection(section).ToList();
            int insertAt;
            if (index >= 0 && index < after.Count)
                insertAt = _draft.Items.IndexOf(after[index]);
            else if (after.Count > 0)
                insertAt = _draft.Items.IndexOf(after[after.Count - 1]) + 1;
            else
                insertAt = _draft.Items.Count;
            _draft.Items.Insert(Math.Max(0, Math.Min(insertAt, _draft.Items.Count)), item);
            RefreshAll(item);
        }

        private void CopyItem(ShelfItem item, string section, int index)
        {
            if (item == null) return;
            section = string.IsNullOrEmpty(section) ? "Favourites" : section;
            var copy = LibraryStore.CloneItem(item);
            copy.Id = Guid.NewGuid().ToString("N");
            copy.Name = ShelfLibrary.UniqueName(_draft.Items, copy.Name);
            copy.Section = section;
            if (!_draft.Sections.Contains(section, StringComparer.OrdinalIgnoreCase))
                _draft.Sections.Add(section);
            var after = _draft.InSection(section).ToList();
            int insertAt;
            if (index >= 0 && index < after.Count)
                insertAt = _draft.Items.IndexOf(after[index]);
            else if (after.Count > 0)
                insertAt = _draft.Items.IndexOf(after[after.Count - 1]) + 1;
            else insertAt = _draft.Items.Count;
            _draft.Items.Insert(Math.Max(0, Math.Min(insertAt, _draft.Items.Count)), copy);
            RefreshAll(copy);
        }

        private void ImportLibrary()
        {
            using (var dialog = new OpenFileDialog
            {
                Title = "导入 QuickShelf 资料库",
                Filter = "QuickShelf library (*.json)|*.json|All files (*.*)|*.*"
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var imported = LibraryStore.ImportJson(File.ReadAllText(dialog.FileName));
                    var result = MessageBox.Show(this,
                        "是：合并到当前库\n否：替换当前库",
                        "导入方式", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                    if (result == DialogResult.Cancel) return;

                    if (result == DialogResult.No)
                    {
                        _draft = imported;
                    }
                    else
                    {
                        foreach (var section in imported.Sections)
                            if (!_draft.Sections.Contains(section, StringComparer.OrdinalIgnoreCase))
                                _draft.Sections.Add(section);
                        foreach (var item in imported.Items)
                        {
                            item.Name = ShelfLibrary.UniqueName(_draft.Items, item.Name);
                            _draft.Items.Add(item);
                        }
                    }
                    RefreshAll();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "导入失败：" + ex.Message, "QuickShelf",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void ExportLibrary()
        {
            using (var dialog = new SaveFileDialog
            {
                Title = "导出 QuickShelf 资料库",
                Filter = "QuickShelf library (*.json)|*.json",
                FileName = "quickshelf-library.json"
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(dialog.FileName, LibraryStore.ExportJson(_draft));
                    Host.Toast("已导出到 " + dialog.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "导出失败：" + ex.Message, "QuickShelf",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void SaveAndStay()
        {
            LibraryStore.Save(_draft);
            _saved = true;
            Commands.InvalidateActiveCanvas();
            Host.Toast("资料库已保存。");
        }

        private void OnFormKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F2)
            {
                Rename();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Delete && !_search.Focused)
            {
                DeleteSelected();
                e.Handled = true;
            }
            else if (e.Alt && e.KeyCode == Keys.Up)
            {
                MoveSection(-1);
                e.Handled = true;
            }
            else if (e.Alt && e.KeyCode == Keys.Down)
            {
                MoveSection(1);
                e.Handled = true;
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Never leave a pick armed (and its topmost hint) behind a closed
            // editor.
            try { CanvasHook.CancelPortPick(); } catch { }
            // Closing never nags: pending edits are written quietly so the
            // library always matches what the user last saw.
            if (!_saved && e.CloseReason == CloseReason.UserClosing)
            {
                try { LibraryStore.Save(_draft); } catch { }
                _saved = true;
            }
            base.OnFormClosing(e);
        }

        private static string SectionOf(ShelfItem item)
        {
            return string.IsNullOrEmpty(item?.Section) ? "Favourites" : item.Section;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _tooltip.Dispose();
            base.Dispose(disposing);
        }

        private sealed class CueTextBox : TextBox
        {
            private const int EmSetCueBanner = 0x1501;

            [DllImport("user32.dll", CharSet = CharSet.Unicode)]
            private static extern IntPtr SendMessage(IntPtr hWnd, int msg,
                IntPtr wParam, string lParam);

            public string Placeholder { get; set; } = "";

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                if (!string.IsNullOrEmpty(Placeholder))
                    SendMessage(Handle, EmSetCueBanner, (IntPtr)1, Placeholder);
            }
        }
    }
}
