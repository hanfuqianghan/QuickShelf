using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Grasshopper;

namespace QuickShelf
{
    internal sealed class ItemPropertiesForm : Form
    {
        private static ItemPropertiesForm _open;

        private readonly ShelfItem _item;
        private readonly TextBox _name;
        private readonly ComboBox _section;
        private readonly TextBox _notes;
        private readonly ShelfItem _iconValues = new ShelfItem();
        private readonly PictureBox _preview;
        private readonly FavouriteIconsPanel _icons;
        private Action<ShelfItem> _saved;
        private bool _committed;

        internal static bool IsOpen =>
            _open != null && !_open.IsDisposed;

        /// <summary>
        /// Shows the properties window modelessly. It has to be modeless: the
        /// preferred-port cards arm a canvas port pick, and a modal window
        /// would swallow every click that should reach the Grasshopper canvas.
        /// </summary>
        public static void ShowFor(ShelfItem item, ShelfLibrary library,
            Action<ShelfItem> saved = null)
        {
            if (item == null) return;

            if (_open != null && !_open.IsDisposed)
            {
                if (ReferenceEquals(_open._item, item))
                {
                    CanvasHook.CancelPortPick();
                    _open._saved = saved ?? _open._saved;
                    WindowLayering.Show(_open);
                    return;
                }
                _open.Close();
            }

            var form = new ItemPropertiesForm(item, library) { _saved = saved };
            _open = form;
            form.FormClosed += (s, e) =>
            {
                if (_open == form) _open = null;
            };

            // Both the library and this form must stay siblings. Making one the
            // owner of the other forces the owner permanently behind it, so the
            // library title bar could never be clicked after a port pick.
            IWin32Window owner = Instances.DocumentEditor;
            if (owner != null && ReferenceEquals(owner, form)) owner = null;
            try
            {
                if (owner != null) form.Show(owner);
                else form.Show();
            }
            catch
            {
                if (form.IsDisposed) throw;
                form.Show();
            }
            WindowLayering.Raise(form);
        }

        /// <summary>
        /// Closes the window without saving. Called when the library draft it
        /// points into is replaced, so it can never edit a stale copy.
        /// </summary>
        public static void CloseCurrent()
        {
            if (_open == null || _open.IsDisposed) return;
            try { _open.Close(); } catch { }
            _open = null;
        }

        public ItemPropertiesForm(ShelfItem item, ShelfLibrary library)
        {
            _item = item;
            _iconValues.CopyCustomizationFrom(item);
            _iconValues.Icon = item.Icon;
            _iconValues.Objects = item.Objects;

            Text = "收藏属性";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            // Keep the properties window as a sibling of the library. Neither
            // window is permanently topmost, so their own modal dialogs,
            // menus and drop-downs can always appear above them, while
            // WindowLayering still brings either window to the front when it
            // is opened or restored after a canvas pick.
            TopMost = false;
            ClientSize = new Size(600, 620);
            BackColor = Brand.Paper;
            Font = new Font("Segoe UI", 9.75f);
            AutoScaleMode = AutoScaleMode.Dpi;

            Controls.Add(new Label
            {
                Text = item.IsGroup ? "组件组属性" : "收藏属性",
                Font = new Font("Segoe UI Semibold", 13f),
                ForeColor = Brand.Ink,
                AutoSize = true,
                Location = new Point(20, 14)
            });

            var icon = IconFor(item);
            _preview = new PictureBox
            {
                Location = new Point(382, 12),
                Size = new Size(48, 48),
                SizeMode = PictureBoxSizeMode.Zoom,
                Image = icon,
                BackColor = Color.White
            };
            Controls.Add(_preview);

            Controls.Add(LabelAt("名称", 20, 58));
            _name = new TextBox
            {
                Location = new Point(20, 78),
                Width = 550,
                Text = item.Name ?? "",
                Font = Font,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Color.White
            };
            Controls.Add(_name);

            Controls.Add(LabelAt("分区", 20, 114));
            _section = new ComboBox
            {
                Location = new Point(20, 134),
                Width = 550,
                DropDownStyle = ComboBoxStyle.DropDown,
                Font = Font,
                BackColor = Color.White,
                Text = item.Section ?? ""
            };
            foreach (var section in library.Sections) _section.Items.Add(section);
            Controls.Add(_section);

            Controls.Add(LabelAt("备注", 20, 170));
            _notes = new TextBox
            {
                Location = new Point(20, 190),
                Width = 550,
                Height = 58,
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                Text = item.Notes ?? "",
                Font = Font,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Color.White
            };
            Controls.Add(_notes);

            _icons = new FavouriteIconsPanel(
                FavouriteIconsPanel.PartsFromItem(item), _iconValues, 560)
            {
                Location = new Point(20, 256)
            };
            Controls.Add(_icons);

            var details = new Label
            {
                Text = $"{item.KindLabel} · {item.Objects?.Count ?? 0} 个对象 · " +
                       $"{item.Wires?.Count ?? 0} 条内部连线",
                ForeColor = Brand.Grey,
                AutoSize = true,
                Location = new Point(20, 552)
            };
            Controls.Add(details);

            var ok = new Button
            {
                Text = "确定",
                Location = new Point(406, 576),
                Size = new Size(78, 30),
                FlatStyle = FlatStyle.System
            };
            ok.Click += (s, e) => SaveAndClose();
            Controls.Add(ok);

            var cancel = new Button
            {
                Text = "取消",
                Location = new Point(492, 576),
                Size = new Size(78, 30),
                FlatStyle = FlatStyle.System
            };
            cancel.Click += (s, e) => Close();
            Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;
        }

        private void SaveAndClose()
        {
            string name = _name.Text.Trim();
            if (string.IsNullOrEmpty(name))
            {
                MessageBox.Show(this, "名称不能为空。", "QuickShelf");
                return;
            }

            _item.Name = name;
            _item.Section = string.IsNullOrWhiteSpace(_section.Text)
                ? "Favourites"
                : _section.Text.Trim();
            _item.Notes = _notes.Text.Trim();
            _icons?.ApplyTo(_iconValues);
            _item.CopyCustomizationFrom(_iconValues);
            _committed = true;
            Close();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { CanvasHook.CancelPortPick(); } catch { }
            if (_open == this) _open = null;
            if (_committed)
            {
                try { _saved?.Invoke(_item); } catch { }
            }
            base.OnFormClosed(e);
        }

        private static Bitmap IconFor(ShelfItem item)
        {
            Bitmap bitmap = StarterLibrary.ResolveIcon(item);
            return bitmap ?? Brand.PlaceholderIcon(40);
        }

        private static Label LabelAt(string text, int x, int y)
        {
            return new Label
            {
                Text = text,
                ForeColor = Brand.Grey,
                AutoSize = true,
                Location = new Point(x, y)
            };
        }
    }
}
