using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;

namespace QuickShelf
{
    internal sealed class LibraryList : Control
    {
        private readonly List<Row> _rows = new List<Row>();
        private readonly List<ShelfItem> _visible = new List<ShelfItem>();
        private readonly HashSet<ShelfItem> _selected = new HashSet<ShelfItem>();
        private readonly Dictionary<string, Bitmap> _icons = new Dictionary<string, Bitmap>();
        private readonly Dictionary<string, Bitmap> _sideIcons =
            new Dictionary<string, Bitmap>();
        private readonly Dictionary<ShelfItem, int> _itemIndex =
            new Dictionary<ShelfItem, int>();
        private readonly Dictionary<ShelfItem, Tile> _tileByItem =
            new Dictionary<ShelfItem, Tile>();
        private readonly Dictionary<string, int> _sectionCounts =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<int, Font> _nameFonts =
            new Dictionary<int, Font>();
        private Font _headerFont;
        private ShelfLibrary _library;
        private string _query = "";
        private string _selectedSection;
        private ShelfItem _anchor;
        private ShelfItem _pressItem;
        private string _pressSection;
        private int _pressSectionIndex = -1;
        private Point _pressPoint;
        private bool _dragging;
        private bool _dragCopy;
        private Point _dragPoint;
        private DropTarget _drop;
        private int _scroll;
        private int _hover = -1;
        private ShelfItem _hoverItem;
        private int _contentHeight;
        private int _displayedColumns;
        private int _tileWidth = 68;
        private static Func<bool> _altKeyOverride = () =>
            (ModifierKeys & Keys.Alt) == Keys.Alt;

        internal static Func<bool> AltKeyOverride
        {
            get => _altKeyOverride;
            set => _altKeyOverride = value ?? (() =>
                (ModifierKeys & Keys.Alt) == Keys.Alt);
        }

        private static bool AltDown()
        {
            return _altKeyOverride();
        }
        /// <summary>
        /// Width of one cell slot in the current layout. A paired tile spans
        /// two slots, so its icons are sized from this single-slot width to
        /// match a single battery icon exactly.
        /// </summary>
        private int _layoutTileWidth = 68;
        private bool _showNames = true;

        public event EventHandler SelectionChanged;
        public event Action<ShelfItem> ItemActivated;
        public event Action<ShelfItem, string, int> ItemMoved;
        public event Action<ShelfItem, string, int> ItemCopied;
        public event Action<ShelfItem, Point> ItemDropped;
        public event Action<string, int> SectionMoved;
        public event Action<ShelfItem, Point> ItemMenuRequested;
        /// <summary>Raised with the battery under the mouse, or null.</summary>
        public event Action<ShelfItem> HoverChanged;

        public LibraryList()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
            TabStop = true;
        }

        public IReadOnlyList<ShelfItem> SelectedItems =>
            _selected.Count == 0
                ? (IReadOnlyList<ShelfItem>)Array.Empty<ShelfItem>()
                : _visible.Where(i => _selected.Contains(i)).ToList();

        public int SelectionCount => _selected.Count;
        public int DisplayedColumns => _displayedColumns;
        public int TileWidth => _tileWidth;

        public string SelectedSection
        {
            get
            {
                var item = SelectedItems.FirstOrDefault();
                if (item != null)
                    return string.IsNullOrEmpty(item.Section) ? "Favourites" : item.Section;
                return _selectedSection;
            }
        }

        public void SetLibrary(ShelfLibrary library, string query)
        {
            _library = library;
            _query = query ?? "";
            // Icons are cached per item id. A refresh can follow an edit that
            // replaced an item's icon, so drop the decoded bitmaps.
            ClearIconCache();
            if (library == null)
            {
                _selected.Clear();
            }
            else
            {
                var live = new HashSet<ShelfItem>(library.Items);
                _selected.RemoveWhere(i => !live.Contains(i));
            }
            Rebuild();
        }

        private void ClearIconCache()
        {
            foreach (var bitmap in _icons.Values)
            {
                try { bitmap.Dispose(); } catch { }
            }
            _icons.Clear();
            foreach (var bitmap in _sideIcons.Values)
            {
                try { bitmap.Dispose(); } catch { }
            }
            _sideIcons.Clear();
        }

        public void SetQuery(string query)
        {
            _query = query ?? "";
            Rebuild();
        }

        public void RefreshList()
        {
            Rebuild();
        }

        public void SetDisplay(int tileSize, bool showNames)
        {
            tileSize = Math.Max(24, Math.Min(120, tileSize));
            if (_tileWidth == tileSize && _showNames == showNames) return;
            _tileWidth = tileSize;
            _showNames = showNames;
            Rebuild();
        }

        public void SelectItem(ShelfItem item)
        {
            _selected.Clear();
            if (item != null && _visible.Contains(item))
            {
                _selected.Add(item);
                _anchor = item;
                _selectedSection = string.IsNullOrEmpty(item.Section)
                    ? "Favourites"
                    : item.Section;
                EnsureVisible(item);
            }
            Invalidate();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        public void SelectSection(string section)
        {
            _selected.Clear();
            _anchor = null;
            _selectedSection = section;
            Invalidate();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        private void Rebuild()
        {
            _rows.Clear();
            _visible.Clear();
            _itemIndex.Clear();
            _tileByItem.Clear();
            _sectionCounts.Clear();
            _contentHeight = 0;
            if (_library == null) return;

            const int margin = 6;
            const int headerH = 23;
            const int gap = 3;
            int available = Math.Max(60, Width - margin * 2);
            int minimum = _showNames
                ? Math.Max(24, _tileWidth)
                : Math.Max(34, Math.Min(54, _tileWidth));
            int columns = Math.Max(1,
                (available + gap) / (minimum + gap));
            int tileW = Math.Max(28,
                (available - gap * (columns - 1)) / columns);
            int iconSize = _showNames
                ? Math.Max(12, Math.Min(40, (int)(tileW * 0.43f)))
                : Math.Max(22, Math.Min(48, tileW - 10));
            int tileH = _showNames
                ? Math.Max(26, iconSize + 27)
                : Math.Max(32, Math.Min(54, tileW));
            _displayedColumns = columns;
            _layoutTileWidth = tileW;
            int top = 2;

            foreach (var section in _library.Sections)
            {
                var items = _library.InSection(section)
                    .Where(i => string.IsNullOrWhiteSpace(_query) ||
                                i.Matches(_query,
                                    SettingsStore.Current.SectionSearchPrefix))
                    .ToList();
                _sectionCounts[section] = items.Count;
                if (items.Count == 0 && !string.IsNullOrWhiteSpace(_query)) continue;

                _rows.Add(new Row
                {
                    Section = section,
                    IsHeader = true,
                    Top = top,
                    Height = headerH
                });
                top += headerH;

                int cols = 0;
                var row = new Row { Section = section, Top = top, Height = tileH };
                foreach (var item in items)
                {
                    // A left/right pair occupies two cell slots so each half
                    // stays as large as a single battery icon instead of
                    // being squeezed into half a cell.
                    int need = Math.Min(columns, IsPaired(item) ? 2 : 1);
                    if (cols + need > columns)
                    {
                        _rows.Add(row);
                        top += tileH + gap;
                        row = new Row { Section = section, Top = top, Height = tileH };
                        cols = 0;
                    }
                    var tile = new Tile
                    {
                        Item = item,
                        Rect = new Rectangle(margin + cols * (tileW + gap), top,
                            need * (tileW + gap) - gap, tileH)
                    };
                    row.Tiles.Add(tile);
                    _tileByItem[item] = tile;
                    _itemIndex[item] = _visible.Count;
                    _visible.Add(item);
                    cols += need;
                }
                if (row.Tiles.Count > 0)
                {
                    _rows.Add(row);
                    top += tileH + gap;
                }
                top += 3;
            }

            _contentHeight = top + 8;
            _scroll = Math.Max(0, Math.Min(_scroll, Math.Max(0, _contentHeight - Height)));
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Rebuild();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Color.White);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.TranslateTransform(0, -_scroll);
            int clipTop = _scroll;
            int clipBottom = _scroll + ClientSize.Height;

            if (_visible.Count == 0)
            {
                using (var brush = new SolidBrush(Brand.Grey))
                using (var format = new StringFormat
                {
                    Alignment = StringAlignment.Center,
                    LineAlignment = StringAlignment.Center
                })
                {
                    g.DrawString(string.IsNullOrWhiteSpace(_query)
                            ? "资料库为空\n点击「添加电池」或拾取开始"
                            : "没有匹配的收藏",
                        Font, brush, new RectangleF(0, 30, Width, 100), format);
                }
            }

            foreach (var row in _rows)
            {
                if (row.Bottom < clipTop || row.Top > clipBottom) continue;
                if (row.IsHeader)
                {
                    var band = new Rectangle(4, row.Top, Math.Max(20, Width - 8),
                        row.Height);
                    using (var brush = new SolidBrush(Color.FromArgb(182, 54, 43)))
                        g.FillRectangle(brush, band);
                    using (var brush = new SolidBrush(Color.White))
                    {
                        g.DrawString(row.Section, HeaderFont, brush, 11, row.Top + 4);
                        int count = _sectionCounts.TryGetValue(row.Section,
                            out var cached) ? cached : 0;
                        var countText = count.ToString();
                        var size = g.MeasureString(countText, HeaderFont);
                        g.DrawString(countText, HeaderFont, brush,
                            band.Right - size.Width - 10, row.Top + 4);
                    }
                    if (string.Equals(row.Section, _selectedSection,
                            StringComparison.OrdinalIgnoreCase) && _selected.Count == 0)
                    {
                        using (var pen = new Pen(Color.FromArgb(240, 190, 70), 2f))
                            g.DrawRectangle(pen, band.X + 1, band.Y + 1, band.Width - 2, band.Height - 2);
                    }
                    continue;
                }

                foreach (var tile in row.Tiles) DrawTile(g, tile);
            }

            if (_dragging && _dragPoint != Point.Empty && _pressItem != null)
                DrawGhost(g, _pressItem, _dragCopy);
            if (_dragging && _drop != null)
            {
                var marker = DropMarker(_drop);
                if (!marker.IsEmpty)
                {
                    using (var brush = new SolidBrush(Brand.Coral))
                        g.FillRectangle(brush, marker);
                }
            }
            if (_dragging && _pressSection != null)
            {
                var marker = SectionMarker(SectionDropIndex(_dragPoint));
                if (!marker.IsEmpty)
                {
                    using (var brush = new SolidBrush(Brand.Coral))
                        g.FillRectangle(brush, marker);
                }
            }

            if (_contentHeight > Height)
            {
                int track = Height - 8;
                int thumb = Math.Max(24, (int)(track * (Height / (float)_contentHeight)));
                int y = 4 + (int)((track - thumb) *
                    (_scroll / (float)Math.Max(1, _contentHeight - Height)));
                using (var brush = new SolidBrush(Color.FromArgb(60, Brand.Grey)))
                    g.FillRectangle(brush, Width - 7, y, 4, thumb);
            }
        }

        private void DrawTile(Graphics g, Tile tile)
        {
            bool selected = _selected.Contains(tile.Item);
            bool hover = _itemIndex.TryGetValue(tile.Item, out var index) &&
                         index == _hover;
            var rect = tile.Rect;

            using (var path = Rounded(rect, 6))
            using (var brush = new SolidBrush(selected
                       ? Color.FromArgb(255, 235, 228)
                       : hover ? Color.FromArgb(249, 246, 239) : Color.White))
            using (var pen = new Pen(selected ? Brand.Coral : Brand.Line,
                       selected ? 1.25f : 1f))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }

            // A paired tile spans two cell slots; its icons must be sized
            // from the single-cell width so both halves match a single
            // battery icon exactly.
            int unitWidth = IsPaired(tile.Item) ? _layoutTileWidth : rect.Width;
            int iconSize = IconSizeFor(unitWidth, tile.Item);
            int pad = IsPaired(tile.Item) ? 1 : 3;
            var iconArea = _showNames
                ? new Rectangle(rect.X + pad, rect.Y + 5,
                    Math.Max(6, rect.Width - pad * 2), iconSize)
                : new Rectangle(rect.X + pad,
                    rect.Y + (rect.Height - iconSize) / 2,
                    Math.Max(6, rect.Width - pad * 2), iconSize);
            DrawItemIcons(g, tile.Item, iconArea);

            if (_showNames)
            {
                float fontSize = Math.Max(6.4f,
                    Math.Min(8.6f, rect.Width / 10.4f));
                int textTop = Math.Min(rect.Y + iconSize + 5, rect.Bottom - 10);
                var textRect = new Rectangle(rect.X + 2, textTop,
                    Math.Max(10, rect.Width - 4),
                    Math.Max(10, rect.Bottom - textTop - 1));
                TextRenderer.DrawText(g, tile.Item.Name, NameFont(fontSize),
                    textRect, Brand.Ink,
                    TextFormatFlags.HorizontalCenter |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis |
                    TextFormatFlags.NoPrefix);
            }

        }

        private static GraphicsPath Rounded(Rectangle rect, int radius)
        {
            var path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static bool IsPaired(ShelfItem item)
        {
            return SettingsStore.Current.EnablePairedIcons && item != null &&
                   item.HasPairedIcon;
        }

        /// <summary>
        /// Icon height for a tile. Paired tiles span two cell slots, so each
        /// half already gets a full cell width and no extra height is needed
        /// to keep the halves legible next to a single glyph.
        /// </summary>
        private int IconSizeFor(int tileWidth, ShelfItem item)
        {
            if (!_showNames)
                return Math.Max(22, Math.Min(48, tileWidth - 12));
            return Math.Max(12, Math.Min(40, (int)(tileWidth * 0.43f)));
        }

        private void DrawGhost(Graphics g, ShelfItem item, bool copy)
        {
            // A single tile-sized chip follows the cursor; the old wide
            // name strip covered the list and made drop targets unreadable.
            int size = Math.Max(22, Math.Min(40, _tileWidth));
            // A paired battery keeps both full-size halves side by side, so
            // the ghost is two cells wide instead of squeezing the pair.
            int ghostW = IsPaired(item) ? size * 2 + 2 : size;
            var rect = new Rectangle(_dragPoint.X - ghostW / 2,
                _dragPoint.Y + _scroll - size / 2, size, size);
            rect.Width = ghostW;
            using (var brush = new SolidBrush(Color.FromArgb(190, Color.White)))
            using (var pen = new Pen(copy ? Color.FromArgb(40, 150, 90) : Brand.Coral, 1.4f))
            using (var path = Rounded(rect, 6))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
            if (copy)
            {
                using (var brush = new SolidBrush(Color.FromArgb(40, 150, 90)))
                    g.DrawString("复制", Font, brush, rect.X + 3, rect.Y);
            }
            DrawItemIcons(g, item, new Rectangle(rect.X + 3, rect.Y + 3,
                Math.Max(6, rect.Width - 6), Math.Max(6, rect.Height - 6)));
        }

        private Bitmap IconFor(ShelfItem item)
        {
            if (item == null) return Brand.PlaceholderIcon(18);
            if (_icons.TryGetValue(item.Id, out var cached)) return cached;
            Bitmap bitmap = StarterLibrary.ResolveIcon(item);
            if (bitmap == null) bitmap = Brand.PlaceholderIcon(18);
            _icons[item.Id] = bitmap;
            return bitmap;
        }

        /// <summary>
        /// Draws a favourite's icon area. Pairs are drawn exactly like the
        /// palette draws them, so the library never shows only the left half
        /// of a customised left/right icon.
        /// </summary>
        private void DrawItemIcons(Graphics g, ShelfItem item, Rectangle area)
        {
            if (SettingsStore.Current.EnablePairedIcons && item != null &&
                item.HasPairedIcon && area.Width >= 10 && area.Height >= 8)
            {
                var left = SideIconFor(item.LeftIcon, item.Id + ":L");
                var right = SideIconFor(item.RightIcon, item.Id + ":R");
                if (left != null || right != null)
                {
                    int link = left != null && right != null
                        ? Math.Max(1, Math.Min(5, area.Width / 16))
                        : 0;
                    int size = Math.Max(7, Math.Min(area.Height,
                        (area.Width - link) / 2));
                    int y = area.Y + Math.Max(0, (area.Height - size) / 2);
                    if (left != null && right != null)
                    {
                        int pairWidth = size * 2 + link;
                        int x = area.X + Math.Max(0, (area.Width - pairWidth) / 2);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(left, new Rectangle(x, y, size, size));
                        g.DrawImage(right, new Rectangle(
                            x + size + link, y, size, size));
                        using (var pen = new Pen(
                                   Color.FromArgb(190, Brand.Coral),
                                   Math.Max(1f, size / 14f)))
                            g.DrawLine(pen, x + size, y + size / 2f,
                                x + size + link, y + size / 2f);
                    }
                    else
                    {
                        var icon = left ?? right;
                        g.DrawImage(icon, new Rectangle(
                            area.X + (area.Width - size) / 2, y, size, size));
                    }
                    return;
                }
            }

            var single = IconFor(item);
            if (single == null) return;
            int side = Math.Max(8, Math.Min(area.Height, area.Width));
            g.DrawImage(single, new Rectangle(
                area.X + (area.Width - side) / 2,
                area.Y + (area.Height - side) / 2, side, side));
        }

        private Bitmap SideIconFor(string base64, string key)
        {
            if (string.IsNullOrEmpty(base64)) return null;
            if (_sideIcons.TryGetValue(key, out var cached)) return cached;
            var bitmap = StarterLibrary.DecodeIcon(base64);
            if (bitmap != null) _sideIcons[key] = bitmap;
            return bitmap;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();

            var header = HeaderAt(e.Location);
            if (header != null)
            {
                if (e.Button == MouseButtons.Left)
                {
                    _selected.Clear();
                    _anchor = null;
                    _selectedSection = header.Section;
                    _pressSection = header.Section;
                    _pressSectionIndex = _library == null
                        ? -1
                        : _library.Sections.IndexOf(header.Section);
                    _pressPoint = e.Location;
                    _dragging = false;
                    _dragPoint = Point.Empty;
                    Invalidate();
                    SelectionChanged?.Invoke(this, EventArgs.Empty);
                }
                return;
            }

            var tile = TileAt(e.Location);
            if (tile == null) return;
            var item = tile.Item;

            if (e.Button == MouseButtons.Right)
            {
                if (!_selected.Contains(item))
                {
                    _selected.Clear();
                    _selected.Add(item);
                    _anchor = item;
                    _selectedSection = SectionOf(item);
                    Invalidate();
                    SelectionChanged?.Invoke(this, EventArgs.Empty);
                }
                ItemMenuRequested?.Invoke(item, PointToScreen(e.Location));
                return;
            }

            if (e.Button != MouseButtons.Left) return;
            bool ctrl = (ModifierKeys & Keys.Control) == Keys.Control;
            bool shift = (ModifierKeys & Keys.Shift) == Keys.Shift;

            if (shift && _anchor != null)
            {
                int from = _visible.IndexOf(_anchor);
                int to = _visible.IndexOf(item);
                if (from >= 0 && to >= 0)
                {
                    _selected.Clear();
                    if (from > to) { int t = from; from = to; to = t; }
                    for (int i = from; i <= to; i++) _selected.Add(_visible[i]);
                }
            }
            else if (ctrl)
            {
                if (!_selected.Remove(item))
                {
                    _selected.Add(item);
                    _anchor = item;
                }
                else if (_anchor == item)
                {
                    _anchor = null;
                }
            }
            else if (!_selected.Contains(item))
            {
                _selected.Clear();
                _selected.Add(item);
                _anchor = item;
            }

            _selectedSection = SectionOf(item);
            _pressItem = item;
            _pressPoint = e.Location;
            _dragPoint = Point.Empty;
            _drop = null;
            _dragging = false;
            Invalidate();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_pressSection != null &&
                (e.Button & MouseButtons.Left) == MouseButtons.Left)
            {
                if (!_dragging &&
                    Math.Abs(e.X - _pressPoint.X) +
                    Math.Abs(e.Y - _pressPoint.Y) > 5)
                {
                    _dragging = true;
                    _dragCopy = AltDown();
                    Capture = true;
                    Cursor = Cursors.SizeAll;
                }
                if (_dragging)
                {
                    _dragPoint = e.Location;
                    _drop = null;
                    Invalidate();
                }
                return;
            }
            if (_pressItem != null && (e.Button & MouseButtons.Left) == MouseButtons.Left)
            {
                if (!_dragging &&
                    string.IsNullOrWhiteSpace(_query) &&
                    Math.Abs(e.X - _pressPoint.X) + Math.Abs(e.Y - _pressPoint.Y) > 6)
                {
                    _dragging = true;
                    Capture = true;
                    Cursor = Cursors.SizeAll;
                }
                if (_dragging)
                {
                    _dragPoint = e.Location;
                    _dragCopy = AltDown();
                    _drop = FindDrop(e.Location);
                    Invalidate();
                }
                return;
            }

            var tile = TileAt(e.Location);
            int index = tile != null && _itemIndex.TryGetValue(tile.Item,
                out var found) ? found : -1;
            if (index != _hover)
            {
                _hover = index;
                Cursor = index >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            var hovered = tile?.Item;
            if (!ReferenceEquals(hovered, _hoverItem))
            {
                _hoverItem = hovered;
                HoverChanged?.Invoke(hovered);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverItem == null) return;
            _hoverItem = null;
            HoverChanged?.Invoke(null);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;

            if (_pressSection != null)
            {
                string section = _pressSection;
                bool moved = _dragging;
                _pressSection = null;
                _dragging = false;
                _dragPoint = Point.Empty;
                Capture = false;
                Cursor = Cursors.Default;
                if (moved)
                {
                    int target = SectionDropIndex(e.Location);
                    if (target >= 0 && target != _pressSectionIndex)
                        SectionMoved?.Invoke(section, target);
                }
                _pressSectionIndex = -1;
                Invalidate();
                return;
            }

            bool dragged = _dragging;
            var drop = _drop;
            bool copy = _dragCopy;
            var item = _pressItem;
            _dragging = false;
            _dragCopy = false;
            _pressItem = null;
            _dragPoint = Point.Empty;
            _drop = null;
            Capture = false;

            if (dragged)
            {
                bool copyOnRelease = copy || AltDown();
                if (item != null && !ClientRectangle.Contains(e.Location))
                {
                    // Dropped outside the editor: hand the tile to the
                    // canvas so it can be instantiated at the cursor.
                    ItemDropped?.Invoke(item, PointToScreen(e.Location));
                }
                else if (drop != null && item != null)
                {
                    if (copyOnRelease)
                        ItemCopied?.Invoke(item, drop.Section, drop.Index);
                    else ItemMoved?.Invoke(item, drop.Section, drop.Index);
                }
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        /// <summary>
        /// Index a dragged section header would land on, derived from the
        /// vertical midpoint of each header band.
        /// </summary>
        private int SectionDropIndex(Point point)
        {
            if (_library == null) return -1;
            point.Y += _scroll;
            int index = 0;
            foreach (var row in _rows)
            {
                if (!row.IsHeader) continue;
                int sectionIndex = _library.Sections.IndexOf(row.Section);
                if (sectionIndex < 0) continue;
                if (point.Y < row.Top + row.Height / 2) return sectionIndex;
                index = sectionIndex + 1;
            }
            return index;
        }

        /// <summary>
        /// Coral insertion rule shown while a section header is dragged.
        /// </summary>
        private Rectangle SectionMarker(int index)
        {
            if (_library == null || index < 0) return Rectangle.Empty;
            Row anchor = null;
            foreach (var row in _rows)
            {
                if (!row.IsHeader) continue;
                int sectionIndex = _library.Sections.IndexOf(row.Section);
                if (sectionIndex < 0) continue;
                if (sectionIndex >= index)
                {
                    anchor = row;
                    break;
                }
            }
            if (anchor == null)
            {
                foreach (var row in _rows)
                    if (row.IsHeader) anchor = row;
                if (anchor == null) return Rectangle.Empty;
                return new Rectangle(4, anchor.Bottom - 1,
                    Math.Max(20, Width - 8), 3);
            }
            return new Rectangle(4, anchor.Top - 1,
                Math.Max(20, Width - 8), 3);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            var tile = TileAt(e.Location);
            if (tile != null) ItemActivated?.Invoke(tile.Item);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            _scroll -= e.Delta;
            _scroll = Math.Max(0, Math.Min(Math.Max(0, _contentHeight - Height), _scroll));
            Invalidate();
        }

        private Row HeaderAt(Point point)
        {
            point.Y += _scroll;
            foreach (var row in _rows)
                if (row.IsHeader && point.Y >= row.Top && point.Y <= row.Bottom)
                    return row;
            return null;
        }

        private Tile TileAt(Point point)
        {
            point.Y += _scroll;
            foreach (var row in _rows)
                foreach (var tile in row.Tiles)
                    if (tile.Rect.Contains(point)) return tile;
            return null;
        }

        private DropTarget FindDrop(Point point)
        {
            point.Y += _scroll;
            foreach (var row in _rows)
                if (row.IsHeader && point.Y >= row.Top && point.Y <= row.Bottom)
                    return new DropTarget(row.Section, 0);

            foreach (var row in _rows)
            {
                if (row.IsHeader || row.Tiles.Count == 0) continue;
                if (point.Y < row.Top || point.Y > row.Bottom) continue;
                string section = row.Section;
                var items = SectionItems(section);
                foreach (var tile in row.Tiles)
                {
                    if (point.X < tile.Rect.Left + tile.Rect.Width / 2)
                        return new DropTarget(section, items.IndexOf(tile.Item));
                }
                return new DropTarget(section, items.IndexOf(row.Tiles.Last().Item) + 1);
            }

            if (_library != null)
            {
                var last = _visible.LastOrDefault();
                if (last != null)
                    return new DropTarget(SectionOf(last), SectionItems(SectionOf(last)).Count);
            }
            return null;
        }

        private List<ShelfItem> SectionItems(string section)
        {
            if (_library == null) return new List<ShelfItem>();
            return _library.InSection(section).Where(i =>
                string.IsNullOrWhiteSpace(_query) ||
                i.Matches(_query,
                    SettingsStore.Current.SectionSearchPrefix)).ToList();
        }

        private string SectionOf(ShelfItem item)
        {
            return string.IsNullOrEmpty(item?.Section) ? "Favourites" : item.Section;
        }

        private Rectangle DropMarker(DropTarget drop)
        {
            var items = SectionItems(drop.Section);
            if (items.Count == 0) return Rectangle.Empty;
            int index = Math.Max(0, Math.Min(drop.Index, items.Count));
            Tile tile = index < items.Count
                ? FindTile(items[index])
                : FindTile(items[items.Count - 1]);
            if (tile == null) return Rectangle.Empty;
            int x = index < items.Count ? tile.Rect.Left - 2 : tile.Rect.Right;
            return new Rectangle(x, tile.Rect.Top, 3, tile.Rect.Height);
        }

        private Tile FindTile(ShelfItem item)
        {
            return item != null && _tileByItem.TryGetValue(item, out var tile)
                ? tile
                : null;
        }

        private void EnsureVisible(ShelfItem item)
        {
            var tile = FindTile(item);
            if (tile == null) return;
            if (tile.Rect.Top < _scroll) _scroll = Math.Max(0, tile.Rect.Top - 8);
            else if (tile.Rect.Bottom > _scroll + Height)
                _scroll = tile.Rect.Bottom - Height + 8;
        }

        private Font HeaderFont =>
            _headerFont ?? (_headerFont =
                Fonts.Create(Font.FontFamily, 8.1f, FontStyle.Bold));

        private Font NameFont(float size)
        {
            int key = (int)Math.Round(size * 10f);
            if (_nameFonts.TryGetValue(key, out var font)) return font;
            font = Fonts.Create(Font.FontFamily, key / 10f,
                FontStyle.Regular);
            _nameFonts[key] = font;
            return font;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (var font in _nameFonts.Values)
                {
                    try { font.Dispose(); } catch { }
                }
                _nameFonts.Clear();
                try { _headerFont?.Dispose(); } catch { }
                _headerFont = null;
                ClearIconCache();
            }
            base.Dispose(disposing);
        }

        private sealed class Row
        {
            public string Section;
            public int Top;
            public int Height;
            public bool IsHeader;
            public int Bottom => Top + Height;
            public List<Tile> Tiles = new List<Tile>();
        }

        private sealed class Tile
        {
            public ShelfItem Item;
            public Rectangle Rect;
        }

        private sealed class DropTarget
        {
            public string Section;
            public int Index;

            public DropTarget(string section, int index)
            {
                Section = section;
                Index = index;
            }
        }
    }
}
