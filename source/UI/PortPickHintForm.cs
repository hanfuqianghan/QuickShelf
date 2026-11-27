using System;
using System.Drawing;
using System.Windows.Forms;
using Grasshopper;
using Grasshopper.GUI.Canvas;

namespace QuickShelf
{
    /// <summary>
    /// Narrow always-on-top strip shown while a preferred port is picked on
    /// the canvas. The properties and library windows hide during the pick,
    /// so this strip is the guaranteed way back: it stays above other
    /// windows, cancels on click, on Esc (handled by the canvas) and after a
    /// timeout if no click ever arrives.
    /// </summary>
    internal sealed class PortPickHintForm : Form
    {
        private static PortPickHintForm _open;
        private readonly Timer _timeout;
        private readonly Label _message;
        private readonly Label _badge;

        private PortPickHintForm(string text)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Brand.Ink;
            ClientSize = new Size(560, 60);
            Font = new Font("Segoe UI", 10f);
            DoubleBuffered = true;

            _badge = new Label
            {
                Text = "⌖",
                ForeColor = Color.White,
                BackColor = Brand.Grey,
                AutoSize = false,
                Location = new Point(12, 12),
                Size = new Size(36, 36),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI Semibold", 16f)
            };
            Controls.Add(_badge);

            _message = new Label
            {
                Text = text,
                ForeColor = Color.White,
                AutoSize = false,
                Location = new Point(58, 8),
                Size = new Size(386, 44),
                TextAlign = ContentAlignment.MiddleLeft
            };
            Controls.Add(_message);

            var cancel = new Button
            {
                Text = "取消 (Esc)",
                Location = new Point(456, 14),
                Size = new Size(92, 32),
                FlatStyle = FlatStyle.Flat,
                BackColor = Brand.Coral,
                ForeColor = Color.White,
                UseVisualStyleBackColor = false,
                TextAlign = ContentAlignment.MiddleCenter
            };
            cancel.FlatAppearance.BorderSize = 0;
            cancel.Click += (s, e) => CanvasHook.CancelPortPick();
            Controls.Add(cancel);

            _timeout = new Timer { Interval = 120000 };
            _timeout.Tick += (s, e) => CanvasHook.CancelPortPick();
        }

        internal string StatusText => _message.Text;

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                parameters.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
                return parameters;
            }
        }

        internal static void ShowHint(string text)
        {
            CloseHint();
            var form = new PortPickHintForm(text ?? "在画布上单击端口（Esc 取消）");
            _open = form;
            form.FormClosed += (s, e) =>
            {
                if (_open == form) _open = null;
            };
            form.Place();
            try
            {
                var editor = Instances.DocumentEditor;
                try
                {
                    if (editor != null && !editor.IsDisposed && editor.Visible)
                        form.Show(editor);
                    else form.Show();
                }
                catch
                {
                    if (form.IsDisposed) throw;
                    form.Show();
                }
                WindowLayering.Raise(form, false);
                WindowLayering.ReassertTopMost(form);
                form._timeout.Start();
            }
            catch
            {
                if (_open == form) _open = null;
                try { form.Dispose(); } catch { }
            }
        }

        internal static void CloseHint()
        {
            var form = _open;
            if (form == null) return;
            _open = null;
            try { form._timeout.Stop(); } catch { }
            try { form.Close(); } catch { }
            try { form.Dispose(); } catch { }
        }

        internal static void SetStatus(string text, bool warning = false)
        {
            var form = _open;
            if (form == null || form.IsDisposed) return;
            try
            {
                form._message.Text = string.IsNullOrWhiteSpace(text)
                    ? "请在画布上单击端口（Esc 取消）"
                    : text;
                form._badge.Text = warning ? "!" : "⌖";
                form._badge.BackColor = warning ? Brand.Coral : Brand.Grey;
                form._badge.ForeColor = Color.White;
                form.Invalidate(true);
                WindowLayering.Raise(form, false);
                WindowLayering.ReassertTopMost(form);
            }
            catch
            {
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { _timeout?.Stop(); } catch { }
                try { _timeout?.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }

        private void Place()
        {
            var screen = Screen.PrimaryScreen;
            Rectangle area = screen == null ? Rectangle.Empty
                : screen.WorkingArea;
            try
            {
                GH_Canvas canvas = Instances.ActiveCanvas;
                if (canvas != null && !canvas.IsDisposed && canvas.IsHandleCreated &&
                    canvas.Width > 0 && canvas.Height > 0)
                {
                    Point origin = canvas.PointToScreen(Point.Empty);
                    Rectangle bounds = new Rectangle(origin, canvas.Size);
                    area = bounds;
                }
            }
            catch
            {
            }
            if (area.Width <= 0 || area.Height <= 0) return;
            Location = new Point(
                area.Left + Math.Max(0, (area.Width - Width) / 2),
                area.Top + 10);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Brand.Coral, 2f))
                e.Graphics.DrawRectangle(pen, 1, 1,
                    Math.Max(0, Width - 3), Math.Max(0, Height - 3));
        }
    }
}
