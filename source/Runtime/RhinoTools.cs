using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Grasshopper;
using Grasshopper.GUI.Canvas;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Parameters;
using Grasshopper.Kernel.Types;
using Rhino;
using Rhino.DocObjects;
using Rhino.Input.Custom;

namespace QuickShelf
{
    internal static class RhinoTools
    {
        private const int SwShow = 5;
        private const int SwRestore = 9;
        private const uint WmKeyFirst = 0x0100;
        private const uint WmKeyLast = 0x0109;
        private const uint PmRemove = 0x0001;
        private const uint SwpNoSize = 0x0001;
        private const uint SwpNoMove = 0x0002;
        private const uint SwpShowWindow = 0x0040;
        private static readonly IntPtr HwndTopmost = new IntPtr(-1);
        private static readonly IntPtr HwndNotTopmost = new IntPtr(-2);
        private static bool _picking;
        private static DateTime _pickCooldownUntil = DateTime.MinValue;

        public static void PickObjects()
        {
            // The Rhino picker is modal. Key messages that were queued while
            // it ran can reach the canvas right after it closes and fire the
            // shortcut again, which used to stack duplicate parameters.
            if (_picking) return;
            if (DateTime.UtcNow < _pickCooldownUntil) return;
            _picking = true;
            try
            {
                PickObjectsCore();
            }
            finally
            {
                _picking = false;
                _pickCooldownUntil = DateTime.UtcNow.AddMilliseconds(600);
                DrainPendingKeyMessages();
            }
        }

        private static void PickObjectsCore()
        {
            var canvas = Instances.ActiveCanvas;
            var document = canvas?.Document;
            if (canvas?.Viewport == null || document == null) return;
            if (RhinoDoc.ActiveDoc == null)
            {
                Host.Toast("请先在 Rhino 中打开一个文档。");
                return;
            }

            var getter = new GetObject
            {
                SubObjectSelect = false,
                GeometryFilter = ObjectType.AnyObject,
                DeselectAllBeforePostSelect = false
            };
            getter.SetCommandPrompt("选择要拾取到 Grasshopper 的 Rhino 物件");
            getter.GetMultiple(1, 0);
            if (getter.CommandResult() != Rhino.Commands.Result.Success) return;

            var picked = new List<ObjRef>();
            var seen = new HashSet<Guid>();
            foreach (var reference in getter.Objects())
            {
                if (reference == null || reference.Object() == null) continue;
                if (!seen.Add(reference.ObjectId)) continue;
                picked.Add(reference);
            }
            if (picked.Count == 0)
            {
                Host.Toast("没有拾取到物件。");
                return;
            }

            PointF origin = VisibleCenter(canvas);
            origin = FindFreeSpot(document, origin);

            IGH_DocumentObject createdObject = CreateGeometryParam(picked, origin);
            if (createdObject == null)
                createdObject = CreateGuidParam(picked, origin);
            if (createdObject == null)
            {
                Host.Toast("没有创建拾取参数。");
                return;
            }

            try
            {
                document.UndoUtil.RecordAddObjectEvent(
                    "QuickShelf 拾取 Rhino 物件", createdObject);
                document.AddObject(createdObject, false, document.ObjectCount);
            }
            catch (Exception ex)
            {
                Host.Toast("插入拾取参数失败：" + ex.Message);
                return;
            }

            foreach (var obj in document.Objects)
            {
                if (obj?.Attributes != null)
                    obj.Attributes.Selected = ReferenceEquals(obj, createdObject);
            }
            try { document.NewSolution(false); } catch { }
            try
            {
                canvas.Invalidate();
                canvas.Refresh();
            }
            catch
            {
            }
            Host.Toast("已拾取 " + picked.Count + " 个 Rhino 物件到同一个参数中。");
        }

        private static void DrainPendingKeyMessages()
        {
            try
            {
                var message = new NativeMessage();
                for (int i = 0; i < 32; i++)
                {
                    if (!PeekMessage(ref message, IntPtr.Zero, WmKeyFirst,
                            WmKeyLast, PmRemove)) break;
                }
            }
            catch
            {
            }
        }

        private static IGH_DocumentObject CreateGeometryParam(
            IList<ObjRef> references, PointF location)
        {
            var goos = new List<IGH_GeometricGoo>();
            ObjRef first = null;
            foreach (var reference in references)
            {
                if (reference == null) continue;
                IGH_GeometricGoo goo = null;
                try { goo = GH_Convert.ObjRefToGeometry(reference); } catch { }
                if (goo == null)
                {
                    var geometry = reference.Object()?.Geometry;
                    if (geometry == null) continue;
                    try { goo = GH_Convert.ToGeometricGoo(geometry); } catch { }
                }
                if (goo == null) continue;
                goos.Add(goo);
                if (first == null) first = reference;
            }
            if (goos.Count == 0) return null;

            var param = new Param_Geometry
            {
                NickName = BuildNickname(first, goos.Count),
                Optional = true
            };
            try { param.CreateAttributes(); } catch { }
            if (param.Attributes == null) return null;
            foreach (var goo in goos)
            {
                if (!param.AddPersistentData(goo)) return null;
            }
            Place(param, location);
            return param;
        }

        private static IGH_DocumentObject CreateGuidParam(
            IList<ObjRef> references, PointF location)
        {
            var valid = references.Where(reference => reference != null).ToList();
            if (valid.Count == 0) return null;

            var param = new Param_Guid
            {
                NickName = BuildNickname(valid[0], valid.Count) + " ID",
                Optional = true
            };
            try { param.CreateAttributes(); } catch { }
            if (param.Attributes == null) return null;
            int added = 0;
            foreach (var reference in valid)
            {
                if (param.AddPersistentData(new GH_Guid(reference.ObjectId))) added++;
            }
            if (added == 0) return null;
            Place(param, location);
            return param;
        }

        private static string BuildNickname(ObjRef first, int count)
        {
            if (count == 1 && first != null)
            {
                var only = first.Object();
                string name = only?.Attributes?.Name;
                if (!string.IsNullOrWhiteSpace(name)) return name;
                return only?.Geometry?.GetType().Name ?? "Rhino 物件";
            }
            return "Rhino 物件 (" + count + ")";
        }

        private static void Place(IGH_DocumentObject obj, PointF location)
        {
            if (obj?.Attributes == null) return;
            var size = obj.Attributes.Bounds.Size;
            if (size.Width <= 0f) size.Width = 100f;
            if (size.Height <= 0f) size.Height = 24f;
            obj.Attributes.Pivot = new PointF(
                location.X - size.Width / 2f,
                location.Y - size.Height / 2f);
            try { obj.Attributes.ExpireLayout(); } catch { }
            try { obj.Attributes.PerformLayout(); } catch { }
        }

        /// <summary>
        /// Nudge the insertion point downwards until it no longer sits on top
        /// of an existing battery, so repeated picks never stack invisibly.
        /// </summary>
        private static PointF FindFreeSpot(GH_Document document, PointF center)
        {
            const float width = 120f;
            const float height = 30f;
            const float gap = 12f;
            if (document == null) return center;

            var occupied = new List<RectangleF>();
            try
            {
                foreach (var obj in document.Objects)
                {
                    var bounds = obj?.Attributes?.Bounds ?? RectangleF.Empty;
                    if (bounds.Width > 0f && bounds.Height > 0f)
                        occupied.Add(bounds);
                }
            }
            catch
            {
                return center;
            }

            var probe = new RectangleF(center.X - width / 2f,
                center.Y - height / 2f, width, height);
            for (int step = 0; step < 200; step++)
            {
                bool clash = false;
                foreach (var bounds in occupied)
                {
                    if (probe.IntersectsWith(bounds))
                    {
                        clash = true;
                        break;
                    }
                }
                if (!clash) return new PointF(probe.Left + width / 2f,
                    probe.Top + height / 2f);
                probe.Y = probe.Bottom + gap;
            }
            return center;
        }

        private static PointF VisibleCenter(GH_Canvas canvas)
        {
            try
            {
                return canvas.Viewport.UnprojectPoint(new PointF(
                    canvas.ClientSize.Width / 2f,
                    canvas.ClientSize.Height / 2f));
            }
            catch
            {
                return canvas.Viewport.MidPoint;
            }
        }

        public static void ShowRhinoViewport()
        {
            try
            {
                if (RhinoViewportPane.Open(Instances.ActiveCanvas))
                    return;
            }
            catch (Exception ex)
            {
                Host.Toast("打开 Rhino 视口失败，尝试切换到主窗口：" + ex.Message);
            }

            try
            {
                IntPtr handle = FindRhinoWindow();
                if (handle == IntPtr.Zero)
                {
                    Host.Toast("未找到 Rhino 主窗口。");
                    return;
                }
                handle = RootWindow(handle);

                var editor = Instances.DocumentEditor;
                if (editor != null)
                {
                    try
                    {
                        if (editor.TopMost) editor.TopMost = false;
                    }
                    catch
                    {
                    }
                }

                if (IsIconic(handle))
                    ShowWindowAsync(handle, SwRestore);

                // Rhino's own focus API handles the embedded Grasshopper
                // window better than a raw SetForegroundWindow call.
                try
                {
                    if (RhinoDoc.ActiveDoc != null)
                        RhinoApp.SetFocusToMainWindow(RhinoDoc.ActiveDoc);
                    else
                        RhinoApp.SetFocusToMainWindow();
                }
                catch
                {
                }

                bool activated = GetForegroundWindow() == handle;
                if (!activated)
                    activated = ActivateWindow(handle);
                if (!activated)
                {
                    try
                    {
                        if (RhinoDoc.ActiveDoc != null)
                            RhinoApp.SetFocusToMainWindow(RhinoDoc.ActiveDoc);
                        else
                            RhinoApp.SetFocusToMainWindow();
                        System.Threading.Thread.Sleep(60);
                    }
                    catch
                    {
                    }
                    activated = GetForegroundWindow() == RootWindow(handle);
                }

                Host.Toast(activated
                    ? "已切换到 Rhino 视口。"
                    : "已尝试打开 Rhino 视口，但系统未授予前台焦点。");
            }
            catch (Exception ex)
            {
                Host.Toast("打开 Rhino 视口失败：" + ex.Message);
            }
        }

        public static void ToggleRhinoViewport()
        {
            if (RhinoViewportPane.IsOpen)
            {
                RhinoViewportPane.CloseCurrent();
                return;
            }
            ShowRhinoViewport();
        }

        private static IntPtr FindRhinoWindow()
        {
            IntPtr main = RootWindow(RhinoApp.MainWindowHandle());
            if (IsUsableWindow(main)) return main;

            try
            {
                IntPtr processWindow = RootWindow(
                    Process.GetCurrentProcess().MainWindowHandle);
                if (IsUsableWindow(processWindow)) return processWindow;
            }
            catch
            {
            }

            IntPtr editorHandle = IntPtr.Zero;
            try
            {
                editorHandle = Instances.DocumentEditor?.Handle ?? IntPtr.Zero;
            }
            catch
            {
            }

            IntPtr best = IntPtr.Zero;
            int bestScore = -1;
            uint processId = (uint)Process.GetCurrentProcess().Id;
            EnumWindows((window, state) =>
            {
                if (window == editorHandle || !IsWindowVisible(window)) return true;
                GetWindowThreadProcessId(window, out uint owner);
                if (owner != processId) return true;

                string title = WindowText(window);
                string className = WindowClass(window);
                if (Contains(title, "Grasshopper") || Contains(className, "Grasshopper"))
                    return true;

                if (!GetWindowRect(window, out Rect rect)) return true;
                int width = rect.Right - rect.Left;
                int height = rect.Bottom - rect.Top;
                if (width <= 0 || height <= 0) return true;

                int score = width * height;
                if (Contains(title, "Rhino") || Contains(className, "Rhino"))
                    score += 100000000;
                if (score <= bestScore) return true;
                bestScore = score;
                best = window;
                return true;
            }, IntPtr.Zero);
            return RootWindow(best);
        }

        private static bool ActivateWindow(IntPtr window)
        {
            window = RootWindow(window);
            if (window == IntPtr.Zero) return false;
            IntPtr foreground = GetForegroundWindow();
            uint foregroundThread = foreground == IntPtr.Zero
                ? 0
                : GetWindowThreadProcessId(foreground, out _);
            uint targetThread = GetWindowThreadProcessId(window, out _);
            bool attached = false;

            try
            {
                if (foregroundThread != 0 && targetThread != 0 &&
                    foregroundThread != targetThread)
                {
                    attached = AttachThreadInput(foregroundThread, targetThread, true);
                }

                if (IsIconic(window))
                    ShowWindowAsync(window, SwRestore);
                else
                    ShowWindowAsync(window, SwShow);
                ShowWindow(window, SwRestore);
                BringWindowToTop(window);
                SetWindowPos(window, HwndTopmost, 0, 0, 0, 0,
                    SwpNoSize | SwpNoMove | SwpShowWindow);
                SetWindowPos(window, HwndNotTopmost, 0, 0, 0, 0,
                    SwpNoSize | SwpNoMove | SwpShowWindow);
                SetForegroundWindow(window);
                SetActiveWindow(window);
                SwitchToThisWindow(window, true);
            }
            finally
            {
                if (attached)
                    AttachThreadInput(foregroundThread, targetThread, false);
            }

            return GetForegroundWindow() == window;
        }

        private static bool IsUsableWindow(IntPtr window)
        {
            return window != IntPtr.Zero && IsWindow(window) && IsWindowVisible(window);
        }

        private static IntPtr RootWindow(IntPtr window)
        {
            if (window == IntPtr.Zero) return IntPtr.Zero;
            try
            {
                IntPtr root = GetAncestor(window, 2);
                return root == IntPtr.Zero ? window : root;
            }
            catch
            {
                return window;
            }
        }

        private static bool Contains(string text, string value)
        {
            return !string.IsNullOrEmpty(text) &&
                   text.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string WindowText(IntPtr window)
        {
            int length = GetWindowTextLength(window);
            if (length <= 0) return "";
            var text = new StringBuilder(length + 1);
            GetWindowText(window, text, text.Capacity);
            return text.ToString();
        }

        private static string WindowClass(IntPtr window)
        {
            var text = new StringBuilder(256);
            GetClassName(window, text, text.Capacity);
            return text.ToString();
        }

        private delegate bool EnumWindowsProc(IntPtr window, IntPtr state);

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeMessage
        {
            public IntPtr Hwnd;
            public uint Message;
            public IntPtr WParam;
            public IntPtr LParam;
            public uint Time;
            public int PointX;
            public int PointY;
        }

        [DllImport("user32.dll")]
        private static extern bool PeekMessage(ref NativeMessage message,
            IntPtr window, uint first, uint last, uint remove);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr state);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr window, uint flags);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out Rect rect);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr window, StringBuilder text, int count);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextLength(IntPtr window);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, StringBuilder name, int count);

        [DllImport("user32.dll")]
        private static extern bool ShowWindowAsync(IntPtr window, int command);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr window, int command);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool BringWindowToTop(IntPtr window);

        [DllImport("user32.dll")]
        private static extern IntPtr SetActiveWindow(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool SwitchToThisWindow(IntPtr window, bool altTab);

        [DllImport("user32.dll")]
        private static extern bool AttachThreadInput(uint attachTo, uint attachFrom,
            bool attach);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter,
            int x, int y, int width, int height, uint flags);
    }
}
