using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Grasshopper;
using Grasshopper.Kernel;

namespace QuickShelf
{
    public sealed class CaptureForm : Form
    {
        private static CaptureForm _open;

        private IList<IGH_DocumentObject> _selection;
        private readonly TextBox _name;
        private readonly ComboBox _section;
        private readonly TextBox _notes;
        private readonly CheckBox _keepSettings;
        private readonly FavouriteIconsPanel _icons;
        private Action<ShelfItem> _saved;
        private bool _committed;
        private ShelfItem _item;

        public string ItemName => _name.Text.Trim();
        public string Section => string.IsNullOrWhiteSpace(_section.Text)
            ? "Favourites"
            : _section.Text.Trim();
        public string Notes => _notes.Text.Trim();
        public bool KeepSettings => _keepSettings.Checked;

        /// <summary>
        /// Shows the save window modelessly. It has to be modeless: the
        /// preferred-port cards arm a canvas port pick, and a modal window
        /// would swallow every click that should reach the Grasshopper canvas
        /// (and could never be brought back to click 保存 afterwards).
        /// </summary>
        public static void ShowFor(IList<IGH_DocumentObject> selection,
            IWin32Window owner, bool preferGroup, Action<ShelfItem> saved,
            string suggestedSection = null)
        {
            if (selection == null) return;

            if (_open != null && !_open.IsDisposed)
            {
                CanvasHook.CancelPortPick();
                _open._selection = selection;
                _open._saved = saved;
                WindowLayering.Show(_open);
                return;
            }

            var form = new CaptureForm(selection, preferGroup, suggestedSection)
            {
                _saved = saved
            };
            _open = form;
            form.FormClosed += (s, e) =>
            {
                if (_open == form) _open = null;
            };

            // Both the library and this save window must stay siblings.
            // Making one the owner of the other forces the owner permanently
            // behind it, so the library title bar could never be clicked
            // after a port pick.
            IWin32Window actualOwner = owner ?? Instances.DocumentEditor;
            if (actualOwner != null && ReferenceEquals(actualOwner, form))
                actualOwner = null;
            try
            {
                if (actualOwner != null) form.Show(actualOwner);
                else form.Show();
            }
            catch
            {
                if (form.IsDisposed) throw;
                form.Show();
            }
            WindowLayering.Raise(form);
        }

        public CaptureForm(IList<IGH_DocumentObject> selection,
            bool preferGroup = false, string suggestedSection = null)
        {
            _selection = selection;
            var library = LibraryStore.Library;
            var parts = new List<IGH_DocumentObject>();
            try { parts = Recipe.ExpandSelection(selection); } catch { }

            string defaultName = "Favourite";
            if (preferGroup)
                defaultName = "Group";
            else if (selection.Count == 1 && selection[0] != null)
                defaultName = selection[0].Name;
            else if (selection.Count > 1)
                defaultName = "Group";

            Text = preferGroup ? "保存为收藏组" : "保存为收藏";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            // Keep the save window a sibling of the library and palette.
            // Neither window is permanently topmost, so their own modal
            // dialogs, menus and drop-downs can always appear above them,
            // while WindowLayering still brings either window to the front
            // when it is opened or restored after a canvas pick.
            TopMost = false;
            ClientSize = new Size(560, 648);
            BackColor = Brand.Paper;
            Font = new Font("Segoe UI", 9.75f);
            AutoScaleMode = AutoScaleMode.Dpi;

            var title = new Label
            {
                Text = preferGroup || parts.Count > 1
                    ? "保存这个收藏组"
                    : "保存这个组件",
                Font = new Font("Segoe UI Semibold", 13f),
                ForeColor = Brand.Ink,
                AutoSize = true,
                Location = new Point(20, 14)
            };
            Controls.Add(title);

            var subtitle = new Label
            {
                Text = "保存设置、参数名称与内部数据，以及组内连线；可替换面板图标与首选端口。",
                ForeColor = Brand.Grey,
                AutoSize = true,
                Location = new Point(22, 44)
            };
            Controls.Add(subtitle);

            Controls.Add(LabelAt("名称", 22, 74));
            _name = Input(22, 94, 516, defaultName);
            Controls.Add(_name);

            Controls.Add(LabelAt("分区", 22, 130));
            _section = new ComboBox
            {
                Location = new Point(22, 150),
                Width = 516,
                DropDownStyle = ComboBoxStyle.DropDown,
                Font = Font,
                BackColor = Color.White
            };
            foreach (var s in library.Sections) _section.Items.Add(s);
            _section.Text = !string.IsNullOrEmpty(suggestedSection) &&
                            library.Sections.Contains(suggestedSection)
                ? suggestedSection
                : (preferGroup || parts.Count > 1) &&
                  library.Sections.Contains("Groups")
                ? "Groups"
                : (library.Sections.Count > 0 ? library.Sections[0] : "Favourites");
            Controls.Add(_section);

            Controls.Add(LabelAt("备注 / 搜索", 22, 186));
            _notes = new TextBox
            {
                Location = new Point(22, 206),
                Width = 516,
                Height = 46,
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Font,
                BackColor = Color.White
            };
            Controls.Add(_notes);

            _keepSettings = new CheckBox
            {
                Text = "保留组件设置（配方）",
                Location = new Point(22, 258),
                AutoSize = true,
                Checked = true,
                ForeColor = Brand.Ink
            };
            Controls.Add(_keepSettings);

            var seed = new ShelfItem();
            try
            {
                if (parts.Count > 0)
                    seed.Icon = StarterLibrary.EncodeIcon(parts[0].Icon_24x24);
            }
            catch
            {
            }
            _icons = new FavouriteIconsPanel(parts, seed, 516)
            {
                Location = new Point(20, 288)
            };
            Controls.Add(_icons);

            var ok = ButtonAt("保存", 356, 604);
            ok.Click += (s, e) => SaveNow();
            Controls.Add(ok);

            var cancel = ButtonAt("取消", 444, 604);
            cancel.Click += (s, e) => Close();
            Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;
        }

        private void SaveNow()
        {
            if (string.IsNullOrWhiteSpace(_name.Text))
            {
                MessageBox.Show(this, "请填写名称。", "QuickShelf");
                return;
            }

            var item = Recipe.Capture(ItemName, Section, _selection,
                KeepSettings);
            if (item == null || item.Objects.Count == 0)
            {
                Host.Toast("所选内容不包含可保存的组件。");
                return;
            }

            ApplyTo(item);
            _item = item;
            _committed = true;
            Close();
        }

        public void ApplyTo(ShelfItem item)
        {
            if (item == null) return;
            item.Notes = Notes ?? "";
            _icons?.ApplyTo(item);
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

        private static Label LabelAt(string text, int x, int y)
        {
            return new Label
            {
                Text = text,
                Location = new Point(x, y),
                AutoSize = true,
                ForeColor = Brand.Grey
            };
        }

        private TextBox Input(int x, int y, int width, string value)
        {
            return new TextBox
            {
                Location = new Point(x, y),
                Width = width,
                Text = value,
                Font = Font,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Color.White
            };
        }

        private Button ButtonAt(string text, int x, int y)
        {
            return new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(78, 30),
                FlatStyle = FlatStyle.System,
                Font = Font
            };
        }
    }
}
