using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Rhino;
using Rhino.ApplicationSettings;
using Rhino.Commands;

namespace QuickShelf
{
    /// <summary>
    /// A compact copy of Rhino's command window, embedded in the viewport
    /// pane. It reads Rhino's real history and prompt, executes through
    /// RhinoApp.RunScript, and forwards answers to an active command through
    /// SendKeystrokes, so command logic stays entirely inside Rhino.
    /// </summary>
    internal sealed class RhinoCommandBar : UserControl
    {
        public const int PreferredHeight = 164;
        public const int MinimumHeight = 96;
        internal static readonly Color Surface = Color.FromArgb(30, 32, 36);

        private readonly RichTextBox _history;
        private readonly ComboBox _input;
        private readonly Label _prompt;
        private readonly FlowLayoutPanel _options;
        private readonly Timer _timer;
        private readonly List<string> _submitted = new List<string>();
        private string _lastHistory;
        private string _promptDefault = "";
        private int _historyIndex = -1;
        private string _livePrompt = "";
        private List<string> _liveOptions = new List<string>();
        private bool _subscribed;

        public RhinoCommandBar()
        {
            BackColor = Surface;
            Padding = new Padding(6, 4, 6, 4);
            MinimumSize = new Size(180, MinimumHeight);

            _history = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = Surface,
                ForeColor = Color.Gainsboro,
                Font = new Font("Consolas", 9f),
                DetectUrls = false,
                ScrollBars = RichTextBoxScrollBars.Vertical,
                WordWrap = true,
                TabStop = false
            };
            _history.MouseDown += (s, e) =>
            {
                if (e.Button == MouseButtons.Left) FocusPrompt();
            };

            _prompt = new Label
            {
                Text = "命令:",
                AutoSize = false,
                Width = 42,
                Dock = DockStyle.Left,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Color.Gainsboro,
                BackColor = Surface,
                Font = new Font("Segoe UI", 9f)
            };

            _input = new ComboBox
            {
                Dock = DockStyle.Fill,
                FlatStyle = FlatStyle.Flat,
                DropDownStyle = ComboBoxStyle.DropDown,
                AutoCompleteMode = AutoCompleteMode.SuggestAppend,
                AutoCompleteSource = AutoCompleteSource.ListItems,
                Font = new Font("Consolas", 10f),
                BackColor = Color.FromArgb(44, 47, 53),
                ForeColor = Color.White
            };
            _input.KeyDown += OnInputKeyDown;
            _input.KeyPress += OnInputKeyPress;

            var clear = new Button
            {
                Text = "清屏",
                Dock = DockStyle.Right,
                Width = 48,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(44, 47, 53),
                ForeColor = Color.Gainsboro,
                TabStop = false
            };
            clear.FlatAppearance.BorderColor = Color.FromArgb(72, 76, 84);
            clear.Click += (s, e) => ClearHistory();

            var cancel = new Button
            {
                Text = "Esc",
                Dock = DockStyle.Right,
                Width = 44,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(44, 47, 53),
                ForeColor = Color.Gainsboro,
                TabStop = false
            };
            cancel.FlatAppearance.BorderColor = Color.FromArgb(72, 76, 84);
            cancel.Click += (s, e) => CancelCommand();

            var inputRow = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 30,
                BackColor = Surface
            };
            inputRow.Controls.Add(_input);
            inputRow.Controls.Add(cancel);
            inputRow.Controls.Add(clear);
            inputRow.Controls.Add(_prompt);

            _options = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 26,
                WrapContents = false,
                AutoScroll = true,
                FlowDirection = FlowDirection.LeftToRight,
                BackColor = Color.FromArgb(36, 38, 43),
                Padding = new Padding(2, 2, 2, 2),
                Visible = false
            };

            Controls.Add(_history);
            Controls.Add(_options);
            Controls.Add(inputRow);

            _timer = new Timer { Interval = 350 };
            _timer.Tick += (s, e) => RefreshFromRhino();
            Load += (s, e) =>
            {
                LoadCommands();
                ApplyAppearance();
                SubscribePrompt();
                RefreshFromRhino(true);
                if (Visible) _timer.Start();
            };
            // Polling Rhino's history costs nothing while the strip is hidden,
            // so only run the timer when the bar is actually on screen.
            VisibleChanged += (s, e) =>
            {
                if (!IsHandleCreated) return;
                if (Visible)
                {
                    RefreshFromRhino(true);
                    _timer.Start();
                }
                else
                {
                    _timer.Stop();
                }
            };
            HandleDestroyed += (s, e) => _timer.Stop();
        }

        internal string HistoryText => _history.Text;
        internal string PromptText => _prompt.Text;
        internal ComboBox InputBox => _input;
        internal FlowLayoutPanel OptionsPanel => _options;
        internal static int CommandNameCount { get; private set; }

        internal void FocusPrompt()
        {
            try
            {
                _input.Focus();
                _input.SelectionStart = _input.Text.Length;
            }
            catch
            {
            }
        }

        internal void RefreshNow()
        {
            RefreshFromRhino(true);
        }

        internal void Submit(string text)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0)
            {
                // Rhino repeats the previous command on a bare Enter.
                if (_submitted.Count == 0) return;
                text = _submitted[_submitted.Count - 1];
            }
            try
            {
                if (Command.InCommand())
                    RhinoApp.SendKeystrokes(text, true);
                else
                    RhinoApp.RunScript(text, false);
                Remember(text);
                _input.Text = "";
                RefreshFromRhino(true);
            }
            catch (Exception ex)
            {
                AppendLine("命令执行失败: " + ex.Message);
            }
        }

        internal void CancelCommand()
        {
            try
            {
                RhinoApp.SendKeystrokes("\u001b", false);
            }
            catch
            {
            }
            try
            {
                if (Command.InCommand())
                {
                    IntPtr main = RhinoApp.MainWindowHandle();
                    if (main != IntPtr.Zero)
                    {
                        PostMessage(main, 0x0100, (IntPtr)0x1B, IntPtr.Zero);
                        PostMessage(main, 0x0101, (IntPtr)0x1B, IntPtr.Zero);
                    }
                }
            }
            catch
            {
            }
            RefreshFromRhino(true);
        }

        internal void ClearHistory()
        {
            try { RhinoApp.ClearCommandHistoryWindow(); }
            catch
            {
            }
            _history.Clear();
            _lastHistory = "";
        }

        private void OnInputKeyPress(object sender, KeyPressEventArgs e)
        {
            if (e.KeyChar == (char)Keys.Escape)
            {
                e.Handled = true;
                CancelCommand();
            }
        }

        private void OnInputKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                Submit(_input.Text);
                return;
            }
            if (e.KeyCode == Keys.Tab)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                CompleteCommand();
                return;
            }
            if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                CancelCommand();
                return;
            }
            if (e.KeyCode == Keys.Up && !_input.DroppedDown)
            {
                e.SuppressKeyPress = true;
                StepHistory(1);
                return;
            }
            if (e.KeyCode == Keys.Down && !_input.DroppedDown)
            {
                e.SuppressKeyPress = true;
                StepHistory(-1);
            }
        }

        /// <summary>
        /// Tab cycles through the command list entries that start with what is
        /// already typed, the same way Rhino's command line completes names.
        /// </summary>
        private void CompleteCommand()
        {
            string typed = (_input.Text ?? "").Trim();
            if (typed.Length == 0) return;
            string current = _input.Text;
            int start = 0;
            for (int i = 0; i < _input.Items.Count; i++)
            {
                string name = _input.Items[i] as string;
                if (string.IsNullOrEmpty(name) ||
                    !name.StartsWith(typed, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (string.Equals(name, current, StringComparison.OrdinalIgnoreCase))
                {
                    start = i + 1;
                    continue;
                }
                if (i < start) continue;
                _input.Text = name;
                _input.SelectionStart = _input.Text.Length;
                return;
            }
            for (int i = 0; i < Math.Min(start, _input.Items.Count); i++)
            {
                string name = _input.Items[i] as string;
                if (string.IsNullOrEmpty(name) ||
                    !name.StartsWith(typed, StringComparison.OrdinalIgnoreCase))
                    continue;
                _input.Text = name;
                _input.SelectionStart = _input.Text.Length;
                return;
            }
        }

        private void StepHistory(int delta)
        {
            if (_submitted.Count == 0) return;
            _historyIndex = Math.Max(-1,
                Math.Min(_submitted.Count - 1, _historyIndex + delta));
            if (_historyIndex < 0)
            {
                _input.Text = "";
            }
            else
            {
                _input.Text = _submitted[_submitted.Count - 1 - _historyIndex];
                _input.SelectionStart = _input.Text.Length;
            }
        }

        private void Remember(string text)
        {
            if (_submitted.Count == 0 ||
                !string.Equals(_submitted[_submitted.Count - 1], text,
                    StringComparison.Ordinal))
                _submitted.Add(text);
            if (_submitted.Count > 100)
                _submitted.RemoveAt(0);
            _historyIndex = -1;
        }

        private void LoadCommands()
        {
            try
            {
                string[] names = Command.GetCommandNames(true, true);
                if (names == null) return;
                var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                _input.BeginUpdate();
                try
                {
                    _input.Items.Clear();
                    foreach (string name in names)
                    {
                        if (string.IsNullOrWhiteSpace(name)) continue;
                        if (unique.Add(name)) _input.Items.Add(name);
                    }
                }
                finally
                {
                    _input.EndUpdate();
                }
                CommandNameCount = _input.Items.Count;
            }
            catch
            {
                CommandNameCount = 0;
            }
        }

        private void ApplyAppearance()
        {
            try
            {
                Color back = AppearanceSettings.CommandPromptBackgroundColor;
                Color fore = AppearanceSettings.CommandPromptTextColor;
                if (back.IsEmpty) back = Surface;
                if (fore.IsEmpty) fore = Color.Gainsboro;
                _history.BackColor = back;
                _history.ForeColor = fore;
                _prompt.BackColor = back;
                _prompt.ForeColor = fore;
                BackColor = back;
                _options.BackColor = ControlPaint.Dark(back, 0.06f);
                int size = AppearanceSettings.CommandPromptFontSize;
                if (size >= 7 && size <= 24)
                    _history.Font = new Font("Consolas", size);
            }
            catch
            {
            }
        }

        private void RefreshFromRhino(bool force = false)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                string text = RhinoApp.CommandHistoryWindowText ?? "";
                string prompt = _livePrompt;
                if (string.IsNullOrWhiteSpace(prompt))
                    prompt = RhinoApp.CommandPrompt ?? "";
                if (string.IsNullOrWhiteSpace(prompt))
                    prompt = _promptDefault;
                prompt = (prompt ?? "").Trim();
                if (prompt.Length > 0 && !prompt.StartsWith("命令", StringComparison.Ordinal))
                    _prompt.Text = prompt + ":";
                else
                    _prompt.Text = "命令:";
                ResizePrompt();

                if (!force && string.Equals(text, _lastHistory,
                        StringComparison.Ordinal))
                    return;
                _lastHistory = text;
                bool atBottom = _history.TextLength == 0 ||
                    _history.SelectionStart >= _history.TextLength - 2;
                string shown = TrimHistory(text, 400);
                if (!string.Equals(_history.Text, shown, StringComparison.Ordinal))
                {
                    _history.Text = shown;
                    if (atBottom) ScrollToEnd();
                }
            }
            catch
            {
            }
        }

        /// <summary>
        /// Rhino prompts can be short ("命令") or long ("指定基点或输入选项"),
        /// so the label grows with the text instead of clipping it.
        /// </summary>
        private void ResizePrompt()
        {
            try
            {
                int width = TextRenderer.MeasureText(_prompt.Text,
                    _prompt.Font).Width + 10;
                width = Math.Max(42, Math.Min(220, width));
                if (_prompt.Width != width) _prompt.Width = width;
            }
            catch
            {
            }
        }

        private static string TrimHistory(string text, int maxLines)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            if (lines.Length <= maxLines) return string.Join(Environment.NewLine, lines);
            return string.Join(Environment.NewLine,
                lines.Skip(lines.Length - maxLines));
        }

        private void ScrollToEnd()
        {
            try
            {
                _history.SelectionStart = _history.TextLength;
                _history.SelectionLength = 0;
                _history.ScrollToCaret();
            }
            catch
            {
            }
        }

        private void AppendLine(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            _history.AppendText(Environment.NewLine + text);
            ScrollToEnd();
        }

        private void SubscribePrompt()
        {
            if (_subscribed) return;
            try
            {
                EventInfo evt = typeof(RhinoApp).GetEvent(
                    "CommandPromptChanged",
                    BindingFlags.Public | BindingFlags.Static);
                if (evt == null || evt.EventHandlerType == null) return;
                Type args = evt.EventHandlerType.GetGenericArguments()
                    .FirstOrDefault();
                if (args == null) return;
                GetType().GetMethod(nameof(SubscribePromptEvent),
                        BindingFlags.Instance | BindingFlags.NonPublic)
                    .MakeGenericMethod(args)
                    .Invoke(this, new object[] { evt });
                _subscribed = true;
            }
            catch
            {
            }
        }

        private void SubscribePromptEvent<T>(EventInfo evt) where T : EventArgs
        {
            EventHandler<T> handler = (sender, args) =>
                OnPromptChanged(args);
            evt.AddEventHandler(null, handler);
        }

        private void OnPromptChanged(EventArgs args)
        {
            if (args == null || IsDisposed) return;
            try
            {
                Type type = args.GetType();
                _livePrompt = type.GetProperty("Prompt")?.GetValue(args, null)
                    as string ?? "";
                string fallback = type.GetProperty("PromptDefault")
                    ?.GetValue(args, null) as string ?? "";
                _promptDefault = fallback;
                if (string.IsNullOrWhiteSpace(_livePrompt))
                    _livePrompt = fallback;

                var options = type.GetProperty("Options")?.GetValue(args, null)
                    as IEnumerable;
                _liveOptions = new List<string>();
                if (options != null)
                {
                    foreach (object option in options)
                    {
                        string name = OptionLabel(option);
                        if (!string.IsNullOrWhiteSpace(name))
                            _liveOptions.Add(name);
                    }
                }
                if (InvokeRequired)
                    BeginInvoke(new Action(RefreshOptions));
                else
                    RefreshOptions();
                RefreshFromRhino(true);
            }
            catch
            {
            }
        }

        private static string OptionLabel(object option)
        {
            if (option == null) return null;
            try
            {
                Type type = option.GetType();
                string name = type.GetProperty("LocalName")?.GetValue(option, null)
                    as string;
                if (string.IsNullOrWhiteSpace(name))
                    name = type.GetProperty("EnglishName")?.GetValue(option, null)
                        as string;
                if (string.IsNullOrWhiteSpace(name)) return null;
                string value = null;
                object kind = type.GetProperty("OptionType")?.GetValue(option, null);
                string kindName = kind?.ToString() ?? "";
                if (kindName.IndexOf("Toggle", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    object toggle = type.GetProperty("CurrentToggleValue")
                        ?.GetValue(option, null);
                    if (toggle != null) value = Convert.ToBoolean(toggle) ? "开" : "关";
                }
                else if (kindName.IndexOf("List", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    string current = type.GetProperty("StringOptionValue")
                        ?.GetValue(option, null) as string;
                    if (!string.IsNullOrWhiteSpace(current)) value = current;
                }
                else if (kindName.IndexOf("Number", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    object number = type.GetProperty("CurrentNumericValue")
                        ?.GetValue(option, null);
                    if (number != null)
                        value = Convert.ToDouble(number).ToString("0.###");
                }
                return string.IsNullOrEmpty(value) ? name : name + " " + value;
            }
            catch
            {
                return null;
            }
        }

        private void RefreshOptions()
        {
            if (IsDisposed) return;
            _options.SuspendLayout();
            try
            {
                _options.Controls.Clear();
                foreach (string label in _liveOptions)
                {
                    string send = label;
                    int space = label.IndexOf(' ');
                    if (space > 0) send = label.Substring(0, space);
                    var chip = new Button
                    {
                        Text = label,
                        AutoSize = true,
                        Height = 20,
                        FlatStyle = FlatStyle.Flat,
                        BackColor = Color.FromArgb(52, 56, 63),
                        ForeColor = Color.Gainsboro,
                        Margin = new Padding(0, 0, 4, 0),
                        TabStop = false
                    };
                    chip.FlatAppearance.BorderColor = Color.FromArgb(78, 82, 90);
                    chip.Click += (s, e) => Submit(send);
                    _options.Controls.Add(chip);
                }
                _options.Visible = _options.Controls.Count > 0;
            }
            finally
            {
                _options.ResumeLayout(true);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try
                {
                    _timer.Stop();
                    _timer.Dispose();
                }
                catch
                {
                }
            }
            base.Dispose(disposing);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr window, uint message,
            IntPtr wParam, IntPtr lParam);
    }
}
