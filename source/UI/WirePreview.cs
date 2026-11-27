using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Grasshopper;
using Grasshopper.GUI.Canvas;

namespace QuickShelf
{
    /// <summary>
    /// Live preview of the segmented wire geometry, the native fallback and
    /// the three width styles. Shared by the unified control panel and the
    /// wire options dialog so the preview cannot drift from the canvas.
    /// </summary>
    internal sealed class WirePreview : Control
    {
        private static Color WireColour =>
            GH_Skin.wire_default.IsEmpty
                ? Color.FromArgb(96, 96, 96)
                : GH_Skin.wire_default;

        public bool Orthogonal { get; set; }
        public WireStyle Style { get; set; } = WireStyle.Thick;
        public bool Active { get; set; } = true;
        public bool Segmented { get; set; } = true;

        public WirePreview()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Color.White);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var border = new Pen(Brand.Line))
                g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);

            var samples = new[]
            {
                new RectangleF(16, 16, Width - 32, 26),
                new RectangleF(16, 50, Width - 32, 26)
            };
            var types = new[] { GH_WireType.generic, GH_WireType.list };
            if (Active)
            {
                for (int i = 0; i < samples.Length; i++)
                    DrawSample(g, samples[i], types[i]);
                return;
            }

            PointF start = new PointF(16f, 40f);
            PointF end = new PointF(Width - 16f, 52f);
            using (var path = WireRenderer.BuildNativePath(start, end))
            using (var pen = new Pen(WireColour, 3f))
            {
                pen.LineJoin = LineJoin.Round;
                if (path != null) g.DrawPath(pen, path);
            }
            TextRenderer.DrawText(g, "已关闭 · 使用 Grasshopper 原生曲线",
                Font, new Rectangle(0, 64, Width, Height - 64),
                Brand.Grey,
                TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine);
        }

        private void DrawSample(Graphics g, RectangleF area, GH_WireType type)
        {
            PointF start = new PointF(area.Left,
                area.Top + area.Height * 0.28f);
            PointF end = new PointF(area.Right,
                area.Top + area.Height * 0.72f);
            if (Style == WireStyle.None)
            {
                DrawPortHalo(g, start);
                using (var hint = new Pen(Color.FromArgb(150,
                           WireColour), 1.35f))
                {
                    hint.LineJoin = LineJoin.Round;
                    using (var path = Segmented
                               ? WireRenderer.BuildPath(
                                   WireRenderer.Corners(start, end,
                                       Orthogonal ? 0 : 1))
                               : WireRenderer.BuildNativePath(start, end))
                    {
                        if (path != null) g.DrawPath(hint, path);
                    }
                }
                TextRenderer.DrawText(g, "无线：端口显示圆点，选中电池时出现细线",
                    Font, Rectangle.Round(area), Brand.Grey,
                    TextFormatFlags.HorizontalCenter |
                    TextFormatFlags.VerticalCenter);
                return;
            }

            using (var path = Segmented
                       ? WireRenderer.BuildPath(
                           WireRenderer.Corners(start, end,
                               Orthogonal ? 0 : 1))
                       : WireRenderer.BuildNativePath(start, end))
            using (var pen = new Pen(WireColour, 3f *
                       WireRenderer.PenScale(Style)))
            {
                pen.LineJoin = LineJoin.Round;
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                if (Style == WireStyle.Thick && type == GH_WireType.list)
                    pen.CompoundArray = new[] { 0f, 0.38f, 0.62f, 1f };
                if (path != null) g.DrawPath(pen, path);
            }
        }

        private static void DrawPortHalo(Graphics g, PointF point)
        {
            var center = Point.Round(point);
            for (int ring = 0; ring <= 2; ring++)
            {
                int radius = 5 + 3 * ring;
                using (var brush = new LinearGradientBrush(
                           new Rectangle(center.X - radius,
                               center.Y - radius, radius * 2,
                               radius * 2),
                           Color.FromArgb(0, 0, 0, 0),
                           Color.FromArgb(70, 0, 0, 0),
                           LinearGradientMode.Vertical))
                using (var pen = new Pen(brush, 1f))
                {
                    brush.WrapMode = WrapMode.TileFlipXY;
                    brush.SetSigmaBellShape(0.5f);
                    g.DrawEllipse(pen, center.X - radius,
                        center.Y - radius, radius * 2, radius * 2);
                }
            }
        }
    }
}
