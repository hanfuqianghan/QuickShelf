using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace QuickShelf
{
    internal static class Brand
    {
        public static readonly Color Ink = Color.FromArgb(34, 36, 41);
        public static readonly Color Paper = Color.FromArgb(250, 249, 246);
        public static readonly Color Coral = Color.FromArgb(240, 96, 78);
        public static readonly Color CoralSoft = Color.FromArgb(255, 226, 219);
        public static readonly Color Grey = Color.FromArgb(138, 141, 148);
        public static readonly Color Line = Color.FromArgb(226, 223, 216);
        public static readonly Color Hover = Color.FromArgb(244, 240, 232);

        private static Bitmap _icon;
        private static Bitmap _viewportIcon;
        private static readonly Dictionary<string, Bitmap> Cache =
            new Dictionary<string, Bitmap>(StringComparer.Ordinal);

        public static Bitmap Icon
        {
            get
            {
                if (_icon == null) _icon = DrawIcon(24);
                return _icon;
            }
        }

        public static Bitmap ViewportIcon
        {
            get
            {
                if (_viewportIcon == null) _viewportIcon = DrawViewportIcon(24);
                return _viewportIcon;
            }
        }

        public static Bitmap SnapIcon =>
            Cached("snap", DrawSnapIcon);
        public static Bitmap CaptureIcon =>
            Cached("capture", DrawCaptureIcon);
        public static Bitmap BatchCaptureIcon =>
            Cached("batch", DrawBatchIcon);
        public static Bitmap LibraryAddIcon =>
            Cached("libraryAdd", DrawLibraryAddIcon);
        public static Bitmap SectionIcon =>
            Cached("section", DrawSectionIcon);
        public static Bitmap GroupIcon =>
            Cached("group", DrawGroupIcon);
        public static Bitmap HiddenSectionIcon =>
            Cached("hiddenSection", DrawHiddenSectionIcon);
        public static Bitmap RenameIcon =>
            Cached("rename", DrawRenameIcon);
        public static Bitmap MoveUpIcon =>
            Cached("moveUp", DrawMoveUpIcon);
        public static Bitmap MoveDownIcon =>
            Cached("moveDown", DrawMoveDownIcon);
        public static Bitmap MoveIcon =>
            Cached("move", DrawMoveIcon);
        public static Bitmap DeleteIcon =>
            Cached("delete", DrawDeleteIcon);
        public static Bitmap DuplicateIcon =>
            Cached("duplicate", DrawDuplicateIcon);
        public static Bitmap ConfigIcon =>
            Cached("config", DrawConfigIcon);
        public static Bitmap ExportIcon =>
            Cached("export", DrawExportIcon);
        public static Bitmap ImportIcon =>
            Cached("import", DrawImportIcon);
        public static Bitmap SettingsIcon =>
            Cached("settings", DrawSettingsIcon);
        public static Bitmap PropertiesIcon =>
            Cached("properties", DrawPropertiesIcon);
        public static Bitmap UpdateIcon =>
            Cached("update", DrawUpdateIcon);
        public static Bitmap PaletteIcon =>
            Cached("palette", DrawPaletteIcon);
        public static Bitmap NamesIcon =>
            Cached("names", DrawNamesIcon);
        public static Bitmap WireStyleIcon =>
            Cached("wireStyle", DrawWireStyleIcon);
        public static Bitmap SegmentedWireIcon =>
            Cached("segmented", DrawSegmentedWireIcon);
        /// <summary>
        /// A battery body with a downward pick arrow: the "pick selected
        /// batteries into favourites" toolbar toggle. Uses the same coral
        /// body / ink label language as the component-name glyph.
        /// </summary>
        public static Bitmap PickCaptureIcon =>
            Cached("pickCapture", DrawPickCaptureIcon);
        public static Bitmap CommandBarIcon =>
            Cached("commandBar", DrawCommandBarIcon);
        /// <summary>
        /// Battery with its name written above it: the "show component names"
        /// toolbar toggle.
        /// </summary>
        public static Bitmap ComponentNameIcon =>
            Cached("componentName", DrawComponentNameIcon);

        /// <summary>
        /// Toolbar glyph that shows the style currently in effect: a bold
        /// stroke for thick, a hairline for thin and a dotted line with a
        /// port dot for wireless.
        /// </summary>
        public static Bitmap WireStyleIconFor(WireStyle style)
        {
            switch (style)
            {
                case WireStyle.Thin:
                    return Cached("wireStyleThin", DrawWireStyleThinIcon);
                case WireStyle.None:
                    return Cached("wireStyleNone", DrawWireStyleNoneIcon);
                default:
                    return WireStyleIcon;
            }
        }

        private static Bitmap Cached(string key,
            Action<Graphics, float> paint)
        {
            if (Cache.TryGetValue(key, out var bitmap)) return bitmap;
            bitmap = new Bitmap(24, 24);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);
                paint(g, 1f);
            }
            Cache[key] = bitmap;
            return bitmap;
        }

        private static Pen Pen(Color color, float width, float scale,
            bool round = true)
        {
            var pen = new Pen(color, width * scale);
            if (round)
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
            }
            return pen;
        }

        private static void DrawCaptureIcon(Graphics g, float s)
        {
            using (var pen = Pen(Coral, 1.8f, s))
            {
                g.DrawLine(pen, 3 * s, 8 * s, 3 * s, 3 * s);
                g.DrawLine(pen, 3 * s, 3 * s, 8 * s, 3 * s);
                g.DrawLine(pen, 16 * s, 3 * s, 21 * s, 3 * s);
                g.DrawLine(pen, 21 * s, 3 * s, 21 * s, 8 * s);
                g.DrawLine(pen, 21 * s, 16 * s, 21 * s, 21 * s);
                g.DrawLine(pen, 21 * s, 21 * s, 16 * s, 21 * s);
                g.DrawLine(pen, 8 * s, 21 * s, 3 * s, 21 * s);
                g.DrawLine(pen, 3 * s, 21 * s, 3 * s, 16 * s);
            }
            using (var brush = new SolidBrush(Ink))
                g.FillEllipse(brush, 9.5f * s, 9.5f * s, 5 * s, 5 * s);
        }

        private static void DrawBatchIcon(Graphics g, float s)
        {
            using (var back = new SolidBrush(CoralSoft))
            using (var outline = Pen(Line, 1.3f, s))
            {
                g.FillRectangle(back, 7 * s, 3 * s, 13 * s, 10 * s);
                g.DrawRectangle(outline, 7 * s, 3 * s, 13 * s, 10 * s);
                g.FillRectangle(back, 4 * s, 7 * s, 13 * s, 10 * s);
                g.DrawRectangle(outline, 4 * s, 7 * s, 13 * s, 10 * s);
            }
            using (var card = new SolidBrush(Color.White))
            using (var accent = Pen(Coral, 1.7f, s))
            using (var outline = Pen(Ink, 1.2f, s))
            {
                g.FillRectangle(card, 2 * s, 11 * s, 14 * s, 10 * s);
                g.DrawRectangle(outline, 2 * s, 11 * s, 14 * s, 10 * s);
                g.DrawLine(accent, 5 * s, 17.5f * s, 13 * s, 17.5f * s);
                g.DrawLine(accent, 5 * s, 14.5f * s, 10 * s, 14.5f * s);
            }
            using (var plus = Pen(Coral, 1.9f, s))
            {
                g.DrawLine(plus, 19 * s, 16 * s, 19 * s, 22 * s);
                g.DrawLine(plus, 16 * s, 19 * s, 22 * s, 19 * s);
            }
        }

        private static void DrawLibraryAddIcon(Graphics g, float s)
        {
            using (var tile = new SolidBrush(CoralSoft))
            using (var outline = Pen(Ink, 1.25f, s))
            {
                foreach (var x in new[] { 3f, 11.5f })
                {
                    g.FillRectangle(tile, x * s, 3 * s, 7 * s, 7 * s);
                    g.DrawRectangle(outline, x * s, 3 * s, 7 * s, 7 * s);
                }
                foreach (var y in new[] { 11.5f })
                {
                    g.FillRectangle(tile, 3 * s, y * s, 7 * s, 7 * s);
                    g.DrawRectangle(outline, 3 * s, y * s, 7 * s, 7 * s);
                }
            }
            using (var plus = Pen(Coral, 2.1f, s))
            {
                g.DrawLine(plus, 18.5f * s, 12.5f * s, 18.5f * s, 20.5f * s);
                g.DrawLine(plus, 14.5f * s, 16.5f * s, 22.5f * s, 16.5f * s);
            }
        }

        private static void DrawSectionIcon(Graphics g, float s)
        {
            using (var folder = new SolidBrush(CoralSoft))
            using (var outline = Pen(Ink, 1.4f, s))
            using (var path = RoundedRectangle(
                       new RectangleF(2.5f * s, 6 * s, 17 * s, 13 * s),
                       2.2f * s))
            {
                g.FillPath(folder, path);
                g.DrawPath(outline, path);
                g.DrawLine(outline, 3.5f * s, 6 * s, 3.5f * s, 4.5f * s);
                g.DrawLine(outline, 3.5f * s, 4.5f * s, 9 * s, 4.5f * s);
                g.DrawLine(outline, 9 * s, 4.5f * s, 11 * s, 6 * s);
            }
            using (var plus = Pen(Coral, 1.8f, s))
            {
                g.DrawLine(plus, 11 * s, 10.5f * s, 11 * s, 16.5f * s);
                g.DrawLine(plus, 8 * s, 13.5f * s, 14 * s, 13.5f * s);
            }
        }

        /// <summary>
        /// Two small tiles joined by a wire: the "save selection as a group"
        /// glyph, distinct from the single framed capture icon.
        /// </summary>
        private static void DrawGroupIcon(Graphics g, float s)
        {
            using (var body = new SolidBrush(CoralSoft))
            using (var outline = Pen(Ink, 1.3f, s))
            {
                var left = RoundedRectangle(
                    new RectangleF(2.5f * s, 6 * s, 7 * s, 7 * s), 1.6f * s);
                var right = RoundedRectangle(
                    new RectangleF(14.5f * s, 11 * s, 7 * s, 7 * s), 1.6f * s);
                g.FillPath(body, left);
                g.DrawPath(outline, left);
                g.FillPath(body, right);
                g.DrawPath(outline, right);
            }
            using (var wire = Pen(Coral, 1.8f, s))
            {
                g.DrawLine(wire, 9.5f * s, 9.5f * s, 12 * s, 9.5f * s);
                g.DrawLine(wire, 12 * s, 9.5f * s, 12 * s, 14.5f * s);
                g.DrawLine(wire, 12 * s, 14.5f * s, 14.5f * s, 14.5f * s);
            }
        }

        /// <summary>
        /// Folder with a struck-through eye: hide / reveal a library section.
        /// </summary>
        private static void DrawHiddenSectionIcon(Graphics g, float s)
        {
            using (var folder = new SolidBrush(CoralSoft))
            using (var outline = Pen(Ink, 1.4f, s))
            using (var path = RoundedRectangle(
                       new RectangleF(2.5f * s, 7 * s, 13 * s, 12 * s),
                       2.2f * s))
            {
                g.FillPath(folder, path);
                g.DrawPath(outline, path);
                g.DrawLine(outline, 3.5f * s, 7 * s, 3.5f * s, 5.5f * s);
                g.DrawLine(outline, 3.5f * s, 5.5f * s, 8 * s, 5.5f * s);
                g.DrawLine(outline, 8 * s, 5.5f * s, 9.8f * s, 7 * s);
            }
            using (var eye = Pen(Coral, 1.6f, s))
            {
                g.DrawArc(eye, 14.2f * s, 12 * s, 8 * s, 6 * s, 200, 140);
                g.DrawArc(eye, 14.2f * s, 12 * s, 8 * s, 6 * s, 20, 140);
            }
            using (var slash = Pen(Ink, 1.6f, s))
                g.DrawLine(slash, 14.5f * s, 18.5f * s, 21.5f * s, 11.5f * s);
        }

        private static void DrawRenameIcon(Graphics g, float s)
        {
            using (var body = new SolidBrush(CoralSoft))
            using (var outline = Pen(Ink, 1.4f, s))
            using (var pencil = RoundedRectangle(
                       new RectangleF(4 * s, 14 * s, 14 * s, 5 * s),
                       1.2f * s))
            {
                g.FillPath(body, pencil);
                g.DrawPath(outline, pencil);
            }
            using (var tip = new SolidBrush(Coral))
                g.FillPolygon(tip, new[]
                {
                    new PointF(18 * s, 14.4f * s),
                    new PointF(21.5f * s, 10.5f * s),
                    new PointF(20 * s, 17.5f * s)
                });
            using (var line = Pen(Ink, 1.2f, s))
                g.DrawLine(line, 6 * s, 20 * s, 16 * s, 20 * s);
        }

        private static void DrawMoveUpIcon(Graphics g, float s)
        {
            using (var pen = Pen(Coral, 2.1f, s))
            {
                g.DrawLine(pen, 12 * s, 20 * s, 12 * s, 5 * s);
                g.DrawLine(pen, 6 * s, 11 * s, 12 * s, 5 * s);
                g.DrawLine(pen, 18 * s, 11 * s, 12 * s, 5 * s);
            }
        }

        private static void DrawMoveDownIcon(Graphics g, float s)
        {
            using (var pen = Pen(Coral, 2.1f, s))
            {
                g.DrawLine(pen, 12 * s, 4 * s, 12 * s, 19 * s);
                g.DrawLine(pen, 6 * s, 13 * s, 12 * s, 19 * s);
                g.DrawLine(pen, 18 * s, 13 * s, 12 * s, 19 * s);
            }
        }

        private static void DrawMoveIcon(Graphics g, float s)
        {
            using (var folder = new SolidBrush(CoralSoft))
            using (var outline = Pen(Ink, 1.35f, s))
            using (var path = RoundedRectangle(
                       new RectangleF(2 * s, 7 * s, 14 * s, 12 * s),
                       2 * s))
            {
                g.FillPath(folder, path);
                g.DrawPath(outline, path);
                g.DrawLine(outline, 3 * s, 7 * s, 3 * s, 5 * s);
                g.DrawLine(outline, 3 * s, 5 * s, 8 * s, 5 * s);
                g.DrawLine(outline, 8 * s, 5 * s, 10 * s, 7 * s);
            }
            using (var pen = Pen(Coral, 1.9f, s))
            {
                g.DrawLine(pen, 15 * s, 15 * s, 22 * s, 15 * s);
                g.DrawLine(pen, 19 * s, 12 * s, 22 * s, 15 * s);
                g.DrawLine(pen, 19 * s, 18 * s, 22 * s, 15 * s);
            }
        }

        private static void DrawDeleteIcon(Graphics g, float s)
        {
            using (var pen = Pen(Ink, 1.6f, s))
            {
                g.DrawLine(pen, 5 * s, 7 * s, 19 * s, 7 * s);
                g.DrawLine(pen, 9 * s, 7 * s, 9 * s, 4 * s);
                g.DrawLine(pen, 9 * s, 4 * s, 15 * s, 4 * s);
                g.DrawLine(pen, 15 * s, 4 * s, 15 * s, 7 * s);
            }
            using (var body = new SolidBrush(CoralSoft))
            using (var outline = Pen(Coral, 1.5f, s))
            using (var path = RoundedRectangle(
                       new RectangleF(6 * s, 8 * s, 12 * s, 12 * s),
                       2 * s))
            {
                g.FillPath(body, path);
                g.DrawPath(outline, path);
            }
            using (var pen = Pen(Coral, 1.25f, s))
            {
                g.DrawLine(pen, 10 * s, 11 * s, 10 * s, 17 * s);
                g.DrawLine(pen, 14 * s, 11 * s, 14 * s, 17 * s);
            }
        }

        private static void DrawDuplicateIcon(Graphics g, float s)
        {
            using (var back = new SolidBrush(CoralSoft))
            using (var outline = Pen(Ink, 1.25f, s))
            {
                g.FillRectangle(back, 4 * s, 3 * s, 12 * s, 12 * s);
                g.DrawRectangle(outline, 4 * s, 3 * s, 12 * s, 12 * s);
                g.FillRectangle(back, 9 * s, 9 * s, 12 * s, 12 * s);
                g.DrawRectangle(outline, 9 * s, 9 * s, 12 * s, 12 * s);
            }
            using (var pen = Pen(Coral, 1.7f, s))
            {
                g.DrawLine(pen, 12 * s, 15 * s, 18 * s, 15 * s);
                g.DrawLine(pen, 15 * s, 12 * s, 15 * s, 18 * s);
            }
            using (var line = Pen(Coral, 1.35f, s))
            {
                g.DrawLine(line, 3 * s, 21 * s, 9 * s, 21 * s);
                g.DrawLine(line, 4.5f * s, 19.5f * s, 7.5f * s, 22.5f * s);
            }
        }

        private static void DrawConfigIcon(Graphics g, float s)
        {
            using (var box = new SolidBrush(CoralSoft))
            using (var outline = Pen(Ink, 1.35f, s))
            {
                g.FillRectangle(box, 3 * s, 7 * s, 18 * s, 13 * s);
                g.DrawRectangle(outline, 3 * s, 7 * s, 18 * s, 13 * s);
                g.FillRectangle(box, 2 * s, 4 * s, 20 * s, 5 * s);
                g.DrawRectangle(outline, 2 * s, 4 * s, 20 * s, 5 * s);
                g.DrawLine(outline, 12 * s, 9 * s, 12 * s, 20 * s);
            }
            using (var pen = Pen(Coral, 1.8f, s))
                g.DrawLine(pen, 9 * s, 2 * s, 15 * s, 2 * s);
        }

        private static void DrawExportIcon(Graphics g, float s)
        {
            using (var tray = Pen(Ink, 1.5f, s))
            {
                g.DrawLine(tray, 4 * s, 13 * s, 4 * s, 20 * s);
                g.DrawLine(tray, 4 * s, 20 * s, 20 * s, 20 * s);
                g.DrawLine(tray, 20 * s, 20 * s, 20 * s, 13 * s);
            }
            using (var arrow = Pen(Coral, 2f, s))
            {
                g.DrawLine(arrow, 12 * s, 17 * s, 12 * s, 4 * s);
                g.DrawLine(arrow, 7 * s, 9 * s, 12 * s, 4 * s);
                g.DrawLine(arrow, 17 * s, 9 * s, 12 * s, 4 * s);
            }
        }

        private static void DrawImportIcon(Graphics g, float s)
        {
            using (var tray = Pen(Ink, 1.5f, s))
            {
                g.DrawLine(tray, 4 * s, 13 * s, 4 * s, 20 * s);
                g.DrawLine(tray, 4 * s, 20 * s, 20 * s, 20 * s);
                g.DrawLine(tray, 20 * s, 20 * s, 20 * s, 13 * s);
            }
            using (var arrow = Pen(Coral, 2f, s))
            {
                g.DrawLine(arrow, 12 * s, 4 * s, 12 * s, 17 * s);
                g.DrawLine(arrow, 7 * s, 12 * s, 12 * s, 17 * s);
                g.DrawLine(arrow, 17 * s, 12 * s, 12 * s, 17 * s);
            }
        }

        private static void DrawSettingsIcon(Graphics g, float s)
        {
            using (var pen = Pen(Ink, 1.5f, s))
            {
                g.DrawLine(pen, 4 * s, 7 * s, 20 * s, 7 * s);
                g.DrawLine(pen, 4 * s, 12 * s, 20 * s, 12 * s);
                g.DrawLine(pen, 4 * s, 17 * s, 20 * s, 17 * s);
            }
            using (var knob = new SolidBrush(Coral))
            {
                g.FillEllipse(knob, 7 * s, 4.5f * s, 5 * s, 5 * s);
                g.FillEllipse(knob, 13 * s, 9.5f * s, 5 * s, 5 * s);
                g.FillEllipse(knob, 8 * s, 14.5f * s, 5 * s, 5 * s);
            }
        }

        private static void DrawPropertiesIcon(Graphics g, float s)
        {
            using (var pen = Pen(Ink, 1.4f, s))
            {
                g.DrawLine(pen, 3 * s, 8 * s, 21 * s, 8 * s);
                g.DrawLine(pen, 3 * s, 16 * s, 21 * s, 16 * s);
            }
            using (var knob = new SolidBrush(Coral))
            {
                g.FillRectangle(knob, 8 * s, 4.5f * s, 4 * s, 7 * s);
                g.FillRectangle(knob, 14 * s, 12.5f * s, 4 * s, 7 * s);
            }
        }

        private static void DrawUpdateIcon(Graphics g, float s)
        {
            using (var pen = Pen(Coral, 1.9f, s))
            {
                g.DrawArc(pen, 4 * s, 4 * s, 16 * s, 16 * s, 35, 285);
                g.DrawLine(pen, 18.5f * s, 3.5f * s, 20 * s, 8 * s);
                g.DrawLine(pen, 20 * s, 8 * s, 15.5f * s, 8.5f * s);
            }
            using (var brush = new SolidBrush(Ink))
                g.FillEllipse(brush, 9 * s, 9 * s, 6 * s, 6 * s);
        }

        private static void DrawPaletteIcon(Graphics g, float s)
        {
            using (var brush = new SolidBrush(Coral))
            using (var ink = new SolidBrush(Ink))
            {
                for (int row = 0; row < 3; row++)
                for (int col = 0; col < 3; col++)
                {
                    var brushToUse = (row + col) % 3 == 0 ? ink : brush;
                    g.FillEllipse(brushToUse,
                        (4.5f + col * 6f) * s,
                        (4.5f + row * 6f) * s,
                        3.2f * s, 3.2f * s);
                }
            }
        }

        private static void DrawNamesIcon(Graphics g, float s)
        {
            using (var font = Fonts.Create("Segoe UI", 10.5f * s,
                       FontStyle.Bold, GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(Ink))
            {
                g.DrawString("Aa", font, brush, 1.2f * s, 4.5f * s);
            }
            using (var pen = Pen(Coral, 1.5f, s))
                g.DrawLine(pen, 4 * s, 20.5f * s, 20 * s, 20.5f * s);
        }

        private static void DrawSnapIcon(Graphics g, float s)
        {
            using (var magnet = Pen(Coral, 2.1f, s))
            {
                g.DrawArc(magnet, 4 * s, 3 * s, 16 * s, 13 * s, 180f, 180f);
                g.DrawLine(magnet, 4 * s, 9.5f * s, 4 * s, 18 * s);
                g.DrawLine(magnet, 20 * s, 9.5f * s, 20 * s, 18 * s);
            }
            using (var tip = Pen(Ink, 2.4f, s))
            {
                g.DrawLine(tip, 4 * s, 18 * s, 4 * s, 21 * s);
                g.DrawLine(tip, 20 * s, 18 * s, 20 * s, 21 * s);
            }
            using (var guide = Pen(Ink, 1.1f, s))
            {
                guide.DashStyle = DashStyle.Dash;
                g.DrawLine(guide, 2 * s, 12 * s, 22 * s, 12 * s);
            }
        }

        /// <summary>
        /// Three nested strokes: thick, thin and a dotted wireless line. It is
        /// deliberately readable at 16 px, because it lives in the canvas
        /// toolbar next to Grasshopper's own 16 px icons.
        /// </summary>
        private static void DrawWireStyleIcon(Graphics g, float s)
        {
            using (var thick = Pen(Coral, 3.2f, s))
            using (var thin = Pen(Ink, 1.2f, s))
            using (var dotted = Pen(Grey, 1.2f, s))
            {
                dotted.DashStyle = DashStyle.Dot;
                g.DrawLine(thick, 3 * s, 6 * s, 21 * s, 6 * s);
                g.DrawLine(thin, 3 * s, 12 * s, 21 * s, 12 * s);
                g.DrawLine(dotted, 3 * s, 18 * s, 21 * s, 18 * s);
            }
            using (var brush = new SolidBrush(Coral))
            {
                g.FillEllipse(brush, 2 * s, 4.5f * s, 3 * s, 3 * s);
                g.FillEllipse(brush, 19 * s, 16.5f * s, 3 * s, 3 * s);
            }
        }

        /// <summary>
        /// A wire that turns twice: the segmented style at a glance.
        /// </summary>
        private static void DrawSegmentedWireIcon(Graphics g, float s)
        {
            using (var pen = Pen(Coral, 2.1f, s))
            {
                g.DrawLine(pen, 2.5f * s, 18 * s, 8.5f * s, 18 * s);
                g.DrawLine(pen, 8.5f * s, 18 * s, 8.5f * s, 6 * s);
                g.DrawLine(pen, 8.5f * s, 6 * s, 16 * s, 6 * s);
                g.DrawLine(pen, 16 * s, 6 * s, 16 * s, 14 * s);
                g.DrawLine(pen, 16 * s, 14 * s, 21.5f * s, 14 * s);
            }
            using (var brush = new SolidBrush(Ink))
            {
                g.FillEllipse(brush, 1.5f * s, 16.5f * s, 3 * s, 3 * s);
                g.FillEllipse(brush, 20 * s, 12.5f * s, 3 * s, 3 * s);
            }
        }

        /// <summary>
        /// Terminal prompt with a caret and history line: the embedded Rhino
        /// command strip toggle in the canvas toolbar.
        /// </summary>
        private static void DrawCommandBarIcon(Graphics g, float s)
        {
            // Coral frame + caret so the glyph reads on both the dark canvas
            // toolbar and the light theme, like the other QuickShelf icons.
            using (var frame = Pen(Coral, 1.9f, s))
            using (var screen = RoundedRectangle(new RectangleF(
                       2.5f * s, 3.5f * s, 19f * s, 17f * s), 2.4f * s))
            {
                frame.LineJoin = LineJoin.Round;
                g.DrawPath(frame, screen);
            }
            using (var caret = Pen(Coral, 2.2f, s))
            {
                g.DrawLine(caret, 6.2f * s, 8.2f * s, 9.2f * s, 11.2f * s);
                g.DrawLine(caret, 9.2f * s, 11.2f * s, 6.2f * s, 14.2f * s);
            }
            using (var line = Pen(Coral, 1.5f, s))
                g.DrawLine(line, 11.2f * s, 14.3f * s, 17.8f * s, 14.3f * s);
            using (var history = Pen(Color.FromArgb(190, 192, 198), 1.2f, s))
            {
                history.DashStyle = DashStyle.Dot;
                g.DrawLine(history, 6.2f * s, 18f * s, 17.8f * s, 18f * s);
            }
        }

        /// <summary>
        /// A battery body with a name bar above it, so the toolbar toggle
        /// reads as "component names" rather than generic text.
        /// </summary>
        private static void DrawComponentNameIcon(Graphics g, float s)
        {
            using (var body = RoundedRectangle(new RectangleF(
                       3.5f * s, 9.5f * s, 17f * s, 10.5f * s), 2f * s))
            using (var pen = Pen(Coral, 1.7f, s))
            using (var fill = new SolidBrush(Color.FromArgb(52,
                       Coral.R, Coral.G, Coral.B)))
            {
                g.FillPath(fill, body);
                g.DrawPath(pen, body);
            }
            using (var label = Pen(Ink, 1.7f, s))
            {
                g.DrawLine(label, 5.5f * s, 5.6f * s, 15f * s, 5.6f * s);
                g.DrawLine(label, 5.5f * s, 2.9f * s, 18.5f * s, 2.9f * s);
            }
            using (var port = new SolidBrush(Ink))
            {
                g.FillEllipse(port, 5.6f * s, 13.2f * s, 2.6f * s, 2.6f * s);
                g.FillEllipse(port, 15.8f * s, 13.2f * s, 2.6f * s, 2.6f * s);
            }
        }

        private static void DrawPickCaptureIcon(Graphics g, float s)
        {
            using (var body = RoundedRectangle(new RectangleF(
                       3.5f * s, 9.5f * s, 17f * s, 10.5f * s), 2f * s))
            using (var pen = Pen(Coral, 1.7f, s))
            using (var fill = new SolidBrush(Color.FromArgb(52,
                       Coral.R, Coral.G, Coral.B)))
            {
                g.FillPath(fill, body);
                g.DrawPath(pen, body);
            }
            using (var label = Pen(Ink, 1.7f, s))
            {
                g.DrawLine(label, 5.5f * s, 5.6f * s, 15f * s, 5.6f * s);
                g.DrawLine(label, 5.5f * s, 2.9f * s, 18.5f * s, 2.9f * s);
            }
            using (var port = new SolidBrush(Ink))
            {
                g.FillEllipse(port, 5.6f * s, 13.2f * s, 2.6f * s, 2.6f * s);
                g.FillEllipse(port, 15.8f * s, 13.2f * s, 2.6f * s, 2.6f * s);
            }
            using (var arrow = Pen(Ink, 1.8f, s))
            {
                g.DrawLine(arrow, 10.7f * s, 1f * s, 10.7f * s, 9.3f * s);
                g.DrawLine(arrow, 8f * s, 6.4f * s, 10.7f * s, 9.3f * s);
                g.DrawLine(arrow, 13.4f * s, 6.4f * s, 10.7f * s, 9.3f * s);
            }
        }

        private static void DrawWireStyleThinIcon(Graphics g, float s)
        {
            using (var pen = Pen(Ink, 1.1f, s))
            {
                g.DrawLine(pen, 3 * s, 8 * s, 21 * s, 8 * s);
                g.DrawLine(pen, 3 * s, 13 * s, 21 * s, 13 * s);
                g.DrawLine(pen, 3 * s, 18 * s, 21 * s, 18 * s);
            }
            using (var brush = new SolidBrush(Coral))
            {
                g.FillEllipse(brush, 1.5f * s, 6.5f * s, 3 * s, 3 * s);
                g.FillEllipse(brush, 19.5f * s, 16.5f * s, 3 * s, 3 * s);
            }
        }

        private static void DrawWireStyleNoneIcon(Graphics g, float s)
        {
            using (var pen = Pen(Coral, 1.5f, s))
            {
                pen.DashStyle = DashStyle.Dot;
                g.DrawLine(pen, 3 * s, 12 * s, 21 * s, 12 * s);
            }
            using (var ink = new SolidBrush(Ink))
            using (var paper = new SolidBrush(Paper))
            {
                g.FillEllipse(ink, 3 * s, 9 * s, 6 * s, 6 * s);
                g.FillEllipse(paper, 4.4f * s, 10.4f * s, 3.2f * s, 3.2f * s);
                g.FillEllipse(ink, 15 * s, 9 * s, 6 * s, 6 * s);
                g.FillEllipse(paper, 16.4f * s, 10.4f * s, 3.2f * s, 3.2f * s);
            }
        }

        public static Bitmap DrawIcon(int size)
        {
            var bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float s = size / 24f;
                using (var pen = new Pen(Coral, 2.2f * s))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawBezier(pen,
                        new PointF(3 * s, 18 * s),
                        new PointF(8 * s, 4 * s),
                        new PointF(16 * s, 20 * s),
                        new PointF(21 * s, 6 * s));
                }
                using (var brush = new SolidBrush(Ink))
                {
                    float d = 4.6f * s;
                    g.FillEllipse(brush, 12 * s - d / 2, 12 * s - d / 2, d, d);
                }
                using (var brush = new SolidBrush(Paper))
                {
                    float d = 2.1f * s;
                    g.FillEllipse(brush, 12 * s - d / 2, 12 * s - d / 2, d, d);
                }
            }
            return bmp;
        }

        public static Bitmap PlaceholderIcon(int size)
        {
            var bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (var pen = new Pen(Line, 1.4f))
                using (var brush = new SolidBrush(Hover))
                {
                    var r = new RectangleF(1.5f, 1.5f, size - 3, size - 3);
                    g.FillRectangle(brush, r);
                    g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
                }
                using (var pen = new Pen(Grey, 1.6f))
                {
                    g.DrawLine(pen, size * 0.32f, size * 0.5f, size * 0.68f, size * 0.5f);
                    g.DrawLine(pen, size * 0.5f, size * 0.32f, size * 0.5f, size * 0.68f);
                }
            }
            return bmp;
        }

        public static Bitmap DrawViewportIcon(int size)
        {
            var bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float s = size / 24f;

                using (var frame = new Pen(Ink, 1.9f * s))
                using (var screen = RoundedRectangle(new RectangleF(
                           2.5f * s, 2.5f * s, 19f * s, 14f * s), 2.6f * s))
                {
                    frame.LineJoin = LineJoin.Round;
                    g.DrawPath(frame, screen);
                }

                using (var stand = new Pen(Ink, 1.9f * s))
                {
                    stand.StartCap = LineCap.Round;
                    stand.EndCap = LineCap.Round;
                    g.DrawLine(stand, 12f * s, 16.5f * s, 12f * s, 20.3f * s);
                    g.DrawLine(stand, 8.3f * s, 20.6f * s, 15.7f * s, 20.6f * s);
                }

                var top = new[]
                {
                    new PointF(12f * s, 4.5f * s),
                    new PointF(17f * s, 7.2f * s),
                    new PointF(12f * s, 9.9f * s),
                    new PointF(7f * s, 7.2f * s)
                };
                using (var light = new SolidBrush(CoralSoft))
                    g.FillPolygon(light, top);
                using (var left = new SolidBrush(Coral))
                    g.FillPolygon(left, new[]
                    {
                        top[3], top[2],
                        new PointF(12f * s, 13.1f * s),
                        new PointF(7f * s, 10.4f * s)
                    });
                using (var right = new SolidBrush(Ink))
                    g.FillPolygon(right, new[]
                    {
                        top[1], top[2],
                        new PointF(12f * s, 13.1f * s),
                        new PointF(17f * s, 10.4f * s)
                    });
            }
            return bmp;
        }

        private static GraphicsPath RoundedRectangle(RectangleF bounds,
            float radius)
        {
            var path = new GraphicsPath();
            float diameter = Math.Max(0.1f, radius * 2f);
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180f, 90f);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter,
                270f, 90f);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter,
                diameter, diameter, 0f, 90f);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter,
                diameter, 90f, 90f);
            path.CloseFigure();
            return path;
        }
    }
}
