using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Grasshopper.Kernel;

namespace QuickShelf
{
    internal sealed class IconOptionsForm : Form
    {
        private readonly ShelfItem _values;
        private readonly FavouriteIconsPanel _panel;

        public IconOptionsForm(IList<IGH_DocumentObject> parts, ShelfItem values)
        {
            _values = values ?? new ShelfItem();

            Text = "图标与首选端口";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(548, 330);
            BackColor = Brand.Paper;
            Font = new Font("Segoe UI", 9.75f);
            AutoScaleMode = AutoScaleMode.Dpi;

            Controls.Add(new Label
            {
                Text = "替换收藏图标",
                Font = new Font("Segoe UI Semibold", 12f),
                ForeColor = Brand.Ink,
                AutoSize = true,
                Location = new Point(16, 10)
            });

            _panel = new FavouriteIconsPanel(parts, _values, 508)
            {
                Location = new Point(16, 42)
            };
            Controls.Add(_panel);

            var ok = new Button
            {
                Text = "确定",
                Location = new Point(360, 286),
                Size = new Size(78, 30),
                FlatStyle = FlatStyle.System
            };
            ok.Click += (s, e) =>
            {
                _panel.ApplyTo(_values);
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(ok);

            var cancel = new Button
            {
                Text = "取消",
                Location = new Point(448, 286),
                Size = new Size(78, 30),
                FlatStyle = FlatStyle.System,
                DialogResult = DialogResult.Cancel
            };
            Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;
        }
    }
}
