using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Grasshopper.GUI;
using Grasshopper.GUI.Canvas;
using Grasshopper.GUI.Canvas.Interaction;
using Grasshopper.Kernel;

namespace QuickShelf
{
    internal sealed class WireCutter : GH_AbstractInteraction
    {
        private readonly GH_Canvas _canvas;
        private readonly List<PointF> _points = new List<PointF>();
        private readonly List<(IGH_Param Target, IGH_Param Source)> _pending =
            new List<(IGH_Param, IGH_Param)>();
        private bool _finished;

        public WireCutter(GH_Canvas canvas, GH_CanvasMouseEvent e)
            : base(canvas, e, true)
        {
            _canvas = canvas;
            _points.Add(e.CanvasLocation);
            canvas.CanvasPostPaintOverlay += Draw;
            canvas.Cursor = Cursors.Cross;
        }

        public override GH_ObjectResponse RespondToMouseMove(GH_Canvas sender, GH_CanvasMouseEvent e)
        {
            _points.Add(e.CanvasLocation);
            sender.Invalidate();
            return GH_ObjectResponse.Handled;
        }

        public override GH_ObjectResponse RespondToMouseUp(GH_Canvas sender, GH_CanvasMouseEvent e)
        {
            if (e.Button == MouseButtons.Left) Finish();
            return GH_ObjectResponse.Handled;
        }

        public override GH_ObjectResponse RespondToKeyDown(GH_Canvas sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) Cancel();
            return GH_ObjectResponse.Handled;
        }

        private void Finish()
        {
            if (_finished) return;
            _finished = true;

            try
            {
                if (_canvas.Document != null && _points.Count > 1)
                {
                    _pending.Clear();
                    var wires = CollectWires(_canvas.Document);
                    foreach (var wire in wires)
                    {
                        if (Crosses(wire.A, wire.B))
                            _pending.Add((wire.Target, wire.Source));
                    }

                    if (_pending.Count > 0)
                    {
                        var undo = new WireRemovalAction(_pending);
                        _canvas.Document.UndoUtil.RecordEvent("QuickShelf cut wires", undo);
                        foreach (var pair in _pending)
                        {
                            try { pair.Target.RemoveSource(pair.Source); } catch { }
                        }
                        Host.Toast($"已切断 {_pending.Count} 根连线");
                        Host.RefreshCanvas(_canvas);
                    }
                }
            }
            catch
            {
            }

            Dispose();
        }

        private void Cancel()
        {
            if (_finished) return;
            _finished = true;
            Dispose();
        }

        private void Dispose()
        {
            try { _canvas.CanvasPostPaintOverlay -= Draw; } catch { }
            try { _canvas.Cursor = Cursors.Default; } catch { }
            if (_canvas.ActiveInteraction == this) _canvas.ActiveInteraction = null;
            try { _canvas.Invalidate(); } catch { }
        }

        private static List<(PointF A, PointF B, IGH_Param Target, IGH_Param Source)>
            CollectWires(GH_Document document)
        {
            var result = new List<(PointF, PointF, IGH_Param, IGH_Param)>();
            foreach (var obj in document.Objects)
            {
                if (obj == null) continue;
                if (obj is IGH_Component component)
                {
                    foreach (var input in component.Params.Input)
                    {
                        if (input == null || input.SourceCount == 0) continue;
                        var gauge = input.Attributes?.GetTopLevel;
                        if (gauge == null) continue;
                        foreach (var source in input.Sources)
                        {
                            var sourceGauge = source?.Attributes?.GetTopLevel;
                            if (sourceGauge == null) continue;
                            result.Add((sourceGauge.OutputGrip, gauge.InputGrip, input, source));
                        }
                    }
                }
                else if (obj is IGH_Param param)
                {
                    if (param.SourceCount == 0) continue;
                    var gauge = param.Attributes?.GetTopLevel;
                    if (gauge == null) continue;
                    foreach (var source in param.Sources)
                    {
                        var sourceGauge = source?.Attributes?.GetTopLevel;
                        if (sourceGauge == null) continue;
                        result.Add((sourceGauge.OutputGrip, gauge.InputGrip, param, source));
                    }
                }
            }
            return result;
        }

        private bool Crosses(PointF a, PointF b)
        {
            // The wire on screen follows the segmented path, so a straight
            // chord between the grips would miss cuts near the corners.
            PointF[] corners = null;
            try
            {
                var settings = SettingsStore.Current;
                if (settings != null && settings.DrawSegmentedWires)
                    corners = WireRenderer.Corners(a, b, settings.WireVariant);
            }
            catch
            {
                corners = null;
            }

            for (int i = 1; i < _points.Count; i++)
            {
                PointF strokeStart = _points[i - 1];
                PointF strokeEnd = _points[i];
                if (corners == null || corners.Length < 2)
                {
                    if (SegmentsIntersect(a, b, strokeStart, strokeEnd))
                        return true;
                    continue;
                }

                for (int c = 1; c < corners.Length; c++)
                {
                    if (SegmentsIntersect(corners[c - 1], corners[c],
                            strokeStart, strokeEnd))
                        return true;
                }
            }
            return false;
        }

        private static bool SegmentsIntersect(PointF p1, PointF p2, PointF p3, PointF p4)
        {
            float d1 = Cross(p3, p4, p1);
            float d2 = Cross(p3, p4, p2);
            float d3 = Cross(p1, p2, p3);
            float d4 = Cross(p1, p2, p4);
            if (((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) &&
                ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0)))
                return true;
            return false;
        }

        private static float Cross(PointF a, PointF b, PointF c)
        {
            return (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        }

        private void Draw(GH_Canvas canvas)
        {
            if (_points.Count < 2) return;
            var g = canvas.Graphics;
            if (g == null) return;

            var previous = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var glow = new Pen(Color.FromArgb(70, Brand.Coral), 7f))
                using (var pen = new Pen(Brand.Coral, 2f))
                {
                    pen.DashStyle = DashStyle.Dash;
                    g.DrawLines(glow, _points.ToArray());
                    g.DrawLines(pen, _points.ToArray());
                }
            }
            finally
            {
                g.Restore(previous);
            }
        }
    }

    internal sealed class WireRemovalAction : Grasshopper.Kernel.Undo.GH_UndoAction
    {
        private readonly List<(IGH_Param Target, IGH_Param Source)> _wires;

        public WireRemovalAction(List<(IGH_Param Target, IGH_Param Source)> wires)
        {
            _wires = wires;
        }

        protected override void Internal_Undo(GH_Document document)
        {
            foreach (var wire in _wires)
            {
                try { wire.Target.AddSource(wire.Source); } catch { }
            }
        }

        protected override void Internal_Redo(GH_Document document)
        {
            foreach (var wire in _wires)
            {
                try { wire.Target.RemoveSource(wire.Source); } catch { }
            }
        }
    }
}
