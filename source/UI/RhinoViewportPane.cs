using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Grasshopper;
using Grasshopper.GUI.Canvas;
using Rhino;
using Rhino.Display;

namespace QuickShelf
{
    internal sealed class RhinoViewportPane : UserControl
    {
        private static GH_Canvas _canvas;
        private static RhinoViewportPane _pane;
        private static Splitter _splitter;
        private static int _lastWidth = 420;

        public static event EventHandler OpenStateChanged;

        public static bool IsOpen =>
            _pane != null && !_pane.IsDisposed && _pane.Visible;

        private readonly NativeRhinoViewHost _host;
        private readonly RhinoCommandBar _commandBar;
        private readonly TableLayoutPanel _stack;
        private readonly Panel _grip;
        private bool _dragging;
        private int _dragStartY;
        private int _dragStartHeight;
        private static ToolStripComboBox _projection;
        private static ToolStrip _toolbarHost;
        private static readonly List<ToolStripItem> ToolbarItems =
            new List<ToolStripItem>();

        private RhinoViewportPane()
        {
            MinimumSize = new Size(260, 180);
            BackColor = SystemColors.Control;

            _host = new NativeRhinoViewHost
            {
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                BackColor = SystemColors.AppWorkspace
            };

            _commandBar = new RhinoCommandBar
            {
                Dock = DockStyle.Fill,
                Margin = Padding.Empty
            };
            _grip = new Panel
            {
                Dock = DockStyle.Fill,
                Height = 5,
                BackColor = Color.FromArgb(52, 55, 61),
                Cursor = Cursors.HSplit,
                Margin = Padding.Empty
            };
            _grip.MouseDown += (sender, args) =>
            {
                if (args.Button != MouseButtons.Left) return;
                _dragging = true;
                _dragStartY = Cursor.Position.Y;
                _dragStartHeight = SettingsStore.Current.RhinoCommandBarHeight;
                _grip.Capture = true;
            };
            _grip.MouseMove += (sender, args) =>
            {
                if (!_dragging) return;
                int delta = Cursor.Position.Y - _dragStartY;
                if (SettingsStore.Current.RhinoCommandBarPlacement == 1)
                    delta = -delta;
                int next = Math.Max(RhinoCommandBar.MinimumHeight, Math.Min(620,
                    _dragStartHeight + delta));
                if (next == SettingsStore.Current.RhinoCommandBarHeight) return;
                SettingsStore.Current.RhinoCommandBarHeight = next;
                ApplyCommandBarLayout();
            };
            _grip.MouseUp += (sender, args) =>
            {
                if (!_dragging) return;
                _dragging = false;
                _grip.Capture = false;
                SettingsStore.Save();
            };

            _stack = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                BackColor = SystemColors.Control
            };
            _stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            _stack.Controls.Add(_commandBar, 0, 0);
            _stack.Controls.Add(_grip, 0, 1);
            _stack.Controls.Add(_host, 0, 2);
            Controls.Add(_stack);
            ApplyCommandBarLayout();
        }

        internal RhinoCommandBar CommandBar => _commandBar;

        internal static bool IsCommandBarVisible =>
            _pane != null && !_pane.IsDisposed &&
            SettingsStore.Current.ShowRhinoCommandBar;

        internal static void ToggleCommandBar()
        {
            if (!IsOpen)
            {
                // The bar lives inside the pane, so opening it from the
                // toolbar should bring the pane up instead of silently
                // flipping an invisible setting.
                RhinoTools.ShowRhinoViewport();
                if (!IsOpen) return;
                if (!SettingsStore.Current.ShowRhinoCommandBar)
                {
                    SettingsStore.Current.ShowRhinoCommandBar = true;
                    SettingsStore.Save();
                    RefreshCommandBarLayout();
                }
                if (_pane != null && !_pane.IsDisposed)
                    _pane._commandBar.FocusPrompt();
                Host.RefreshViewportState();
                return;
            }
            var settings = SettingsStore.Current;
            settings.ShowRhinoCommandBar = !settings.ShowRhinoCommandBar;
            SettingsStore.Save();
            if (_pane != null && !_pane.IsDisposed)
            {
                _pane.ApplyCommandBarLayout();
                if (settings.ShowRhinoCommandBar) _pane._commandBar.FocusPrompt();
            }
            Host.RefreshViewportState();
        }

        internal static void ToggleCommandBarPlacement()
        {
            var settings = SettingsStore.Current;
            settings.RhinoCommandBarPlacement =
                settings.RhinoCommandBarPlacement == 1 ? 0 : 1;
            SettingsStore.Save();
            if (_pane != null && !_pane.IsDisposed)
                _pane.ApplyCommandBarLayout();
            Host.RefreshViewportState();
        }

        /// <summary>
        /// Re-reads the command bar settings after the options dialog changed
        /// them, without toggling anything.
        /// </summary>
        internal static void RefreshCommandBarLayout()
        {
            if (_pane == null || _pane.IsDisposed) return;
            _pane.ApplyCommandBarLayout();
        }

        private void ApplyCommandBarLayout()
        {
            bool show = SettingsStore.Current.ShowRhinoCommandBar;
            bool below = SettingsStore.Current.RhinoCommandBarPlacement == 1;
            int height = SettingsStore.Current.RhinoCommandBarHeight;
            _commandBar.Visible = show;
            _grip.Visible = show;
            _stack.SuspendLayout();
            try
            {
                _stack.Controls.Remove(_commandBar);
                _stack.Controls.Remove(_grip);
                _stack.Controls.Remove(_host);
                _stack.RowStyles.Clear();
                _stack.RowCount = 3;
                if (!show)
                {
                    _stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 0f));
                    _stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 0f));
                    _stack.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
                    _stack.Controls.Add(_commandBar, 0, 0);
                    _stack.Controls.Add(_grip, 0, 1);
                    _stack.Controls.Add(_host, 0, 2);
                    return;
                }

                if (below)
                {
                    _stack.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
                    _stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 5f));
                    _stack.RowStyles.Add(new RowStyle(SizeType.Absolute,
                        height));
                    _stack.Controls.Add(_host, 0, 0);
                    _stack.Controls.Add(_grip, 0, 1);
                    _stack.Controls.Add(_commandBar, 0, 2);
                }
                else
                {
                    _stack.RowStyles.Add(new RowStyle(SizeType.Absolute,
                        height));
                    _stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 5f));
                    _stack.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
                    _stack.Controls.Add(_commandBar, 0, 0);
                    _stack.Controls.Add(_grip, 0, 1);
                    _stack.Controls.Add(_host, 0, 2);
                }
            }
            finally
            {
                _stack.ResumeLayout(true);
                _stack.PerformLayout();
            }
        }

        /// <summary>
        /// Places the whole viewport control row (File/Edit/View, projection,
        /// fit, refresh, close) at the very front of Grasshopper's main canvas
        /// toolbar, so the pane does not need a toolbar row of its own.
        /// </summary>
        internal static void SyncToolbar(ToolStrip toolbar)
        {
            if (toolbar == null) return;
            if (_pane == null || _pane.IsDisposed || !_pane.Visible)
            {
                RemoveToolbarItems(toolbar);
                return;
            }

            if (ReferenceEquals(_toolbarHost, toolbar) && ToolbarItems.Count > 0 &&
                ToolbarItems.All(item => ReferenceEquals(item.Owner, toolbar)))
            {
                RefreshProjection();
                return;
            }

            RemoveToolbarItems(toolbar);
            BuildToolbarItems(toolbar);
            for (int i = ToolbarItems.Count - 1; i >= 0; i--)
                toolbar.Items.Insert(0, ToolbarItems[i]);
            _toolbarHost = toolbar;
            RefreshProjection();
        }

        private static void BuildToolbarItems(ToolStrip toolbar)
        {
            ToolbarItems.Clear();
            ToolbarItems.AddRange(RhinoMenuBar.Create());

            ToolbarItems.Add(new ToolStripLabel("Rhino 视口")
            {
                Tag = "QuickShelfViewportLabel",
                Margin = new Padding(2, 0, 2, 0)
            });

            _projection = new ToolStripComboBox
            {
                Tag = "QuickShelfProjection",
                DropDownStyle = ComboBoxStyle.DropDownList,
                AutoSize = false,
                Width = 96,
                FlatStyle = FlatStyle.Standard
            };
            _projection.Items.AddRange(new object[]
            {
                "透视", "顶视图", "前视图", "右视图", "后视图", "左视图", "底视图"
            });
            _projection.SelectedIndex = 0;
            _projection.SelectedIndexChanged += (sender, args) =>
            {
                var pane = _pane;
                if (pane == null || pane.IsDisposed) return;
                pane._host.ApplyProjection(ProjectionFor(_projection.SelectedIndex));
            };
            ToolbarItems.Add(_projection);

            var fit = new ToolStripButton("缩放全部")
            {
                DisplayStyle = ToolStripItemDisplayStyle.Text
            };
            fit.Click += (sender, args) => _pane?._host.ZoomExtents();
            ToolbarItems.Add(fit);

            var refresh = new ToolStripButton("刷新")
            {
                DisplayStyle = ToolStripItemDisplayStyle.Text
            };
            refresh.Click += (sender, args) => _pane?._host.RedrawView();
            ToolbarItems.Add(refresh);

            ToolbarItems.Add(new ToolStripSeparator());

            var close = new ToolStripButton("关闭")
            {
                DisplayStyle = ToolStripItemDisplayStyle.Text,
                Alignment = ToolStripItemAlignment.Right
            };
            close.Click += (sender, args) => CloseCurrent();
            ToolbarItems.Add(close);
        }

        private static void RemoveToolbarItems(ToolStrip toolbar)
        {
            foreach (var item in ToolbarItems.ToList())
            {
                try
                {
                    if (ReferenceEquals(item.Owner, toolbar))
                        toolbar.Items.Remove(item);
                    item.Dispose();
                }
                catch
                {
                }
            }
            ToolbarItems.Clear();
            if (ReferenceEquals(_toolbarHost, toolbar)) _toolbarHost = null;
            _projection = null;
        }

        private static void RefreshProjection()
        {
            if (_projection == null) return;
        }

        public static bool Open(GH_Canvas canvas)
        {
            Control parent = canvas != null && !canvas.IsDisposed
                ? canvas.Parent
                : null;
            if (parent == null || parent.IsDisposed)
                parent = Instances.DocumentEditor;
            if (canvas == null || canvas.IsDisposed || parent == null)
            {
                Host.Toast("未找到 Grasshopper 画布容器，无法打开 Rhino 视口。");
                return false;
            }

            if (_pane != null && !_pane.IsDisposed && ReferenceEquals(_canvas, canvas))
            {
                _pane.Visible = true;
                _pane._host.EnsureView();
                _pane._host.SyncNow();
                _pane.Focus();
                RaiseOpenStateChanged();
                return true;
            }

            CloseCurrent();

            var pane = new RhinoViewportPane
            {
                Dock = DockStyle.Left,
                Width = Math.Max(300, Math.Min(_lastWidth, parent.ClientSize.Width / 2))
            };
            var splitter = new Splitter
            {
                Dock = DockStyle.Left,
                Width = 5,
                MinSize = 260,
                MinExtra = 260
            };

            parent.Controls.Add(splitter);
            parent.Controls.Add(pane);
            if (parent.Controls.Count >= 3)
            {
                parent.Controls.SetChildIndex(splitter, 1);
                parent.Controls.SetChildIndex(pane, 2);
            }
            parent.PerformLayout();

            _canvas = canvas;
            _pane = pane;
            _splitter = splitter;
            pane.Disposed += (sender, args) =>
            {
                if (ReferenceEquals(_pane, pane))
                    ClearState();
            };
            pane._host.EnsureView();
            Host.SyncViewportToolbarNow();
            RaiseOpenStateChanged();
            return true;
        }

        public static void CloseCurrent()
        {
            RhinoViewportPane pane = _pane;
            Splitter splitter = _splitter;
            GH_Canvas canvas = _canvas;
            ClearState();

            try { splitter?.Dispose(); }
            catch
            {
            }
            try { pane?.Dispose(); }
            catch
            {
            }

            try
            {
                canvas?.Parent?.PerformLayout();
                canvas?.Focus();
                Commands.InvalidateActiveCanvas();
            }
            catch
            {
            }
            Host.SyncViewportToolbarNow();
            RaiseOpenStateChanged();
        }

        private static void ClearState()
        {
            if (_pane != null && _pane.Visible)
                _lastWidth = Math.Max(260, _pane.Width);
            _canvas = null;
            _pane = null;
            _splitter = null;
        }

        private static void RaiseOpenStateChanged()
        {
            try { OpenStateChanged?.Invoke(null, EventArgs.Empty); }
            catch
            {
            }
        }

        protected override void Dispose(bool disposing)
        {
            _host.ReleaseView();
            base.Dispose(disposing);
        }

        private static DefinedViewportProjection ProjectionFor(int index)
        {
            switch (index)
            {
                case 1: return DefinedViewportProjection.Top;
                case 2: return DefinedViewportProjection.Front;
                case 3: return DefinedViewportProjection.Right;
                case 4: return DefinedViewportProjection.Back;
                case 5: return DefinedViewportProjection.Left;
                case 6: return DefinedViewportProjection.Bottom;
                default: return DefinedViewportProjection.Perspective;
            }
        }
    }

    internal sealed class NativeRhinoViewHost : Control
    {
        private const int SwHide = 0;
        private const int SwShowNoActivate = 4;
        private const int GwlStyle = -16;
        private const int GwlpHwndParent = -8;
        private const uint SwpNoZOrder = 0x0004;
        private const uint SwpNoActivate = 0x0010;
        private const uint SwpFrameChanged = 0x0020;
        private const uint SwpShowWindow = 0x0040;
        private const uint GaRoot = 2;

        private const long WsCaption = 0x00C00000L;
        private const long WsThickFrame = 0x00040000L;
        private const long WsSysMenu = 0x00080000L;
        private const long WsMinimizeBox = 0x00020000L;
        private const long WsMaximizeBox = 0x00010000L;
        private const long WsChild = 0x40000000L;
        private const long WsPopup = unchecked((long)0x80000000L);
        private const long WsClipChildren = 0x02000000L;
        private const long WsClipSiblings = 0x04000000L;

        private readonly Timer _timer;
        private RhinoView _view;
        private RhinoDoc _document;
        private IntPtr _frame;
        private Guid _previousViewport;
        private bool _creating;
        private bool _embedded;
        private DateTime _retryAfter;
        private int _failures;
        private int _locateFailures;

        public NativeRhinoViewHost()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            AccessibleName = "可交互的 Rhino 视口";

            _timer = new Timer { Interval = 90 };
            _timer.Tick += (sender, args) => SyncNow();
            _timer.Start();
        }

        public bool HasView =>
            _view != null &&
            _view.Handle != IntPtr.Zero &&
            IsWindow(_view.Handle) &&
            (_frame == IntPtr.Zero || IsWindow(_frame));

        public void EnsureView()
        {
            SyncNow();
        }

        public void SyncNow()
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (DateTime.UtcNow < _retryAfter)
            {
                _timer.Interval = 3000;
                _timer.Start();
                return;
            }
            _timer.Interval = 90;

            Form editor = Instances.DocumentEditor;
            bool visible = Visible && editor != null && editor.Visible &&
                           editor.WindowState != FormWindowState.Minimized &&
                           Width > 16 && Height > 16;
            if (!visible)
            {
                HideFrame();
                _timer.Start();
                return;
            }

            if (_document != null && !ReferenceEquals(_document, RhinoDoc.ActiveDoc))
                ReleaseView();

            if (!HasView && !_creating)
            {
                if (_view != null || _document != null || _frame != IntPtr.Zero)
                    ReleaseView();
                if (Rhino.Commands.Command.InCommand())
                {
                    _timer.Start();
                    return;
                }
                if (RhinoDoc.ActiveDoc == null)
                {
                    _timer.Start();
                    Invalidate();
                    return;
                }
                try
                {
                    CreateView();
                    _failures = 0;
                    _lastError = null;
                }
                catch (Exception ex)
                {
                    _failures++;
                    RetryLater();
                    ReportError(ex);
                    Invalidate();
                    _timer.Start();
                    return;
                }
            }

            if (_view != null && _frame == IntPtr.Zero)
            {
                if (!LocateEmbed())
                {
                    _locateFailures++;
                    if (_locateFailures > 20)
                    {
                        _locateFailures = 0;
                        _failures++;
                        RetryLater();
                        ReportError(new InvalidOperationException(
                            "无法定位 Rhino 视口浮动窗口，可能被 Rhino 主窗口接管。"));
                        _timer.Interval = 3000;
                    }
                    Invalidate();
                    _timer.Start();
                    return;
                }
                _locateFailures = 0;
            }

            if (!HasView) return;

            PositionFrame();
            ShowWindow(_frame, SwShowNoActivate);
            _timer.Start();
        }

        private void RetryLater()
        {
            _retryAfter = DateTime.UtcNow.AddSeconds(
                Math.Min(15, 1.5 * _failures));
            _timer.Interval = 3000;
        }

        private string _lastError;
        private DateTime _lastErrorAt;

        private void ReportError(Exception exception)
        {
            string message = exception?.Message ?? "未知错误";
            var now = DateTime.UtcNow;
            if (string.Equals(message, _lastError,
                    StringComparison.Ordinal) &&
                (now - _lastErrorAt).TotalSeconds < 5)
                return;
            _lastError = message;
            _lastErrorAt = now;
            Host.Toast("打开 Rhino 视口失败：" + message);
        }

        public void ApplyProjection(DefinedViewportProjection projection)
        {
            if (!HasView) return;
            try
            {
                _view.MainViewport.SetProjection(projection, projection.ToString(), true);
                _view.Redraw();
            }
            catch (Exception ex)
            {
                Host.Toast("切换投影失败：" + ex.Message);
            }
        }

        public void ZoomExtents()
        {
            if (!HasView) return;
            try
            {
                _view.MainViewport.ZoomExtents();
                _view.Redraw();
            }
            catch (Exception ex)
            {
                Host.Toast("缩放视口失败：" + ex.Message);
            }
        }

        public void RedrawView()
        {
            try { _view?.Redraw(); }
            catch
            {
            }
        }

        public void ReleaseView()
        {
            _timer.Stop();
            HideFrame();

            RhinoView view = _view;
            RhinoDoc document = _document;
            Guid previous = _previousViewport;
            IntPtr frame = _frame;
            bool embedded = _embedded;
            _view = null;
            _document = null;
            _frame = IntPtr.Zero;
            _embedded = false;

            if (view == null) return;
            Action close = () =>
            {
                try
                {
                    // Hand the frame back to the desktop before Rhino closes
                    // it, otherwise the window would be destroyed while still
                    // parented to a WinForms control.
                    if (embedded && frame != IntPtr.Zero && IsWindow(frame))
                    {
                        SetParent(frame, IntPtr.Zero);
                        long style = GetWindowLongPtr(frame, GwlStyle).ToInt64();
                        style &= ~(WsChild | WsClipChildren | WsClipSiblings);
                        style |= WsPopup;
                        SetWindowLongPtr(frame, GwlStyle, new IntPtr(style));
                    }
                    if (document != null && IsWindow(view.Handle))
                    {
                        RhinoView fallback = document.Views
                            .FirstOrDefault(candidate =>
                                candidate.ActiveViewportID == previous) ??
                            document.Views.FirstOrDefault(candidate =>
                                candidate.ActiveViewportID !=
                                view.ActiveViewportID);
                        if (fallback != null &&
                            ReferenceEquals(document.Views.ActiveView, view))
                            document.Views.ActiveView = fallback;
                    }
                    view.Close();
                }
                catch
                {
                }
            };

            // Closing a view while a Rhino command owns the document can throw
            // or corrupt the command state, so defer it to the next idle pass.
            if (!Rhino.Commands.Command.InCommand())
            {
                close();
                return;
            }

            EventHandler idle = null;
            idle = (sender, args) =>
            {
                if (Rhino.Commands.Command.InCommand()) return;
                try { RhinoApp.Idle -= idle; } catch { }
                close();
            };
            RhinoApp.Idle += idle;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            _timer.Start();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            // Reposition immediately so the native view never lags behind a
            // splitter drag; the timer only covers external moves.
            if (!_creating) SyncNow();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) SyncNow();
            else HideFrame();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            ReleaseView();
            base.OnHandleDestroyed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try
                {
                    _timer.Stop();
                    _timer.Dispose();
                }
                catch
                {
                }
            }
            ReleaseView();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            try
            {
                base.OnPaint(e);
                if (HasView) return;
                string text;
                if (_view == null && RhinoDoc.ActiveDoc == null)
                    text = "等待 Rhino 文档…";
                else if (_lastError != null)
                    text = "视口连接失败：" + _lastError;
                else
                    text = "正在连接 Rhino 视口…";
                TextRenderer.DrawText(e.Graphics, text, Font, ClientRectangle,
                    SystemColors.GrayText,
                    TextFormatFlags.HorizontalCenter |
                    TextFormatFlags.VerticalCenter);
            }
            catch
            {
            }
        }

        private void CreateView()
        {
            _creating = true;
            try
            {
                _document = RhinoDoc.ActiveDoc;
                _previousViewport = _document?.Views?.ActiveView != null
                    ? _document.Views.ActiveView.ActiveViewportID
                    : Guid.Empty;
                Rectangle screen = RectangleToScreen(ClientRectangle);
                _view = _document.Views.Add("QuickShelf",
                    DefinedViewportProjection.Perspective, screen, true);
                if (_view == null)
                    throw new InvalidOperationException("Rhino 无法创建浮动视口。");
            }
            finally
            {
                _creating = false;
            }
        }

        private bool LocateEmbed()
        {
            if (_view == null) return false;
            IntPtr handle = _view.Handle;
            if (handle == IntPtr.Zero || !IsWindow(handle)) return false;

            IntPtr main = RhinoApp.MainWindowHandle();
            IntPtr frame = IntPtr.Zero;

            IntPtr root = GetAncestor(handle, GaRoot);
            if (root != IntPtr.Zero && root != main && IsWindow(root))
                frame = root;

            if (frame == IntPtr.Zero)
            {
                IntPtr parent = GetParent(handle);
                if (parent != IntPtr.Zero &&
                    parent != main &&
                    IsWindow(parent))
                    frame = parent;
            }

            if (frame == IntPtr.Zero &&
                handle != main &&
                IsWindow(handle))
                frame = handle;

            if (frame == IntPtr.Zero) return false;

            _frame = frame;
            try { _view.TitleVisible = false; }
            catch
            {
            }
            ShowWindow(_frame, SwHide);
            long style = GetWindowLongPtr(_frame, GwlStyle).ToInt64();
            style &= ~(WsCaption | WsThickFrame | WsSysMenu |
                       WsMinimizeBox | WsMaximizeBox | WsPopup);
            style |= WsChild | WsClipChildren | WsClipSiblings;
            SetWindowLongPtr(_frame, GwlStyle, new IntPtr(style));

            // GWLP_HWNDPARENT only sets the owner of a popup window. It
            // never makes the Rhino view a child of the Grasshopper
            // editor, which is why the pane stayed a separate window.
            // SetParent performs the real re-parenting.
            SetParent(_frame, Handle);
            // Re-parenting can be refused by the other process, so trust
            // only what the window manager reports back.
            _embedded = GetParent(_frame) == Handle;
            if (!_embedded)
            {
                // Fall back to an owned window positioned over the pane.
                long popup = GetWindowLongPtr(_frame, GwlStyle).ToInt64();
                popup &= ~(WsChild | WsClipChildren | WsClipSiblings);
                popup |= WsPopup;
                SetWindowLongPtr(_frame, GwlStyle, new IntPtr(popup));
                Form editor = Instances.DocumentEditor;
                SetWindowLongPtr(_frame, GwlpHwndParent,
                    editor != null ? editor.Handle : Handle);
            }

            PositionFrame(true);
            try { _document.Views.ActiveView = _view; }
            catch
            {
            }
            try { SetFocus(_view.Handle); }
            catch
            {
            }
            _view.Redraw();
            return true;
        }

        private void PositionFrame(bool force = false)
        {
            if (_frame == IntPtr.Zero || !IsWindow(_frame)) return;
            Rectangle target = _embedded
                ? ClientRectangle
                : RectangleToScreen(ClientRectangle);
            GetWindowRect(_frame, out NativeRect current);
            if (!force &&
                current.Right - current.Left == target.Width &&
                current.Bottom - current.Top == target.Height)
                return;

            SetWindowPos(_frame, IntPtr.Zero,
                target.Left, target.Top, target.Width, target.Height,
                SwpNoZOrder | SwpNoActivate | SwpFrameChanged |
                SwpShowWindow);
        }

        private void HideFrame()
        {
            if (_frame != IntPtr.Zero && IsWindow(_frame))
            {
                try { ShowWindow(_frame, SwHide); }
                catch
                {
                }
            }
        }

        private static IntPtr GetWindowLongPtr(IntPtr window, int index)
        {
            return IntPtr.Size == 8
                ? GetWindowLongPtr64(window, index)
                : new IntPtr(GetWindowLong32(window, index));
        }

        private static IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value)
        {
            return IntPtr.Size == 8
                ? SetWindowLongPtr64(window, index, value)
                : new IntPtr(SetWindowLong32(window, index, value.ToInt32()));
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr window, uint flags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetParent(IntPtr window);

        [DllImport("user32.dll")]
        private static extern IntPtr SetFocus(IntPtr window);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetParent(IntPtr child, IntPtr parent);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr window, int command);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out NativeRect rectangle);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter,
            int x, int y, int width, int height, uint flags);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong32(IntPtr window, int index);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr window, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        private static extern int SetWindowLong32(IntPtr window, int index, int value);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr window, int index,
            IntPtr value);
    }
}
