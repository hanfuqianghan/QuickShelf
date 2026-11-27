using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using Grasshopper.GUI;
using Grasshopper.GUI.Canvas;
using Grasshopper.GUI.Canvas.Interaction;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Special;
using Grasshopper.Kernel.Undo;

namespace QuickShelf
{
    /// <summary>
    /// Drop-in replacement for Grasshopper's own drag interaction that adds
    /// Polymita style snapping.
    ///
    /// The important difference from translating the selection from a mouse
    /// move handler is that every position is recomputed as
    /// <c>origin + delta + snap</c>. Nothing accumulates, so the battery stays
    /// welded to the guide instead of drifting by a pixel per mouse move, and
    /// there is exactly one layout pass per move instead of two. That is what
    /// removes the stutter on dense canvases.
    /// </summary>
    internal sealed class DragSnapInteraction : GH_DragInteraction
    {
        private readonly GH_Document _document;
        private readonly PointF _origin;
        private readonly SnapCache _cache;
        private readonly List<IGH_DocumentObject> _movers =
            new List<IGH_DocumentObject>();
        private readonly Dictionary<IGH_DocumentObject, PointF> _pivots =
            new Dictionary<IGH_DocumentObject, PointF>();
        private readonly List<GH_Group> _affectedGroups = new List<GH_Group>();
        private readonly List<float> _anchorRows = new List<float>();
        private readonly List<WireSnapAlignment> _wireRows =
            new List<WireSnapAlignment>();
        private readonly SnapOptions _options;

        private RectangleF _bounds;
        private float? _guideX;
        private float? _guideY;
        private SnapGuide _guideXInfo;
        private SnapGuide _guideYInfo;
        private bool _prepared;
        private bool _native;
        private bool _destroyed;
        private bool _moved;
        private bool _committed;
        private GH_UndoRecord _undo;

        internal static bool CanStart(GH_Canvas canvas, Keys modifiers)
        {
            if (canvas?.Document == null) return false;
            if (modifiers != Keys.None && modifiers != Keys.Shift) return false;
            if (!SnapSettings.SnapEnabled(SettingsStore.Current)) return false;
            return canvas.Document.SelectedCount > 0;
        }

        internal DragSnapInteraction(GH_Canvas canvas, GH_CanvasMouseEvent e)
            : base(canvas, e)
        {
            _document = canvas.Document;
            _origin = e.CanvasLocation;
            _options = SnapSettings.FromSettings(SettingsStore.Current,
                Math.Max(0.05f, canvas.Viewport.Zoom));
            _cache = SnapCache.Build(_document, _document.SelectedObjects());
            Prepare();
            canvas.CanvasPostPaintObjects += Paint;
        }

        private void Prepare()
        {
            if (_prepared) return;
            _prepared = true;
            if (_cache.Selected.Count == 0) return;

            // A drag that started on a group outline moves the whole group as
            // one unit. Polymita's "编组吸附编组" then lets only other groups
            // attract it, which stops a group from being pulled apart by the
            // batteries it contains.
            // Grasshopper selects a group without selecting its members, so
            // "the drag started on a group outline" is not enough on its own:
            // a selection made entirely of groups must also count.
            var selectedNow = _document.SelectedObjects().ToList();
            bool onlyGroups = selectedNow.Count > 0 &&
                              selectedNow.All(obj => obj is GH_Group);
            _cache.GroupDrag = Reference() is GH_Group || onlyGroups;
            if (_cache.GroupDrag && _options.GroupsAsUnit)
                _options.OnlyGroups = true;

            var movers = new List<IGH_DocumentObject>(_cache.Selected);
            foreach (var group in selectedNow.OfType<GH_Group>())
            {
                foreach (var member in group.ObjectsRecursive())
                {
                    if (member is GH_Group) continue;
                    if (member?.Attributes == null) continue;
                    if (!movers.Contains(member)) movers.Add(member);
                }
            }

            foreach (var obj in movers)
            {
                if (obj?.Attributes == null) continue;
                _movers.Add(obj);
                _pivots[obj] = obj.Attributes.Pivot;
            }
            if (_movers.Count == 0) return;

            try
            {
                RectangleF bounds = _movers[0].Attributes.Bounds;
                for (int i = 1; i < _movers.Count; i++)
                    bounds = RectangleF.Union(bounds, _movers[i].Attributes.Bounds);
                _bounds = bounds;
            }
            catch
            {
                _bounds = RectangleF.Empty;
            }

            foreach (var group in _document.Objects.OfType<GH_Group>())
            {
                // Selected groups follow their members, and groups that hold
                // part of the selection have to grow with it. Both only need
                // a relayout, their pivots are derived from the members.
                if (_cache.SelectedSet.Contains(group) ||
                    SnapCache.GroupContainsAny(group, _cache.SelectedSet))
                    _affectedGroups.Add(group);
            }

            // Group the wire rows by anchor so a battery with several wires
            // settles on their average instead of fighting between them.
            foreach (var alignment in _cache.WireAlignments)
            {
                _anchorRows.Add(alignment.MovingPoint.Y);
                _wireRows.Add(alignment);
            }

            try
            {
                _undo = _document.UndoUtil.CreatePivotEvent("QuickShelf 吸附移动",
                    _movers);
            }
            catch
            {
                _undo = null;
            }
        }

        private IGH_DocumentObject Reference()
        {
            try
            {
                var attribute = _document.FindAttribute(_origin, true);
                return attribute?.GetTopLevel?.DocObject;
            }
            catch
            {
                return null;
            }
        }

        private void Position(PointF delta)
        {
            foreach (var obj in _movers)
            {
                if (!_pivots.TryGetValue(obj, out var pivot)) continue;
                obj.Attributes.Pivot = new PointF(pivot.X + delta.X,
                    pivot.Y + delta.Y);
                obj.Attributes.ExpireLayout();
                obj.Attributes.PerformLayout();
            }
            // Group outlines are not part of the pivot table, so they only
            // need a relayout to follow their members.
            foreach (var group in _affectedGroups)
            {
                try
                {
                    group.Attributes.ExpireLayout();
                    group.Attributes.PerformLayout();
                }
                catch
                {
                }
            }
        }

        public override GH_ObjectResponse RespondToMouseMove(GH_Canvas sender,
            GH_CanvasMouseEvent e)
        {
            if (sender == null || sender.Document != _document)
                return GH_ObjectResponse.Release;
            if ((e.Button & MouseButtons.Left) == 0)
            {
                EndInterrupted();
                return GH_ObjectResponse.Release;
            }
            if (_native)
                return base.RespondToMouseMove(sender, e);

            PointF delta = new PointF(e.CanvasX - CanvasPointDown.X,
                e.CanvasY - CanvasPointDown.Y);
            if (!IsActive && Math.Abs(delta.X) * sender.Viewport.Zoom <= 2f &&
                Math.Abs(delta.Y) * sender.Viewport.Zoom <= 2f)
                return GH_ObjectResponse.Ignore;

            m_active = true;
            Prepare();
            if (_movers.Count == 0) return GH_ObjectResponse.Release;

            Keys modifiers = Control.ModifierKeys;
            int axis = 0;
            if ((modifiers & Keys.Shift) == Keys.Shift)
                axis = Math.Abs(delta.X) >= Math.Abs(delta.Y) ? 1 : 2;
            if (axis == 1) delta.Y = 0f;
            else if (axis == 2) delta.X = 0f;

            _guideX = _guideY = null;
            _guideXInfo = _guideYInfo = null;
            if (_bounds.Width > 0f && _bounds.Height > 0f)
            {
                RectangleF moving = _bounds;
                moving.Offset(delta);
                var snap = Compute(moving, delta);
                delta.X += snap.DeltaX;
                delta.Y += snap.DeltaY;
                _guideX = snap.GuideX;
                _guideY = snap.GuideY;
                _guideXInfo = snap.VerticalGuide;
                _guideYInfo = snap.HorizontalGuide;
            }

            if (axis == 1) _guideY = null;
            else if (axis == 2) _guideX = null;

            Position(delta);
            _moved = Math.Abs(delta.X) > 0.001f || Math.Abs(delta.Y) > 0.001f;
            sender.Invalidate();
            return GH_ObjectResponse.Handled;
        }

        private SnapResult Compute(RectangleF moving, PointF delta)
        {
            var settings = SettingsStore.Current;
            var cells = _options.CellsEnabled
                ? _cache.CellIndex.Query(RectangleF.Inflate(moving,
                    Math.Max(_options.EdgeStrength, _options.CenterStrength) + 1f,
                    Math.Max(_options.EdgeStrength, _options.CenterStrength) + 1f))
                : EmptyRects;
            var groups = _options.GroupsEnabled
                ? _cache.GroupIndex.Query(RectangleF.Inflate(moving,
                    Math.Max(_options.GroupEdgeStrength,
                        _options.GroupCenterStrength) + 1f,
                    Math.Max(_options.GroupEdgeStrength,
                        _options.GroupCenterStrength) + 1f))
                : EmptyRects;
            var wires = _options.WiresEnabled ? WireRows(delta.Y) : EmptyWires;
            return CanvasSnap.ComputeSmart(moving, cells, groups, wires, _options);
        }

        /// <summary>
        /// Reuses the per drag alignment list: the vertical offset between the
        /// grips never changes, so only the moving row needs to be shifted by
        /// the current delta. No allocation happens during the drag.
        /// </summary>
        private List<WireSnapAlignment> WireRows(float deltaY)
        {
            if (_wireRows.Count == 0) return EmptyWires;
            for (int i = 0; i < _wireRows.Count; i++)
            {
                var row = _wireRows[i];
                row.MovingPoint = new PointF(row.MovingPoint.X,
                    _anchorRows[i] + deltaY);
            }
            return _wireRows;
        }

        private static readonly List<RectangleF> EmptyRects =
            new List<RectangleF>();
        private static readonly List<WireSnapAlignment> EmptyWires =
            new List<WireSnapAlignment>();

        public override GH_ObjectResponse RespondToMouseUp(GH_Canvas sender,
            GH_CanvasMouseEvent e)
        {
            if (sender == null || sender.Document != _document)
                return GH_ObjectResponse.Release;
            if (_native)
                return base.RespondToMouseUp(sender, e);
            if (e.Button != MouseButtons.Left)
                return GH_ObjectResponse.Release;

            try
            {
                RespondToMouseMove(sender, e);
            }
            catch
            {
            }
            Commit();
            return GH_ObjectResponse.Release;
        }

        private void Commit()
        {
            if (!_moved || _committed) return;
            // Grasshopper destroys the interaction right after the mouse up
            // response, so Destroy() must never treat a finished drag as an
            // aborted one. Without this the committed move is reverted.
            _committed = true;
            if (_undo == null) return;
            var undo = _undo;
            _undo = null;
            try
            {
                _document.UndoUtil.RecordEvent(undo);
                _document.Modified();
                // Same follow up as Grasshopper's own drag: a moved battery
                // can invalidate the preview boundary caches.
                if (_document.PreviewBoundary != null)
                {
                    _document.DestroyPreviewCaches();
                    Canvas?.Refresh();
                }
            }
            catch
            {
            }
        }

        public override GH_ObjectResponse RespondToMouseDown(GH_Canvas sender,
            GH_CanvasMouseEvent e)
        {
            EndInterrupted();
            m_active = false;
            return GH_ObjectResponse.Release;
        }

        public override GH_ObjectResponse RespondToKeyDown(GH_Canvas sender,
            KeyEventArgs e)
        {
            if (_native) return base.RespondToKeyDown(sender, e);

            if (e.KeyCode == Keys.Menu || e.KeyCode == Keys.Alt)
            {
                // Alt is Grasshopper's copy drag. Put everything back first,
                // then hand this very key event to the base interaction so it
                // switches itself into copy mode. Forgetting the forward
                // leaves the drag in move mode and Alt would appear dead.
                Position(PointF.Empty);
                _guideX = _guideY = null;
                _native = true;
                try { sender?.Invalidate(); } catch { }
                return base.RespondToKeyDown(sender, e);
            }
            if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Cancel)
            {
                Position(PointF.Empty);
                _guideX = _guideY = null;
                _moved = false;
                _committed = false;
                try { sender?.Invalidate(); } catch { }
                return GH_ObjectResponse.Release;
            }
            return GH_ObjectResponse.Ignore;
        }

        public override GH_ObjectResponse RespondToKeyUp(GH_Canvas sender,
            KeyEventArgs e)
        {
            return _native
                ? base.RespondToKeyUp(sender, e)
                : GH_ObjectResponse.Ignore;
        }

        private void EndInterrupted()
        {
            if (_destroyed || _native) return;
            Commit();
        }

        private void Paint(GH_Canvas canvas)
        {
            if (_destroyed || _native) return;
            if (!SettingsStore.Current.ShowSnapGuides) return;
            var graphics = canvas?.Graphics;
            var viewport = canvas?.Viewport;
            if (graphics == null || viewport == null) return;
            var visible = viewport.VisibleRegion;
            if (visible.Width <= 0f || visible.Height <= 0f) return;
            float zoom = Math.Max(0.05f, viewport.Zoom);

            GraphicsState state = null;
            try
            {
                state = graphics.Save();
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                if (_guideX.HasValue)
                {
                    using (var pen = GuidePen(_guideXInfo, zoom))
                        graphics.DrawLine(pen, _guideX.Value, visible.Top,
                            _guideX.Value, visible.Bottom);
                }
                if (_guideY.HasValue)
                {
                    using (var pen = GuidePen(_guideYInfo, zoom))
                        graphics.DrawLine(pen, visible.Left, _guideY.Value,
                            visible.Right, _guideY.Value);
                }
            }
            catch
            {
            }
            finally
            {
                if (state != null) graphics.Restore(state);
            }
        }

        private static Pen GuidePen(SnapGuide guide, float zoom)
        {
            Color color = guide?.Color ?? Color.Green;
            float width = Math.Max(0.8f, (guide?.Width ?? 2f) / zoom);
            var pen = new Pen(color, width);
            int style = guide?.Style ?? 0;
            if (style == 1)
            {
                pen.DashStyle = DashStyle.Dash;
                pen.DashPattern = new[] { 5f, 4f };
            }
            else if (style == 2)
            {
                pen.DashStyle = DashStyle.Dot;
                pen.DashPattern = new[] { 1.6f, 3.2f };
            }
            return pen;
        }

        public override void Destroy()
        {
            if (_destroyed) return;
            _destroyed = true;
            var canvas = Canvas;
            try
            {
                if (!_native && _moved && !_committed) Position(PointF.Empty);
            }
            finally
            {
                try { if (canvas != null) canvas.CanvasPostPaintObjects -= Paint; }
                catch
                {
                }
                _guideX = _guideY = null;
                try { canvas?.Invalidate(); } catch { }
                base.Destroy();
            }
        }
    }
}
