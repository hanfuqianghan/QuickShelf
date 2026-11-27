using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Grasshopper;
using Grasshopper.GUI.Canvas;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Special;

namespace QuickShelf
{
    internal sealed class QuickFindForm : Form
    {
        private readonly List<FindItem> _items;
        private readonly TextBox _search;
        private readonly ListBox _list;
        private readonly Label _count;
        private readonly Font _titleFont = new Font("Segoe UI Semibold", 9.75f);
        private readonly Font _detailFont = new Font("Segoe UI", 8.25f);
        private bool _loading;

        private QuickFindForm(IEnumerable<FindItem> items)
        {
            _items = items?.ToList() ?? new List<FindItem>();

            Text = "快速定位";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(580, 470);
            BackColor = Brand.Paper;
            Font = new Font("Segoe UI", 9.75f);
            AutoScaleMode = AutoScaleMode.Dpi;
            KeyPreview = true;

            Controls.Add(new Label
            {
                Text = "快速定位",
                Location = new Point(18, 12),
                AutoSize = true,
                ForeColor = Brand.Ink,
                Font = new Font("Segoe UI Semibold", 14f)
            });
            Controls.Add(new Label
            {
                Text = "搜索组件、输入/输出端口、参数或组；Enter 选中并居中。",
                Location = new Point(18, 42),
                AutoSize = true,
                ForeColor = Brand.Grey,
                Font = new Font("Segoe UI", 8.5f)
            });

            _search = new TextBox
            {
                Location = new Point(18, 66),
                Width = 544,
                Font = new Font("Segoe UI", 11.5f),
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Color.White
            };
            _search.TextChanged += (s, e) => Filter();
            _search.KeyDown += OnSearchKeyDown;
            Controls.Add(_search);

            _list = new ListBox
            {
                Location = new Point(18, 104),
                Size = new Size(544, 300),
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Color.White,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 40,
                IntegralHeight = false,
                Font = new Font("Segoe UI", 9.75f)
            };
            _list.DrawItem += OnDrawItem;
            _list.DoubleClick += (s, e) => Accept();
            _list.KeyDown += OnListKeyDown;
            Controls.Add(_list);

            _count = new Label
            {
                Location = new Point(18, 410),
                Size = new Size(320, 22),
                ForeColor = Brand.Grey,
                Font = new Font("Segoe UI", 8.5f)
            };
            Controls.Add(_count);

            Controls.Add(new Label
            {
                Text = "↑↓ 选择 · Enter 定位 · Esc 关闭",
                Location = new Point(306, 410),
                AutoSize = true,
                ForeColor = Brand.Grey,
                Font = new Font("Segoe UI", 8.5f)
            });

            var locate = new Button
            {
                Text = "定位",
                Location = new Point(470, 434),
                Size = new Size(92, 28),
                FlatStyle = FlatStyle.System
            };
            locate.Click += (s, e) => Accept();
            Controls.Add(locate);

            var close = new Button
            {
                Text = "关闭",
                Location = new Point(374, 434),
                Size = new Size(88, 28),
                FlatStyle = FlatStyle.System,
                DialogResult = DialogResult.Cancel
            };
            Controls.Add(close);
            CancelButton = close;

            Shown += (s, e) =>
            {
                _search.Focus();
                Filter();
            };
        }

        public static void ShowFor(GH_Canvas canvas)
        {
            var document = canvas?.Document;
            if (document == null) return;
            var items = Collect(document);
            if (items.Count == 0)
            {
                Host.Toast("当前文档没有可定位的对象。");
                return;
            }
            using (var form = new QuickFindForm(items))
            {
                var owner = Instances.DocumentEditor;
                if (owner != null && !owner.IsDisposed) form.ShowDialog(owner);
                else form.ShowDialog();
            }
        }

        private static List<FindItem> Collect(GH_Document document)
        {
            var items = new List<FindItem>();
            foreach (var obj in document.Objects)
            {
                if (obj == null) continue;
                if (obj is IGH_Component component)
                {
                    string name = component.NickName ?? component.Name ?? "";
                    items.Add(new FindItem
                    {
                        Target = component,
                        Title = name,
                        Detail = "组件 · " + component.Name + "  [" +
                                 component.Category + "]",
                        Search = (name + " " + component.Name + " " +
                                  component.Category + " " +
                                  component.SubCategory + " 组件").ToLowerInvariant()
                    });
                    foreach (var param in component.Params.Input)
                        AddParam(items, component, param, "输入");
                    foreach (var param in component.Params.Output)
                        AddParam(items, component, param, "输出");
                }
                else if (obj is IGH_Param param)
                {
                    string name = param.NickName ?? param.Name ?? "";
                    items.Add(new FindItem
                    {
                        Target = param,
                        Title = name,
                        Detail = "参数 · " + param.TypeName,
                        Search = (name + " " + param.Name + " " +
                                  param.TypeName + " 参数").ToLowerInvariant()
                    });
                }
                else if (obj is GH_Group group)
                {
                    string name = group.NickName ?? "";
                    if (string.IsNullOrWhiteSpace(name)) name = "组";
                    items.Add(new FindItem
                    {
                        Target = group,
                        Title = name,
                        Detail = "组 · " + group.ObjectIDs.Count + " 个对象",
                        Search = (name + " 组 group").ToLowerInvariant()
                    });
                }
            }
            return items
                .GroupBy(item => item.Target)
                .Select(group => group.First())
                .OrderBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        private static void AddParam(List<FindItem> items, IGH_Component owner,
            IGH_Param param, string direction)
        {
            if (param == null) return;
            string ownerName = owner.NickName ?? owner.Name ?? "";
            string name = param.NickName ?? param.Name ?? "";
            items.Add(new FindItem
            {
                Target = param,
                Owner = owner,
                Title = ownerName + "  ▸  " + name,
                Detail = direction + " · " + param.TypeName,
                Search = (ownerName + " " + owner.Name + " " + name + " " +
                          param.Name + " " + direction + " " + param.TypeName)
                    .ToLowerInvariant()
            });
        }

        private void Filter()
        {
            if (_loading) return;
            var tokens = (_search.Text ?? "")
                .Split(new[] { ' ', '\t' },
                    StringSplitOptions.RemoveEmptyEntries)
                .Select(token => token.ToLowerInvariant()).ToArray();
            var matches = _items.Where(item =>
                    tokens.Length == 0 ||
                    tokens.All(token => item.Search.Contains(token)))
                .Take(400)
                .ToList();

            _loading = true;
            _list.BeginUpdate();
            try
            {
                _list.Items.Clear();
                foreach (var item in matches) _list.Items.Add(item);
                if (_list.Items.Count > 0) _list.SelectedIndex = 0;
            }
            finally
            {
                _list.EndUpdate();
                _loading = false;
            }
            _count.Text = tokens.Length == 0
                ? "共 " + _items.Count + " 个对象"
                : "找到 " + matches.Count + " 个结果" +
                  (matches.Count >= 400 ? "（仅显示前 400 个）" : "");
        }

        private void OnSearchKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Down && _list.Items.Count > 0)
            {
                _list.Focus();
                if (_list.SelectedIndex < 0) _list.SelectedIndex = 0;
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Enter)
            {
                Accept();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                Close();
            }
        }

        private void OnListKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                Accept();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                Close();
            }
            else if (e.KeyCode == Keys.Back && _list.SelectedIndex < 0)
            {
                _search.Focus();
            }
        }

        private void Accept()
        {
            if (!(_list.SelectedItem is FindItem item)) return;
            var target = item.Target as IGH_DocumentObject;
            var document = target?.OnPingDocument();
            if (target == null || document == null) return;

            IGH_DocumentObject select = target;
            if (target is IGH_Param param)
            {
                try
                {
                    var top = param.Attributes?.GetTopLevel?.DocObject;
                    if (top != null && top != param) select = top;
                }
                catch
                {
                }
            }
            foreach (var obj in document.Objects)
            {
                if (obj?.Attributes == null) continue;
                obj.Attributes.Selected = ReferenceEquals(obj, select);
            }
            CanvasTools.CenterOn(select);
            try { Instances.ActiveCanvas?.Invalidate(); } catch { }
            Close();
        }

        private void OnDrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _list.Items.Count) return;
            var item = (FindItem)_list.Items[e.Index];
            bool selected = (e.State & DrawItemState.Selected) ==
                            DrawItemState.Selected;
            using (var back = new SolidBrush(selected
                       ? Color.FromArgb(255, 237, 231)
                       : Color.White))
                e.Graphics.FillRectangle(back, e.Bounds);
            using (var pen = new Pen(Brand.Line))
                e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1,
                    e.Bounds.Right, e.Bounds.Bottom - 1);

            var titleRect = new Rectangle(e.Bounds.Left + 10, e.Bounds.Top + 4,
                e.Bounds.Width - 20, 20);
            var detailRect = new Rectangle(e.Bounds.Left + 10, e.Bounds.Top + 21,
                e.Bounds.Width - 20, 17);
            TextRenderer.DrawText(e.Graphics, item.Title,
                _titleFont, titleRect, Brand.Ink,
                TextFormatFlags.Left | TextFormatFlags.EndEllipsis |
                TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(e.Graphics, item.Detail,
                _detailFont, detailRect, Brand.Grey,
                TextFormatFlags.Left | TextFormatFlags.EndEllipsis |
                TextFormatFlags.NoPrefix);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _titleFont.Dispose();
                _detailFont.Dispose();
            }
            base.Dispose(disposing);
        }

        private sealed class FindItem
        {
            public IGH_DocumentObject Target;
            public IGH_DocumentObject Owner;
            public string Title;
            public string Detail;
            public string Search;

            public override string ToString()
            {
                return Title + "  ·  " + Detail;
            }
        }
    }
}
