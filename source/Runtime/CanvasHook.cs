using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Grasshopper;
using Grasshopper.GUI;
using Grasshopper.GUI.Canvas;
using Grasshopper.GUI.Canvas.Interaction;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Special;

namespace QuickShelf
{
    internal sealed class CanvasHook
    {
        private static readonly FontFamily LabelFamily = CreateLabelFamily();
        private static readonly FieldInfo SourceField =
            typeof(GH_WireInteraction).GetField("m_source",
                BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly FieldInfo FromInputField =
            typeof(GH_WireInteraction).GetField("m_dragfrominput",
                BindingFlags.Instance | BindingFlags.NonPublic);

        // One hook per canvas. Attach used to run again whenever the canvas
        // temporarily had no document, which stacked duplicate KeyDown
        // handlers: one shortcut press then ran the command several times and
        // produced overlapping batteries.
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable
            <GH_Canvas, CanvasHook> Hooks =
                new System.Runtime.CompilerServices.ConditionalWeakTable
                    <GH_Canvas, CanvasHook>();

        internal static int HookCount { get; private set; }

        private static PendingWire _pending;
        private static PortPick _portPick;

        private sealed class PortPick
        {
            public bool Inputs;
            public Action<Guid, int, string> Done;
        }
        private DateTime _lastShiftUp = DateTime.MinValue;
        // Static so that a stale duplicate hook (older build) cannot run the
        // same command twice for one key press.
        private static readonly object CommandGate = new object();
        private static string _lastCommand;
        private static DateTime _lastCommandAt = DateTime.MinValue;
        private Point _mouseDownPoint;
        private bool _leftDown;
        private bool _dragMoved;
        private static WeakReference<GH_Canvas> _lastPointerCanvas;
        private static Point _lastPointerControl;
        private static bool _hasLastPointer;
        private DateTime _lastSelectionRefresh = DateTime.MinValue;

        private CanvasHook()
        {
        }

        public static void Attach(GH_Canvas canvas)
        {
            if (canvas == null) return;
            if (Hooks.TryGetValue(canvas, out _)) return;

            var hook = new CanvasHook();
            Hooks.Add(canvas, hook);
            HookCount++;
            canvas.MouseDown += hook.OnMouseDown;
            canvas.MouseMove += hook.OnMouseMove;
            canvas.MouseUp += hook.OnMouseUp;
            canvas.MouseDoubleClick += hook.OnMouseDoubleClick;
            canvas.CanvasPostPaintObjects += hook.OnPostPaintObjects;
            canvas.CanvasPaintBegin += hook.OnPaintBegin;
            canvas.CanvasPrePaintWires += hook.OnPrePaintWires;
            WireRenderer.Attach(canvas);
            canvas.KeyDown += hook.OnKeyDown;
            canvas.KeyUp += hook.OnKeyUp;
            canvas.Disposed += (s, e) =>
            {
                if (_pending != null) _pending = null;
                Hooks.Remove(canvas);
                HookCount--;
            };
        }

        private static FontFamily CreateLabelFamily()
        {
            try { return new FontFamily("Segoe UI"); }
            catch
            {
                try { return new FontFamily("Microsoft YaHei UI"); }
                catch { return FontFamily.GenericSansSerif; }
            }
        }

        /// <summary>
        /// Catches documents that are loaded after the canvas was attached.
        /// Healing is idempotent and guarded per document, so this is cheap.
        /// </summary>
        private void OnPaintBegin(GH_Canvas canvas)
        {
            try { WireRenderer.HealLegacyWireDisplay(canvas?.Document); }
            catch
            {
            }
        }

        /// <summary>
        /// Runs immediately before the wire pass of every paint, including
        /// the offscreen renders used by Hi-Res export and by the tests.
        /// </summary>
        private void OnPrePaintWires(GH_Canvas canvas)
        {
            try { WireRenderer.PrepareReveal(canvas?.Document); }
            catch
            {
            }
            try { WireRenderer.VerifyPaintPath(canvas); }
            catch
            {
            }
        }

        private void OnPostPaintObjects(GH_Canvas canvas)
        {
            if (_leftDown && _dragMoved) return;

            var document = canvas.Document;
            var graphics = canvas.Graphics;
            if (document == null || graphics == null) return;

            var viewport = canvas.Viewport;
            if (viewport == null) return;
            var visible = viewport.VisibleRegion;
            float zoom = Math.Max(0.05f, viewport.Zoom);
            var settings = SettingsStore.Current;

            if (settings.ShowNativeComponentNames ||
                settings.LargeGroupTitlesWhenZoomedOut)
            {
                GraphicsState nameState = null;
                try
                {
                    nameState = graphics.Save();
                    graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    graphics.TextRenderingHint = TextRenderingHint.AntiAlias;
                    if (settings.ShowNativeComponentNames)
                        DrawNativeNameLabels(canvas, graphics, document, zoom);
                    if (settings.LargeGroupTitlesWhenZoomedOut)
                        DrawGroupTitles(canvas, graphics, document, zoom,
                            settings);
                }
                catch
                {
                }
                finally
                {
                    if (nameState != null) graphics.Restore(nameState);
                }
            }
        }

        private static void DrawNativeNameLabels(GH_Canvas canvas, Graphics graphics,
            GH_Document document, float zoom)
        {
            if (zoom < 0.18f) return;
            using (var font = CreateNativeFont(canvas))
            {
                if (font == null) return;
                using (var format = new StringFormat
                {
                    Alignment = StringAlignment.Center,
                    LineAlignment = StringAlignment.Center,
                    FormatFlags = StringFormatFlags.NoWrap |
                                  StringFormatFlags.NoClip
                })
                {
                    var settings = SettingsStore.Current;
                    var visible = canvas.Viewport.VisibleRegion;
                    foreach (var obj in document.Objects)
                    {
                        if (!(obj is IGH_Component component)) continue;
                        var attributes = component.Attributes;
                        if (attributes == null) continue;
                        var bounds = attributes.Bounds;
                        if (bounds.Width <= 1f || bounds.Height <= 1f) continue;
                        if (!NearViewport(bounds, visible, 140f / zoom))
                            continue;

                        string text = settings.UseNativeNicknames
                            ? component.NickName
                            : component.Name;
                        if (string.IsNullOrWhiteSpace(text)) continue;
                        if (text.Length > 64) text = text.Substring(0, 63) + "…";

                        var size = graphics.MeasureString(text, font);
                        float x = bounds.Left + (bounds.Width - size.Width) / 2f - 2f;
                        float y = bounds.Top - size.Height - 5f;
                        var rect = new RectangleF(x, y, size.Width + 4f,
                            size.Height + 2f);
                        using (var path = new GraphicsPath())
                        {
                            try
                            {
                                path.AddString(text, font.FontFamily,
                                    (int)font.Style, font.Size, rect, format);
                            }
                            catch
                            {
                                continue;
                            }

                            using (var halo = new Pen(
                                       Color.FromArgb(225, 255, 255, 255),
                                       Math.Max(2f, font.Size * 0.18f)))
                            using (var fill = new SolidBrush(
                                       Color.FromArgb(238, 38, 40, 46)))
                            {
                                halo.LineJoin = LineJoin.Round;
                                graphics.DrawPath(halo, path);
                                graphics.FillPath(fill, path);
                            }
                        }
                    }
                }
            }
        }

        private static void DrawGroupTitles(GH_Canvas canvas, Graphics graphics,
            GH_Document document, float zoom, AppSettings settings)
        {
            if (zoom * 100f > Math.Max(1, settings.GroupZoomThreshold)) return;

            GraphicsState state = null;
            try
            {
                state = graphics.Save();
                graphics.ResetTransform();
                graphics.PageUnit = GraphicsUnit.Pixel;
                graphics.PageScale = 1f;
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.TextRenderingHint = TextRenderingHint.AntiAlias;

                using (var font = Fonts.Create("Segoe UI",
                           Math.Max(10, settings.GroupTitleSize),
                           FontStyle.Bold, GraphicsUnit.Pixel))
                using (var fill = new SolidBrush(Color.FromArgb(225, 255, 255, 255)))
                using (var border = new Pen(Color.FromArgb(190, Brand.Line), 1f))
                {
                    foreach (var group in document.Objects.OfType<GH_Group>())
                    {
                        string text = string.IsNullOrWhiteSpace(group.NickName)
                            ? group.Name
                            : group.NickName;
                        if (string.IsNullOrWhiteSpace(text)) continue;
                        var bounds = GroupBounds(group, document);
                        if (bounds.Width <= 1f || bounds.Height <= 1f) continue;
                        if (!NearViewport(bounds, canvas.Viewport.VisibleRegion,
                                80f / zoom))
                            continue;

                        PointF point = canvas.Viewport.ProjectPoint(
                            new PointF(bounds.Left, bounds.Top));
                        var size = graphics.MeasureString(text, font);
                        var rect = new RectangleF(point.X + 4f, point.Y + 4f,
                            size.Width + 12f, size.Height + 4f);
                        graphics.FillRectangle(fill, rect);
                        graphics.DrawRectangle(border, rect.X, rect.Y,
                            rect.Width, rect.Height);
                        graphics.DrawString(text, font, Brushes.Black,
                            rect.X + 6f, rect.Y + 2f);
                    }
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

        private static Font CreateNativeFont(GH_Canvas canvas)
        {
            try
            {
                // GH_FontServer lives in Grasshopper.Kernel, not in
                // Grasshopper.GUI. Looking it up in the GUI namespace always
                // returned null, so every host fell back to a guessed font.
                var server = typeof(GH_Canvas).Assembly.GetType(
                    "Grasshopper.Kernel.GH_FontServer");
                var property = server?.GetProperty("StandardAdjusted",
                    BindingFlags.Static | BindingFlags.Public |
                    BindingFlags.NonPublic);
                if (property?.GetValue(null) is Font standard)
                    return Fonts.Restyle(standard, FontStyle.Italic);
            }
            catch
            {
            }
            try
            {
                if (canvas.Font != null)
                    return Fonts.Restyle(canvas.Font, FontStyle.Italic);
                return Fonts.Create("Segoe UI", 11f, FontStyle.Italic,
                    GraphicsUnit.Pixel);
            }
            catch
            {
                return null;
            }
        }

        private static RectangleF GroupBounds(GH_Group group, GH_Document document)
        {
            try
            {
                var bounds = group.Attributes?.Bounds ?? RectangleF.Empty;
                if (bounds.Width > 1f && bounds.Height > 1f) return bounds;
            }
            catch
            {
            }

            RectangleF result = RectangleF.Empty;
            foreach (var id in group.ObjectIDs)
            {
                var member = FindObject(document, id);
                if (member?.Attributes == null) continue;
                var box = member.Attributes.Bounds;
                if (box.Width <= 0f || box.Height <= 0f) continue;
                result = result.IsEmpty ? box : RectangleF.Union(result, box);
            }
            return result;
        }

        private static bool NearViewport(RectangleF bounds, RectangleF visible,
            float margin)
        {
            if (visible.Width <= 0f || visible.Height <= 0f) return true;
            return bounds.IntersectsWith(
                RectangleF.Inflate(visible, margin, margin));
        }

        private static IGH_DocumentObject FindObject(GH_Document document, Guid id)
        {
            if (document == null) return null;
            foreach (var obj in document.Objects)
                if (obj != null && obj.InstanceGuid == id) return obj;
            return null;
        }

        private void OnMouseDoubleClick(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            var canvas = (GH_Canvas)sender;
            RememberPointer(canvas, e.Location);
        }

        private void OnMouseDown(object sender, MouseEventArgs e)
        {
            var canvas = (GH_Canvas)sender;
            var settings = SettingsStore.Current;
            var cme = new GH_CanvasMouseEvent(canvas.Viewport, e);
            RememberPointer(canvas, e.Location);

            if (_portPick != null && e.Button == MouseButtons.Right)
            {
                CancelPortPick();
                Host.Toast("已取消端口拾取。");
                return;
            }

            if (_portPick != null && e.Button == MouseButtons.Left)
            {
                var pick = _portPick;
                _portPick = null;
                try
                {
                    if (TryPickPort(canvas, cme.CanvasLocation, pick.Inputs,
                            out Guid owner, out int port, out string name))
                    {
                        try { canvas.Cursor = Cursors.Default; } catch { }
                        pick.Done?.Invoke(owner, port, name);
                        EndPortPick();
                    }
                    else
                    {
                        // Keep the session armed so a near miss does not force
                        // the user back into the properties window.
                        _portPick = pick;
                        PortPickHintForm.SetStatus(
                            "没有点中端口，请再点一次（Esc 或右键取消）", true);
                        Host.Toast("没有点中端口，请再点一次（Esc 取消）。");
                    }
                }
                catch
                {
                    try { canvas.Cursor = Cursors.Default; } catch { }
                    EndPortPick();
                }
                return;
            }

            if (e.Button == MouseButtons.Left)
            {
                _leftDown = true;
                _dragMoved = false;
                _mouseDownPoint = e.Location;
            }

            if (PaletteForm.IsOpen && settings.CloseOnCanvasClick)
                PaletteForm.CloseCurrent();

            if (e.Button != MouseButtons.Left) return;
            if (canvas.Document == null) return;

            var modifiers = Control.ModifierKeys;
            bool blank = HitTestBlank(canvas, cme.CanvasLocation);
            if (e.Clicks >= 2 &&
                NearPort(canvas, cme.CanvasLocation, settings.PortReach,
                    Math.Max(0.05f, canvas.Viewport.Zoom)))
            {
                _pending = null;
                return;
            }

            if (modifiers == Keys.None && _pending != null)
            {
                var pending = _pending;
                _pending = null;
                if ((DateTime.UtcNow - pending.When).TotalSeconds < 4 && blank &&
                    settings.EnablePalette)
                {
                    PaletteForm.ShowFor(canvas, pending.Source, pending.FromInput,
                        canvas.PointToScreen(e.Location), cme.CanvasLocation);
                    return;
                }
            }

            // Grasshopper has already created its own drag interaction for
            // this click. Replace it with the snapping one, which recomputes
            // every position from the drag origin and therefore stays welded
            // to the guide instead of drifting.
            if (DragSnapInteraction.CanStart(canvas, modifiers) &&
                canvas.ActiveInteraction is GH_DragInteraction &&
                !(canvas.ActiveInteraction is DragSnapInteraction))
            {
                try
                {
                    canvas.ActiveInteraction = new DragSnapInteraction(canvas, cme);
                    return;
                }
                catch
                {
                }
            }

            if (modifiers == Keys.None)
            {
                var interaction = canvas.ActiveInteraction;
                if (interaction is GH_WireInteraction &&
                    !(interaction is ShelfWireInteraction))
                {
                    try
                    {
                        var source = SourceField?.GetValue(interaction) as IGH_Param;
                        bool fromInput = FromInputField != null &&
                                         (bool)FromInputField.GetValue(interaction);
                        if (source != null)
                        {
                            canvas.ActiveInteraction =
                                new ShelfWireInteraction(canvas, cme, source, fromInput);
                        }
                    }
                    catch
                    {
                    }
                }
                return;
            }

            if ((modifiers & Keys.Control) == Keys.Control &&
                (modifiers & (Keys.Shift | Keys.Alt)) == Keys.None && blank &&
                settings.EnableWireCut)
            {
                canvas.ActiveInteraction = new WireCutter(canvas, cme);
            }
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            var canvas = (GH_Canvas)sender;
            RememberPointer(canvas, e.Location);
            if (!_leftDown || e.Button != MouseButtons.Left) return;
            if (canvas.Document == null) return;

            int dx = e.X - _mouseDownPoint.X;
            int dy = e.Y - _mouseDownPoint.Y;
            if (!_dragMoved && dx * dx + dy * dy < 9) return;

            var interaction = canvas.ActiveInteraction;
            if (!(interaction is GH_DragInteraction)) return;
            _dragMoved = true;
            // The snapping interaction does its own positioning while the
            // mouse moves; snapping here as well would move the selection
            // twice per frame.
        }

        private void OnMouseUp(object sender, MouseEventArgs e)
        {
            var canvas = (GH_Canvas)sender;
            RememberPointer(canvas, e.Location);
            if (e.Button != MouseButtons.Left) return;
            _leftDown = false;
            _dragMoved = false;

            // Grasshopper changes the selection on mouse up, so the toolbar
            // icon still showed the previously selected battery's style.
            // Throttle it: a click that only pans must not rebuild the icon.
            var now = DateTime.UtcNow;
            if ((now - _lastSelectionRefresh).TotalMilliseconds > 120)
            {
                _lastSelectionRefresh = now;
                try { Host.RefreshWireState(); } catch { }
            }
        }
        /// <summary>
        /// Arms a one-shot port pick: the next left click on the canvas
        /// reports the clicked port instead of starting a drag. Used by the
        /// favourite properties card so a preferred port can be chosen by
        /// pointing at the real battery.
        /// </summary>
        internal static void BeginPortPick(bool inputs,
            Action<Guid, int, string> done)
        {
            if (done == null) return;
            EndPortPick();
            _portPick = new PortPick { Inputs = inputs, Done = done };
            var canvas = Instances.ActiveCanvas;
            if (canvas != null && !canvas.IsDisposed)
            {
                try { canvas.Cursor = Cursors.Cross; } catch { }
                try { canvas.Invalidate(); } catch { }
                Host.Toast(inputs
                    ? "在画布上单击要作为首选输入的端口（Esc 取消）。"
                    : "在画布上单击要作为首选输出的端口（Esc 取消）。");
            }
            PortPickHintForm.ShowHint(inputs
                ? "请在画布上单击端口，作为首选输入"
                : "请在画布上单击端口，作为首选输出");
        }

        internal static void CancelPortPick()
        {
            if (_portPick == null) return;
            _portPick = null;
            var canvas = Instances.ActiveCanvas;
            if (canvas != null && !canvas.IsDisposed)
            {
                try { canvas.Cursor = Cursors.Default; } catch { }
                try { canvas.Invalidate(); } catch { }
            }
            EndPortPick();
        }

        internal static bool PortPickActive => _portPick != null;

        /// <summary>
        /// Raised once when a port pick session ends, whether it produced a
        /// port, missed, or was cancelled. The properties window uses it to
        /// bring itself back after being hidden so the canvas was clickable.
        /// </summary>
        internal static event Action PortPickEnded;

        private static void EndPortPick()
        {
            try { PortPickHintForm.CloseHint(); } catch { }
            var handler = PortPickEnded;
            PortPickEnded = null;
            if (handler == null) return;
            try { handler(); } catch { }
        }

        /// <summary>
        /// Brings the Grasshopper canvas forward after the picker windows
        /// moved aside, so the next click lands on the canvas instead of a
        /// Rhino viewport hiding behind it.
        /// </summary>
        internal static void FocusCanvas()
        {
            try
            {
                var editor = Instances.DocumentEditor;
                if (editor != null && !editor.IsDisposed)
                    WindowLayering.Raise(editor);
            }
            catch
            {
            }
            try
            {
                var canvas = Instances.ActiveCanvas;
                if (canvas != null && !canvas.IsDisposed) canvas.Focus();
            }
            catch
            {
            }
        }

        private static bool TryPickPort(GH_Canvas canvas, PointF point,
            bool inputs, out Guid owner, out int portIndex, out string name)
        {
            owner = Guid.Empty;
            portIndex = -1;
            name = null;
            if (canvas?.Document == null) return false;

            float zoom = Math.Max(0.05f, canvas.Viewport.Zoom);
            float limit = Math.Max(14f, 26f / zoom);
            limit *= limit;
            float best = float.MaxValue;

            foreach (var obj in canvas.Document.Objects)
            {
                if (obj is IGH_Component component)
                {
                    var ports = inputs ? component.Params.Input
                        : component.Params.Output;
                    for (int i = 0; i < ports.Count; i++)
                    {
                        float distance;
                        if (!GripDistance(ports[i], point, inputs, out distance))
                            continue;
                        if (distance > limit || distance >= best) continue;
                        best = distance;
                        owner = obj.ComponentGuid;
                        portIndex = i;
                        name = PortLabel(ports[i], i);
                    }
                }
                else if (obj is IGH_Param parameter)
                {
                    float distance;
                    if (!GripDistance(parameter, point, inputs, out distance))
                        continue;
                    if (distance > limit || distance >= best) continue;
                    best = distance;
                    owner = parameter.ComponentGuid;
                    portIndex = 0;
                    name = PortLabel(parameter, 0);
                }
            }
            return portIndex >= 0;
        }

        private static bool GripDistance(IGH_Param parameter, PointF point,
            bool inputs, out float distance)
        {
            distance = float.MaxValue;
            if (parameter?.Attributes == null) return false;
            try
            {
                PointF grip;
                if (inputs)
                {
                    if (!parameter.Attributes.HasInputGrip) return false;
                    grip = parameter.Attributes.InputGrip;
                }
                else
                {
                    if (!parameter.Attributes.HasOutputGrip) return false;
                    grip = parameter.Attributes.OutputGrip;
                }
                float dx = grip.X - point.X;
                float dy = grip.Y - point.Y;
                distance = dx * dx + dy * dy;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string PortLabel(IGH_Param parameter, int index)
        {
            string label = parameter?.NickName;
            if (string.IsNullOrWhiteSpace(label)) label = parameter?.Name;
            if (string.IsNullOrWhiteSpace(label)) label = "端口 " + index;
            return label;
        }

        private static bool NearPort(GH_Canvas canvas, PointF point, int reach,
            float zoom)
        {
            if (canvas?.Document == null || reach <= 0) return false;
            float radius = reach / zoom;
            float limit = radius * radius;
            foreach (var obj in canvas.Document.Objects)
            {
                if (obj is IGH_Component component)
                {
                    foreach (var input in component.Params.Input)
                        if (GripNear(input, point, limit)) return true;
                    foreach (var output in component.Params.Output)
                        if (GripNear(output, point, limit)) return true;
                }
                else if (obj is IGH_Param parameter &&
                         GripNear(parameter, point, limit))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool GripNear(IGH_Param parameter, PointF point, float limit)
        {
            if (parameter?.Attributes == null) return false;
            try
            {
                if (parameter.Attributes.HasInputGrip)
                {
                    float dx = parameter.Attributes.InputGrip.X - point.X;
                    float dy = parameter.Attributes.InputGrip.Y - point.Y;
                    if (dx * dx + dy * dy <= limit) return true;
                }
                if (parameter.Attributes.HasOutputGrip)
                {
                    float dx = parameter.Attributes.OutputGrip.X - point.X;
                    float dy = parameter.Attributes.OutputGrip.Y - point.Y;
                    if (dx * dx + dy * dy <= limit) return true;
                }
            }
            catch
            {
            }
            return false;
        }

        private static PointF OutputGrip(IGH_Param parameter)
        {
            try
            {
                if (parameter?.Attributes?.HasOutputGrip == true)
                    return parameter.Attributes.OutputGrip;
            }
            catch
            {
            }
            var bounds = parameter?.Attributes?.Bounds ?? RectangleF.Empty;
            return new PointF(bounds.Right, bounds.Top + bounds.Height / 2f);
        }

        private static PointF InputGrip(IGH_Param parameter)
        {
            try
            {
                if (parameter?.Attributes?.HasInputGrip == true)
                    return parameter.Attributes.InputGrip;
            }
            catch
            {
            }
            var bounds = parameter?.Attributes?.Bounds ?? RectangleF.Empty;
            return new PointF(bounds.Left, bounds.Top + bounds.Height / 2f);
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            var canvas = (GH_Canvas)sender;
            var settings = SettingsStore.Current;

            // The keystroke is meant for Rhino when the focused window is the
            // embedded viewport pane, the native Rhino view it hosts, or any
            // other Rhino viewport. Shortcuts typed there must not fire
            // commands on the Grasshopper canvas.
            if (KeyHook.FocusIsRhinoViewport())
                return;

            if (e.KeyCode == Keys.Escape)
            {
                if (_portPick != null)
                {
                    CancelPortPick();
                    Host.Toast("已取消端口拾取。");
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    return;
                }
                if (PaletteForm.IsOpen)
                {
                    PaletteForm.CloseCurrent();
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
                _pending = null;
                return;
            }

            if (ShortcutCatalog.TryHandle(e, out string command))
            {
                // The palette search toggle is deliberately scoped to the
                // moment the mouse hovers the open palette. The canvas must
                // not run it (and not swallow the key) while the pointer is
                // elsewhere; the keyboard hook only dispatches it inside the
                // palette bounds.
                if (command == ShortcutCatalog.TogglePaletteSearch &&
                    !PaletteForm.MouseOver)
                    return;
                Run(command, canvas);
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }

            if (e.KeyCode != Keys.ShiftKey && e.KeyCode != Keys.ControlKey &&
                e.KeyCode != Keys.Menu)
            {
                _lastShiftUp = DateTime.MinValue;
            }
        }

        private void OnKeyUp(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.ShiftKey) return;
            if (!SettingsStore.Current.OpenOnDoubleShift) return;

            var now = DateTime.UtcNow;
            if ((now - _lastShiftUp).TotalMilliseconds < 420)
            {
                _lastShiftUp = DateTime.MinValue;
                PaletteForm.OpenBrowse((GH_Canvas)sender);
            }
            else
            {
                _lastShiftUp = now;
            }
        }

        /// <summary>
        /// Single entry point for every shortcut, shared by the canvas
        /// KeyDown handler and the thread keyboard hook. The 450 ms gate
        /// absorbs the cases where both paths see one physical key press.
        /// </summary>
        internal static bool Run(string command, GH_Canvas canvas)
        {
            if (string.IsNullOrEmpty(command)) return false;
            var now = DateTime.UtcNow;
            lock (CommandGate)
            {
                if (_lastCommand == command &&
                    (now - _lastCommandAt).TotalMilliseconds < 450)
                    return false;
                _lastCommand = command;
                _lastCommandAt = now;
            }
            if (canvas == null) canvas = Instances.ActiveCanvas;

            switch (command)
            {
                case ShortcutCatalog.Palette:
                    PaletteForm.OpenBrowse(canvas);
                    break;
                case ShortcutCatalog.Library:
                    Commands.EditLibrary();
                    break;
                case ShortcutCatalog.Save:
                    Commands.SaveSelection();
                    break;
                case ShortcutCatalog.SaveGroup:
                    Commands.SaveSelection(true);
                    break;
                case ShortcutCatalog.Connect:
                    Commands.ConnectSelection();
                    break;
                case ShortcutCatalog.Copy:
                    Commands.CopySelection();
                    break;
                case ShortcutCatalog.QuickFind:
                    QuickFindForm.ShowFor(canvas);
                    break;
                case ShortcutCatalog.AlignLeft:
                    CanvasTools.Align(AlignMode.Left);
                    break;
                case ShortcutCatalog.AlignCenter:
                    CanvasTools.Align(AlignMode.CenterHorizontal);
                    break;
                case ShortcutCatalog.AlignRight:
                    CanvasTools.Align(AlignMode.Right);
                    break;
                case ShortcutCatalog.AlignTop:
                    CanvasTools.Align(AlignMode.Top);
                    break;
                case ShortcutCatalog.AlignMiddle:
                    CanvasTools.Align(AlignMode.CenterVertical);
                    break;
                case ShortcutCatalog.AlignBottom:
                    CanvasTools.Align(AlignMode.Bottom);
                    break;
                case ShortcutCatalog.DistributeHorizontal:
                    CanvasTools.Align(AlignMode.DistributeHorizontal);
                    break;
                case ShortcutCatalog.DistributeVertical:
                    CanvasTools.Align(AlignMode.DistributeVertical);
                    break;
                case ShortcutCatalog.ArrangeTopInGroup:
                    CanvasTools.Arrange(ArrangeMode.AlignTop, true);
                    break;
                case ShortcutCatalog.ArrangeTopFree:
                    CanvasTools.Arrange(ArrangeMode.AlignTop, false);
                    break;
                case ShortcutCatalog.ArrangeMiddleInGroup:
                    CanvasTools.Arrange(ArrangeMode.AlignMiddle, true);
                    break;
                case ShortcutCatalog.ArrangeMiddleFree:
                    CanvasTools.Arrange(ArrangeMode.AlignMiddle, false);
                    break;
                case ShortcutCatalog.ArrangeBottomInGroup:
                    CanvasTools.Arrange(ArrangeMode.AlignBottom, true);
                    break;
                case ShortcutCatalog.ArrangeBottomFree:
                    CanvasTools.Arrange(ArrangeMode.AlignBottom, false);
                    break;
                case ShortcutCatalog.ArrangeInputInGroup:
                    CanvasTools.Arrange(ArrangeMode.AlignInput, true);
                    break;
                case ShortcutCatalog.ArrangeInputFree:
                    CanvasTools.Arrange(ArrangeMode.AlignInput, false);
                    break;
                case ShortcutCatalog.InsertRelay:
                    CanvasTools.InsertRelays();
                    break;
                case ShortcutCatalog.AddParamUpstream:
                    CanvasTools.AddParams(true);
                    break;
                case ShortcutCatalog.AddParamDownstream:
                    CanvasTools.AddParams(false);
                    break;
                case ShortcutCatalog.RemoveParam:
                    CanvasTools.RemoveParams();
                    break;
                case ShortcutCatalog.SelectSameType:
                    CanvasTools.SelectSameType();
                    break;
                case ShortcutCatalog.SelectConnected:
                    CanvasTools.SelectConnected();
                    break;
                case ShortcutCatalog.GroupSelected:
                    CanvasTools.GroupSelected();
                    break;
                case ShortcutCatalog.ToggleLock:
                    CanvasTools.ToggleLockSelected();
                    break;
                case ShortcutCatalog.Tidy:
                    Commands.TidySpacing();
                    break;
                case ShortcutCatalog.GroupOverlap:
                    Commands.GroupOverlapping();
                    break;
                case ShortcutCatalog.ToggleNames:
                    Commands.ToggleTileNames();
                    break;
                case ShortcutCatalog.ToggleAutoTile:
                    Commands.ToggleAutoTile();
                    break;
                case ShortcutCatalog.TogglePalette:
                    Host.ToggleReleasePalette();
                    break;
                case ShortcutCatalog.ToggleWireCut:
                    Commands.ToggleWireCut();
                    break;
                case ShortcutCatalog.WireStyleThick:
                    Commands.SetWireStyle(WireStyle.Thick);
                    break;
                case ShortcutCatalog.WireStyleThin:
                    Commands.SetWireStyle(WireStyle.Thin);
                    break;
                case ShortcutCatalog.WireStyleNone:
                    Commands.SetWireStyle(WireStyle.None);
                    break;
                case ShortcutCatalog.CycleWireStyle:
                    Commands.CycleWireStyle();
                    break;
                case ShortcutCatalog.ToggleFullNames:
                    CanvasTools.ToggleFullNames();
                    break;
                case ShortcutCatalog.ReloadLibrary:
                    Commands.ReloadLibrary();
                    break;
                case ShortcutCatalog.Settings:
                    ControlPanelForm.ShowEditor(0);
                    break;
                case ShortcutCatalog.PickObject:
                    RhinoTools.PickObjects();
                    break;
                case ShortcutCatalog.ShowRhinoViewport:
                    RhinoTools.ShowRhinoViewport();
                    break;
                case ShortcutCatalog.ToggleRhinoCommandBar:
                    RhinoViewportPane.ToggleCommandBar();
                    break;
                case ShortcutCatalog.ToggleRhinoCommandBarPlacement:
                    RhinoViewportPane.ToggleCommandBarPlacement();
                    break;
                case ShortcutCatalog.CycleIconDisplay:
                    CanvasTools.CycleIconDisplay();
                    break;
                case ShortcutCatalog.TogglePaletteSearch:
                    if (!PaletteForm.MouseOver) return false;
                    PaletteForm.ToggleSearchBox();
                    break;
                default:
                    return false;
            }
            return true;
        }

        internal static bool HitTestBlank(GH_Canvas canvas, PointF canvasPoint)
        {
            try
            {
                return canvas.Document == null ||
                       canvas.Document.FindAttribute(canvasPoint, false) == null;
            }
            catch
            {
                return true;
            }
        }

        private static void RememberPointer(GH_Canvas canvas, Point control)
        {
            if (canvas == null) return;
            _lastPointerCanvas = new WeakReference<GH_Canvas>(canvas);
            _lastPointerControl = control;
            _hasLastPointer = true;
        }

        internal static bool TryGetLastPointer(GH_Canvas canvas, out Point control)
        {
            control = Point.Empty;
            if (!_hasLastPointer || canvas == null ||
                _lastPointerCanvas == null ||
                !_lastPointerCanvas.TryGetTarget(out var last) ||
                !ReferenceEquals(last, canvas) ||
                !canvas.ClientRectangle.Contains(_lastPointerControl))
                return false;

            control = _lastPointerControl;
            return true;
        }

        internal static void SetPending(IGH_Param source, bool fromInput)
        {
            if (!SettingsStore.Current.SingleClickWiring) return;
            _pending = new PendingWire
            {
                Source = source,
                FromInput = fromInput,
                When = DateTime.UtcNow
            };
        }

        private sealed class PendingWire
        {
            public IGH_Param Source;
            public bool FromInput;
            public DateTime When;
        }
    }
}
