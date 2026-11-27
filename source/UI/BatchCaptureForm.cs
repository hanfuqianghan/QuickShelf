using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Grasshopper.Kernel;

namespace QuickShelf
{
    public sealed class BatchCaptureForm : Form
    {
        private readonly List<Candidate> _candidates = new List<Candidate>();
        private readonly DataGridView _grid;
        private readonly ComboBox _section;
        private readonly CheckBox _keepSettings;
        private readonly Label _countLabel;
        private readonly Button _accept;

        public string DestinationSection =>
            string.IsNullOrWhiteSpace(_section.Text)
                ? "Favourites"
                : _section.Text.Trim();

        public bool KeepSettings => _keepSettings.Checked;

        public List<BatchCaptureEntry> Entries =>
            _candidates.Select(candidate =>
                new BatchCaptureEntry(candidate.Object, candidate.Name)).ToList();

        public int BatteryCount => _candidates.Count;

        public BatchCaptureForm(IEnumerable<IGH_DocumentObject> selection,
            ShelfLibrary library)
        {
            var entries = BatchCapture.CreateEntries(selection);
            foreach (var entry in entries)
            {
                Bitmap icon = null;
                try
                {
                    var source = BatchCapture.IconOf(entry.Object);
                    if (source != null) icon = new Bitmap(source);
                }
                catch
                {
                }
                icon ??= Brand.PlaceholderIcon(24);

                _candidates.Add(new Candidate
                {
                    Object = entry.Object,
                    Name = entry.Name,
                    TypeName = string.IsNullOrWhiteSpace(
                        entry.Object.Category)
                        ? entry.Object.GetType().Name
                        : entry.Object.Category + " / " +
                          entry.Object.SubCategory,
                    Icon = icon
                });
            }

            Text = "拾取单电池为收藏";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(660, 594);
            BackColor = Brand.Paper;
            Font = new Font("Segoe UI", 9.75f);
            AutoScaleMode = AutoScaleMode.Dpi;
            KeyPreview = true;

            var iconView = new PictureBox
            {
                Image = Brand.BatchCaptureIcon,
                Location = new Point(20, 16),
                Size = new Size(24, 24),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent
            };
            Controls.Add(iconView);

            Controls.Add(new Label
            {
                Text = "拾取到收藏栏",
                Location = new Point(54, 12),
                AutoSize = true,
                Font = new Font("Segoe UI Semibold", 15f),
                ForeColor = Brand.Ink
            });
            Controls.Add(new Label
            {
                Text = "选中的每个电池都会成为一条独立收藏，可逐条改名。",
                Location = new Point(56, 43),
                AutoSize = true,
                ForeColor = Brand.Grey
            });

            _countLabel = new Label
            {
                Text = _candidates.Count + " 个电池",
                Location = new Point(20, 72),
                Size = new Size(620, 22),
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Brand.Coral,
                Font = new Font("Segoe UI Semibold", 9.5f)
            };
            Controls.Add(_countLabel);

            _grid = new DataGridView
            {
                Location = new Point(20, 98),
                Size = new Size(620, 310),
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                AutoGenerateColumns = false,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single,
                ColumnHeadersHeight = 30,
                ColumnHeadersHeightSizeMode =
                    DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                RowHeadersVisible = false,
                RowTemplate = { Height = 34 },
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = true,
                GridColor = Brand.Line,
                EnableHeadersVisualStyles = false,
                EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2
            };
            _grid.ColumnHeadersDefaultCellStyle.BackColor =
                Color.FromArgb(244, 240, 232);
            _grid.ColumnHeadersDefaultCellStyle.ForeColor = Brand.Ink;
            _grid.ColumnHeadersDefaultCellStyle.Font =
                new Font("Segoe UI Semibold", 8.75f);
            _grid.DefaultCellStyle.Font =
                new Font("Segoe UI", 9f);
            _grid.DefaultCellStyle.SelectionBackColor = Brand.CoralSoft;
            _grid.DefaultCellStyle.SelectionForeColor = Brand.Ink;
            _grid.DefaultCellStyle.Padding = new Padding(2, 0, 2, 0);

            _grid.Columns.Add(new DataGridViewImageColumn
            {
                HeaderText = "",
                Width = 38,
                ImageLayout = DataGridViewImageCellLayout.Zoom,
                ReadOnly = true,
                Resizable = DataGridViewTriState.False
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = "收藏名称",
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                FillWeight = 100,
                MinimumWidth = 180
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = "电池类型",
                Width = 150,
                ReadOnly = true
            });
            _grid.CellEndEdit += (s, e) =>
            {
                if (e.ColumnIndex != 1 || e.RowIndex < 0) return;
                var candidate = CandidateAt(e.RowIndex);
                if (candidate == null) return;
                string text = Convert.ToString(
                    _grid.Rows[e.RowIndex].Cells[1].Value)?.Trim();
                if (!string.IsNullOrWhiteSpace(text)) candidate.Name = text;
                else _grid.Rows[e.RowIndex].Cells[1].Value = candidate.Name;
            };
            Controls.Add(_grid);

            Controls.Add(new Label
            {
                Text = "目标分区",
                Location = new Point(20, 426),
                AutoSize = true,
                ForeColor = Brand.Grey
            });
            _section = new ComboBox
            {
                Location = new Point(20, 447),
                Width = 300,
                DropDownStyle = ComboBoxStyle.DropDown,
                Font = Font,
                BackColor = Color.White
            };
            if (library?.Sections != null)
            {
                foreach (var section in library.Sections)
                    if (!string.IsNullOrWhiteSpace(section))
                        _section.Items.Add(section);
            }
            string defaultSection = SettingsStore.Current.LastSection;
            if (string.IsNullOrWhiteSpace(defaultSection) ||
                (_section.Items.Count > 0 &&
                 !_section.Items.Cast<string>().Any(s => string.Equals(s,
                     defaultSection, StringComparison.OrdinalIgnoreCase))))
                defaultSection = library?.Sections?.FirstOrDefault() ??
                                 "Favourites";
            _section.Text = defaultSection;
            Controls.Add(_section);

            _keepSettings = new CheckBox
            {
                Text = "保留每个电池的设置（配方）",
                Location = new Point(340, 447),
                AutoSize = true,
                Checked = true,
                ForeColor = Brand.Ink
            };
            Controls.Add(_keepSettings);

            Controls.Add(new Label
            {
                Text = "提示：拾取只保存电池本身，原电池之间的连线不会带入收藏。",
                Location = new Point(20, 486),
                AutoSize = true,
                ForeColor = Brand.Grey
            });

            var remove = FooterButton("移除", (s, e) => RemoveSelected());
            remove.Location = new Point(20, 536);
            Controls.Add(remove);

            var up = FooterButton("上移", (s, e) => MoveSelected(-1));
            up.Location = new Point(110, 536);
            up.Size = new Size(74, 30);
            Controls.Add(up);

            var down = FooterButton("下移", (s, e) => MoveSelected(1));
            down.Location = new Point(190, 536);
            down.Size = new Size(74, 30);
            Controls.Add(down);

            var cancel = FooterButton("取消", (s, e) => Close());
            cancel.Location = new Point(468, 536);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);

            _accept = new Button
            {
                Text = "加入收藏",
                Location = new Point(532, 536),
                Size = new Size(108, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = Brand.Coral,
                ForeColor = Color.White,
                Image = Brand.CaptureIcon,
                ImageAlign = ContentAlignment.MiddleLeft,
                TextAlign = ContentAlignment.MiddleCenter,
                TextImageRelation = TextImageRelation.ImageBeforeText,
                Padding = new Padding(4, 0, 0, 0),
                UseVisualStyleBackColor = false
            };
            _accept.FlatAppearance.BorderSize = 0;
            _accept.Click += (s, e) => Accept();
            Controls.Add(_accept);

            AcceptButton = _accept;
            CancelButton = cancel;
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Delete &&
                    !_grid.IsCurrentCellInEditMode)
                {
                    RemoveSelected();
                    e.Handled = true;
                }
            };

            RebuildRows();
            if (_candidates.Count == 0)
            {
                _accept.Enabled = false;
                _countLabel.Text = "没有可拾取的电池";
                _countLabel.ForeColor = Brand.Grey;
            }
        }

        private void RebuildRows()
        {
            _grid.Rows.Clear();
            foreach (var candidate in _candidates)
            {
                int index = _grid.Rows.Add(candidate.Icon,
                    candidate.Name, candidate.TypeName);
                _grid.Rows[index].Tag = candidate;
            }
            if (_grid.Rows.Count > 0)
            {
                _grid.Rows[0].Selected = true;
                _grid.CurrentCell = _grid.Rows[0].Cells[1];
            }
            UpdateCount();
        }

        private void UpdateCount()
        {
            if (_candidates.Count > 0)
            {
                _countLabel.Text = _candidates.Count + " 个电池 · 每个都会单独收藏";
                _countLabel.ForeColor = Brand.Coral;
            }
            _accept.Enabled = _candidates.Count > 0;
        }

        private Candidate CandidateAt(int rowIndex)
        {
            return rowIndex >= 0 && rowIndex < _grid.Rows.Count
                ? _grid.Rows[rowIndex].Tag as Candidate
                : null;
        }

        private void RemoveSelected()
        {
            var selected = _grid.SelectedRows.Cast<DataGridViewRow>()
                .Select(row => row.Tag as Candidate)
                .Where(candidate => candidate != null)
                .ToList();
            if (selected.Count == 0 && _grid.CurrentRow != null)
                selected.Add(_grid.CurrentRow.Tag as Candidate);

            foreach (var candidate in selected.Where(c => c != null))
            {
                _candidates.Remove(candidate);
                candidate.Icon?.Dispose();
            }
            RebuildRows();
            if (_candidates.Count == 0)
            {
                _countLabel.Text = "没有可拾取的电池";
                _countLabel.ForeColor = Brand.Grey;
            }
        }

        private void MoveSelected(int delta)
        {
            var selected = _grid.SelectedRows.Cast<DataGridViewRow>()
                .Select(row => row.Tag as Candidate)
                .Where(candidate => candidate != null)
                .ToList();
            if (selected.Count == 0) return;
            if (delta < 0)
            {
                foreach (var candidate in selected.OrderBy(
                             c => _candidates.IndexOf(c)))
                {
                    int index = _candidates.IndexOf(candidate);
                    if (index <= 0) continue;
                    var previous = _candidates[index - 1];
                    if (selected.Contains(previous)) continue;
                    _candidates[index - 1] = candidate;
                    _candidates[index] = previous;
                }
            }
            else
            {
                foreach (var candidate in selected.OrderByDescending(
                             c => _candidates.IndexOf(c)))
                {
                    int index = _candidates.IndexOf(candidate);
                    if (index < 0 || index >= _candidates.Count - 1) continue;
                    var next = _candidates[index + 1];
                    if (selected.Contains(next)) continue;
                    _candidates[index + 1] = candidate;
                    _candidates[index] = next;
                }
            }

            var keep = new HashSet<Candidate>(selected);
            RebuildRows();
            foreach (DataGridViewRow row in _grid.Rows)
                row.Selected = keep.Contains(row.Tag as Candidate);
            if (_grid.SelectedRows.Count > 0)
                _grid.CurrentCell = _grid.SelectedRows[0].Cells[1];
        }

        private void Accept()
        {
            if (_candidates.Count == 0)
            {
                MessageBox.Show(this, "请先选择要拾取的电池。", "QuickShelf");
                return;
            }
            try { _grid.EndEdit(); } catch { }
            foreach (var candidate in _candidates)
            {
                candidate.Name = string.IsNullOrWhiteSpace(candidate.Name)
                    ? candidate.Object.Name
                    : candidate.Name.Trim();
                if (string.IsNullOrWhiteSpace(candidate.Name))
                    candidate.Name = "Battery";
            }
            SettingsStore.Current.LastSection = DestinationSection;
            SettingsStore.Save();
            DialogResult = DialogResult.OK;
            Close();
        }

        private static Button FooterButton(string text, EventHandler handler)
        {
            var button = new Button
            {
                Text = text,
                Location = new Point(20, 536),
                Size = new Size(82, 30),
                FlatStyle = FlatStyle.System,
                Font = new Font("Segoe UI", 9f)
            };
            button.Click += handler;
            return button;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (var candidate in _candidates)
                    candidate.Icon?.Dispose();
            }
            base.Dispose(disposing);
        }

        private sealed class Candidate
        {
            public IGH_DocumentObject Object;
            public string Name;
            public string TypeName;
            public Bitmap Icon;
        }
    }
}
