using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Rhino;
using Rhino.ApplicationSettings;

namespace QuickShelf
{
    /// <summary>
    /// Rhino's File/Edit/View menus as compact drop-down buttons that live in
    /// the viewport pane's own toolbar row, so they take no extra height.
    /// Every entry runs the real Rhino command, so dialogs, prompts and recent
    /// files behave exactly like the application menu.
    /// </summary>
    internal static class RhinoMenuBar
    {
        /// <summary>
        /// Builds the File/Edit/View buttons plus the trailing separator so the
        /// caller can place them at the very front of a shared toolbar row.
        /// </summary>
        public static ToolStripItem[] Create()
        {
            var file = Button("文件(&F)", "QuickShelfMenuFile", Populate);
            var edit = Button("编辑(&E)", "QuickShelfMenuEdit", PopulateEdit);
            var view = Button("查看(&V)", "QuickShelfMenuView", PopulateView);
            return new ToolStripItem[]
            {
                file, edit, view, new ToolStripSeparator()
            };
        }

        public static void Attach(ToolStrip toolbar)
        {
            if (toolbar == null) return;
            var items = Create();
            for (int i = items.Length - 1; i >= 0; i--)
                toolbar.Items.Insert(0, items[i]);
        }

        private static ToolStripDropDownButton Button(string text, string tag,
            Action<ToolStripItemCollection> populate)
        {
            var button = new ToolStripDropDownButton(text)
            {
                Tag = tag,
                ShowDropDownArrow = false,
                AutoToolTip = false,
                Padding = new Padding(7, 0, 7, 0)
            };
            button.DropDownOpening += (sender, args) =>
            {
                button.DropDownItems.Clear();
                populate(button.DropDownItems);
            };
            // Keep the drop-down list in the normal light theme so the labels
            // stay readable; only the toolbar row itself is dark.
            button.DropDown.RenderMode = ToolStripRenderMode.System;
            return button;
        }

        private static void PopulateEdit(ToolStripItemCollection drop)
        {
            bool hasDocument = RhinoDoc.ActiveDoc != null;
            drop.Add(Item("撤销(&U)", "undo", "Undo", "Ctrl+Z",
                hasDocument));
            drop.Add(Item("重做(&R)", "redo", "Redo", "Ctrl+Y",
                hasDocument));
            drop.Add(new ToolStripSeparator());
            drop.Add(Item("剪切(&T)", "cut", "Cut", "Ctrl+X",
                hasDocument));
            drop.Add(Item("复制(&C)", "copyItem", "Copy", "Ctrl+C",
                hasDocument));
            drop.Add(Item("粘贴(&P)", "paste", "Paste", "Ctrl+V",
                hasDocument));
            drop.Add(Item("删除(&D)", "delete", "Delete", "Delete",
                hasDocument));
            drop.Add(new ToolStripSeparator());
            drop.Add(Item("全选(&A)", "selAll", "SelAll", "Ctrl+A",
                hasDocument));
            drop.Add(Item("取消选择(&N)", "selNone", "SelNone",
                "Esc", hasDocument));
            drop.Add(new ToolStripSeparator());
            drop.Add(Item("物件属性(&P)...", "properties",
                "Properties", null, hasDocument));
        }

        private static void PopulateView(ToolStripItemCollection drop)
        {
            bool hasDocument = RhinoDoc.ActiveDoc != null;
            drop.Add(Macro("缩放全部(&E)", "zoomExtents",
                "_Zoom _Extents", null, hasDocument));
            drop.Add(Macro("缩放选取(&S)", "zoomSelected",
                "_Zoom _Selected", null, hasDocument));
            drop.Add(new ToolStripSeparator());
            drop.Add(Item("格线(&G)", "grid", "Grid", null,
                hasDocument));
            drop.Add(Item("捕捉(&S)", "snap", "Snap", null,
                hasDocument));
            drop.Add(Item("正交(&O)", "ortho", "Ortho", null,
                hasDocument));
            drop.Add(Item("操作轴(&B)", "gumball", "Gumball", null,
                hasDocument));
            drop.Add(new ToolStripSeparator());
            drop.Add(Item("全屏(&F)", "fullscreen", "Fullscreen",
                null, true));
            drop.Add(new ToolStripSeparator());
            drop.Add(Item("视口属性(&V)...", "viewProperties",
                "ViewportProperties", null, hasDocument));
        }

        private static void Populate(ToolStripItemCollection drop)
        {
            var document = RhinoDoc.ActiveDoc;
            bool hasDocument = document != null;
            bool hasPath = hasDocument &&
                           !string.IsNullOrWhiteSpace(document.Path);

            drop.Add(Item("新建(&N)...", "doc", "New", "Ctrl+N", true));
            drop.Add(Item("打开(&O)...", "open", "Open", "Ctrl+O", true));
            drop.Add(Item("恢复(&V)", "revert", "Revert", null, hasPath));
            drop.Add(new ToolStripSeparator());

            drop.Add(Item("保存文件(&S)", "save", "Save", "Ctrl+S",
                hasDocument));
            drop.Add(Item("最小化保存(&V)...", "saveSmall",
                "SaveSmall", null, hasDocument));
            drop.Add(Item("递增保存(&C)", "incremental",
                "IncrementalSave", null, hasDocument));
            drop.Add(Item("另存为(&A)...", "saveAs", "SaveAs", null,
                hasDocument));
            drop.Add(Item("另存为模板(&M)...", "template",
                "SaveAsTemplate", null, hasDocument));
            drop.Add(Item("另存为副本(&C)...", "copy", "SaveACopy",
                null, hasDocument));
            drop.Add(new ToolStripSeparator());

            drop.Add(Item("插入(&N)...", "insert", "Insert", "Ctrl+I",
                hasDocument));
            drop.Add(Item("导入(&I)...", "import", "Import", null,
                hasDocument));
            var importFrom = Item("从文件导入(&F)...", "importFrom",
                "Import", null, hasDocument);
            importFrom.Click += (sender, args) => ImportFromFile();
            drop.Add(importFrom);
            drop.Add(Item("导出选取的物件(&E)...", "export", "Export",
                null, hasDocument));
            drop.Add(Item("以基点导出(&E)...", "exportOrigin",
                "ExportWithOrigin", null, hasDocument));
            drop.Add(new ToolStripSeparator());

            drop.Add(Item("分工工作(&W)", "worksession",
                "Worksession", null, true));
            drop.Add(new ToolStripSeparator());

            drop.Add(Item("附注(&T)", "notes", "Notes", null,
                hasDocument));
            drop.Add(Item("文件属性(&R)...", "properties",
                "DocumentProperties", null, hasDocument));
            drop.Add(new ToolStripSeparator());

            drop.Add(Item("打印(&P)", "print", "Print", "Ctrl+P",
                hasDocument));
            drop.Add(new ToolStripSeparator());
            drop.Add(Item("退出(&E)", "exit", "Exit", "Ctrl+Q", true));
            drop.Add(new ToolStripSeparator());
            drop.Add(RecentItem());
        }

        private static ToolStripMenuItem Item(string text, string icon,
            string command, string shortcut, bool enabled)
        {
            var item = new ToolStripMenuItem(text)
            {
                Image = RhinoMenuIcons.Get(icon),
                ImageScaling = ToolStripItemImageScaling.None,
                Enabled = enabled
            };
            if (!string.IsNullOrEmpty(shortcut))
                item.ShortcutKeyDisplayString = shortcut;
            item.Click += (sender, args) => Run(command);
            return item;
        }

        private static ToolStripMenuItem Macro(string text, string icon,
            string script, string shortcut, bool enabled)
        {
            var item = new ToolStripMenuItem(text)
            {
                Image = RhinoMenuIcons.Get(icon),
                ImageScaling = ToolStripItemImageScaling.None,
                Enabled = enabled
            };
            if (!string.IsNullOrEmpty(shortcut))
                item.ShortcutKeyDisplayString = shortcut;
            item.Click += (sender, args) => RunScript(script);
            return item;
        }

        private static ToolStripMenuItem RecentItem()
        {
            var recent = new ToolStripMenuItem("最近使用的文件")
            {
                Image = RhinoMenuIcons.Get("clock"),
                ImageScaling = ToolStripItemImageScaling.None
            };

            string[] files;
            try { files = FileSettings.RecentlyOpenedFiles() ?? new string[0]; }
            catch { files = new string[0]; }

            recent.Enabled = files.Length > 0;
            foreach (string path in files.Where(path =>
                         !string.IsNullOrWhiteSpace(path)).Take(15))
            {
                string full = path;
                var entry = new ToolStripMenuItem(Path.GetFileName(full))
                {
                    ToolTipText = full
                };
                entry.Click += (sender, args) => Open(full);
                recent.DropDownItems.Add(entry);
            }
            return recent;
        }

        /// <summary>Runs a Rhino command by its English name.</summary>
        public static void Run(string englishName)
        {
            if (string.IsNullOrWhiteSpace(englishName)) return;
            RunScript(englishName.StartsWith("_", StringComparison.Ordinal)
                ? englishName
                : "_" + englishName);
        }

        public static void RunScript(string script)
        {
            if (string.IsNullOrWhiteSpace(script)) return;
            try
            {
                RhinoApp.RunScript(script, false);
            }
            catch (Exception ex)
            {
                Host.Toast("执行 Rhino 命令失败：" + ex.Message);
            }
        }

        public static void Open(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            Run("Open \"" + path.Replace("\"", "") + "\"");
        }

        private static void ImportFromFile()
        {
            using (var dialog = new OpenFileDialog
                   {
                       Title = "从文件导入",
                       Filter = "Rhino 文件 (*.3dm)|*.3dm|" +
                                "所有支持的格式|*.3dm;*.dwg;*.dxf;*.obj;*.stl;" +
                                "*.step;*.stp;*.iges;*.igs;*.skp;*.fbx;*.3ds;" +
                                "*.ply;*.ai;*.svg|所有文件 (*.*)|*.*",
                       CheckFileExists = true
                   })
            {
                if (dialog.ShowDialog() != DialogResult.OK) return;
                Run("_-Import \"" + dialog.FileName.Replace("\"", "") + "\"");
            }
        }
    }

    /// <summary>Small 16 px glyphs so the menu reads like Rhino's own.</summary>
    internal static class RhinoMenuIcons
    {
        private static readonly Dictionary<string, Image> Cache =
            new Dictionary<string, Image>(StringComparer.Ordinal);

        private static readonly Color Ink = Color.FromArgb(64, 68, 76);
        private static readonly Color Blue = Color.FromArgb(58, 118, 190);
        private static readonly Color Coral = Color.FromArgb(226, 92, 72);
        private static readonly Color Green = Color.FromArgb(72, 148, 104);
        private static readonly Color Amber = Color.FromArgb(214, 158, 58);
        private static readonly Color Paper = Color.White;

        public static Image Get(string key)
        {
            if (Cache.TryGetValue(key, out var image)) return image;
            image = Draw(key);
            Cache[key] = image;
            return image;
        }

        private static Image Draw(string key)
        {
            var bitmap = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                switch (key)
                {
                    case "doc": DrawPage(g, Coral); break;
                    case "copy": DrawPage(g, Amber); DrawPage(g, Blue, 3); break;
                    case "template": DrawPage(g, Blue); DrawGrid(g); break;
                    case "insert": DrawPage(g, Green); DrawPlus(g, Green); break;
                    case "open": DrawFolder(g); break;
                    case "revert": DrawRevert(g); break;
                    case "save": DrawFloppy(g, Blue); break;
                    case "saveSmall": DrawFloppy(g, Blue); DrawArrow(g, 10, 12,
                        -1, Green); break;
                    case "incremental": DrawFloppy(g, Blue); DrawPlus(g, Green,
                        10, 11); break;
                    case "saveAs": DrawFloppy(g, Blue); DrawPencil(g); break;
                    case "import": DrawTray(g, Green, true); break;
                    case "importFrom": DrawTray(g, Amber, true); break;
                    case "export": DrawTray(g, Coral, false); break;
                    case "exportOrigin": DrawTray(g, Blue, false); break;
                    case "worksession": DrawLink(g); break;
                    case "notes": DrawNote(g); break;
                    case "properties": DrawGear(g); break;
                    case "print": DrawPrinter(g); break;
                    case "exit": DrawExit(g); break;
                    case "clock": DrawClock(g); break;
                    case "undo": DrawArrowCircle(g, Blue); break;
                    case "redo": DrawArrowCircle(g, Green); break;
                    case "cut": DrawScissors(g); break;
                    case "copyItem": DrawPage(g, Blue); DrawPage(g, Blue, 3); break;
                    case "paste": DrawPage(g, Green); DrawClip(g); break;
                    case "delete": DrawDelete(g); break;
                    case "selAll": DrawSelect(g, true); break;
                    case "selNone": DrawSelect(g, false); break;
                    case "zoomExtents": DrawZoom(g, true); break;
                    case "zoomSelected": DrawZoom(g, false); break;
                    case "grid": DrawGridIcon(g); break;
                    case "snap": DrawSnap(g); break;
                    case "ortho": DrawOrtho(g); break;
                    case "gumball": DrawGumball(g); break;
                    case "fullscreen": DrawFullscreen(g); break;
                    case "viewProperties": DrawGear(g); break;
                    default: DrawPage(g, Ink); break;
                }
            }
            return bitmap;
        }

        private static Pen Pen(Color color, float width = 1.3f)
        {
            var pen = new Pen(color, width)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            return pen;
        }

        private static void DrawPage(Graphics g, Color color, int offset = 0)
        {
            var rect = new Rectangle(3 + offset, 1 + offset, 9, 12);
            using (var brush = new SolidBrush(Paper))
            using (var pen = Pen(color))
            {
                g.FillRectangle(brush, rect);
                g.DrawRectangle(pen, rect);
            }
        }

        private static void DrawGrid(Graphics g)
        {
            using (var pen = Pen(Color.FromArgb(120, Blue), 0.9f))
            {
                g.DrawLine(pen, 5, 5, 10, 5);
                g.DrawLine(pen, 5, 8, 10, 8);
                g.DrawLine(pen, 5, 11, 8, 11);
            }
        }

        private static void DrawPlus(Graphics g, Color color, int x = 9, int y = 10)
        {
            using (var pen = Pen(color, 1.8f))
            {
                g.DrawLine(pen, x - 2, y, x + 2, y);
                g.DrawLine(pen, x, y - 2, x, y + 2);
            }
        }

        private static void DrawFolder(Graphics g)
        {
            using (var brush = new SolidBrush(Amber))
            using (var pen = Pen(Color.FromArgb(176, 120, 32)))
            {
                g.FillRectangle(brush, 1, 4, 14, 9);
                g.FillRectangle(brush, 1, 2, 6, 3);
                g.DrawRectangle(pen, 1, 4, 13, 9);
            }
        }

        private static void DrawRevert(Graphics g)
        {
            using (var pen = Pen(Blue, 1.6f))
            {
                g.DrawArc(pen, 2, 2, 12, 12, 40, 280);
                g.DrawLine(pen, 2, 2, 2, 6);
                g.DrawLine(pen, 2, 2, 6, 2);
            }
        }

        private static void DrawFloppy(Graphics g, Color color)
        {
            using (var brush = new SolidBrush(color))
            using (var white = new SolidBrush(Paper))
            using (var pen = Pen(Color.FromArgb(40, 60, 90), 0.8f))
            {
                g.FillRectangle(brush, 1, 1, 13, 13);
                g.DrawRectangle(pen, 1, 1, 13, 13);
                g.FillRectangle(white, 4, 2, 7, 5);
                g.FillRectangle(white, 3, 9, 9, 5);
                g.DrawRectangle(pen, 3, 9, 9, 5);
            }
        }

        private static void DrawPencil(Graphics g)
        {
            using (var pen = Pen(Coral, 1.6f))
            {
                g.DrawLine(pen, 8, 13, 14, 7);
                g.DrawLine(pen, 9, 14, 15, 8);
                g.DrawLine(pen, 8, 13, 9, 14);
            }
        }

        private static void DrawArrow(Graphics g, int x, int y, int direction,
            Color color)
        {
            using (var pen = Pen(color, 1.6f))
            {
                g.DrawLine(pen, x, y - 3, x, y + 2);
                g.DrawLine(pen, x - 2, y, x, y + 2);
                g.DrawLine(pen, x + 2, y, x, y + 2);
            }
        }

        private static void DrawTray(Graphics g, Color color, bool inbound)
        {
            using (var pen = Pen(color, 1.5f))
            {
                g.DrawLine(pen, 2, 9, 2, 14);
                g.DrawLine(pen, 2, 14, 14, 14);
                g.DrawLine(pen, 14, 14, 14, 9);
                if (inbound)
                {
                    g.DrawLine(pen, 8, 1, 8, 9);
                    g.DrawLine(pen, 5, 6, 8, 9);
                    g.DrawLine(pen, 11, 6, 8, 9);
                }
                else
                {
                    g.DrawLine(pen, 8, 9, 8, 1);
                    g.DrawLine(pen, 5, 4, 8, 1);
                    g.DrawLine(pen, 11, 4, 8, 1);
                }
            }
        }

        private static void DrawLink(Graphics g)
        {
            using (var pen = Pen(Blue, 1.6f))
            {
                g.DrawArc(pen, 1, 5, 8, 7, 90, 180);
                g.DrawArc(pen, 7, 4, 8, 7, 270, 180);
            }
        }

        private static void DrawNote(Graphics g)
        {
            using (var brush = new SolidBrush(Color.FromArgb(252, 226, 140)))
            using (var pen = Pen(Color.FromArgb(180, 140, 40), 1f))
            {
                g.FillRectangle(brush, 2, 2, 12, 12);
                g.DrawRectangle(pen, 2, 2, 11, 11);
                g.DrawLine(pen, 4, 6, 11, 6);
                g.DrawLine(pen, 4, 9, 11, 9);
            }
        }

        private static void DrawGear(Graphics g)
        {
            using (var pen = Pen(Ink, 1.5f))
            {
                g.DrawEllipse(pen, 4, 4, 8, 8);
                g.DrawEllipse(pen, 6, 6, 4, 4);
                for (int i = 0; i < 8; i++)
                {
                    double angle = i * Math.PI / 4;
                    g.DrawLine(pen,
                        8 + (float)(Math.Cos(angle) * 5),
                        8 + (float)(Math.Sin(angle) * 5),
                        8 + (float)(Math.Cos(angle) * 7),
                        8 + (float)(Math.Sin(angle) * 7));
                }
            }
        }

        private static void DrawPrinter(Graphics g)
        {
            using (var brush = new SolidBrush(Color.FromArgb(96, 104, 116)))
            using (var white = new SolidBrush(Paper))
            using (var pen = Pen(Ink, 1f))
            {
                g.FillRectangle(white, 4, 2, 8, 4);
                g.DrawRectangle(pen, 4, 2, 8, 4);
                g.FillRectangle(brush, 1, 6, 14, 7);
                g.FillRectangle(white, 4, 10, 8, 5);
                g.DrawRectangle(pen, 4, 10, 8, 5);
            }
        }

        private static void DrawExit(Graphics g)
        {
            using (var pen = Pen(Coral, 1.6f))
            {
                g.DrawLine(pen, 3, 2, 3, 14);
                g.DrawLine(pen, 3, 2, 9, 2);
                g.DrawLine(pen, 3, 14, 9, 14);
                g.DrawLine(pen, 7, 8, 14, 8);
                g.DrawLine(pen, 11, 5, 14, 8);
                g.DrawLine(pen, 11, 11, 14, 8);
            }
        }

        private static void DrawClock(Graphics g)
        {
            using (var pen = Pen(Ink, 1.4f))
            {
                g.DrawEllipse(pen, 2, 2, 12, 12);
                g.DrawLine(pen, 8, 8, 8, 4);
                g.DrawLine(pen, 8, 8, 11, 9);
            }
        }

        private static void DrawArrowCircle(Graphics g, Color color)
        {
            using (var pen = Pen(color, 1.5f))
            {
                g.DrawArc(pen, 2, 2, 12, 12, 60, 290);
                g.DrawLine(pen, 11, 1, 14, 4);
                g.DrawLine(pen, 14, 4, 11, 7);
            }
        }

        private static void DrawScissors(Graphics g)
        {
            using (var pen = Pen(Ink, 1.3f))
            {
                g.DrawEllipse(pen, 1, 9, 4, 4);
                g.DrawEllipse(pen, 1, 2, 4, 4);
                g.DrawLine(pen, 4, 10, 14, 3);
                g.DrawLine(pen, 4, 5, 14, 12);
            }
        }

        private static void DrawClip(Graphics g)
        {
            using (var pen = Pen(Color.FromArgb(120, 124, 132), 1.2f))
            {
                g.DrawLine(pen, 6, 1, 6, 5);
                g.DrawLine(pen, 10, 1, 10, 5);
                g.DrawLine(pen, 5, 4, 11, 4);
            }
        }

        private static void DrawDelete(Graphics g)
        {
            using (var pen = Pen(Coral, 1.6f))
            {
                g.DrawLine(pen, 3, 3, 13, 13);
                g.DrawLine(pen, 13, 3, 3, 13);
            }
        }

        private static void DrawSelect(Graphics g, bool filled)
        {
            using (var pen = Pen(Blue, 1.2f))
            using (var brush = new SolidBrush(filled
                       ? Color.FromArgb(120, Blue)
                       : Color.Transparent))
            {
                var rect = new Rectangle(2, 2, 12, 12);
                if (filled) g.FillRectangle(brush, rect);
                g.DrawRectangle(pen, rect);
                if (!filled)
                {
                    g.DrawLine(pen, 4, 12, 12, 4);
                }
            }
        }

        private static void DrawZoom(Graphics g, bool extents)
        {
            using (var pen = Pen(Ink, 1.5f))
            {
                g.DrawEllipse(pen, 2, 2, 8, 8);
                g.DrawLine(pen, 9, 9, 14, 14);
                if (extents)
                {
                    g.DrawLine(pen, 4, 6, 8, 6);
                    g.DrawLine(pen, 6, 4, 6, 8);
                }
                else
                {
                    g.FillEllipse(Brushes.Black, 5, 5, 3, 3);
                }
            }
        }

        private static void DrawGridIcon(Graphics g)
        {
            using (var pen = Pen(Ink, 1.1f))
            {
                g.DrawRectangle(pen, 2, 2, 12, 12);
                for (int i = 1; i < 3; i++)
                {
                    g.DrawLine(pen, 2 + i * 4, 2, 2 + i * 4, 14);
                    g.DrawLine(pen, 2, 2 + i * 4, 14, 2 + i * 4);
                }
            }
        }

        private static void DrawSnap(Graphics g)
        {
            using (var pen = Pen(Coral, 1.5f))
            {
                g.DrawLine(pen, 2, 12, 12, 2);
                g.DrawLine(pen, 8, 12, 12, 8);
                g.DrawEllipse(pen, 9, 2, 4, 4);
            }
        }

        private static void DrawOrtho(Graphics g)
        {
            using (var pen = Pen(Blue, 1.5f))
            {
                g.DrawLine(pen, 2, 13, 14, 13);
                g.DrawLine(pen, 2, 13, 2, 2);
                g.DrawLine(pen, 2, 8, 8, 8);
                g.DrawLine(pen, 8, 8, 8, 13);
            }
        }

        private static void DrawGumball(Graphics g)
        {
            using (var pen = Pen(Green, 1.5f))
            {
                g.DrawLine(pen, 8, 8, 14, 8);
                g.DrawLine(pen, 8, 8, 8, 2);
                g.DrawLine(pen, 8, 8, 3, 12);
                g.DrawLine(pen, 12, 6, 14, 8);
                g.DrawLine(pen, 12, 10, 14, 8);
            }
        }

        private static void DrawFullscreen(Graphics g)
        {
            using (var pen = Pen(Ink, 1.4f))
            {
                g.DrawLine(pen, 2, 6, 2, 2);
                g.DrawLine(pen, 2, 2, 6, 2);
                g.DrawLine(pen, 10, 2, 14, 2);
                g.DrawLine(pen, 14, 2, 14, 6);
                g.DrawLine(pen, 14, 10, 14, 14);
                g.DrawLine(pen, 14, 14, 10, 14);
                g.DrawLine(pen, 6, 14, 2, 14);
                g.DrawLine(pen, 2, 14, 2, 10);
            }
        }
    }
}
