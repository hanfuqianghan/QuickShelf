using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace QuickShelf
{
    /// <summary>
    /// Raises tool windows with Win32 as well as WinForms. Form.Activate alone
    /// can silently fail when Rhino owns the foreground window, which left the
    /// library and properties windows behind the canvas after a port pick.
    /// </summary>
    internal static class WindowLayering
    {
        private static readonly IntPtr HwndTop = IntPtr.Zero;
        private static readonly IntPtr HwndTopMost = new IntPtr(-1);

        private const uint SwpNoSize = 0x0001;
        private const uint SwpNoMove = 0x0002;
        private const uint SwpNoActivate = 0x0010;
        private const uint SwpShowWindow = 0x0040;
        private const uint SwpNoOwnerZOrder = 0x0200;

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter,
            int x, int y, int width, int height, uint flags);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr window, int command);

        internal static void Show(Form form, bool activate = true)
        {
            if (form == null || form.IsDisposed) return;
            if (!form.Visible)
            {
                try { form.Show(); }
                catch
                {
                    if (form.IsDisposed) return;
                    try { form.Show(); } catch { return; }
                }
            }
            Raise(form, activate);
        }

        internal static void Raise(Form form, bool activate = true)
        {
            if (form == null || form.IsDisposed) return;

            try
            {
                if (!form.Visible) form.Show();
                if (form.WindowState == FormWindowState.Minimized)
                    form.WindowState = FormWindowState.Normal;
                form.BringToFront();
                if (activate) form.Activate();

                if (!form.IsHandleCreated) return;
                IntPtr insertAfter = form.TopMost ? HwndTopMost : HwndTop;
                SetWindowPos(form.Handle, insertAfter, 0, 0, 0, 0,
                    SwpNoMove | SwpNoSize | SwpNoActivate | SwpShowWindow |
                    SwpNoOwnerZOrder);
                if (activate)
                {
                    ShowWindow(form.Handle, 5); // SW_SHOW
                    SetForegroundWindow(form.Handle);
                }
            }
            catch
            {
            }
        }

        internal static void ReassertTopMost(Form form)
        {
            if (form == null || form.IsDisposed || !form.IsHandleCreated) return;
            try
            {
                SetWindowPos(form.Handle, HwndTopMost, 0, 0, 0, 0,
                    SwpNoMove | SwpNoSize | SwpNoActivate | SwpShowWindow |
                    SwpNoOwnerZOrder);
            }
            catch
            {
            }
        }
    }
}
