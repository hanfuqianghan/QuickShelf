using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace QuickShelf
{
    public sealed class ConfigurationForm : Form
    {
        private readonly ShelfLibrary _library;
        private readonly AppSettings _settings;

        public ConfigurationBundle ImportedBundle { get; private set; }

        public ConfigurationForm(ShelfLibrary library, AppSettings settings)
        {
            _library = library ?? new ShelfLibrary();
            _settings = settings ?? new AppSettings();

            Text = "QuickShelf · 配置归档";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            TopMost = true;
            ClientSize = new Size(660, 486);
            BackColor = Brand.Paper;
            Font = new Font("Segoe UI", 9.75f);
            AutoScaleMode = AutoScaleMode.Dpi;

            Controls.Add(new PictureBox
            {
                Image = Brand.ConfigIcon,
                Location = new Point(20, 17),
                Size = new Size(26, 26),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent
            });
            Controls.Add(new Label
            {
                Text = "配置归档",
                Location = new Point(56, 12),
                AutoSize = true,
                Font = new Font("Segoe UI Semibold", 16f),
                ForeColor = Brand.Ink
            });
            Controls.Add(new Label
            {
                Text = "把资料库、面板、快捷键和全部外观设置打包，方便迁移到另一台电脑。",
                Location = new Point(58, 47),
                AutoSize = true,
                ForeColor = Brand.Grey
            });

            var summary = new Panel
            {
                Location = new Point(20, 82),
                Size = new Size(620, 156),
                BackColor = Color.White
            };
            summary.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode =
                    System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var pen = new Pen(Brand.Line))
                {
                    e.Graphics.DrawRectangle(pen, 0, 0,
                        summary.Width - 1, summary.Height - 1);
                }
                using (var brush = new SolidBrush(Brand.Coral))
                    e.Graphics.FillRectangle(brush, 0, 0, 5,
                        summary.Height);
            };
            Controls.Add(summary);

            int count = _library.Items?.Count ?? 0;
            int sections = _library.Sections?.Count ?? 0;
            int shortcuts = _settings.Shortcuts?.Count ?? 0;
            AddMetric(summary, "收藏", count.ToString(), 28, 22);
            AddMetric(summary, "分区", sections.ToString(), 178, 22);
            AddMetric(summary, "快捷键", shortcuts.ToString(), 328, 22);
            AddMetric(summary, "图标格",
                _settings.LibraryTileSize + " px", 478, 22);

            summary.Controls.Add(new Label
            {
                Text = "包含：library.json + settings.json + 全部快捷键与画布偏好",
                Location = new Point(28, 108),
                AutoSize = true,
                ForeColor = Brand.Grey,
                Font = new Font("Segoe UI", 8.5f)
            });
            summary.Controls.Add(new Label
            {
                Text = "产品：QuickShelf  ·  架构：1  ·  当前版本：" +
                       QuickShelfInfo.VersionText,
                Location = new Point(28, 129),
                AutoSize = true,
                ForeColor = Brand.Grey,
                Font = new Font("Segoe UI", 8.5f)
            });

            Controls.Add(new Label
            {
                Text = "导出会生成一个 .qsconfig 文件；导入时会先用完整配置替换当前资料库和设置。",
                Location = new Point(22, 256),
                AutoSize = true,
                ForeColor = Brand.Ink
            });
            Controls.Add(new Label
            {
                Text = "导入前会自动在当前配置目录中保留一份备份，避免误覆盖。",
                Location = new Point(22, 280),
                AutoSize = true,
                ForeColor = Brand.Grey
            });

            var export = ActionButton("导出完整配置…", Brand.ExportIcon,
                (s, e) => ExportConfiguration());
            export.Location = new Point(20, 328);
            export.Size = new Size(180, 38);
            Controls.Add(export);

            var import = ActionButton("导入完整配置…", Brand.ImportIcon,
                (s, e) => ImportConfiguration());
            import.Location = new Point(210, 328);
            import.Size = new Size(180, 38);
            Controls.Add(import);

            var folder = ActionButton("打开配置目录", Brand.SectionIcon,
                (s, e) => OpenRootFolder());
            folder.Location = new Point(400, 328);
            folder.Size = new Size(160, 38);
            Controls.Add(folder);

            var close = new Button
            {
                Text = "关闭",
                DialogResult = DialogResult.Cancel,
                Location = new Point(570, 328),
                Size = new Size(70, 38),
                FlatStyle = FlatStyle.System,
                Font = new Font("Segoe UI", 9f)
            };
            Controls.Add(close);

            Controls.Add(new Label
            {
                Text = "配置目录：" + AppPaths.Root,
                Location = new Point(22, 408),
                Size = new Size(616, 40),
                ForeColor = Brand.Grey,
                Font = new Font("Consolas", 8.25f)
            });

            AcceptButton = export;
            CancelButton = close;
        }

        private static void AddMetric(Control parent, string caption,
            string value, int x, int y)
        {
            parent.Controls.Add(new Label
            {
                Text = value,
                Location = new Point(x, y),
                AutoSize = true,
                Font = new Font("Segoe UI Semibold", 19f),
                ForeColor = Brand.Ink
            });
            parent.Controls.Add(new Label
            {
                Text = caption,
                Location = new Point(x + 2, y + 39),
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = Brand.Grey
            });
        }

        private static Button ActionButton(string text, Bitmap icon,
            EventHandler handler)
        {
            var button = new Button
            {
                Text = text,
                Image = icon,
                ImageAlign = ContentAlignment.MiddleLeft,
                TextAlign = ContentAlignment.MiddleRight,
                TextImageRelation = TextImageRelation.ImageBeforeText,
                Padding = new Padding(8, 0, 8, 0),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                UseVisualStyleBackColor = false,
                Font = new Font("Segoe UI", 9f),
                Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderColor = Brand.Line;
            button.FlatAppearance.BorderSize = 1;
            button.Click += handler;
            return button;
        }

        private void ExportConfiguration()
        {
            using (var dialog = new SaveFileDialog
            {
                Title = "导出 QuickShelf 完整配置",
                Filter = "QuickShelf 配置 (*.qsconfig)|*.qsconfig|" +
                         "JSON (*.json)|*.json",
                FileName = "QuickShelf-配置-" +
                           DateTime.Now.ToString("yyyyMMdd") + ".qsconfig",
                AddExtension = true,
                DefaultExt = "qsconfig"
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(dialog.FileName,
                        ConfigurationBundle.ExportJson(_library, _settings));
                    Host.Toast("完整配置已导出到 " + dialog.FileName);
                    MessageBox.Show(this,
                        "已导出完整配置：\n" + dialog.FileName,
                        "QuickShelf", MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "导出失败：" + ex.Message,
                        "QuickShelf", MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            }
        }

        private void ImportConfiguration()
        {
            using (var dialog = new OpenFileDialog
            {
                Title = "导入 QuickShelf 完整配置",
                Filter = "QuickShelf 配置 (*.qsconfig)|*.qsconfig|" +
                         "JSON (*.json)|*.json|所有文件 (*.*)|*.*"
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var bundle = ConfigurationBundle.ImportJson(
                        File.ReadAllText(dialog.FileName));
                    var result = MessageBox.Show(this,
                        "即将替换当前资料库和全部设置：\n\n" +
                        "收藏：" + bundle.Library.Items.Count + " 个\n" +
                        "分区：" + bundle.Library.Sections.Count + " 个\n" +
                        "快捷键：" +
                        (bundle.Settings.Shortcuts?.Count ?? 0) + " 项\n" +
                        "导出时间：" +
                        bundle.ExportedAt.ToString("yyyy-MM-dd HH:mm") +
                        "\n\n导入前会自动备份当前配置。是否继续？",
                        "导入完整配置", MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question);
                    if (result != DialogResult.Yes) return;

                    ImportedBundle = bundle;
                    DialogResult = DialogResult.OK;
                    Close();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "导入失败：" + ex.Message,
                        "QuickShelf", MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            }
        }

        private void OpenRootFolder()
        {
            try
            {
                Directory.CreateDirectory(AppPaths.Root);
                Process.Start(new ProcessStartInfo
                {
                    FileName = AppPaths.Root,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法打开配置目录：" + ex.Message,
                    "QuickShelf", MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }
    }
}
