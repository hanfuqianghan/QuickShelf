using System;
using System.Drawing;
using System.Windows.Forms;

namespace QuickShelf
{
    internal sealed class SnapOptionsPanel : UserControl
    {
        /// <summary>
        /// Raised whenever any snap option changes, so the modeless settings
        /// window can persist and preview it immediately.
        /// </summary>
        public event EventHandler Changed;

        private void RaiseChanged()
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Colour buttons have no ValueChanged event of their own; they raise
        /// a plain Click, so the panel forwards it after the picker closes.
        /// </summary>
        private void HookColour(ColourButton button)
        {
            button.Click += (s, e) => RaiseChanged();
        }
        private readonly CheckBox _enabled;
        private readonly CheckBox _cellsEnabled;
        private readonly NumericUpDown _cellRadius;
        private readonly CheckBox _edgesEnabled;
        private readonly NumericUpDown _edgeStrength;
        private readonly ColourButton _edgeColour;
        private readonly NumericUpDown _edgeWidth;
        private readonly ComboBox _edgeStyle;
        private readonly CheckBox _centersEnabled;
        private readonly NumericUpDown _centerStrength;
        private readonly ColourButton _centerColour;
        private readonly NumericUpDown _centerWidth;
        private readonly ComboBox _centerStyle;
        private readonly CheckBox _wiresEnabled;
        private readonly NumericUpDown _wireStrength;
        private readonly ColourButton _wireColour;
        private readonly NumericUpDown _wireWidth;
        private readonly ComboBox _wireStyle;
        private readonly CheckBox _groupsEnabled;
        private readonly NumericUpDown _groupRadius;
        private readonly CheckBox _groupEdgesEnabled;
        private readonly NumericUpDown _groupEdgeStrength;
        private readonly ColourButton _groupEdgeColour;
        private readonly NumericUpDown _groupEdgeWidth;
        private readonly ComboBox _groupEdgeStyle;
        private readonly CheckBox _groupCentersEnabled;
        private readonly NumericUpDown _groupCenterStrength;
        private readonly ColourButton _groupCenterColour;
        private readonly NumericUpDown _groupCenterWidth;
        private readonly ComboBox _groupCenterStyle;
        private readonly CheckBox _showGuides;
        private readonly CheckBox _groupsAsUnit;

        private TabPage _page;

        public SnapOptionsPanel()
        {
            BackColor = Brand.Paper;
            Font = new Font("Segoe UI", 9.5f);

            var header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 64,
                BackColor = Brand.Paper
            };

            header.Controls.Add(new Label
            {
                Text = "吸附",
                Font = new Font("Segoe UI Semibold", 11f),
                ForeColor = Brand.Ink,
                AutoSize = true,
                Location = new Point(10, 7)
            });

            var reset = new Button
            {
                Text = "恢复默认",
                Location = new Point(388, 5),
                Size = new Size(104, 26),
                FlatStyle = FlatStyle.System,
                Font = new Font("Segoe UI", 9f),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            reset.Click += (s, e) => ResetToDefaults();
            header.Controls.Add(reset);

            _enabled = CheckIn(header, "启用吸附总开关", 10, 34, true);
            _showGuides = CheckIn(header, "显示吸附参考线", 210, 34, true);

            var tabs = new TabControl
            {
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 9.25f)
            };
            var cellPage = Page(tabs, "电池");
            var groupPage = Page(tabs, "编组");

            Controls.Add(tabs);
            Controls.Add(header);

            _page = cellPage;
            int y = 12;
            Section("吸附电池", y);
            _cellsEnabled = Check("启用", 350, y, true);
            LabelAt("搜索半径 (px)", 10, y + 26);
            _cellRadius = Number(180, y + 24, 100, 1, 5000, 5000);
            y += 58;
            y = GuideSection("电池边框", y, out _edgesEnabled,
                out _edgeStrength, out _edgeColour, out _edgeWidth,
                out _edgeStyle);
            y = GuideSection("电池中心", y, out _centersEnabled,
                out _centerStrength, out _centerColour, out _centerWidth,
                out _centerStyle);
            GuideSection("已连接的连线", y, out _wiresEnabled,
                out _wireStrength, out _wireColour, out _wireWidth,
                out _wireStyle);

            _page = groupPage;
            y = 12;
            Section("吸附编组", y);
            _groupsEnabled = Check("启用", 350, y, true);
            LabelAt("编组搜索半径 (px)", 10, y + 26);
            _groupRadius = Number(180, y + 24, 100, 1, 5000, 600);
            y += 58;
            _groupsAsUnit = Check("把编组当作一个整体吸附（编组之间相互吸附）",
                10, y, true);
            y += 28;
            y = GuideSection("编组边框", y, out _groupEdgesEnabled,
                out _groupEdgeStrength, out _groupEdgeColour,
                out _groupEdgeWidth, out _groupEdgeStyle);
            GuideSection("编组中心线", y, out _groupCentersEnabled,
                out _groupCenterStrength, out _groupCenterColour,
                out _groupCenterWidth, out _groupCenterStyle);

            _page = cellPage;
        }

        private static TabPage Page(TabControl tabs, string title)
        {
            var page = new TabPage(title)
            {
                BackColor = Brand.Paper,
                Padding = new Padding(8)
            };
            tabs.TabPages.Add(page);
            return page;
        }

        public void LoadFrom(AppSettings settings)
        {
            if (settings == null) return;
            _enabled.Checked = settings.EnableSnapping;
            _cellsEnabled.Checked = settings.SnapCellsEnabled;
            _cellRadius.Value = Clamp(_cellRadius, settings.SnapCellSearchRadius);
            _edgesEnabled.Checked = settings.SnapToEdges;
            _edgeStrength.Value = Clamp(_edgeStrength, settings.SnapEdgeStrength);
            _edgeColour.SetValue(Color.FromArgb(settings.SnapEdgeGuideColor));
            _edgeWidth.Value = Clamp(_edgeWidth, (decimal)settings.SnapEdgeGuideWidth);
            _edgeStyle.SelectedIndex = ClampStyle(settings.SnapEdgeGuideStyle,
                settings.SnapEdgeGuideDashed);
            _centersEnabled.Checked = settings.SnapToCenters;
            _centerStrength.Value = Clamp(_centerStrength,
                settings.SnapCenterStrength);
            _centerColour.SetValue(Color.FromArgb(settings.SnapCenterGuideColor));
            _centerWidth.Value = Clamp(_centerWidth,
                (decimal)settings.SnapCenterGuideWidth);
            _centerStyle.SelectedIndex = ClampStyle(
                settings.SnapCenterGuideStyle,
                settings.SnapCenterGuideDashed);
            _wiresEnabled.Checked = settings.SnapWiresEnabled;
            _wireStrength.Value = Clamp(_wireStrength, settings.SnapWireStrength);
            _wireColour.SetValue(Color.FromArgb(settings.SnapWireGuideColor));
            _wireWidth.Value = Clamp(_wireWidth,
                (decimal)settings.SnapWireGuideWidth);
            _wireStyle.SelectedIndex = ClampStyle(settings.SnapWireGuideStyle,
                settings.SnapWireGuideDashed);
            _groupsEnabled.Checked = settings.SnapGroupsEnabled;
            _groupRadius.Value = Clamp(_groupRadius,
                settings.SnapGroupSearchRadius);
            _groupsAsUnit.Checked = settings.SnapGroupsAsUnit;
            _groupEdgesEnabled.Checked = settings.SnapGroupEdgesEnabled;
            _groupEdgeStrength.Value = Clamp(_groupEdgeStrength,
                settings.SnapGroupEdgeStrength);
            _groupEdgeColour.SetValue(
                Color.FromArgb(settings.SnapGroupEdgeGuideColor));
            _groupEdgeWidth.Value = Clamp(_groupEdgeWidth,
                (decimal)settings.SnapGroupEdgeGuideWidth);
            _groupEdgeStyle.SelectedIndex = ClampStyle(
                settings.SnapGroupEdgeGuideStyle,
                settings.SnapGroupEdgeGuideDashed);
            _groupCentersEnabled.Checked = settings.SnapGroupCentersEnabled;
            _groupCenterStrength.Value = Clamp(_groupCenterStrength,
                settings.SnapGroupCenterStrength);
            _groupCenterColour.SetValue(
                Color.FromArgb(settings.SnapGroupCenterGuideColor));
            _groupCenterWidth.Value = Clamp(_groupCenterWidth,
                (decimal)settings.SnapGroupCenterGuideWidth);
            _groupCenterStyle.SelectedIndex = ClampStyle(
                settings.SnapGroupCenterGuideStyle,
                settings.SnapGroupCenterGuideDashed);
            _showGuides.Checked = settings.ShowSnapGuides;
            SyncEnabledState();
        }

        public void ApplyTo(AppSettings settings)
        {
            if (settings == null) return;
            settings.EnableSnapping = _enabled.Checked;
            settings.SnapCellsEnabled = _cellsEnabled.Checked;
            settings.EnableCanvasSnap = _cellsEnabled.Checked;
            settings.SnapCellSearchRadius = (int)_cellRadius.Value;
            settings.SnapToEdges = _edgesEnabled.Checked;
            settings.SnapEdgeStrength = (int)_edgeStrength.Value;
            settings.SnapEdgeGuideColor = _edgeColour.Value.ToArgb();
            settings.SnapEdgeGuideWidth = (float)_edgeWidth.Value;
            settings.SnapEdgeGuideStyle = _edgeStyle.SelectedIndex;
            settings.SnapEdgeGuideDashed = _edgeStyle.SelectedIndex == 1;
            settings.SnapToCenters = _centersEnabled.Checked;
            settings.SnapCenterStrength = (int)_centerStrength.Value;
            settings.SnapCenterGuideColor = _centerColour.Value.ToArgb();
            settings.SnapCenterGuideWidth = (float)_centerWidth.Value;
            settings.SnapCenterGuideStyle = _centerStyle.SelectedIndex;
            settings.SnapCenterGuideDashed = _centerStyle.SelectedIndex == 1;
            settings.SnapWiresEnabled = _wiresEnabled.Checked;
            settings.SnapWireStrength = (int)_wireStrength.Value;
            settings.SnapWireGuideColor = _wireColour.Value.ToArgb();
            settings.SnapWireGuideWidth = (float)_wireWidth.Value;
            settings.SnapWireGuideStyle = _wireStyle.SelectedIndex;
            settings.SnapWireGuideDashed = _wireStyle.SelectedIndex == 1;
            settings.SnapGroupsEnabled = _groupsEnabled.Checked;
            settings.SnapGroupSearchRadius = (int)_groupRadius.Value;
            settings.SnapGroupsAsUnit = _groupsAsUnit.Checked;
            settings.SnapGroupEdgesEnabled = _groupEdgesEnabled.Checked;
            settings.SnapGroupEdgeStrength = (int)_groupEdgeStrength.Value;
            settings.SnapGroupEdgeGuideColor = _groupEdgeColour.Value.ToArgb();
            settings.SnapGroupEdgeGuideWidth = (float)_groupEdgeWidth.Value;
            settings.SnapGroupEdgeGuideStyle = _groupEdgeStyle.SelectedIndex;
            settings.SnapGroupEdgeGuideDashed =
                _groupEdgeStyle.SelectedIndex == 1;
            settings.SnapGroupCentersEnabled = _groupCentersEnabled.Checked;
            settings.SnapGroupCenterStrength = (int)_groupCenterStrength.Value;
            settings.SnapGroupCenterGuideColor = _groupCenterColour.Value.ToArgb();
            settings.SnapGroupCenterGuideWidth = (float)_groupCenterWidth.Value;
            settings.SnapGroupCenterGuideStyle =
                _groupCenterStyle.SelectedIndex;
            settings.SnapGroupCenterGuideDashed =
                _groupCenterStyle.SelectedIndex == 1;
            settings.ShowSnapGuides = _showGuides.Checked;
        }

        public void ResetToDefaults()
        {
            LoadFrom(new AppSettings());
        }

        private int GuideSection(string title, int y, out CheckBox enabled,
            out NumericUpDown strength, out ColourButton colour,
            out NumericUpDown width, out ComboBox style)
        {
            Section(title, y);
            enabled = Check("启用", 350, y, true);

            LabelAt("吸附强度 (px)", 10, y + 26);
            strength = Number(180, y + 24, 100, 0, 200, 10);

            LabelAt("参考线样式", 10, y + 56);
            colour = new ColourButton(Color.Green)
            {
                Location = new Point(180, y + 52)
            };
            HookColour(colour);
            _page.Controls.Add(colour);
            width = Number(224, y + 52, 60, 0.5m, 12m, 2m);
            width.DecimalPlaces = 1;
            width.Increment = 0.5m;
            style = new ComboBox
            {
                Location = new Point(296, y + 54),
                Width = 92,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = Font,
                BackColor = Color.White
            };
            style.Items.Add("实体");
            style.Items.Add("虚线");
            style.Items.Add("点线");
            style.SelectedIndex = 0;
            _page.Controls.Add(style);
            style.SelectedIndexChanged += (s, e) => RaiseChanged();
            strength.ValueChanged += (s, e) => RaiseChanged();
            width.ValueChanged += (s, e) => RaiseChanged();
            return y + 86;
        }

        private void Section(string text, int y)
        {
            _page.Controls.Add(new Label
            {
                Text = text,
                Location = new Point(10, y),
                AutoSize = true,
                Font = new Font("Segoe UI Semibold", 9.5f),
                ForeColor = Brand.Ink
            });
        }

        private Label LabelAt(string text, int x, int y)
        {
            var label = new Label
            {
                Text = text,
                Location = new Point(x, y),
                AutoSize = true,
                ForeColor = Brand.Grey
            };
            _page.Controls.Add(label);
            return label;
        }

        private CheckBox Check(string text, int x, int y, bool value)
        {
            var box = CheckIn(_page, text, x, y, value);
            box.CheckedChanged += (s, e) => SyncEnabledState();
            box.CheckedChanged += (s, e) => RaiseChanged();
            return box;
        }

        private static CheckBox CheckIn(Control parent, string text, int x,
            int y, bool value)
        {
            var box = new CheckBox
            {
                Text = text,
                Location = new Point(x, y),
                AutoSize = true,
                Checked = value,
                ForeColor = Brand.Ink
            };
            parent.Controls.Add(box);
            return box;
        }

        private NumericUpDown Number(int x, int y, int width, decimal min,
            decimal max, decimal value)
        {
            var box = new NumericUpDown
            {
                Location = new Point(x, y),
                Width = width,
                Minimum = min,
                Maximum = max,
                Value = Math.Max(min, Math.Min(max, value)),
                Font = Font,
                BorderStyle = BorderStyle.FixedSingle
            };
            _page.Controls.Add(box);
            return box;
        }

        private void SyncEnabledState()
        {
            if (_cellsEnabled == null || _edgesEnabled == null ||
                _centersEnabled == null || _wiresEnabled == null ||
                _groupsEnabled == null || _groupEdgesEnabled == null ||
                _groupCentersEnabled == null)
                return;
            if (_groupsAsUnit == null) return;

            bool master = _enabled == null || _enabled.Checked;
            _cellsEnabled.Enabled = master;
            _cellRadius.Enabled = master && _cellsEnabled.Checked;
            _edgesEnabled.Enabled = master;
            SetGuideEnabled(_edgesEnabled, _edgeStrength, _edgeColour,
                _edgeWidth, _edgeStyle, master);
            _centersEnabled.Enabled = master;
            SetGuideEnabled(_centersEnabled, _centerStrength, _centerColour,
                _centerWidth, _centerStyle, master);
            _wiresEnabled.Enabled = master;
            SetGuideEnabled(_wiresEnabled, _wireStrength, _wireColour,
                _wireWidth, _wireStyle, master);
            _groupsEnabled.Enabled = master;
            _groupRadius.Enabled = master && _groupsEnabled.Checked;
            _groupsAsUnit.Enabled = master && _groupsEnabled.Checked;
            _groupEdgesEnabled.Enabled = master;
            SetGuideEnabled(_groupEdgesEnabled, _groupEdgeStrength,
                _groupEdgeColour, _groupEdgeWidth, _groupEdgeStyle, master);
            _groupCentersEnabled.Enabled = master;
            SetGuideEnabled(_groupCentersEnabled, _groupCenterStrength,
                _groupCenterColour, _groupCenterWidth, _groupCenterStyle, master);
        }

        private static void SetGuideEnabled(CheckBox enabled,
            NumericUpDown strength, ColourButton colour, NumericUpDown width,
            ComboBox style, bool master = true)
        {
            bool value = master && enabled.Checked;
            strength.Enabled = value;
            colour.Enabled = value;
            width.Enabled = value;
            style.Enabled = value;
        }

        private static decimal Clamp(NumericUpDown box, decimal value)
        {
            return Math.Max(box.Minimum, Math.Min(box.Maximum, value));
        }

        private static int ClampStyle(int style, bool dashed)
        {
            if (style < 0 || style > 2) return dashed ? 1 : 0;
            return style;
        }

        private sealed class ColourButton : Button
        {
            public Color Value { get; private set; }

            public ColourButton(Color value)
            {
                Size = new Size(36, 24);
                FlatStyle = FlatStyle.Flat;
                UseVisualStyleBackColor = false;
                FlatAppearance.BorderColor = Brand.Line;
                Text = "";
                SetValue(value);
                Click += (s, e) =>
                {
                    using (var dialog = new ColorDialog
                    {
                        Color = Value,
                        FullOpen = true,
                        AnyColor = true
                    })
                    {
                        if (dialog.ShowDialog(this) == DialogResult.OK)
                            SetValue(dialog.Color);
                    }
                };
            }

            public void SetValue(Color value)
            {
                Value = value;
                BackColor = value;
                Invalidate();
            }
        }
    }
}
