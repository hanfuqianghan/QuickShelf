using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Grasshopper;
using Grasshopper.Kernel;

namespace QuickShelf
{
    internal sealed class ComponentPickerForm : Form
    {
        private readonly TextBox _search;
        private readonly ListView _list;
        private readonly ImageList _icons;
        private readonly Button _ok;

        public IReadOnlyList<IGH_ObjectProxy> SelectedProxies =>
            _list.Items.Cast<ListViewItem>()
                .Where(row => row.Selected)
                .Select(row => row.Tag as IGH_ObjectProxy)
                .Where(proxy => proxy != null)
                .ToList();

        public IGH_ObjectProxy SelectedProxy =>
            SelectedProxies.FirstOrDefault();

        public ComponentPickerForm()
        {
            Text = "添加电池";
            FormBorderStyle = FormBorderStyle.SizableToolWindow;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(720, 540);
            MinimumSize = new Size(560, 380);
            BackColor = Brand.Paper;
            Font = new Font("Segoe UI", 9.75f);
            AutoScaleMode = AutoScaleMode.Dpi;
            ShowInTaskbar = false;

            Controls.Add(new Label
            {
                Text = "从 Grasshopper 库中添加电池",
                Font = new Font("Segoe UI Semibold", 12f),
                ForeColor = Brand.Ink,
                AutoSize = true,
                Location = new Point(18, 14)
            });
            Controls.Add(new Label
            {
                Text = "按住 Ctrl 或 Shift 可一次添加多个电池。",
                ForeColor = Brand.Grey,
                AutoSize = true,
                Location = new Point(20, 42)
            });

            _search = new TextBox
            {
                Location = new Point(18, 70),
                Width = 684,
                Font = new Font("Segoe UI", 10.5f),
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Color.White,
                Anchor = AnchorStyles.Top | AnchorStyles.Left |
                         AnchorStyles.Right
            };
            _search.TextChanged += (s, e) => Populate();
            Controls.Add(_search);

            _icons = new ImageList
            {
                ColorDepth = ColorDepth.Depth32Bit,
                ImageSize = new Size(24, 24),
                TransparentColor = Color.Transparent
            };

            _list = new ListView
            {
                Location = new Point(18, 104),
                Size = new Size(684, 362),
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = true,
                HideSelection = false,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Color.White,
                Font = Font,
                SmallImageList = _icons,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom |
                         AnchorStyles.Left | AnchorStyles.Right
            };
            _list.Columns.Add("名称", 260);
            _list.Columns.Add("分类", 180);
            _list.Columns.Add("子分类", 224);
            _list.DoubleClick += (s, e) => Accept();
            _list.SelectedIndexChanged += (s, e) => UpdateSelection();
            Controls.Add(_list);

            var cancel = new Button
            {
                Text = "取消",
                DialogResult = DialogResult.Cancel,
                Location = new Point(618, 486),
                Size = new Size(84, 30),
                FlatStyle = FlatStyle.System,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right
            };
            Controls.Add(cancel);

            _ok = new Button
            {
                Text = "添加所选",
                Location = new Point(502, 486),
                Size = new Size(108, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = Brand.Coral,
                ForeColor = Color.White,
                UseVisualStyleBackColor = false,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right
            };
            _ok.FlatAppearance.BorderSize = 0;
            _ok.Click += (s, e) => Accept();
            Controls.Add(_ok);

            AcceptButton = _ok;
            CancelButton = cancel;
            Populate();
        }

        private void Populate()
        {
            string query = _search.Text.Trim();
            IEnumerable<IGH_ObjectProxy> proxies;
            try
            {
                proxies = Instances.ComponentServer.ObjectProxies
                    .Where(p => p != null && p.Type != null && !p.Obsolete && p.Desc != null)
                    .Where(p => string.IsNullOrEmpty(query) ||
                                Contains(p.Desc.Name, query) ||
                                Contains(p.Desc.Category, query) ||
                                Contains(p.Desc.SubCategory, query))
                    .OrderBy(p => p.Desc.Category)
                    .ThenBy(p => p.Desc.Name)
                    .Take(600);
            }
            catch
            {
                proxies = Enumerable.Empty<IGH_ObjectProxy>();
            }

            _list.BeginUpdate();
            _icons.Images.Clear();
            int fallbackIcon = AddIcon(null);
            _list.Items.Clear();
            foreach (var proxy in proxies)
            {
                int imageIndex = fallbackIcon;
                try
                {
                    if (proxy.Icon != null)
                        imageIndex = AddIcon(proxy.Icon);
                }
                catch
                {
                }

                var row = new ListViewItem(proxy.Desc.Name ?? "", imageIndex);
                row.SubItems.Add(proxy.Desc.Category ?? "");
                row.SubItems.Add(proxy.Desc.SubCategory ?? "");
                row.Tag = proxy;
                _list.Items.Add(row);
            }
            _list.EndUpdate();
            if (_list.Items.Count > 0)
            {
                _list.Items[0].Selected = true;
                _list.Items[0].Focused = true;
            }
            UpdateSelection();
        }

        private int AddIcon(Bitmap source)
        {
            Bitmap bitmap = source == null
                ? Brand.PlaceholderIcon(24)
                : new Bitmap(source);
            _icons.Images.Add(bitmap);
            return _icons.Images.Count - 1;
        }

        private static bool Contains(string text, string query)
        {
            return !string.IsNullOrEmpty(text) &&
                   text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void Accept()
        {
            if (SelectedProxies.Count == 0)
            {
                MessageBox.Show(this, "请至少选择一个电池。", "QuickShelf");
                return;
            }
            DialogResult = DialogResult.OK;
            Close();
        }

        private void UpdateSelection()
        {
            if (_ok == null || _ok.IsDisposed) return;
            int count = SelectedProxies.Count;
            _ok.Text = count > 1 ? $"添加 {count} 个" : "添加所选";
            _ok.Enabled = count > 0;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _icons?.Dispose();
            base.Dispose(disposing);
        }
    }
}
