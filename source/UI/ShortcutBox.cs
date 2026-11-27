using System;
using System.Drawing;
using System.Windows.Forms;

namespace QuickShelf
{
    /// <summary>
    /// Read-only text box that turns a key press into a normalised shortcut
    /// binding. Delete clears it, two fast Shift presses become the palette
    /// gesture, and any other key is formatted by ShortcutCatalog.
    /// </summary>
    internal sealed class ShortcutBox : TextBox
    {
        private DateTime _lastShift = DateTime.MinValue;

        public string Binding { get; private set; }

        public event EventHandler BindingChanged;

        public ShortcutBox(string binding)
        {
            ReadOnly = true;
            BorderStyle = BorderStyle.FixedSingle;
            BackColor = Color.White;
            TextAlign = HorizontalAlignment.Center;
            ShortcutsEnabled = false;
            SetBinding(binding);
        }

        public void SetBinding(string binding)
        {
            Binding = ShortcutCatalog.Normalize(binding);
            Text = string.IsNullOrEmpty(Binding)
                ? "（未设置）"
                : Binding == "Shift+Shift"
                    ? "Shift Shift"
                    : Binding;
            BindingChanged?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Tab)
            {
                base.OnKeyDown(e);
                return;
            }

            if (e.KeyCode == Keys.Back || e.KeyCode == Keys.Delete)
            {
                SetBinding("");
            }
            else if (e.KeyCode == Keys.ShiftKey && !e.Control && !e.Alt)
            {
                var now = DateTime.UtcNow;
                if ((now - _lastShift).TotalMilliseconds < 450)
                {
                    SetBinding("Shift+Shift");
                    _lastShift = DateTime.MinValue;
                }
                else
                {
                    _lastShift = now;
                }
            }
            else
            {
                string value = ShortcutCatalog.Format(e.KeyData);
                if (!string.IsNullOrEmpty(value)) SetBinding(value);
            }

            e.Handled = true;
            e.SuppressKeyPress = true;
        }
    }
}
