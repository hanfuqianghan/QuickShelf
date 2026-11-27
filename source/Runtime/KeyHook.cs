using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Grasshopper;
using Grasshopper.GUI;
using Grasshopper.GUI.Canvas;
using Rhino;
using Rhino.Display;

namespace QuickShelf
{
    /// <summary>
    /// Windows turns Alt+letter into WM_SYSKEYDOWN so the window menu can
    /// claim it as an accelerator. Rhino's menu bar eats those messages
    /// before the Grasshopper canvas ever sees a KeyDown, which made every
    /// Alt shortcut (Alt+W pick, Alt+1/2/3/4 wire styles, Alt+G icon cycle,
    /// Alt+Q copy, Alt+T tidy) dead. A thread-local WH_KEYBOARD hook sees the
    /// key before that translation and dispatches the command itself.
    /// </summary>
    internal static class KeyHook
    {
        private const int WH_KEYBOARD = 2;
        private const int HC_ACTION = 0;
        private const long WM_KEYUP_FLAG = 0xC0000000L;
        private const long WM_REPEAT_FLAG = 0x40000000L;

        private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, HookProc callback,
            IntPtr module, uint threadId);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hook);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hook, int code,
            IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        private static HookProc _callback;
        private static IntPtr _hook;
        private static bool _failed;

        internal static bool Installed => _hook != IntPtr.Zero;
        internal static string Error { get; private set; }

        internal static void Install()
        {
            if (_hook != IntPtr.Zero || _failed) return;
            try
            {
                _callback = OnKey;
                _hook = SetWindowsHookEx(WH_KEYBOARD, _callback, IntPtr.Zero,
                    GetCurrentThreadId());
                if (_hook == IntPtr.Zero)
                {
                    _failed = true;
                    Error = "SetWindowsHookEx failed: " +
                            Marshal.GetLastWin32Error();
                }
            }
            catch (Exception ex)
            {
                _failed = true;
                Error = ex.Message;
            }
        }

        internal static void Uninstall()
        {
            if (_hook == IntPtr.Zero) return;
            try { UnhookWindowsHookEx(_hook); } catch { }
            _hook = IntPtr.Zero;
            _callback = null;
        }

        private static IntPtr OnKey(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code != HC_ACTION) return CallNextHookEx(_hook, code, wParam, lParam);

            try
            {
                // Only handle the key-down half; the up event must pass
                // through so Grasshopper can finish its own interactions.
                if ((lParam.ToInt64() & WM_KEYUP_FLAG) != 0)
                    return CallNextHookEx(_hook, code, wParam, lParam);
                // Auto-repeat must not re-run a command: a single-letter
                // binding would otherwise fire dozens of times while held.
                if ((lParam.ToInt64() & WM_REPEAT_FLAG) != 0)
                    return CallNextHookEx(_hook, code, wParam, lParam);

                // The keystroke is meant for Rhino when the focused window is
                // the embedded viewport pane, the native Rhino view it hosts,
                // or any other Rhino viewport. Shortcuts typed there must not
                // fire commands on the Grasshopper canvas.
                if (FocusIsRhinoViewport())
                    return CallNextHookEx(_hook, code, wParam, lParam);

                var canvas = Instances.ActiveCanvas;
                if (canvas == null || canvas.IsDisposed) 
                    return CallNextHookEx(_hook, code, wParam, lParam);

                var key = (Keys)wParam.ToInt32();
                var state = key | Control.ModifierKeys;

                // The reveal shortcut must also work while the palette or the
                // library editor is open: those panels own the mouse and the
                // keyboard, so the CanvasIsActive / TextInputHasFocus checks
                // below would drop it, and the panel KeyPreview can never see
                // Alt+letter at all (Windows turns it into a menu accelerator
                // before the panel does). Only the hook can deliver that
                // toggle, so exactly this command is exempted for the time a
                // QuickShelf panel is on screen.
                bool panelScoped = PanelScopedDispatch(state);

                // A live drag or wire gesture owns the keyboard; Alt is also
                // Grasshopper's copy-drag modifier, so never steal it there.
                if (canvas.ActiveInteraction != null || Control.MouseButtons != MouseButtons.None)
                    return CallNextHookEx(_hook, code, wParam, lParam);

                if (!CanvasIsActive(canvas) && !panelScoped)
                    return CallNextHookEx(_hook, code, wParam, lParam);

                if (TextInputHasFocus() && !panelScoped)
                    return CallNextHookEx(_hook, code, wParam, lParam);

                // The Grasshopper editor enables KeyPreview and forwards every
                // bare A-Z / 0-9 key to Rhino's command line, so a shortcut
                // bound to a single letter would never reach the canvas. The
                // hook sees the key first, so it also dispatches modifier-free
                // bindings - but only when one is configured and the canvas
                // (not Rhino's command line) owns the keyboard.
                if ((state & (Keys.Control | Keys.Alt | Keys.Shift)) == Keys.None &&
                    !CanvasHasKeyboardFocus(canvas))
                    return CallNextHookEx(_hook, code, wParam, lParam);

                if (!ShortcutCatalog.TryMatch(state, out string command))
                    return CallNextHookEx(_hook, code, wParam, lParam);

                // The palette search toggle only exists while the mouse
                // hovers the open palette. Outside those bounds the binding
                // must neither fire nor eat the key, so the press keeps
                // travelling to whatever else wants it.
                if (command == ShortcutCatalog.TogglePaletteSearch &&
                    !PaletteForm.MouseOver)
                    return CallNextHookEx(_hook, code, wParam, lParam);

                // Run on the next message loop turn: the hook must return
                // quickly, and several commands open modal UI.
                canvas.BeginInvoke((Action)(() =>
                {
                    try
                    {
                        if (!canvas.IsDisposed) CanvasHook.Run(command, canvas);
                    }
                    catch
                    {
                    }
                }));
                return new IntPtr(1);
            }
            catch
            {
                return CallNextHookEx(_hook, code, wParam, lParam);
            }
        }

        /// <summary>
        /// True when the pressed key belongs to a command that must also
        /// work while a QuickShelf panel owns the mouse and keyboard. The
        /// hook exempts these commands from its canvas-focus guards:
        /// - reveal hidden sections: works whenever the live palette or the
        ///   library editor is open (the panels cannot receive Alt+letter).
        /// - toggle search box: works only while the mouse actually hovers
        ///   the live palette, so the binding never steals typing elsewhere.
        /// </summary>
        internal static bool PanelScopedDispatch(Keys state)
        {
            if (!ShortcutCatalog.TryMatch(state, out string command))
                return false;
            if (command == ShortcutCatalog.TogglePaletteSearch)
                return PaletteForm.IsOpen && PaletteForm.MouseOver;
            return false;
        }

        private static bool CanvasIsActive(GH_Canvas canvas)
        {
            try
            {
                var editor = Instances.DocumentEditor;
                if (editor == null || editor.IsDisposed) return false;
                if (!canvas.ClientRectangle.Contains(canvas.PointToClient(Cursor.Position)))
                    return false;
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// True when the Grasshopper canvas itself owns the keyboard. A bare
        /// letter binding must not swallow typing meant for Rhino's command
        /// line or for any other text field in the application.
        /// </summary>
        private static bool CanvasHasKeyboardFocus(GH_Canvas canvas)
        {
            try
            {
                var focused = Control.FromHandle(GetFocus());
                if (focused == null) return false;
                if (focused is TextBoxBase || focused is ComboBox) return false;
                for (var control = focused; control != null; control = control.Parent)
                {
                    if (ReferenceEquals(control, canvas)) return true;
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        private static bool TextInputHasFocus()
        {
            try
            {
                var focused = Control.FromHandle(GetFocus());
                if (focused is TextBoxBase) return true;
                for (var parent = focused; parent != null; parent = parent.Parent)
                {
                    if (parent is ToolStrip) return false;
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// True when the window with the keyboard focus is a Rhino viewport:
        /// the QuickShelf viewport pane / its native host control (found by
        /// walking the WinForms parent chain), or a native Rhino view window
        /// tracked by the active document. Typing shortcuts there must stay
        /// in Rhino and never dispatch a QuickShelf command on the canvas.
        /// </summary>
        internal static bool FocusIsRhinoViewport()
        {
            try
            {
                IntPtr focus = GetFocus();
                if (focus == IntPtr.Zero) return false;

                RhinoDoc document = RhinoDoc.ActiveDoc;
                for (IntPtr walk = focus; walk != IntPtr.Zero; walk = GetParent(walk))
                {
                    Control control = Control.FromHandle(walk);
                    if (control is RhinoViewportPane || control is NativeRhinoViewHost)
                        return true;
                    if (document != null)
                    {
                        foreach (RhinoView view in document.Views)
                        {
                            if (view != null && view.Handle != IntPtr.Zero &&
                                view.Handle == walk)
                                return true;
                        }
                    }
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetFocus();

        [DllImport("user32.dll")]
        private static extern IntPtr GetParent(IntPtr window);
    }
}
