using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Grasshopper;
using Grasshopper.Kernel;

namespace QuickShelf
{
    internal sealed class FavouriteIconsPanel : Panel
    {
        private const string DefaultLeft = "（默认图标）";
        private const string NoRight = "（无 · 单图标）";
        private const string AutoPort = "（自动）";
        private const string CustomIcon = "自定义图片…";

        private readonly List<Part> _parts = new List<Part>();
        private readonly ComboBox _left;
        private readonly ComboBox _right;
        private readonly PortCard _input;
        private readonly PortCard _output;
        private readonly PreviewBox _preview;
        private readonly string _fallbackIcon;
        private string _leftIcon;
        private string _rightIcon;
        private string _leftName;
        private string _rightName;
        private bool _loading = true;

        public string LeftIcon => _leftIcon;
        public string RightIcon => _rightIcon;
        public string LeftIconName => _leftName;
        public string RightIconName => _rightName;
        public string PreferredInput => _input.Choice?.Label;
        public string PreferredOutput => _output.Choice?.Label;
        public int PreferredInputObject => _input.Choice?.ObjectIndex ?? -1;
        public int PreferredInputPort => _input.Choice?.PortIndex ?? -1;
        public int PreferredOutputObject => _output.Choice?.ObjectIndex ?? -1;
        public int PreferredOutputPort => _output.Choice?.PortIndex ?? -1;

        public FavouriteIconsPanel(IList<IGH_DocumentObject> objects, ShelfItem existing,
            int width)
        {
            BackColor = Brand.Paper;
            Width = width;
            Height = 292;

            existing ??= new ShelfItem();
            _leftIcon = existing.LeftIcon;
            _rightIcon = existing.RightIcon;
            _leftName = existing.LeftIconName;
            _rightName = existing.RightIconName;
            _fallbackIcon = existing.Icon;

            for (int i = 0; i < (objects?.Count ?? 0); i++)
            {
                _parts.Add(new Part
                {
                    Index = i,
                    Object = objects[i],
                    Label = PartLabel(objects[i], i)
                });
            }
            if (_parts.Count == 0 && existing.Objects != null)
            {
                var restored = PartsFromItem(existing);
                for (int i = 0; i < restored.Count; i++)
                {
                    _parts.Add(new Part
                    {
                        Index = i,
                        Object = restored[i],
                        Label = PartLabel(restored[i], i)
                    });
                }
            }

            AddLabel("左侧图标", 0, 3);
            _left = Combo(92, 0, width - 92);
            _left.Items.Add(DefaultLeft);
            foreach (var part in _parts)
                if (part.Object != null) _left.Items.Add(part.Label);
            _left.Items.Add(CustomIcon);
            _left.SelectedIndexChanged += (s, e) => OnLeftChanged();
            Controls.Add(_left);

            AddLabel("右侧图标", 0, 35);
            _right = Combo(92, 32, width - 92);
            _right.Items.Add(NoRight);
            foreach (var part in _parts)
                if (part.Object != null) _right.Items.Add(part.Label);
            _right.Items.Add(CustomIcon);
            _right.SelectedIndexChanged += (s, e) => OnRightChanged();
            Controls.Add(_right);

            AddLabel("首选端口", 0, 68);
            int cardWidth = Math.Max(120, (width - 8) / 2);
            _input = new PortCard(true, AutoPort)
            {
                Location = new Point(0, 88),
                Size = new Size(cardWidth, 92)
            };
            _input.PickRequested += PickInputPort;
            _input.Cleared += () => _input.Choice = null;
            Controls.Add(_input);

            _output = new PortCard(false, AutoPort)
            {
                Location = new Point(cardWidth + 8, 88),
                Size = new Size(cardWidth, 92)
            };
            _output.PickRequested += PickOutputPort;
            _output.Cleared += () => _output.Choice = null;
            Controls.Add(_output);

            _preview = new PreviewBox
            {
                Location = new Point(0, 190),
                Size = new Size(248, 96),
                BackColor = Color.White
            };
            Controls.Add(_preview);

            Controls.Add(new Label
            {
                Location = new Point(258, 190),
                Size = new Size(Math.Max(80, width - 258), 96),
                ForeColor = Brand.Grey,
                Font = new Font("Segoe UI", 8.25f),
                Text = "左侧预览即收藏栏里\n看到的样子。\n\n" +
                       "单击端口卡片，再到画布\n上点选电池的端口；右键\n卡片可恢复为自动。"
            });

            SelectExisting(existing);
            RefreshPreview();
            _loading = false;
        }

        public void ApplyTo(ShelfItem item)
        {
            if (item == null) return;
            item.LeftIcon = _leftIcon;
            item.RightIcon = _rightIcon;
            item.LeftIconName = _leftName;
            item.RightIconName = _rightName;
            item.PreferredInput = PreferredInput;
            item.PreferredOutput = PreferredOutput;
            item.PreferredInputObject = PreferredInputObject;
            item.PreferredInputPort = PreferredInputPort;
            item.PreferredOutputObject = PreferredOutputObject;
            item.PreferredOutputPort = PreferredOutputPort;
            if (item.PreferredInputObject >= 0 || item.PreferredOutputObject >= 0)
                item.PortIndex = -1;
        }

        public static List<IGH_DocumentObject> PartsFromItem(ShelfItem item)
        {
            var list = new List<IGH_DocumentObject>();
            if (item?.Objects == null) return list;
            foreach (var data in item.Objects)
            {
                IGH_DocumentObject obj = null;
                try { obj = Instances.ComponentServer?.EmitObject(data.Guid); }
                catch { }
                if (obj == null && !string.IsNullOrEmpty(data.TypeName))
                {
                    try
                    {
                        var type = Type.GetType(data.TypeName, false);
                        if (type != null &&
                            typeof(IGH_DocumentObject).IsAssignableFrom(type))
                            obj = (IGH_DocumentObject)Activator.CreateInstance(type);
                    }
                    catch
                    {
                    }
                }
                if (obj != null)
                {
                    try { if (obj.Attributes == null) obj.CreateAttributes(); }
                    catch { }
                }
                list.Add(obj);
            }
            return list;
        }

        private void PickInputPort()
        {
            CanvasHook.BeginPortPick(true, (guid, port, name) =>
            {
                int objectIndex = IndexOf(guid);
                _input.Choice = new PortChoice
                {
                    ObjectIndex = objectIndex,
                    PortIndex = port,
                    Label = LabelFor(objectIndex, name)
                };
            });
            StepAsideForPick();
        }

        private void PickOutputPort()
        {
            CanvasHook.BeginPortPick(false, (guid, port, name) =>
            {
                int objectIndex = IndexOf(guid);
                _output.Choice = new PortChoice
                {
                    ObjectIndex = objectIndex,
                    PortIndex = port,
                    Label = LabelFor(objectIndex, name)
                };
            });
            StepAsideForPick();
        }

        /// <summary>
        /// The properties window sits on top of the canvas, so a click meant
        /// for a port would hit the window instead. Hide it for the duration
        /// of the pick and bring it back afterwards.
        /// </summary>
        private void StepAsideForPick()
        {
            var hidden = new List<Form>();
            var properties = FindForm();
            var library = LibraryForm.Current as Form;
            foreach (var form in new[] { properties, library })
            {
                if (form == null || form.IsDisposed || !form.Visible) continue;
                if (hidden.Contains(form)) continue;
                try
                {
                    form.Hide();
                    hidden.Add(form);
                }
                catch
                {
                }
            }
            if (hidden.Count == 0) return;

            // Hiding our own windows can leave Rhino's viewport in front of
            // the canvas. Bring Grasshopper forward so the next click lands
            // where the user expects.
            CanvasHook.FocusCanvas();

            FormClosingEventHandler drop = null;

            void Restore()
            {
                CanvasHook.PortPickEnded -= Restore;
                if (drop != null)
                    foreach (var form in hidden) form.FormClosing -= drop;
                // Owners first: a WinForms owner that is still hidden keeps
                // its owned windows hidden as well.
                for (int i = hidden.Count - 1; i >= 0; i--)
                {
                    var form = hidden[i];
                    if (form.IsDisposed) continue;
                    WindowLayering.Show(form, false);
                }
                var front = properties ?? library;
                if (front == null || front.IsDisposed) return;
                WindowLayering.Raise(front);
            }

            drop = (s, e) => CanvasHook.PortPickEnded -= Restore;
            foreach (var form in hidden) form.FormClosing += drop;
            CanvasHook.PortPickEnded += Restore;
        }

        private int IndexOf(Guid guid)
        {
            foreach (var part in _parts)
                if (part.Object != null && part.Object.ComponentGuid == guid)
                    return part.Index;
            return -1;
        }

        private string LabelFor(int objectIndex, string portName)
        {
            foreach (var part in _parts)
                if (part.Index == objectIndex && part.Object != null)
                    return part.Label + " · " + portName;
            return portName ?? AutoPort;
        }

        private void SelectExisting(ShelfItem existing)
        {
            _left.SelectedIndex = 0;
            _right.SelectedIndex = 0;

            if (!string.IsNullOrEmpty(_leftIcon))
            {
                int index = FindPart(_leftName);
                if (index >= 0) _left.SelectedIndex = index + 1;
                else if (_left.Items.Contains(CustomIcon))
                    _left.SelectedIndex = _left.Items.Count - 1;
            }
            if (!string.IsNullOrEmpty(_rightIcon))
            {
                int index = FindPart(_rightName);
                if (index >= 0) _right.SelectedIndex = index + 1;
                else if (_right.Items.Contains(CustomIcon))
                    _right.SelectedIndex = _right.Items.Count - 1;
            }

            _input.Choice = existing.PreferredInputObject >= 0
                ? new PortChoice
                {
                    ObjectIndex = existing.PreferredInputObject,
                    PortIndex = existing.PreferredInputPort,
                    Label = existing.PreferredInput ?? AutoPort
                }
                : null;
            _output.Choice = existing.PreferredOutputObject >= 0
                ? new PortChoice
                {
                    ObjectIndex = existing.PreferredOutputObject,
                    PortIndex = existing.PreferredOutputPort,
                    Label = existing.PreferredOutput ?? AutoPort
                }
                : null;
        }

        private int FindPart(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return -1;
            int iconIndex = 0;
            foreach (var part in _parts)
            {
                if (part.Object == null) continue;
                if (string.Equals(part.Label, name, StringComparison.OrdinalIgnoreCase))
                    return iconIndex;
                iconIndex++;
            }
            return -1;
        }

        private void OnLeftChanged()
        {
            if (_loading) return;
            int index = _left.SelectedIndex;
            if (index <= 0)
            {
                _leftIcon = null;
                _leftName = null;
            }
            else if (index == _left.Items.Count - 1 &&
                     string.Equals(_left.Items[index] as string, CustomIcon))
            {
                string base64 = PickImage();
                if (base64 == null)
                {
                    RestoreLeftSelection();
                }
                else
                {
                    _leftIcon = base64;
                    _leftName = CustomIcon;
                }
            }
            else
            {
                var part = PartAt(index - 1);
                if (part != null)
                {
                    _leftIcon = Encode(part.Object);
                    _leftName = part.Label;
                }
            }
            RefreshPreview();
        }

        private void OnRightChanged()
        {
            if (_loading) return;
            int index = _right.SelectedIndex;
            if (index <= 0)
            {
                _rightIcon = null;
                _rightName = null;
            }
            else if (index == _right.Items.Count - 1 &&
                     string.Equals(_right.Items[index] as string, CustomIcon))
            {
                string base64 = PickImage();
                if (base64 == null)
                {
                    RestoreRightSelection();
                }
                else
                {
                    _rightIcon = base64;
                    _rightName = CustomIcon;
                }
            }
            else
            {
                var part = PartAt(index - 1);
                if (part != null)
                {
                    _rightIcon = Encode(part.Object);
                    _rightName = part.Label;
                }
            }
            RefreshPreview();
        }

        private void RestoreLeftSelection()
        {
            _loading = true;
            int index = FindPart(_leftName);
            _left.SelectedIndex = index >= 0 ? index + 1 : 0;
            _loading = false;
        }

        private void RestoreRightSelection()
        {
            _loading = true;
            int index = FindPart(_rightName);
            _right.SelectedIndex = index >= 0 ? index + 1 : 0;
            _loading = false;
        }

        private Part PartAt(int iconIndex)
        {
            int i = 0;
            foreach (var part in _parts)
            {
                if (part.Object == null) continue;
                if (i == iconIndex) return part;
                i++;
            }
            return null;
        }

        private void RefreshPreview()
        {
            _preview.LeftIcon = _leftIcon;
            _preview.RightIcon = _rightIcon;
            _preview.FallbackIcon = _fallbackIcon;
            _preview.Invalidate();
        }

        private static string PickImage()
        {
            using (var dialog = new OpenFileDialog
            {
                Title = "选择图标",
                Filter = "图片|*.png;*.jpg;*.jpeg;*.bmp;*.gif|所有文件|*.*"
            })
            {
                if (dialog.ShowDialog() != DialogResult.OK) return null;
                try
                {
                    using (var source = new Bitmap(dialog.FileName))
                    {
                        int max = 96;
                        if (source.Width <= max && source.Height <= max)
                            return StarterLibrary.EncodeIcon(source);

                        float scale = Math.Min(max / (float)source.Width,
                            max / (float)source.Height);
                        int w = Math.Max(1, (int)(source.Width * scale));
                        int h = Math.Max(1, (int)(source.Height * scale));
                        using (var scaled = new Bitmap(w, h))
                        using (var g = Graphics.FromImage(scaled))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.Clear(Color.Transparent);
                            g.DrawImage(source, 0, 0, w, h);
                            return StarterLibrary.EncodeIcon(scaled);
                        }
                    }
                }
                catch
                {
                    return null;
                }
            }
        }

        private static string Encode(IGH_DocumentObject obj)
        {
            try { return StarterLibrary.EncodeIcon(obj?.Icon_24x24); }
            catch { return null; }
        }

        private static string PartLabel(IGH_DocumentObject obj, int index)
        {
            if (obj == null) return "（缺失）";
            string name = string.IsNullOrWhiteSpace(obj.NickName) ? obj.Name : obj.NickName;
            if (string.IsNullOrWhiteSpace(name)) name = obj.GetType().Name;
            return name;
        }

        private static string PortName(IGH_Param param, int index)
        {
            string name = param?.NickName;
            if (string.IsNullOrWhiteSpace(name)) name = param?.Name;
            if (string.IsNullOrWhiteSpace(name)) name = "端口 " + index;
            return name;
        }

        private void AddLabel(string text, int x, int y)
        {
            var label = new Label
            {
                Text = text,
                Location = new Point(x, y),
                AutoSize = true,
                ForeColor = Brand.Grey
            };
            Controls.Add(label);
        }

        private static ComboBox Combo(int x, int y, int width)
        {
            return new ComboBox
            {
                Location = new Point(x, y),
                Width = width,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", 9.75f),
                BackColor = Color.White
            };
        }

        private sealed class Part
        {
            public int Index;
            public IGH_DocumentObject Object;
            public string Label;
        }

        /// <summary>
        /// A card that shows the chosen preferred port and offers two ways to
        /// set it: click the card and pick the port on the canvas, or clear
        /// back to automatic.
        /// </summary>
        private sealed class PortCard : Control
        {
            private readonly bool _inputs;
            private readonly string _auto;
            private PortChoice _choice;
            private bool _hover;

            public event Action PickRequested;
            public event Action Cleared;

            public PortCard(bool inputs, string auto)
            {
                _inputs = inputs;
                _auto = auto;
                SetStyle(ControlStyles.AllPaintingInWmPaint |
                         ControlStyles.OptimizedDoubleBuffer |
                         ControlStyles.UserPaint, true);
                Cursor = Cursors.Hand;
                BackColor = Brand.Paper;
            }

            public PortChoice Choice
            {
                get => _choice;
                set
                {
                    _choice = value;
                    Invalidate();
                }
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                base.OnMouseEnter(e);
                _hover = true;
                Invalidate();
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                _hover = false;
                Invalidate();
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (e.Button == MouseButtons.Right)
                {
                    Choice = null;
                    Cleared?.Invoke();
                    return;
                }
                if (e.Button == MouseButtons.Left) PickRequested?.Invoke();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(BackColor);

                var card = new Rectangle(0, 0, Width - 1, Height - 1);
                using (var path = Rounded(card, 6))
                using (var brush = new SolidBrush(_hover
                           ? Color.FromArgb(255, 246, 242)
                           : Color.White))
                using (var pen = new Pen(_choice == null
                           ? Brand.Line
                           : Brand.Coral, _hover ? 1.5f : 1.2f))
                {
                    g.FillPath(brush, path);
                    g.DrawPath(pen, path);
                }

                using (var brush = new SolidBrush(Brand.Grey))
                    g.DrawString(_inputs ? "首选输入" : "首选输出",
                        new Font("Segoe UI Semibold", 8.25f), brush, 8, 6);

                string value = _choice?.Label;
                if (string.IsNullOrWhiteSpace(value)) value = _auto;
                var valueRect = new Rectangle(8, 24, Math.Max(20, Width - 16), 30);
                TextRenderer.DrawText(g, value,
                    new Font("Segoe UI", 9f), valueRect,
                    _choice == null ? Brand.Grey : Brand.Ink,
                    TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis |
                    TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(g,
                    _choice == null ? "单击后在画布点选端口" : "单击重选 · 右键自动",
                    new Font("Segoe UI", 7.5f),
                    new Rectangle(8, Height - 22, Math.Max(20, Width - 16), 18),
                    Brand.Grey,
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }

            private static GraphicsPath Rounded(Rectangle rect, int radius)
            {
                var path = new GraphicsPath();
                int d = radius * 2;
                path.AddArc(rect.X, rect.Y, d, d, 180, 90);
                path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
                path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
                path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                return path;
            }
        }

        private sealed class PortChoice
        {
            public int ObjectIndex = -1;
            public int PortIndex = -1;
            public string Label;
            public override string ToString() => Label ?? "";
        }

        private sealed class PreviewBox : Control
        {
            private string _leftIcon;
            private string _rightIcon;
            private string _fallbackIcon;
            private Bitmap _leftBitmap;
            private Bitmap _rightBitmap;
            private Bitmap _fallbackBitmap;

            public string LeftIcon
            {
                get => _leftIcon;
                set
                {
                    _leftIcon = value;
                    _leftBitmap?.Dispose();
                    _leftBitmap = StarterLibrary.DecodeIcon(value);
                    Invalidate();
                }
            }

            public string RightIcon
            {
                get => _rightIcon;
                set
                {
                    _rightIcon = value;
                    _rightBitmap?.Dispose();
                    _rightBitmap = StarterLibrary.DecodeIcon(value);
                    Invalidate();
                }
            }

            public string FallbackIcon
            {
                get => _fallbackIcon;
                set
                {
                    _fallbackIcon = value;
                    _fallbackBitmap?.Dispose();
                    _fallbackBitmap = StarterLibrary.DecodeIcon(value);
                    Invalidate();
                }
            }

            public PreviewBox()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint |
                         ControlStyles.OptimizedDoubleBuffer |
                         ControlStyles.UserPaint, true);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(BackColor);

                var frame = new RectangleF(8, 26, Width - 16, Height - 32);
                using (var path = Rounded(frame, 8))
                using (var brush = new SolidBrush(Color.FromArgb(16, Brand.Coral)))
                using (var pen = new Pen(Color.FromArgb(140, Brand.Coral), 1.4f))
                {
                    g.FillPath(brush, path);
                    g.DrawPath(pen, path);
                }

                var left = _leftBitmap;
                var right = _rightBitmap;
                if (left == null && right == null)
                {
                    var single = _fallbackBitmap;
                    if (single != null)
                        g.DrawImage(single, new Rectangle(Width / 2 - 16, 6, 32, 32));
                    return;
                }

                int size = 30;
                if (left != null && right != null)
                {
                    g.DrawImage(left, new Rectangle(Width / 2 - size - 3, 6, size, size));
                    g.DrawImage(right, new Rectangle(Width / 2 + 3, 6, size, size));
                }
                else
                {
                    var icon = left ?? right;
                    g.DrawImage(icon, new Rectangle(Width / 2 - size / 2, 6, size, size));
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _leftBitmap?.Dispose();
                    _rightBitmap?.Dispose();
                    _fallbackBitmap?.Dispose();
                    _leftBitmap = null;
                    _rightBitmap = null;
                    _fallbackBitmap = null;
                }
                base.Dispose(disposing);
            }

            private static GraphicsPath Rounded(RectangleF rect, float radius)
            {
                var path = new GraphicsPath();
                float d = radius * 2;
                path.AddArc(rect.X, rect.Y, d, d, 180, 90);
                path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
                path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
                path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                return path;
            }
        }
    }
}
