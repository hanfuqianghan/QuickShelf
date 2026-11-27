using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;

namespace QuickShelf
{
    internal sealed class ShelfGrid : Control
    {
        private readonly List<Row> _rows = new List<Row>();
        private readonly List<ShelfItem> _items = new List<ShelfItem>();
        private readonly List<string> _sectionOrder = new List<string>();
        private readonly Dictionary<string, Bitmap> _icons = new Dictionary<string, Bitmap>();
        private readonly Dictionary<ShelfItem, int> _itemIndex =
            new Dictionary<ShelfItem, int>();
        private readonly Dictionary<ShelfItem, Tile> _tileByItem =
            new Dictionary<ShelfItem, Tile>();
        private readonly Dictionary<string, int> _sectionCounts =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<int, Font> _nameFonts =
            new Dictionary<int, Font>();
        private Font _headerFont;
        private int _scroll;
        private int _hover = -1;
        private int _selected = -1;
        private int _contentHeight;
        private int _pressIndex = -1;
        private Point _pressPoint;
        private bool _dragging;
        private bool _dragCopy;
        private Point _dragPoint;
        private DropTarget _drop;
        private bool _namesVisible;
        private int _cellWidth = 72;

        public event Action<ShelfItem> ItemActivated;
        public event Action<ShelfItem, Point> ItemMenuRequested;
        public event Action<Point> BlankAreaMenuRequested;
        public event Action<ShelfItem, string, int> ItemMoved;
        public event Action<ShelfItem, string, int> ItemCopied;
        public event Action<ShelfItem> HoverItemChanged;
        public event Action<string, Point> SectionMenuRequested;

        public bool ReorderEnabled { get; set; } = true;
        public bool NamesVisible => _namesVisible;
        /// <summary>
        /// Reserved blank strip at the right edge, in pixels. The palette
        /// uses it while the search bar is hidden so the floating close
        /// button never covers the last tile of the first row.
        /// </summary>
        public int RightPad { get; set; }

        public ShelfItem Selected =>
            _selected >= 0 && _selected < _items.Count ? _items[_selected] : null;

        public ShelfItem FirstVisible =>
            _items.Count > 0 ? _items[Math.Max(0, Math.Min(_selected, _items.Count - 1))] : null;

        /// <summary>
        /// True when the point hits a tile. The palette uses this while the
        /// search bar is hidden: pressing on blank space drags the palette
        /// window, pressing on a tile inserts or drags the item instead.
        /// </summary>
        public bool IsOverItem(Point point)
        {
            return HitTest(point) >= 0;
        }

        public ShelfGrid()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw, true);
            TabStop = true;
        }

        public void SetItems(List<ShelfItem> items, List<string> sections)
        {
            // Rebuilding used to drop the cached bitmaps without disposing
            // them. Every palette refresh (each keystroke in the search box,
            // each slider tick) then leaked one GDI+ bitmap per visible icon
            // until the process ran out of handles and icons started drawing
            // blank. Release them first.
            DisposeIcons();
            _items.Clear();
            _items.AddRange(items);
            _itemIndex.Clear();
            for (int i = 0; i < _items.Count; i++)
                _itemIndex[_items[i]] = i;
            _scroll = 0;
            _hover = -1;
            _selected = _items.Count > 0 ? 0 : -1;
            _pressIndex = -1;
            _dragging = false;
            _drop = null;
            LayoutRows(sections);
            Invalidate();
        }

        public void Relayout()
        {
            LayoutRows(LibraryStore.Library.Sections);
            Invalidate();
        }

        public void MoveSelection(int delta)
        {
            if (_items.Count == 0) return;
            _selected = Math.Max(0, Math.Min(_items.Count - 1, _selected + delta));
            EnsureVisible(_selected);
            Invalidate();
        }

        private void EnsureVisible(int index)
        {
            if (index < 0 || index >= _items.Count) return;
            if (!_tileByItem.TryGetValue(_items[index], out var tile)) return;
            int rowTop = tile.Rect.Top;
            int rowBottom = tile.Rect.Bottom;
            if (rowTop < _scroll) _scroll = Math.Max(0, rowTop - 6);
            else if (rowBottom > _scroll + Height)
                _scroll = rowBottom - Height + 10;
            if (_scroll > Math.Max(0, _contentHeight - Height))
                _scroll = Math.Max(0, _contentHeight - Height);
        }

        /// <summary>
        /// Narrowest tile that can show a legible caption. Below this the
        /// label degenerates into one letter plus an ellipsis, so named grids
        /// widen their cells to it.
        /// </summary>
        private const int NameMinTile = 44;

        private static bool ShowsNames(int tileWidth)
        {
            return SettingsStore.Current.ShowTileNames && tileWidth >= 16;
        }

        private static int IconSize(int tileWidth)
        {
            if (!ShowsNames(tileWidth))
                return Math.Max(8, tileWidth - 8);
            int size = Math.Max(12,
                Math.Min(70, (int)Math.Round(tileWidth * 0.52f)));
            // A left/right pair has to share the tile width, so each half
            // used to end up smaller than a single glyph and read as a
            // smudge. Paired tiles get a taller icon row (roughly half the
            // tile width per half) while the caption keeps its own strip.
            if (SettingsStore.Current.EnablePairedIcons)
                size = Math.Max(size, PairedHalf(tileWidth));
            // Never let the glyph overflow a narrow tile; the caption is
            // what the user asked for, the icon just has to stay legible.
            return Math.Min(size, Math.Max(8, tileWidth - 6));
        }

        /// <summary>
        /// Width of one half of a left/right pair when the pair is allowed to
        /// use the tile width with only a 2 px gutter. This is the largest a
        /// half can be, so the icon row grows to match it.
        /// </summary>
        private static int PairedHalf(int tileWidth)
        {
            return Math.Max(8, (tileWidth - 4) / 2);
        }

        private static bool IsPaired(ShelfItem item)
        {
            return SettingsStore.Current.EnablePairedIcons && item != null &&
                   item.HasPairedIcon;
        }

        /// <summary>
        /// Pairs get a 2 px gutter instead of the usual 4 px so both halves
        /// stay as large as the tile allows; singles keep the roomier inset.
        /// </summary>
        private static Rectangle IconArea(Rectangle rect, int iconSize,
            bool names, ShelfItem item)
        {
            // A pair needs every pixel: the two halves can never exceed half
            // the tile width, so the usual 4 px inset is dropped to 1 px.
            int pad = IsPaired(item) ? 1 : 4;
            int y = names
                ? rect.Y + 4
                : rect.Y + Math.Max(0, (rect.Height - iconSize) / 2);
            return new Rectangle(rect.X + pad, y,
                Math.Max(4, rect.Width - pad * 2), iconSize);
        }

        /// <summary>
        /// Height of the caption band under a named tile. It scales with the
        /// tile so a tiny grid stays dense: one clipped line below 44 px, a
        /// comfortable two or three lines on roomier tiles.
        /// </summary>
        private static int NameStrip(int tileWidth)
        {
            if (tileWidth < 56) return 29;
            if (tileWidth < 72) return 33;
            return 38;
        }

        private static int CellHeight(int tileWidth)
        {
            if (!ShowsNames(tileWidth)) return tileWidth;
            return Math.Max(tileWidth, IconSize(tileWidth) + 4 +
                NameStrip(tileWidth));
        }

        private int EstimateHeight(int columns, int tileHeight, int headerHeight,
            int top, int gap, bool showSections)
        {
            int total = top;
            foreach (var section in _sectionOrder)
            {
                int count = _sectionCounts.TryGetValue(section, out var cached)
                    ? cached
                    : 0;
                if (count == 0) continue;
                int rows = (count + columns - 1) / columns;
                if (showSections) total += headerHeight;
                total += rows * tileHeight + Math.Max(0, rows - 1) * gap + 6;
            }
            return total + 8;
        }

        private void LayoutRows(List<string> sections)
        {
            _rows.Clear();
            _sectionOrder.Clear();
            _tileByItem.Clear();
            _sectionCounts.Clear();
            _contentHeight = 0;
            if (sections != null)
            {
                foreach (var s in sections)
                    if (!string.IsNullOrEmpty(s) && !_sectionOrder.Contains(s))
                        _sectionOrder.Add(s);
            }
            foreach (var item in _items)
            {
                string section = string.IsNullOrEmpty(item.Section) ? "Favourites" : item.Section;
                if (!_sectionOrder.Contains(section)) _sectionOrder.Add(section);
            }

            var grouped = new Dictionary<string, List<ShelfItem>>(
                StringComparer.OrdinalIgnoreCase);
            foreach (var item in _items)
            {
                string section = SectionOf(item);
                if (!grouped.TryGetValue(section, out var list))
                {
                    list = new List<ShelfItem>();
                    grouped[section] = list;
                }
                list.Add(item);
            }
            foreach (var pair in grouped) _sectionCounts[pair.Key] = pair.Value.Count;

            var settings = SettingsStore.Current;
            int configured = Math.Max(16, Math.Min(160, settings.TileSize));
            bool desiredNames = settings.ShowTileNames;
            // Negative values are meaningful: they let neighbouring tiles
            // overlap, so the step is clamped but the gap itself is not.
            int gapX = Math.Max(-24, Math.Min(24, settings.PaletteGapX));
            int gapY = Math.Max(-24, Math.Min(24, settings.PaletteGapY));
            int gap = gapX;
            int margin = Math.Max(2, Math.Min(20, gapX + 4));
            int columns;
            int tileW;
            int available = Math.Max(16, Width - margin * 2 - RightPad);
            int step = Math.Max(4, configured + gap);

            if (settings.AutoTileSize)
            {
                columns = Math.Max(1, (available + gap) / step);
                tileW = Math.Max(16,
                    (available - gap * (columns - 1)) / columns);
            }
            else
            {
                tileW = configured;
                columns = Math.Max(1, (available + gap) / step);
            }

            // A caption needs roughly 40 px to read: at the shipped 28 px
            // grid every label collapsed to a single letter with an ellipsis,
            // which looked exactly like "names do nothing". Widen the cell to
            // the readable minimum while the icon keeps the user's size, then
            // re-fit the column count so nothing spills off the panel.
            if (desiredNames && tileW < NameMinTile)
            {
                tileW = NameMinTile;
                step = Math.Max(4, tileW + gap);
                columns = Math.Max(1, (available + gap) / step);
            }

            _namesVisible = ShowsNames(tileW);
            _cellWidth = tileW;
            if (_namesVisible != desiredNames)
            {
                gap = gapX;
                margin = Math.Max(2, Math.Min(20, gapX + 4));
            }
            int tileH = CellHeight(tileW);
            int headerH = _namesVisible ? 28 : 24;
            int top = Math.Max(2, Math.Min(20, gapY + 4));

            foreach (var section in _sectionOrder)
            {
                if (!grouped.TryGetValue(section, out var items)) continue;
                if (items.Count == 0) continue;

                if (settings.ShowSections)
                {
                    _rows.Add(new Row
                    {
                        Section = section,
                        Top = top,
                        Height = headerH,
                        IsHeader = true
                    });
                    top += headerH;
                }

                int cols = 0;
                var row = new Row { Top = top, Height = tileH };
                foreach (var item in items)
                {
                    // A left/right pair occupies two cell slots so each half
                    // stays as large as a single battery icon instead of
                    // being squeezed into half a cell.
                    int need = Math.Min(columns, IsPaired(item) ? 2 : 1);
                    if (cols + need > columns)
                    {
                        _rows.Add(row);
                        top += tileH + gapY;
                        row = new Row { Top = top, Height = tileH };
                        cols = 0;
                    }
                    var tile = new Tile
                    {
                        Item = item,
                        Rect = new Rectangle(margin + cols * (tileW + gap), top,
                            need * (tileW + gap) - gap, tileH)
                    };
                    row.Tiles.Add(tile);
                    _tileByItem[tile.Item] = tile;
                    cols += need;
                }
                if (row.Tiles.Count > 0)
                {
                    _rows.Add(row);
                    top += tileH + gapY;
                }
                // Section tails never collapse even when rows overlap, so
                // the next header keeps a readable strip.
                top += Math.Max(2, gapY + 4);
            }

            _contentHeight = top + 8;
            _scroll = Math.Max(0, Math.Min(_scroll,
                Math.Max(0, _contentHeight - Height)));
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Relayout();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Brand.Paper);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.TranslateTransform(0, -_scroll);
            int clipTop = _scroll;
            int clipBottom = _scroll + ClientSize.Height;

            if (_items.Count == 0)
            {
                using (var brush = new SolidBrush(Brand.Grey))
                using (var format = new StringFormat
                {
                    Alignment = StringAlignment.Center,
                    LineAlignment = StringAlignment.Center
                })
                {
                    g.DrawString("没有匹配的收藏\n试试其它关键词", Font, brush,
                        new RectangleF(0, 20, Width, 120), format);
                }
                return;
            }

            foreach (var row in _rows)
            {
                if (row.Bottom < clipTop || row.Top > clipBottom) continue;
                if (row.IsHeader)
                {
                    var band = new Rectangle(8, row.Top, Math.Max(20, Width - 16), row.Height);
                    using (var brush = new SolidBrush(Color.FromArgb(174, 58, 46)))
                        g.FillRectangle(brush, band);
                    using (var brush = new SolidBrush(Color.White))
                    {
                        g.DrawString(row.Section, HeaderFont, brush, 16, row.Top + 5);
                    }
                    continue;
                }

                foreach (var tile in row.Tiles)
                {
                    DrawTile(g, tile);
                }
            }

            if (_dragging && _dragPoint != Point.Empty && _pressIndex >= 0 &&
                _pressIndex < _items.Count)
            {
                DrawGhost(g, _items[_pressIndex], _dragCopy);
            }
            else if (!_dragging && _hover >= 0 && _hover < _items.Count &&
                     _tileByItem.TryGetValue(_items[_hover], out var hoverTile))
            {
                // Painted last so the enlarged icon can overhang its tile
                // without the following rows covering it.
                int hoverUnit = IsPaired(_items[_hover])
                    ? _cellWidth
                    : hoverTile.Rect.Width;
                bool hoverNames = ShowsNames(hoverUnit);
                DrawHoverIcon(g, _items[_hover], hoverTile.Rect, hoverNames,
                    IconSize(hoverUnit));
            }
            if (_dragging && _drop != null)
            {
                var marker = DropMarker(_drop);
                if (!marker.IsEmpty)
                {
                    using (var brush = new SolidBrush(Brand.Coral))
                        g.FillRectangle(brush, marker);
                }
            }

            if (_contentHeight > Height)
            {
                int track = Height - 8;
                int thumb = Math.Max(28, (int)(track * (Height / (float)_contentHeight)));
                int maxScroll = Math.Max(1, _contentHeight - Height);
                int y = 4 + (int)((track - thumb) * (_scroll / (float)maxScroll));
                using (var brush = new SolidBrush(Color.FromArgb(50, Brand.Grey)))
                    g.FillRectangle(brush, Width - 7, y, 4, thumb);
            }
        }

        private void DrawGhost(Graphics g, ShelfItem item, bool copy)
        {
            int tileW = Math.Max(16, _cellWidth);
            int iconSize = IconSize(tileW);
            int tileH = CellHeight(tileW);
            // A paired battery keeps both full-size halves side by side, so
            // the ghost is two cells wide instead of squeezing the pair.
            int ghostW = IsPaired(item) ? tileW * 2 + 2 : tileW;
            var rect = new Rectangle(_dragPoint.X - ghostW / 2,
                _dragPoint.Y + _scroll - tileH / 2, tileW, tileH);
            rect.Width = ghostW;
            using (var brush = new SolidBrush(Color.FromArgb(214, Brand.Paper)))
            using (var pen = new Pen(copy ? Color.FromArgb(40, 150, 90) : Brand.Coral, 1.4f))
            using (var path = Rounded(rect, 8))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
            if (copy)
            {
                using (var brush = new SolidBrush(Color.FromArgb(40, 150, 90)))
                    g.DrawString("复制", Font, brush, rect.X + 4, rect.Y + 2);
            }
            var iconArea = IconArea(rect, iconSize, ShowsNames(tileW), item);
            DrawItemIcons(g, item, iconArea);
            if (ShowsNames(tileW))
            {
                int top = rect.Y + iconSize + 3;
                var textRect = new Rectangle(rect.X + 2, top,
                    Math.Max(8, rect.Width - 4),
                    Math.Max(9, rect.Bottom - top - 1));
                var flags = TextFormatFlags.HorizontalCenter |
                            TextFormatFlags.Top |
                            TextFormatFlags.EndEllipsis |
                            TextFormatFlags.NoPrefix;
                if (textRect.Height >= 20) flags |= TextFormatFlags.WordBreak;
                TextRenderer.DrawText(g, item.Name, Font, textRect,
                    Brand.Ink, flags);
            }
        }

        private void DrawTile(Graphics g, Tile tile)
        {
            int index = _itemIndex.TryGetValue(tile.Item, out var found)
                ? found
                : -1;
            bool hover = index == _hover;
            bool selected = index == _selected;
            var rect = tile.Rect;

            if (hover || selected)
            {
                using (var path = Rounded(rect, 8))
                using (var brush = new SolidBrush(selected ? Brand.CoralSoft : Brand.Hover))
                using (var pen = new Pen(selected ? Color.FromArgb(120, Brand.Coral) : Brand.Line))
                {
                    g.FillPath(brush, path);
                    g.DrawPath(pen, path);
                }
            }

            // A paired tile spans two cell slots; its icons must be sized
            // from the single-cell width so both halves match a single
            // battery icon exactly.
            int unitWidth = IsPaired(tile.Item) ? _cellWidth : rect.Width;
            bool paired = IsPaired(tile.Item);
            bool names = ShowsNames(unitWidth);
            int iconSize = IconSize(unitWidth);
            if (hover && !_dragging)
            {
                // The enlarged glyph is painted after every tile, otherwise
                // the next row's background would cover it.
            }
            else
            {
                var iconArea = IconArea(rect, iconSize, names, tile.Item);
                DrawItemIcons(g, tile.Item, iconArea);
            }

            if (names)
            {
                float fontSize = Math.Max(7.2f,
                    Math.Min(10.5f, rect.Width / 8.2f));
                int top = rect.Y + iconSize + 3;
                var textRect = new Rectangle(rect.X + 2, top,
                    Math.Max(8, rect.Width - 4),
                    Math.Max(9, rect.Bottom - top - 1));
                // Two lines once the caption strip is tall enough for them;
                // tiny tiles keep a single ellipsised line so rows stay
                // dense.
                var flags = TextFormatFlags.HorizontalCenter |
                            TextFormatFlags.Top |
                            TextFormatFlags.EndEllipsis |
                            TextFormatFlags.NoPrefix;
                if (textRect.Height >= 20) flags |= TextFormatFlags.WordBreak;
                TextRenderer.DrawText(g, tile.Item.Name, NameFont(fontSize),
                    textRect, Brand.Ink, flags);
            }

            if (!string.IsNullOrEmpty(tile.Item.Objects.FirstOrDefault()?.Xml) &&
                rect.Width >= 24)
            {
                using (var brush = new SolidBrush(Brand.Coral))
                    g.FillEllipse(brush, rect.X + 5, rect.Y + 5, 4, 4);
            }
        }

        /// <summary>
        /// Draws the hovered tile's icon enlarged around the tile centre plus
        /// a soft halo, so the glyph reads clearly without shifting the grid.
        /// </summary>
        private void DrawHoverIcon(Graphics g, ShelfItem item, Rectangle tile,
            bool names, int iconSize)
        {
            bool paired = IsPaired(item);
            int percent = Math.Max(100, Math.Min(200,
                SettingsStore.Current.HoverZoom));
            float scale = percent / 100f;
            int size = Math.Max(iconSize, (int)Math.Round(iconSize * scale));
            int cx = tile.X + tile.Width / 2;
            int cy = names
                ? tile.Y + 4 + iconSize / 2
                : tile.Y + tile.Height / 2;

            // The grid is painted inside a TranslateTransform(0, -_scroll),
            // so the halo and the glyph are in content coordinates. Only
            // paint when the tile is actually on screen; the clip below is
            // also expressed in content coordinates for the same reason.
            var visible = new Rectangle(0, _scroll, ClientSize.Width,
                ClientSize.Height);
            if (!visible.IntersectsWith(tile)) return;

            var halo = new Rectangle(cx - size / 2 - 5, cy - size / 2 - 5,
                size + 10, size + 10);
            if (halo.Width > 0 && halo.Height > 0)
            {
                using (var path = Rounded(halo, 7))
                using (var brush = new SolidBrush(Color.FromArgb(238, Color.White)))
                using (var pen = new Pen(Color.FromArgb(150, Brand.Coral), 1.3f))
                {
                    g.FillPath(brush, path);
                    g.DrawPath(pen, path);
                }
            }

            // A pair is drawn as two full-size halves, so the hovered glyph
            // gets a two-cell-wide area instead of a square that would
            // squeeze both halves together.
            var area = new Rectangle(
                cx - (paired ? size + 1 : size / 2),
                cy - size / 2,
                paired ? size * 2 + 2 : size,
                size);
            var state = g.Save();
            try
            {
                // ClientRectangle is in control coordinates; the graphics
                // transform is already scrolled, so using it here shifted
                // the clip up by _scroll and silently cut the glyph away
                // from every hovered tile below the first screenful. That
                // is why a hovered tile showed the halo but no icon.
                g.SetClip(visible, CombineMode.Intersect);
                DrawItemIcons(g, item, area);
            }
            finally
            {
                g.Restore(state);
            }
        }

        private Bitmap IconFor(ShelfItem item)
        {
            if (item == null) return Brand.PlaceholderIcon(34);
            if (_icons.TryGetValue(item.Id, out var cached)) return cached;

            // Shared with the library editor so both surfaces always agree.
            Bitmap bitmap = StarterLibrary.ResolveIcon(item);
            if (bitmap == null) bitmap = Brand.PlaceholderIcon(34);
            _icons[item.Id] = bitmap;
            return bitmap;
        }

        private void DrawItemIcons(Graphics g, ShelfItem item, Rectangle area)
        {
            var settings = SettingsStore.Current;
            if (settings.EnablePairedIcons && item != null && item.HasPairedIcon &&
                area.Width >= 12 && area.Height >= 9)
            {
                var left = SideIconFor(item.LeftIcon, item.Id + ":L");
                var right = SideIconFor(item.RightIcon, item.Id + ":R");
                if (left != null || right != null)
                {
                    int link = left != null && right != null
                        ? Math.Max(1, Math.Min(5, area.Width / 16))
                        : 0;
                    int size = Math.Max(8, Math.Min(area.Height,
                        (area.Width - link) / 2));
                    int y = area.Y + Math.Max(0, (area.Height - size) / 2);
                    if (left != null && right != null)
                    {
                        int pairWidth = size * 2 + link;
                        int x = area.X + Math.Max(0, (area.Width - pairWidth) / 2);
                        // Fill the tile: the halves are drawn edge to edge so
                        // both custom icons stay legible instead of sitting
                        // in a wide margin.
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(left, new Rectangle(x, y, size, size));
                        g.DrawImage(right, new Rectangle(
                            x + size + link, y, size, size));
                        // A short coral rule ties the two halves together so
                        // a paired icon still reads as one group at 16 px.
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
            if (_icons.TryGetValue(key, out var cached)) return cached;
            var bitmap = StarterLibrary.DecodeIcon(base64);
            if (bitmap != null) _icons[key] = bitmap;
            return bitmap;
        }

        /// <summary>
        /// Releases every cached bitmap. Called whenever the item list is
        /// rebuilt, otherwise each refresh leaks a bitmap per icon.
        /// </summary>
        private void DisposeIcons()
        {
            foreach (var bitmap in _icons.Values)
            {
                try { bitmap.Dispose(); } catch { }
            }
            _icons.Clear();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_pressIndex >= 0 && (e.Button & MouseButtons.Left) == MouseButtons.Left)
            {
                if (!_dragging && ReorderEnabled &&
                    Math.Abs(e.X - _pressPoint.X) + Math.Abs(e.Y - _pressPoint.Y) > 6)
                {
                    _dragging = true;
                    _dragCopy = (ModifierKeys & Keys.Alt) == Keys.Alt;
                    Capture = true;
                    Cursor = Cursors.SizeAll;
                }
                if (_dragging)
                {
                    _dragPoint = e.Location;
                    _drop = FindDrop(e.Location);
                    Invalidate();
                }
                return;
            }

            int index = HitTest(e.Location);
            if (index != _hover)
            {
                _hover = index;
                Cursor = index >= 0 ? Cursors.Hand : Cursors.Default;
                HoverItemChanged?.Invoke(index >= 0 && index < _items.Count
                    ? _items[index]
                    : null);
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != -1 && !_dragging)
            {
                _hover = -1;
                HoverItemChanged?.Invoke(null);
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button == MouseButtons.Right)
            {
                string section = HeaderAt(e.Location);
                if (!string.IsNullOrEmpty(section))
                {
                    SectionMenuRequested?.Invoke(section,
                        PointToScreen(e.Location));
                    return;
                }
            }
            int index = HitTest(e.Location);
            if (index < 0)
            {
                if (e.Button == MouseButtons.Right)
                    BlankAreaMenuRequested?.Invoke(PointToScreen(e.Location));
                return;
            }

            _selected = index;
            Invalidate();

            if (e.Button == MouseButtons.Right)
            {
                ItemMenuRequested?.Invoke(_items[index], PointToScreen(e.Location));
                return;
            }

            if (e.Button == MouseButtons.Left)
            {
                _pressIndex = index;
                _pressPoint = e.Location;
                _dragPoint = Point.Empty;
                _drop = null;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;

            int index = _pressIndex;
            bool dragged = _dragging;
            var drop = _drop;
            bool copy = _dragCopy;
            _pressIndex = -1;
            _dragging = false;
            _dragCopy = false;
            _dragPoint = Point.Empty;
            _drop = null;
            Capture = false;

            if (dragged)
            {
                if (drop != null && index >= 0 && index < _items.Count)
                {
                    if (copy) ItemCopied?.Invoke(_items[index], drop.Section, drop.Index);
                    else ItemMoved?.Invoke(_items[index], drop.Section, drop.Index);
                }
                Cursor = Cursors.Default;
                Invalidate();
                return;
            }

            if (index >= 0 && index < _items.Count)
                ItemActivated?.Invoke(_items[index]);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if ((ModifierKeys & Keys.Control) == Keys.Control)
            {
                ChangeIconSize(e.Delta > 0 ? 8 : -8);
                return;
            }

            base.OnMouseWheel(e);
            _scroll -= e.Delta;
            _scroll = Math.Max(0, Math.Min(Math.Max(0, _contentHeight - Height), _scroll));
            Invalidate();
        }

        public void ChangeIconSize(int delta)
        {
            var settings = SettingsStore.Current;
            int next = Math.Max(16, Math.Min(160, settings.TileSize + delta));
            if (next == settings.TileSize) return;
            settings.TileSize = next;
            SettingsStore.Save();
            Relayout();
        }

        private int HitTest(Point point)
        {
            point.Y += _scroll;
            foreach (var row in _rows)
            {
                if (row.Bottom < point.Y) continue;
                if (row.Top > point.Y) break;
                foreach (var tile in row.Tiles)
                {
                    if (tile.Rect.Contains(point))
                        return _itemIndex.TryGetValue(tile.Item, out var index)
                            ? index
                            : -1;
                }
            }
            return -1;
        }

        private string HeaderAt(Point point)
        {
            point.Y += _scroll;
            foreach (var row in _rows)
            {
                if (!row.IsHeader) continue;
                if (point.Y >= row.Top && point.Y <= row.Bottom)
                    return row.Section;
            }
            return null;
        }

        private DropTarget FindDrop(Point point)
        {
            point.Y += _scroll;
            foreach (var row in _rows)
            {
                if (row.IsHeader && point.Y >= row.Top && point.Y <= row.Bottom)
                    return new DropTarget(row.Section, 0);
            }

            foreach (var row in _rows)
            {
                if (row.IsHeader || row.Tiles.Count == 0) continue;
                if (point.Y < row.Top || point.Y > row.Bottom) continue;

                string section = SectionOf(row.Tiles[0].Item);
                var items = SectionItems(section);
                foreach (var tile in row.Tiles)
                {
                    if (point.X < tile.Rect.Left + tile.Rect.Width / 2)
                        return new DropTarget(section, items.IndexOf(tile.Item));
                }
                return new DropTarget(section, items.IndexOf(row.Tiles.Last().Item) + 1);
            }

            if (_items.Count > 0)
            {
                var last = _items[_items.Count - 1];
                string section = SectionOf(last);
                return new DropTarget(section, SectionItems(section).Count);
            }
            return null;
        }

        private List<ShelfItem> SectionItems(string section)
        {
            return _items.Where(i =>
                string.Equals(SectionOf(i), section, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        private Rectangle DropMarker(DropTarget drop)
        {
            var items = SectionItems(drop.Section);
            if (items.Count == 0) return Rectangle.Empty;
            int index = Math.Max(0, Math.Min(drop.Index, items.Count));
            Tile tile;
            if (index < items.Count)
                tile = FindTile(items[index]);
            else
                tile = FindTile(items[items.Count - 1]);
            if (tile == null) return Rectangle.Empty;
            int x = index < items.Count ? tile.Rect.Left - 2 : tile.Rect.Right + 1;
            return new Rectangle(x, tile.Rect.Top, 3, tile.Rect.Height);
        }

        private Tile FindTile(ShelfItem item)
        {
            return item != null && _tileByItem.TryGetValue(item, out var tile)
                ? tile
                : null;
        }

        private static string SectionOf(ShelfItem item)
        {
            return string.IsNullOrEmpty(item?.Section)
                ? "Favourites"
                : item.Section;
        }

        private Font HeaderFont =>
            _headerFont ?? (_headerFont =
                Fonts.Create(Font.FontFamily, 8.5f, FontStyle.Bold));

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
                DisposeIcons();
            }
            base.Dispose(disposing);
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
