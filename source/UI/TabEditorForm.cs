using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace QuickShelf
{
    /// <summary>
    /// Right-click editor for a palette section tab. It lists the favourites
    /// in that section so the user can reorder or remove them, mirroring the
    /// per-tab editor in QuickConnection.
    /// </summary>
    internal sealed class TabEditorForm : Form
    {
        private readonly ListBox _list;
        private readonly TextBox _name;
        private readonly Button _up;
        private readonly Button _down;
        private readonly Button _remove;
        private bool _dirty;

        public bool Dirty => _dirty;

        public TabEditorForm(string section, System.Collections.Generic.List<ShelfItem> items)
        {
            Text = "编辑页签 · " + section;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            Size = new Size(420, 420);
            FormBorderStyle = FormBorderStyle.Sizable;
            BackColor = Brand.Paper;
            Font = new Font("Segoe UI", 9.75f);

            var nameRow = new Panel { Dock = DockStyle.Top, Height = 42, BackColor = Brand.Paper };
            nameRow.Controls.Add(new Label
            {
                Text = "分区名称",
                Location = new Point(12, 12),
                AutoSize = true,
                ForeColor = Brand.Grey
            });
            _name = new TextBox
            {
                Text = section,
                Location = new Point(86, 8),
                Size = new Size(300, 24),
                BorderStyle = BorderStyle.FixedSingle
            };
            nameRow.Controls.Add(_name);

            _list = new ListBox
            {
                Dock = DockStyle.Fill,
                IntegralHeight = false,
                Font = Font
            };
            foreach (var item in items) _list.Items.Add(item);
            _list.DisplayMember = "Name";

            var buttons = new Panel { Dock = DockStyle.Bottom, Height = 44, BackColor = Brand.Paper };
            _up = MakeButton("上移", 12);
            _down = MakeButton("下移", 94);
            _remove = MakeButton("移除", 176);
            var save = MakeButton("保存", 220);
            var cancel = MakeButton("取消", 300);
            _up.Click += (s, e) => MoveItem(-1);
            _down.Click += (s, e) => MoveItem(1);
            _remove.Click += (s, e) =>
            {
                int index = _list.SelectedIndex;
                if (index < 0) return;
                _list.Items.RemoveAt(index);
                _dirty = true;
            };
            save.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            buttons.Controls.AddRange(new Control[] { _up, _down, _remove, save, cancel });

            Controls.Add(_list);
            Controls.Add(nameRow);
            Controls.Add(buttons);
            Shown += (s, e) => { TopMost = false; TopMost = true; };
        }

        private Button MakeButton(string text, int x)
        {
            return new Button
            {
                Text = text,
                Location = new Point(x, 9),
                Size = new Size(74, 26),
                FlatStyle = FlatStyle.Flat
            };
        }

        private void MoveItem(int delta)
        {
            int index = _list.SelectedIndex;
            int target = index + delta;
            if (index < 0 || target < 0 || target >= _list.Items.Count) return;
            var item = _list.Items[index];
            _list.Items.RemoveAt(index);
            _list.Items.Insert(target, item);
            _list.SelectedIndex = target;
            _dirty = true;
        }

        public System.Collections.Generic.List<ShelfItem> Result =>
            _list.Items.Cast<ShelfItem>().ToList();

        public string SectionName => _name.Text.Trim();
    }
}
