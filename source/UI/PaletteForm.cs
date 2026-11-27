using System;
using System.Drawing;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Grasshopper.GUI.Canvas;
using Grasshopper.Kernel;

namespace QuickShelf
{
    public sealed class PaletteForm : Form
    {
        private static PaletteForm _current;

        private readonly GH_Canvas _canvas;
        private readonly IGH_Param _source;
        private readonly bool _fromInput;
        private readonly PointF _canvasPoint;
        private readonly SearchBox _search;
        private readonly Panel _tabHost;
        private readonly List<string> _visibleTabs = new List<string>();
        private string _selectedTab;
        private readonly ShelfGrid _grid;
        private readonly Label _hint;
        private Panel _header;
        private Panel _searchHost;
        private Panel _grip;
        private DateTime _shownAt;
        private bool _closing;
        private ShelfItem _hovered;
        private int _resultCount;
        private Point _resizeOrigin;
        private Size _resizeBase;
        private bool _resizing;
        private bool _modalOpen;
        public static bool IsOpen => _current != null && !_current.IsDisposed;

        /// <summary>
        /// True while the mouse pointer sits inside the live palette's
        /// window. The search-box toggle shortcut only responds while the
        /// pointer is over the palette, so typing elsewhere is never stolen.
        /// </summary>
        public static bool MouseOver
        {
            get
            {
                if (_current == null || _current.IsDisposed) return false;
                try
                {
                    return _current.Bounds.Contains(Cursor.Position);
                }
                catch
                {
                    return false;
                }
            }
        }

        private PaletteForm(GH_Canvas canvas, IGH_Param source, bool fromInput,
            Point screen, PointF canvasPoint)
        {
            _canvas = canvas;
            _source = source;
            _fromInput = fromInput;
            _canvasPoint = canvasPoint;

            var settings = SettingsStore.Current;
            string prefix = settings.SectionSearchPrefix ?? "";
            bool spacePrefix = prefix.Length == 1 && prefix[0] == ' ';
            Text = "QuickShelf";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            BackColor = Brand.Paper;
            ShowInTaskbar = false;
            // The live palette must also stay above the topmost library while
            // icon size and spacing are being tuned.
            TopMost = true;
            KeyPreview = true;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9.75f, FontStyle.Regular, GraphicsUnit.Point);

            int width = Math.Max(280, settings.PaletteWidth);
            int height = Math.Max(220, settings.PaletteHeight);
            var screenRect = Screen.FromPoint(screen).WorkingArea;
            width = Math.Min(width, screenRect.Width - 40);
            height = Math.Min(height, screenRect.Height - 40);
            Size = new Size(width, height);

            Location = PlaceNearCursor(screen, Size, screenRect);

            bool tabsEnabled = settings.AutoPaletteSectionTabs;
            if (tabsEnabled)
            {
                var library = LibraryStore.Library;
                _visibleTabs.AddRange(library.Sections.Where(s =>
                    !string.IsNullOrEmpty(s)));
                _selectedTab = settings.PaletteSection;
                if (source != null)
                {
                    var guessed = PortKinds.FindSectionFor(library,
                        PortKinds.KindOf(source));
                    if (guessed != null &&
                        _visibleTabs.Contains(guessed, StringComparer.OrdinalIgnoreCase))
                        _selectedTab = guessed;
                }
                if (_selectedTab == null ||
                    !_visibleTabs.Contains(_selectedTab, StringComparer.OrdinalIgnoreCase))
                {
                    _selectedTab = library.Items.Select(SectionOf).FirstOrDefault() ??
                                   _visibleTabs.FirstOrDefault();
                }
            }

            int clientWidth = width;
            _header = new Panel
            {
                Dock = DockStyle.None,
                Location = new Point(0, 0),
                Size = new Size(clientWidth, 34),
                BackColor = Brand.Paper,
                Padding = Padding.Empty
            };
            _header.MouseDown += DragHeader;
            _header.MouseMove += DragHeaderMove;

            _tabHost = new Panel
            {
                Dock = DockStyle.None,
                Location = new Point(0, 0),
                Size = new Size(clientWidth, 26),
                Height = 26,
                BackColor = Brand.Paper,
                Visible = tabsEnabled
            };

            _searchHost = new Panel
            {
                Location = new Point(14, 4),
                Size = new Size(Math.Max(80, clientWidth - 14 - 38), 26),
                BackColor = Color.White
            };
            _searchHost.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var pen = new Pen(Brand.Line))
                    e.Graphics.DrawRectangle(pen, 0, 0,
                        _searchHost.Width - 1, _searchHost.Height - 1);
                using (var pen = new Pen(Brand.Grey, 1.4f))
                {
                    e.Graphics.DrawEllipse(pen, 7, 7, 8, 8);
                    e.Graphics.DrawLine(pen, 14, 14, 17, 18);
                }
            };
            _header.Controls.Add(_searchHost);

            _search = new SearchBox
            {
                Location = new Point(27, 4),
                Width = Math.Max(40, _searchHost.Width - 33),
                BorderStyle = BorderStyle.None,
                BackColor = Color.White,
                ForeColor = Brand.Ink,
                Font = new Font("Segoe UI", 11f),
                Placeholder = string.IsNullOrEmpty(prefix)
                    ? "搜索组件、配方或分组…"
                    : spacePrefix
                        ? "搜索组件；空格 + 分区名检索整个分区"
                        : "搜索组件；输入 " + prefix.Trim() +
                          "分区名检索整个分区"
            };
            _search.TextChanged += (s, e) => ApplyFilter();
            _search.KeyDown += OnSearchKeyDown;
            _searchHost.Controls.Add(_search);

            bool searchVisible = settings.ShowPaletteSearch;
            _searchHost.Visible = searchVisible;
            _search.Visible = searchVisible;
            _header.Visible = searchVisible;


            _hint = new Label
            {
                Dock = DockStyle.None,
                Height = 22,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(14, 0, 18, 2),
                ForeColor = Brand.Grey,
                BackColor = Brand.Paper,
                Font = new Font("Segoe UI", 8f),
                Text = "单击插入并连线   右键更多选项   Enter 插入   Esc 关闭"
            };

            _grip = new Panel
            {
                Size = new Size(14, 14),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
                Location = new Point(width - 16, height - 16),
                BackColor = Brand.Paper,
                Cursor = Cursors.SizeNWSE,
                TabStop = false
            };
            _grip.Paint += (s, e) =>
            {
                using (var pen = new Pen(Color.FromArgb(130, Brand.Grey), 1.2f))
                {
                    for (int i = 0; i < 3; i++)
                    {
                        int o = 3 + i * 4;
                        e.Graphics.DrawLine(pen, _grip.Width - o, _grip.Height - 2,
                            _grip.Width - 2, _grip.Height - o);
                    }
                }
            };
            _grip.MouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                _resizing = true;
                _resizeOrigin = Cursor.Position;
                _resizeBase = Size;
                _grip.Capture = true;
            };
            _grip.MouseMove += (s, e) =>
            {
                if (!_resizing) return;
                var screen = Screen.FromControl(this).WorkingArea;
                int w = Math.Max(280, _resizeBase.Width + Cursor.Position.X - _resizeOrigin.X);
                int h = Math.Max(220, _resizeBase.Height + Cursor.Position.Y - _resizeOrigin.Y);
                w = Math.Min(w, screen.Width - 16);
                h = Math.Min(h, screen.Height - 16);
                Size = new Size(w, h);
                _grid.Relayout();
            };
            _grip.MouseUp += (s, e) =>
            {
                if (!_resizing) return;
                _resizing = false;
                _grip.Capture = false;
                var settings = SettingsStore.Current;
                settings.PaletteWidth = Width;
                settings.PaletteHeight = Height;
                SettingsStore.Save();
                _grid.Relayout();
            };

            Resize += (s, e) => LayoutHeader();

            _grid = new ShelfGrid
            {
                Dock = DockStyle.None,
                BackColor = Brand.Paper
            };
            _grid.ItemActivated += InsertItem;
            _grid.ItemMenuRequested += ShowItemMenu;
            _grid.BlankAreaMenuRequested += BatchCaptureSelection;
            _grid.SectionMenuRequested += ShowSectionMenu;
            _grid.ItemMoved += MoveItem;
            _grid.ItemCopied += CopyItem;
            _grid.HoverItemChanged += item =>
            {
                _hovered = item;
                UpdateHint();
            };

            Controls.Add(_grid);
            Controls.Add(_hint);
            Controls.Add(_header);
            Controls.Add(_tabHost);
            Controls.Add(_grip);
            if (tabsEnabled) BuildTabs();
            _grip.BringToFront();
            LayoutBody();

            // Blank space in the grid drags the whole palette, keeping the
            // window movable while the header is fully hidden. Pressing a
            // tile still inserts or reorders instead of moving the window.
            _grid.MouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                if (_grid.IsOverItem(e.Location)) return;
                _drag = e.Location;
                _grid.Capture = true;
            };
            _grid.MouseMove += (s, e) =>
            {
                if (e.Button != MouseButtons.Left || _drag == Point.Empty) return;
                Location = new Point(Location.X + e.X - _drag.X,
                    Location.Y + e.Y - _drag.Y);
            };
            _grid.MouseUp += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                _drag = Point.Empty;
                _grid.Capture = false;
            };

            KeyDown += OnFormKeyDown;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ClassStyle |= 0x20000;
                return cp;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _shownAt = DateTime.UtcNow;
            LayoutBody();
            ApplyFilter();
            FocusTarget();
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (_modalOpen) return;
            // Keep the palette on screen while the modeless settings window
            // or the library editor is open, otherwise the user could never
            // watch the icon size change live.
            if (ControlPanelForm.IsOpen || LibraryForm.IsOpen) return;
            if ((DateTime.UtcNow - _shownAt).TotalMilliseconds < 350) return;
            if (!ContainsFocus) Close();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Brand.Line))
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        public static void ShowFor(GH_Canvas canvas, IGH_Param source, bool fromInput,
            Point screen, PointF canvasPoint)
        {
            if (canvas == null) return;
            CloseCurrent();

            var form = new PaletteForm(canvas, source, fromInput, screen, canvasPoint);
            _current = form;
            form.FormClosed += (s, e) =>
            {
                if (_current == form) _current = null;
            };

            var owner = canvas.FindForm();
            if (owner != null && owner != form) form.Show(owner);
            else form.Show();
            form.Activate();
            form.FocusTarget();
        }

        private void FocusTarget()
        {
            if (_searchHost != null && _searchHost.Visible &&
                !_searchHost.IsDisposed)
                _search.Focus();
            else
                _grid.Focus();
        }

        public static void OpenBrowse(GH_Canvas canvas)
        {
            if (canvas == null || canvas.Document == null) return;

            Point control;
            PointF canvasPoint;
            if (!TryResolveBrowseAnchor(canvas, out control, out canvasPoint))
            {
                var middle = canvas.Viewport.ControlMidPoint;
                control = new Point((int)Math.Round(middle.X),
                    (int)Math.Round(middle.Y));
                canvasPoint = canvas.Viewport.MidPoint;
            }

            ShowFor(canvas, null, false, canvas.PointToScreen(control), canvasPoint);
        }

        private void BuildTabs()
        {
            _tabHost.Controls.Clear();
            if (_visibleTabs.Count == 0)
            {
                _tabHost.Visible = false;
                return;
            }
            int x = 6;
            foreach (var section in _visibleTabs)
            {
                var button = new Button
                {
                    Text = section,
                    Tag = section,
                    Location = new Point(x, 2),
                    Size = new Size(Math.Min(120,
                        Math.Max(52, TextRenderer.MeasureText(section, Font).Width + 16)), 22),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = string.Equals(section, _selectedTab,
                        StringComparison.OrdinalIgnoreCase)
                            ? Brand.CoralSoft : Brand.Paper,
                    ForeColor = Brand.Ink,
                    Enabled = true,
                    Cursor = Cursors.Hand
                };
                button.FlatAppearance.BorderColor = Brand.Line;
                button.MouseDown += (s, e) =>
                {
                    if (e.Button != MouseButtons.Right) return;
                    EditTab(section);
                };
                button.Click += (s, e) =>
                {
                    _selectedTab = section;
                    SettingsStore.Current.PaletteSection = section;
                    SettingsStore.Save();
                    if (_search.Text.Length > 0) _search.Text = "";
                    BuildTabs();
                    ApplyFilter();
                };
                _tabHost.Controls.Add(button);
                x += button.Width + 4;
            }
            var add = new Button
            {
                Text = "＋",
                Location = new Point(x, 2),
                Size = new Size(26, 22),
                FlatStyle = FlatStyle.Flat,
                BackColor = Brand.Paper,
                ForeColor = Brand.Ink,
                Cursor = Cursors.Hand
            };
            add.FlatAppearance.BorderColor = Brand.Line;
            add.Click += (s, e) => AddTab();
            _tabHost.Controls.Add(add);
            _tabHost.Visible = true;
            LayoutBody();
        }

        private void EditTab(string section)
        {
            var library = LibraryStore.Library;
            var items = library.Items.Where(i => i != null &&
                string.Equals(SectionOf(i), section, StringComparison.OrdinalIgnoreCase)).ToList();
            using (var editor = new TabEditorForm(section, items))
            {
                if (editor.ShowDialog(this) != DialogResult.OK) return;
                var result = editor.Result;
                string newName = editor.SectionName;
                if (string.IsNullOrWhiteSpace(newName)) newName = section;
                bool renamed = !string.Equals(newName, section, StringComparison.OrdinalIgnoreCase);
                var old = library.Items.Where(i => i != null &&
                    string.Equals(SectionOf(i), section, StringComparison.OrdinalIgnoreCase)).ToList();
                int insertAt = old.Count > 0 ? library.Items.IndexOf(old[0]) : library.Items.Count;
                foreach (var item in old) library.Items.Remove(item);
                for (int i = 0; i < result.Count; i++)
                {
                    result[i].Section = newName;
                    library.Items.Insert(insertAt + i, result[i]);
                }
                if (renamed)
                {
                    int at = library.Sections.IndexOf(section);
                    if (at >= 0) library.Sections[at] = newName;
                    else if (!library.Sections.Contains(newName, StringComparer.OrdinalIgnoreCase))
                        library.Sections.Add(newName);
                    if (string.Equals(SettingsStore.Current.PaletteSection, section,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        SettingsStore.Current.PaletteSection = newName;
                        SettingsStore.Save();
                    }
                }
                LibraryStore.Save(library);
                int tabIndex = _visibleTabs.IndexOf(section);
                if (tabIndex >= 0) _visibleTabs[tabIndex] = newName;
                _selectedTab = newName;
                LibraryForm.RefreshCurrent(true);
                BuildTabs();
                ApplyFilter();
                Host.Toast("已保存页签「" + newName + "」的编辑。");
            }
        }

        private void AddTab()
        {
            var library = LibraryStore.Library;
            string name = Prompt.Section(this, library, _selectedTab);
            if (string.IsNullOrWhiteSpace(name)) return;
            if (!library.Sections.Contains(name, StringComparer.OrdinalIgnoreCase))
                library.Sections.Add(name);
            LibraryStore.Save(library);
            SettingsStore.Current.PaletteSection = name;
            SettingsStore.Save();
            _selectedTab = name;
            if (!_visibleTabs.Contains(name, StringComparer.OrdinalIgnoreCase))
                _visibleTabs.Add(name);
            BuildTabs();
            ApplyFilter();
            LibraryForm.RefreshCurrent(true);
            Host.Toast("已新增分区「" + name + "」。");
        }

        internal static bool TryResolveBrowseAnchor(GH_Canvas canvas,
            out Point control, out PointF canvasPoint)
        {
            control = Point.Empty;
            canvasPoint = PointF.Empty;
            if (canvas == null || canvas.Viewport == null) return false;

            if (!CanvasHook.TryGetLastPointer(canvas, out control))
            {
                control = canvas.CursorControlPosition;
                if (!canvas.ClientRectangle.Contains(control)) return false;
            }

            try
            {
                canvasPoint = canvas.Viewport.UnprojectPoint(
                    new PointF(control.X, control.Y));
            }
            catch
            {
                canvasPoint = canvas.CursorCanvasPosition;
            }
            return true;
        }

        internal static Point PlaceNearCursor(Point cursorScreen, Size size,
            Rectangle workingArea)
        {
            // The mouse is always the palette's top-left corner. Only clamp so
            // the window stays on screen; never flip it above or left of the
            // cursor, which made the panel jump around near screen edges.
            int left = cursorScreen.X;
            int top = cursorScreen.Y;

            left = Math.Max(workingArea.Left,
                Math.Min(left, workingArea.Right - size.Width));
            top = Math.Max(workingArea.Top,
                Math.Min(top, workingArea.Bottom - size.Height));
            return new Point(left, top);
        }

        public static void CloseCurrent()
        {
            if (_current == null) return;
            try
            {
                _current._closing = true;
                _current.Close();
            }
            catch
            {
            }
            _current = null;
        }

        private void ApplyFilter()
        {
            var library = LibraryStore.Library;
            string query = _search.Text;
            string sectionPrefix = SettingsStore.Current.SectionSearchPrefix;
            var items = library.Items.Where(i => i != null &&
                (_visibleTabs.Count == 0 || string.Equals(SectionOf(i), _selectedTab,
                    StringComparison.OrdinalIgnoreCase)) &&
                i.Matches(query, sectionPrefix)).ToList();
            _grid.ReorderEnabled = query.Length == 0;
            if (_visibleTabs.Count > 0) _grid.ReorderEnabled = false;
            var sections = _visibleTabs.Count > 0
                ? new List<string> { _selectedTab }
                : library.Sections.ToList();
            _grid.SetItems(items, sections);
            _resultCount = items.Count;
            _hovered = null;
            UpdateHint();
        }

        private static string SectionOf(ShelfItem item)
        {
            return string.IsNullOrEmpty(item?.Section)
                ? "Favourites"
                : item.Section;
        }

        /// <summary>
        /// Flips the palette search box on or off. Called by the control
        /// panel and by the scoped shortcut, which only fires while the
        /// mouse hovers the palette. Hiding the box clears any filter so a
        /// stale query cannot silently hide everything afterwards.
        /// </summary>
        public static void ToggleSearchBox()
        {
            var settings = SettingsStore.Current;
            settings.ShowPaletteSearch = !settings.ShowPaletteSearch;
            SettingsStore.Save();
            if (_current != null && !_current.IsDisposed)
            {
                _current.LayoutHeader();
                if (_current._searchHost.Visible)
                    _current._search.Focus();
                else
                    _current._grid.Focus();
            }
            Host.Toast(settings.ShowPaletteSearch
                ? "收藏栏搜索框已打开。"
                : "收藏栏搜索框已关闭。");
        }

        private void UpdateHint()
        {
            bool searching = _search.Text.Length > 0;
            if (!_grid.NamesVisible && _hovered != null)
            {
                _hint.Text = _hovered.Name +
                             "   ·   单击插入并连线   Esc 关闭";
                return;
            }
            _hint.Text = searching
                ? $"{_resultCount} 个结果   Enter 插入第一个   Esc 关闭"
                : "单击插入并连线   右键空白拾取   右键页签编辑   Esc 关闭";
        }

        public static void RefreshCurrent()
        {
            if (_current == null || _current.IsDisposed) return;
            try { _current.ApplyFilter(); } catch { }
        }

        public static void RefreshTabsFromLibrary()
        {
            if (_current == null || _current.IsDisposed) return;
            if (_current._tabHost == null || !_current._tabHost.Visible) return;
            try { _current.RebuildTabsFromLibrary(); } catch { }
        }

        private void RebuildTabsFromLibrary()
        {
            var library = LibraryStore.Library;
            _visibleTabs.Clear();
            _visibleTabs.AddRange(library.Sections.Where(s => !string.IsNullOrEmpty(s)));
            if (_selectedTab == null ||
                !_visibleTabs.Contains(_selectedTab, StringComparer.OrdinalIgnoreCase))
                _selectedTab = library.Items.Select(SectionOf).FirstOrDefault() ??
                               _visibleTabs.FirstOrDefault();
            BuildTabs();
            ApplyFilter();
        }

        public static void SetIconSize(int size)
        {
            var settings = SettingsStore.Current;
            size = Math.Max(16, Math.Min(160, size));
            if (settings.TileSize == size) return;
            settings.TileSize = size;
            SettingsStore.Save();
            if (_current == null || _current.IsDisposed) return;
            try { _current._grid.Relayout(); } catch { }
        }

        /// <summary>
        /// Re-reads size, name and spacing preferences without closing and
        /// reopening the palette. Used by the modeless settings window so the
        /// user sees the icon size change while dragging the number box.
        /// </summary>
        public static void ApplyLiveSettings()
        {
            if (_current == null || _current.IsDisposed) return;
            try
            {
                var settings = SettingsStore.Current;
                int width = Math.Max(280, settings.PaletteWidth);
                int height = Math.Max(220, settings.PaletteHeight);
                var screen = Screen.FromControl(_current).WorkingArea;
                width = Math.Min(width, screen.Width - 40);
                height = Math.Min(height, screen.Height - 40);
                if (_current.Size.Width != width ||
                    _current.Size.Height != height)
                    _current.Size = new Size(width, height);
                _current.LayoutHeader();
                _current._grid.Relayout();
                _current.Invalidate();
            }
            catch
            {
            }
        }

        private void MoveItem(ShelfItem item, string section, int index)
        {
            if (item == null) return;
            var library = LibraryStore.Library;
            string oldSection = string.IsNullOrEmpty(item.Section) ? "Favourites" : item.Section;
            section = string.IsNullOrEmpty(section) ? "Favourites" : section;

            var before = library.Items.Where(i => i != null &&
                string.Equals(string.IsNullOrEmpty(i.Section) ? "Favourites" : i.Section,
                    oldSection, StringComparison.OrdinalIgnoreCase)).ToList();
            int oldIndex = before.IndexOf(item);

            if (string.Equals(oldSection, section, StringComparison.OrdinalIgnoreCase))
            {
                if (index > oldIndex) index--;
                if (index == oldIndex) return;
            }

            library.Items.Remove(item);
            item.Section = section;
            if (!library.Sections.Contains(section, StringComparer.OrdinalIgnoreCase))
                library.Sections.Add(section);

            var after = library.Items.Where(i => i != null &&
                string.Equals(string.IsNullOrEmpty(i.Section) ? "Favourites" : i.Section,
                    section, StringComparison.OrdinalIgnoreCase)).ToList();
            int insertAt;
            if (index >= 0 && index < after.Count)
                insertAt = library.Items.IndexOf(after[index]);
            else if (after.Count > 0)
                insertAt = library.Items.IndexOf(after[after.Count - 1]) + 1;
            else
                insertAt = library.Items.Count;

            library.Items.Insert(Math.Max(0, Math.Min(insertAt, library.Items.Count)), item);
            LibraryStore.Save(library);
            ApplyFilter();
        }

        private void CopyItem(ShelfItem item, string section, int index)
        {
            if (item == null) return;
            section = string.IsNullOrEmpty(section) ? "Favourites" : section;
            var library = LibraryStore.Library;
            var copy = LibraryStore.CloneItem(item);
            copy.Id = Guid.NewGuid().ToString("N");
            copy.Name = ShelfLibrary.UniqueName(library.Items, copy.Name);
            copy.Section = section;
            if (!library.Sections.Contains(section, StringComparer.OrdinalIgnoreCase))
                library.Sections.Add(section);
            var after = library.Items.Where(i => i != null &&
                string.Equals(string.IsNullOrEmpty(i.Section) ? "Favourites" : i.Section,
                    section, StringComparison.OrdinalIgnoreCase)).ToList();
            int insertAt;
            if (index >= 0 && index < after.Count)
                insertAt = library.Items.IndexOf(after[index]);
            else if (after.Count > 0)
                insertAt = library.Items.IndexOf(after[after.Count - 1]) + 1;
            else insertAt = library.Items.Count;
            library.Items.Insert(Math.Max(0, Math.Min(insertAt, library.Items.Count)), copy);
            LibraryStore.Save(library);
            ApplyFilter();
            Host.Toast("已复制收藏到「" + section + "」。");
        }

        private void InsertItem(ShelfItem item)
        {
            if (_closing) return;
            _closing = true;
            Commands.InsertItem(item, _canvas, _canvasPoint, _source, _fromInput);
            Close();
        }

        private void ShowItemMenu(ShelfItem item, Point screen)
        {
            var menu = new ContextMenuStrip { Font = Font };
            menu.Items.Add("插入并连线", null, (s, e) => InsertItem(item));
            menu.Items.Add("仅插入，不连线", null, (s, e) =>
            {
                _closing = true;
                Commands.InsertItem(item, _canvas, _canvasPoint, null, false);
                Close();
            });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("从收藏中移除", null, (s, e) =>
            {
                var library = LibraryStore.Library;
                library.Items.Remove(item);
                LibraryStore.Save(library);
                ApplyFilter();
            });
            menu.Show(screen);
        }

        private void ShowSectionMenu(string section, Point screen)
        {
            var menu = new ContextMenuStrip { Font = Font };
            menu.Items.Add("编辑资料库…", null, (s, e) =>
            {
                Close();
                Commands.EditLibrary();
            });
            menu.Show(screen);
        }

        private void BatchCaptureSelection(Point screen)
        {
            if (_modalOpen) return;
            var selection = _canvas?.Document?.SelectedObjects();
            if (selection == null || selection.Count == 0)
            {
                _modalOpen = true;
                try
                {
                    MessageBox.Show(this,
                        "请先在 Grasshopper 画布上选择要拾取的电池。",
                        "QuickShelf", MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
                finally
                {
                    _modalOpen = false;
                    Activate();
                    FocusTarget();
                }
                return;
            }

            _modalOpen = true;
            try
            {
                using (var form = new BatchCaptureForm(selection,
                           LibraryStore.Library))
                {
                    if (form.ShowDialog(this) != DialogResult.OK) return;
                    var saved = BatchCapture.Capture(LibraryStore.Library,
                        form.Entries, form.DestinationSection,
                        form.KeepSettings);
                    if (saved.Count > 0)
                    {
                        LibraryStore.Save();
                        ApplyFilter();
                        Host.Toast("已拾取 " + saved.Count +
                            " 个电池到「" + form.DestinationSection + "」。");
                    }
                }
            }
            finally
            {
                _modalOpen = false;
                if (!IsDisposed)
                {
                    Activate();
                    FocusTarget();
                }
            }
        }

        private void OnSearchKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                Close();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Enter)
            {
                var item = _grid.FirstVisible;
                if (item != null) InsertItem(item);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Down)
            {
                _grid.MoveSelection(1);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Up)
            {
                _grid.MoveSelection(-1);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }

        private void OnFormKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                Close();
                e.Handled = true;
            }
            else if (ShortcutCatalog.Matches(
                         ShortcutCatalog.Get(ShortcutCatalog.TogglePaletteSearch),
                         e))
            {
                // The toggle is deliberately scoped to the pointer hovering
                // the palette: while the panel owns the keyboard but the
                // mouse sits elsewhere, the binding must neither fire nor
                // swallow the key.
                if (MouseOver)
                {
                    CanvasHook.Run(ShortcutCatalog.TogglePaletteSearch,
                        _canvas);
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
            }
            else if (e.KeyCode == Keys.Enter)
            {
                var item = _grid.Selected ?? _grid.FirstVisible;
                if (item != null) InsertItem(item);
                e.Handled = true;
            }
        }

        private Point _drag;

        private void LayoutHeader()
        {
            if (_header == null || _searchHost == null ||
                _grip == null || _hint == null) return;
            int width = ClientSize.Width;
            int searchWidth = Math.Max(80, width - 14 - 38);
            bool searchVisible = SettingsStore.Current.ShowPaletteSearch;
            if (_searchHost.Visible != searchVisible)
            {
                _searchHost.Visible = searchVisible;
                _search.Visible = searchVisible;
            }
            // The header collapses to nothing while the search box is off so
            // the first tile starts at the panel's top-left corner. When the
            // box is on, the header (and therefore the grid) shifts down and
            // the tiles politely make room for it.
            int headerHeight = searchVisible ? 34 : 0;
            if (_header.Visible != searchVisible)
                _header.Visible = searchVisible;
            if (_header.Height != headerHeight)
                _header.Height = headerHeight;
            if (searchVisible)
            {
                _searchHost.Location = new Point(14, 4);
                _searchHost.Size = new Size(searchWidth, 26);
                _search.Width = Math.Max(40, searchWidth - 33);
            }
            if (!searchVisible && _search.Text.Length > 0)
            {
                _search.Text = "";
            }
            _tabHost.Size = new Size(width, 26);
            _grip.Location = new Point(Math.Max(0, width - 16),
                Math.Max(0, ClientSize.Height - 16));
            // Keep the last row of tiles clear of the resize grip.
            _hint.Padding = new Padding(14, 0, 20, 2);
            LayoutBody();
        }

        private void LayoutBody()
        {
            if (_grid == null || _hint == null) return;
            int width = ClientSize.Width;
            int height = ClientSize.Height;
            int tabHeight = _tabHost != null && _tabHost.Visible
                ? _tabHost.Height : 0;
            int searchHeight = _header != null && _header.Visible
                ? _header.Height : 0;
            int hintHeight = _hint.Height;
            int top = tabHeight + searchHeight;

            if (_tabHost != null)
                _tabHost.Location = new Point(0, 0);
            if (_header != null)
                _header.Location = new Point(0, tabHeight);

            int gridHeight = Math.Max(1, height - top - hintHeight);
            _grid.Location = new Point(0, top);
            _grid.Size = new Size(width, gridHeight);
            _hint.Location = new Point(0, height - hintHeight);
            _hint.Size = new Size(width, hintHeight);
            _grip.Location = new Point(Math.Max(0, width - 16),
                Math.Max(0, height - 16));
            _grid.Relayout();
        }

        private void DragHeader(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) _drag = e.Location;
        }

        private void DragHeaderMove(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            Location = new Point(Location.X + e.X - _drag.X, Location.Y + e.Y - _drag.Y);
        }

        private sealed class SearchBox : TextBox
        {
            private const int EmSetCueBanner = 0x1501;

            [DllImport("user32.dll", CharSet = CharSet.Unicode)]
            private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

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
