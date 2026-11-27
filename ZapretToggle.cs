using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ZapretToggle
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    class MainForm : Form
    {
        static readonly Color Green = Color.FromArgb(46, 160, 67);
        static readonly Color Red = Color.FromArgb(203, 56, 55);

        readonly string settingsDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ZapretToggle");
        string SettingsFile { get { return Path.Combine(settingsDir, "settings.ini"); } }

        StatusPill statusPill;
        FlatRoundButton toggleButton;
        TextBox pathBox;
        RoundPanel pathPanel;
        NotifyIcon tray;
        Timer poll;
        bool running, busy;
        volatile bool exiting;
        bool autoStartTried;
        DateTime lastLeftClick = DateTime.MinValue;
        Point lastLeftPoint;
        Icon currentIcon;
        ToolStripMenuItem trayToggle;
        Task currentOp;

        public MainForm()
        {
            Text = "Zapret";
            ClientSize = new Size(440, 200);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f);
            BackColor = Ui.Bg;

            statusPill = new StatusPill
            {
                Location = new Point(20, 18),
                Size = new Size(140, 34),
                BackColor = Ui.Bg,
                Font = new Font("Segoe UI Semibold", 9.5f),
                ForeColor = Color.FromArgb(232, 233, 235)
            };
            Controls.Add(statusPill);

            toggleButton = new FlatRoundButton
            {
                Location = new Point(20, 64),
                Size = new Size(400, 56),
                Radius = 14,
                Font = new Font("Segoe UI Semibold", 11.5f),
                ForeColor = Color.White,
                BackColor = Ui.Bg
            };
            toggleButton.Click += (s, e) => BeginToggle();
            Controls.Add(toggleButton);

            Controls.Add(new Label
            {
                Text = "Батник",
                Location = new Point(20, 136),
                AutoSize = true,
                ForeColor = Ui.Muted,
                BackColor = Ui.Bg,
                Font = new Font("Segoe UI", 8.5f)
            });

            pathPanel = new RoundPanel
            {
                Location = new Point(20, 156),
                Size = new Size(356, 30),
                Radius = 8,
                Fill = Ui.Field,
                BackColor = Ui.Bg
            };
            Controls.Add(pathPanel);

            pathBox = new TextBox
            {
                Location = new Point(10, 7),
                Size = new Size(336, 18),
                BorderStyle = BorderStyle.None,
                BackColor = Ui.Field,
                ForeColor = Color.FromArgb(232, 233, 235),
                Font = new Font("Segoe UI", 9f)
            };
            pathBox.TextChanged += (s, e) => SaveSettings();
            pathPanel.Controls.Add(pathBox);

            var browse = new FlatRoundButton
            {
                Text = "…",
                Location = new Point(384, 156),
                Size = new Size(36, 30),
                Radius = 8,
                Font = new Font("Segoe UI Semibold", 11f),
                ForeColor = Color.FromArgb(220, 221, 224),
                BackColor = Ui.Bg,
                BaseColor = Ui.Button2,
                HoverColor = Ui.Button2Hover,
                PressColor = Ui.Button2Press
            };
            browse.Click += (s, e) => Browse();
            Controls.Add(browse);

            tray = new NotifyIcon { Visible = true, ContextMenuStrip = BuildTrayMenu() };
            tray.MouseUp += (s, e) => OnTrayMouseUp(e);

            LoadSettings();
            running = IsRunning();
            UpdateUi();

            poll = new Timer { Interval = 1000 };
            poll.Tick += (s, e) =>
            {
                bool r = IsRunning();
                if (r != running && !busy) { running = r; UpdateUi(); }
            };
            poll.Start();

            Shown += (s, e) =>
            {
                if (autoStartTried) return;
                autoStartTried = true;
                string bat = pathBox.Text.Trim().Trim('"');
                if (!IsRunning() && bat.Length > 0 && File.Exists(bat))
                    BeginToggle();
            };
        }

        void UpdateUi()
        {
            statusPill.On = running;
            statusPill.Text = running ? "Запущено" : "Остановлено";
            statusPill.Invalidate();

            toggleButton.Enabled = !busy;
            if (!busy)
            {
                toggleButton.Text = running ? "Выключить" : "Включить";
                toggleButton.BaseColor = running ? Red : Green;
                toggleButton.HoverColor = Ui.Lighten(toggleButton.BaseColor, 0.10);
                toggleButton.PressColor = Ui.Darken(toggleButton.BaseColor, 0.10);
                toggleButton.Invalidate();
            }

            if (trayToggle != null)
            {
                trayToggle.Text = running ? "Выключить" : "Включить";
                trayToggle.Enabled = !busy;
            }

            SetTrayIcon(running);
            tray.Text = running ? "Zapret: запущено" : "Zapret: остановлено";
            Text = running ? "Zapret — запущено" : "Zapret — остановлено";
        }

        void SetBusy(string text)
        {
            toggleButton.Enabled = false;
            toggleButton.Text = text;
            toggleButton.BaseColor = Ui.Busy;
            toggleButton.HoverColor = Ui.Busy;
            toggleButton.PressColor = Ui.Busy;
            toggleButton.Invalidate();
            if (trayToggle != null) trayToggle.Enabled = false;
        }

        async void BeginToggle()
        {
            if (busy) return;
            var op = ToggleAsync();
            currentOp = op;
            try { await op; }
            finally { if (currentOp == op) currentOp = null; }
        }

        async Task ToggleAsync()
        {
            if (busy) return;
            running = IsRunning();
            if (running) await StopAsync();
            else await StartAsync();
        }

        async Task StartAsync()
        {
            string bat = pathBox.Text.Trim().Trim('"');
            if (bat.Length == 0)
            {
                MessageBox.Show(this, "Выберите .bat файл в поле «Батник».", "Zapret",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!File.Exists(bat))
            {
                MessageBox.Show(this, "Файл батника не найден:\n" + bat, "Zapret",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            busy = true;
            SetBusy("Запуск...");
            bool ok = false;
            try
            {
                string dir = Path.GetDirectoryName(Path.GetFullPath(bat));
                var before = new HashSet<int>();
                foreach (var p in Process.GetProcessesByName("cmd")) before.Add(p.Id);

                Environment.SetEnvironmentVariable("NO_UPDATE_CHECK", "1");
                var psi = new ProcessStartInfo("cmd.exe", "/c \"\"" + bat + "\"\"")
                {
                    WorkingDirectory = dir,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };

                Process launcher = null;
                try { launcher = Process.Start(psi); }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Не удалось запустить батник:\n" + ex.Message, "Zapret",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }

                if (launcher != null)
                {
                    ok = await Task.Run(() => WaitForWinws(20000));
                    await Task.Run(() =>
                    {
                        HideWinwsConsole(600);
                        KillStrayCmd(before, dir);
                        try { if (!launcher.HasExited) launcher.Kill(); } catch { }
                    });
                }
            }
            finally
            {
                busy = false;
                if (!exiting)
                {
                    running = IsRunning();
                    UpdateUi();
                    if (!ok)
                        MessageBox.Show(this, "winws.exe не запустился.\nПроверьте выбранный батник.", "Zapret",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        async Task StopAsync()
        {
            busy = true;
            SetBusy("Остановка...");
            try
            {
                await Task.Run(() => StopWinws());
            }
            finally
            {
                busy = false;
                running = IsRunning();
                UpdateUi();
            }
        }

        static void StopWinws()
        {
            foreach (var p in Process.GetProcessesByName("winws"))
            {
                try { p.Kill(); } catch { }
            }

            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 3000 && Process.GetProcessesByName("winws").Length > 0)
                System.Threading.Thread.Sleep(100);

            if (Process.GetProcessesByName("winws").Length > 0)
            {
                try
                {
                    var t = Process.Start(new ProcessStartInfo("taskkill", "/IM winws.exe /F")
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true
                    });
                    t.WaitForExit(3000);
                }
                catch { }
            }
        }

        static bool IsRunning()
        {
            try { return Process.GetProcessesByName("winws").Length > 0; }
            catch { return false; }
        }

        bool WaitForWinws(int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                if (IsRunning()) return true;
                if (exiting) return false;
                System.Threading.Thread.Sleep(150);
            }
            return false;
        }

        void HideWinwsConsole(int forMs)
        {
            var sw = Stopwatch.StartNew();
            do
            {
                if (exiting) return;
                var pids = new HashSet<uint>();
                foreach (var p in Process.GetProcessesByName("winws")) pids.Add((uint)p.Id);

                EnumWindows((h, l) =>
                {
                    uint pid;
                    GetWindowThreadProcessId(h, out pid);
                    if (pids.Contains(pid))
                    {
                        var sb = new StringBuilder(64);
                        GetClassName(h, sb, 64);
                        if (sb.ToString() == "ConsoleWindowClass")
                            ShowWindow(h, SW_HIDE);
                    }
                    return true;
                }, IntPtr.Zero);

                System.Threading.Thread.Sleep(200);
            }
            while (sw.ElapsedMilliseconds < forMs);
        }

        static void KillStrayCmd(HashSet<int> before, string dir)
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher(
                    "SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name = 'cmd.exe'"))
                {
                    foreach (ManagementObject o in searcher.Get())
                    {
                        try
                        {
                            int pid = Convert.ToInt32(o["ProcessId"]);
                            if (before.Contains(pid)) continue;
                            string cl = o["CommandLine"] as string;
                            if (string.IsNullOrEmpty(cl)) continue;
                            if (cl.IndexOf(dir, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                try { Process.GetProcessById(pid).Kill(); } catch { }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        void Browse()
        {
            using (var d = new OpenFileDialog
            {
                Filter = "Батники (*.bat)|*.bat|Все файлы (*.*)|*.*",
                CheckFileExists = true
            })
            {
                try { d.InitialDirectory = Path.GetDirectoryName(pathBox.Text); } catch { }
                if (d.ShowDialog(this) == DialogResult.OK) pathBox.Text = d.FileName;
            }
        }

        ContextMenuStrip BuildTrayMenu()
        {
            var m = new ContextMenuStrip();
            trayToggle = new ToolStripMenuItem("Включить", null, (s, e) => BeginToggle());
            m.Items.Add(trayToggle);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Выход", null, (s, e) => ExitApp());
            m.Opening += (s, e) =>
            {
                trayToggle.Text = IsRunning() ? "Выключить" : "Включить";
                trayToggle.Enabled = !busy;
            };
            return m;
        }

        async void ExitApp()
        {
            if (exiting) return;
            exiting = true;
            if (poll != null) poll.Stop();
            if (tray != null) tray.Visible = false;

            if (currentOp != null)
            {
                try { await currentOp; } catch { }
            }
            await Task.Run(() => StopWinws());
            Close();
        }

        void ShowFromTray()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
        }

        void OnTrayMouseUp(MouseEventArgs e)
        {
            // Только двойной клик левой кнопкой открывает окно.
            // Правый клик всегда только показывает контекстное меню.
            if (e.Button != MouseButtons.Left)
            {
                lastLeftClick = DateTime.MinValue;
                return;
            }

            DateTime now = DateTime.Now;
            if (lastLeftClick != DateTime.MinValue &&
                (now - lastLeftClick).TotalMilliseconds <= SystemInformation.DoubleClickTime &&
                Math.Abs(e.X - lastLeftPoint.X) <= SystemInformation.DoubleClickSize.Width &&
                Math.Abs(e.Y - lastLeftPoint.Y) <= SystemInformation.DoubleClickSize.Height)
            {
                lastLeftClick = DateTime.MinValue;
                ShowFromTray();
                return;
            }

            lastLeftClick = now;
            lastLeftPoint = new Point(e.X, e.Y);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
                Hide();
            }
        }

        void LoadSettings()
        {
            string p = "";
            try
            {
                if (File.Exists(SettingsFile))
                {
                    string s = File.ReadAllText(SettingsFile).Trim();
                    if (s.Length > 0) p = s;
                }
            }
            catch { }
            pathBox.Text = p;
        }

        void SaveSettings()
        {
            try
            {
                string p = pathBox.Text.Trim();
                if (p.Length == 0)
                {
                    if (File.Exists(SettingsFile)) File.Delete(SettingsFile);
                    return;
                }
                Directory.CreateDirectory(settingsDir);
                File.WriteAllText(SettingsFile, p);
            }
            catch { }
        }

        void SetTrayIcon(bool on)
        {
            var old = currentIcon;
            currentIcon = MakeIcon(on ? Green : Red);
            tray.Icon = currentIcon;
            Icon = currentIcon;
            if (old != null) old.Dispose();
        }

        static Icon MakeIcon(Color color)
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);

                using (var shadow = new SolidBrush(Color.FromArgb(55, 0, 0, 0)))
                    g.FillEllipse(shadow, 3f, 4f, 27f, 27f);
                using (var b = new SolidBrush(color))
                    g.FillEllipse(b, 2.5f, 2.5f, 27f, 27f);
                using (var p = new Pen(Color.FromArgb(90, 255, 255, 255), 1.2f))
                    g.DrawEllipse(p, 3.2f, 3.2f, 25.6f, 25.6f);

                using (var f = new Font("Segoe UI", 18f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var tb = new SolidBrush(Color.White))
                {
                    var sf = new StringFormat
                    {
                        Alignment = StringAlignment.Center,
                        LineAlignment = StringAlignment.Center
                    };
                    g.DrawString("Z", f, tb, new RectangleF(2, 2, 28, 28), sf);
                }

                IntPtr h = bmp.GetHicon();
                try
                {
                    using (var tmp = Icon.FromHandle(h))
                        return (Icon)tmp.Clone();
                }
                finally { DestroyIcon(h); }
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int on = 1;
                if (DwmSetWindowAttribute(Handle, 20, ref on, sizeof(int)) != 0)
                    DwmSetWindowAttribute(Handle, 19, ref on, sizeof(int));
            }
            catch { }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason != CloseReason.WindowsShutDown
                && e.CloseReason != CloseReason.TaskManagerClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            if (poll != null) poll.Stop();
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            base.OnFormClosing(e);
        }

        const int SW_HIDE = 0;
        delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);
        [DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr hIcon);
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    }

    static class Ui
    {
        public static readonly Color Bg = Color.FromArgb(24, 25, 28);
        public static readonly Color Field = Color.FromArgb(38, 39, 44);
        public static readonly Color Muted = Color.FromArgb(138, 141, 148);
        public static readonly Color Button2 = Color.FromArgb(48, 49, 55);
        public static readonly Color Button2Hover = Color.FromArgb(58, 59, 66);
        public static readonly Color Button2Press = Color.FromArgb(42, 43, 49);
        public static readonly Color Busy = Color.FromArgb(74, 76, 83);

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static Color Lighten(Color c, double f)
        {
            return Blend(c, 255, f);
        }

        public static Color Darken(Color c, double f)
        {
            return Blend(c, 0, f);
        }

        static Color Blend(Color c, int target, double f)
        {
            return Color.FromArgb(c.A,
                (int)Math.Round(c.R + (target - c.R) * f),
                (int)Math.Round(c.G + (target - c.G) * f),
                (int)Math.Round(c.B + (target - c.B) * f));
        }
    }

    class StatusPill : Control
    {
        public bool On;

        public StatusPill()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : BackColor);

            Color accent = On ? Color.FromArgb(46, 160, 67) : Color.FromArgb(203, 56, 55);
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);

            using (var path = Ui.Round(r, Height / 2f))
            {
                using (var b = new SolidBrush(Color.FromArgb(38, 39, 44)))
                    g.FillPath(b, path);
                using (var tint = new SolidBrush(Color.FromArgb(30, accent)))
                    g.FillPath(tint, path);
            }

            using (var glow = new SolidBrush(Color.FromArgb(45, accent)))
                g.FillEllipse(glow, 11f, Height / 2f - 8f, 16f, 16f);
            using (var b = new SolidBrush(accent))
                g.FillEllipse(b, 14f, Height / 2f - 5f, 10f, 10f);

            TextRenderer.DrawText(g, Text, Font, new Rectangle(32, 0, Width - 36, Height),
                ForeColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    class FlatRoundButton : Button
    {
        public Color BaseColor = Color.FromArgb(46, 160, 67);
        public Color HoverColor = Color.FromArgb(56, 172, 78);
        public Color PressColor = Color.FromArgb(38, 140, 58);
        public int Radius = 12;

        bool hover, down;

        public FlatRoundButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : BackColor);

            Color c = !Enabled ? Ui.Busy : (down ? PressColor : (hover ? HoverColor : BaseColor));
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var path = Ui.Round(r, Radius))
            using (var b = new SolidBrush(c))
                g.FillPath(b, path);

            TextRenderer.DrawText(g, Text, Font, ClientRectangle, ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    class RoundPanel : Panel
    {
        public int Radius = 8;
        public Color Fill = Color.FromArgb(38, 39, 44);

        public RoundPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : BackColor);

            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var path = Ui.Round(r, Radius))
            using (var b = new SolidBrush(Fill))
                g.FillPath(b, path);
        }
    }
}
