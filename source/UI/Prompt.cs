using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace QuickShelf
{
    internal static class Prompt
    {
        public static string Text(IWin32Window owner, string title, string label, string value)
        {
            using (var form = new TextPromptForm(title, label, value, null))
            {
                return form.ShowDialog(owner) == DialogResult.OK ? form.Value : null;
            }
        }

        public static string Section(IWin32Window owner, ShelfLibrary library, string current)
        {
            using (var form = new TextPromptForm("选择分区", "分区", current,
                       library.Sections.ToArray()))
            {
                return form.ShowDialog(owner) == DialogResult.OK ? form.Value : null;
            }
        }

        private sealed class TextPromptForm : Form
        {
            private readonly TextBox _box;
            public string Value => _box.Text.Trim();

            public TextPromptForm(string title, string label, string value, string[] choices)
            {
                Text = title;
                FormBorderStyle = FormBorderStyle.FixedDialog;
                StartPosition = FormStartPosition.CenterParent;
                MaximizeBox = false;
                MinimizeBox = false;
                ShowInTaskbar = false;
                ClientSize = new Size(380, choices == null ? 136 : 150);
                BackColor = Brand.Paper;
                Font = new Font("Segoe UI", 9.75f);
                AutoScaleMode = AutoScaleMode.Dpi;

                var caption = new Label
                {
                    Text = label,
                    Location = new Point(18, 14),
                    AutoSize = true,
                    ForeColor = Brand.Grey
                };
                Controls.Add(caption);

                if (choices != null)
                {
                    var combo = new ComboBox
                    {
                        Location = new Point(18, 36),
                        Width = 344,
                        DropDownStyle = ComboBoxStyle.DropDown,
                        Font = Font,
                        BackColor = Color.White,
                        Text = value ?? ""
                    };
                    foreach (var choice in choices) combo.Items.Add(choice);
                    Controls.Add(combo);
                    _box = new TextBox { Visible = false, Text = value ?? "" };
                    Controls.Add(_box);
                    combo.TextChanged += (s, e) => _box.Text = combo.Text;
                }
                else
                {
                    _box = new TextBox
                    {
                        Location = new Point(18, 36),
                        Width = 344,
                        Text = value ?? "",
                        Font = Font,
                        BorderStyle = BorderStyle.FixedSingle,
                        BackColor = Color.White
                    };
                    Controls.Add(_box);
                }

                var ok = new Button
                {
                    Text = "确定",
                    DialogResult = DialogResult.OK,
                    Location = new Point(204, choices == null ? 84 : 98),
                    Size = new Size(74, 28),
                    FlatStyle = FlatStyle.System
                };
                Controls.Add(ok);

                var cancel = new Button
                {
                    Text = "取消",
                    DialogResult = DialogResult.Cancel,
                    Location = new Point(286, choices == null ? 84 : 98),
                    Size = new Size(74, 28),
                    FlatStyle = FlatStyle.System
                };
                Controls.Add(cancel);

                AcceptButton = ok;
                CancelButton = cancel;
            }
        }
    }
}
