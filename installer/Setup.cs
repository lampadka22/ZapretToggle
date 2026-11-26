using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ZapretSetup
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            bool uninstall = false, quiet = false;
            foreach (var a in args)
            {
                if (string.Equals(a, "/uninstall", StringComparison.OrdinalIgnoreCase)) uninstall = true;
                if (string.Equals(a, "/quiet", StringComparison.OrdinalIgnoreCase)) quiet = true;
            }

            if (uninstall)
            {
                Uninstaller.Run(quiet);
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupForm());
        }
    }

    static class Cfg
    {
        public const string AppName = "Zapret Toggle";
        public const string ExeName = "ZapretToggle.exe";
        public const string FolderName = "ZapretToggle";
        public const string Version = "1.0.0";
        public const string RunValue = "ZapretToggle";
        public const string TaskName = "Zapret Toggle";
        public const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ZapretToggle";
        public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static string DefaultDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Programs", FolderName);
            }
        }

        public static string StartMenuShortcut
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                    AppName + ".lnk");
            }
        }
    }

    static class Proc
    {
        public static int Run(string file, string args, int timeoutMs)
        {
            try
            {
                var psi = new ProcessStartInfo(file, args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (var p = Process.Start(psi))
                {
                    p.StandardOutput.ReadToEnd();
                    p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(timeoutMs))
                    {
                        try { p.Kill(); } catch { }
                        return -1;
                    }
                    return p.ExitCode;
                }
            }
            catch { return -1; }
        }

        public static void StartHidden(string file, string args)
        {
            try
            {
                Process.Start(new ProcessStartInfo(file, args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                });
            }
            catch { }
        }
    }

    static class Reg
    {
        public static string InstalledDir()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(Cfg.UninstallKey))
                    if (k != null) return k.GetValue("InstallLocation") as string;
            }
            catch { }
            return null;
        }

        public static bool RunValueExists()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(Cfg.RunKey))
                    return k != null && k.GetValue(Cfg.RunValue) != null;
            }
            catch { return false; }
        }

        public static void RemoveRunValue()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(Cfg.RunKey, true))
                    if (k != null) k.DeleteValue(Cfg.RunValue, false);
            }
            catch { }
        }

        public static void WriteUninstall(string dir, string exe, string uninst)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(Cfg.UninstallKey))
            {
                k.SetValue("DisplayName", Cfg.AppName);
                k.SetValue("DisplayVersion", Cfg.Version);
                k.SetValue("Publisher", Cfg.AppName);
                k.SetValue("InstallLocation", dir);
                k.SetValue("DisplayIcon", exe);
                k.SetValue("UninstallString", "\"" + uninst + "\"");
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                try { k.SetValue("EstimatedSize", (int)(new FileInfo(exe).Length / 1024), RegistryValueKind.DWord); }
                catch { }
            }
        }

        public static void DeleteUninstall()
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(Cfg.UninstallKey, false); }
            catch { }
        }
    }

    static class Tasks
    {
        public static bool Exists()
        {
            return Proc.Run("schtasks.exe", "/Query /TN \"" + Cfg.TaskName + "\"", 8000) == 0;
        }

        public static bool Create(string exePath)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "zapret_toggle_task.xml");
            try
            {
                File.WriteAllText(tmp, BuildXml(exePath), Encoding.Unicode);
                return Proc.Run("schtasks.exe",
                    "/Create /TN \"" + Cfg.TaskName + "\" /XML \"" + tmp + "\" /F", 15000) == 0;
            }
            catch { return false; }
            finally
            {
                try { File.Delete(tmp); } catch { }
            }
        }

        public static void Delete()
        {
            Proc.Run("schtasks.exe", "/Delete /TN \"" + Cfg.TaskName + "\" /F", 10000);
        }

        static string BuildXml(string exePath)
        {
            string user = System.Security.Principal.WindowsIdentity.GetCurrent().Name;
            string u = Esc(user);
            string p = Esc(exePath);
            return
                "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                "  <RegistrationInfo><Description>Zapret Toggle autostart</Description></RegistrationInfo>\r\n" +
                "  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + u + "</UserId></LogonTrigger></Triggers>\r\n" +
                "  <Principals><Principal id=\"Author\"><UserId>" + u + "</UserId>" +
                "<LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n" +
                "  <Settings>" +
                "<MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>" +
                "<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>" +
                "<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>" +
                "<AllowHardTerminate>true</AllowHardTerminate>" +
                "<StartWhenAvailable>false</StartWhenAvailable>" +
                "<RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>" +
                "<IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>" +
                "<AllowStartOnDemand>true</AllowStartOnDemand>" +
                "<Enabled>true</Enabled><Hidden>false</Hidden><RunOnlyIfIdle>false</RunOnlyIfIdle>" +
                "<WakeToRun>false</WakeToRun><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>7</Priority>" +
                "</Settings>\r\n" +
                "  <Actions Context=\"Author\"><Exec><Command>" + p + "</Command></Exec></Actions>\r\n" +
                "</Task>";
        }

        static string Esc(string s)
        {
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")
                    .Replace("\"", "&quot;").Replace("'", "&apos;");
        }
    }

    static class Autostart
    {
        public static bool IsEnabled()
        {
            return Reg.RunValueExists() || Tasks.Exists();
        }

        public static void Enable(string exePath)
        {
            Reg.RemoveRunValue();
            if (!Tasks.Create(exePath))
            {
                using (var k = Registry.CurrentUser.CreateSubKey(Cfg.RunKey))
                    k.SetValue(Cfg.RunValue, "\"" + exePath + "\"");
            }
        }

        public static void Disable()
        {
            Reg.RemoveRunValue();
            Tasks.Delete();
        }
    }

    static class Shortcut
    {
        public static void Create(string lnk, string target, string workDir)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(lnk));
                object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                object sc = shell.GetType().InvokeMember("CreateShortcut",
                    BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                var t = sc.GetType();
                t.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { target });
                t.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { workDir });
                t.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { target + ",0" });
                t.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { Cfg.AppName });
                t.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
            }
            catch { }
        }

        public static void Delete(string lnk)
        {
            try { if (File.Exists(lnk)) File.Delete(lnk); }
            catch { }
        }
    }

    static class Installer
    {
        public static string Install(string dir, bool autostart)
        {
            dir = Path.GetFullPath(dir);
            string root = Path.GetPathRoot(dir);
            if (root != null && string.Equals(root.TrimEnd('\\'), dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                throw new Exception("Выберите папку, а не корень диска.");

            CloseRunningApp();

            Directory.CreateDirectory(dir);
            string exe = Path.Combine(dir, Cfg.ExeName);
            string uninst = Path.Combine(dir, "Uninstall.exe");

            ExtractApp(exe);

            string self = Application.ExecutablePath;
            if (!string.Equals(self, uninst, StringComparison.OrdinalIgnoreCase))
                File.Copy(self, uninst, true);

            Shortcut.Create(Cfg.StartMenuShortcut, exe, dir);

            if (autostart) Autostart.Enable(exe);
            else Autostart.Disable();

            Reg.WriteUninstall(dir, exe, uninst);
            return exe;
        }

        static void ExtractApp(string path)
        {
            var asm = Assembly.GetExecutingAssembly();
            string name = null;
            foreach (var n in asm.GetManifestResourceNames())
            {
                if (n.EndsWith(Cfg.ExeName, StringComparison.OrdinalIgnoreCase)) { name = n; break; }
            }
            if (name == null) throw new Exception("В установщике не найден файл приложения.");

            using (var s = asm.GetManifestResourceStream(name))
            using (var f = File.Create(path))
                s.CopyTo(f);
        }

        static void CloseRunningApp()
        {
            var ps = Process.GetProcessesByName("ZapretToggle");
            if (ps.Length == 0) return;

            if (MessageBox.Show("Zapret Toggle сейчас запущен. Закрыть его и продолжить установку?",
                Cfg.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                throw new OperationCanceledException();

            foreach (var p in ps)
            {
                try { p.Kill(); p.WaitForExit(3000); } catch { }
            }
        }
    }

    static class Uninstaller
    {
        public static void Run(bool quiet)
        {
            if (!quiet && MessageBox.Show("Удалить Zapret Toggle?", "Удаление",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            foreach (var p in Process.GetProcessesByName("ZapretToggle"))
            {
                try { p.Kill(); } catch { }
            }
            foreach (var p in Process.GetProcessesByName("winws"))
            {
                try { p.Kill(); } catch { }
            }

            Autostart.Disable();
            Shortcut.Delete(Cfg.StartMenuShortcut);
            Reg.DeleteUninstall();

            string dir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            string self = Application.ExecutablePath;

            try
            {
                foreach (var f in Directory.GetFiles(dir))
                {
                    if (!string.Equals(f, self, StringComparison.OrdinalIgnoreCase))
                    {
                        try { File.Delete(f); } catch { }
                    }
                }
            }
            catch { }

            if (!quiet)
                MessageBox.Show("Zapret Toggle удалён.", "Удаление",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);

            string cmd = "/c ping 127.0.0.1 -n 4 >nul & del /f /q \"" + self + "\" & rmdir \"" + dir + "\"";
            Proc.StartHidden("cmd.exe", cmd);
            Environment.Exit(0);
        }
    }

    class SetupForm : Form
    {
        TextBox pathBox;
        CheckBox autoCheck;
        FlatRoundButton installBtn;
        bool update;

        public SetupForm()
        {
            Text = Cfg.AppName + " — установка";
            ClientSize = new Size(480, 300);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f);
            BackColor = Ui.Bg;

            var logo = new PictureBox
            {
                Location = new Point(20, 18),
                Size = new Size(40, 40),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Ui.Bg
            };
            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                logo.Image = Icon.ToBitmap();
            }
            catch { }
            Controls.Add(logo);

            var title = new Label
            {
                Text = Cfg.AppName,
                Location = new Point(72, 14),
                AutoSize = true,
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", 15f),
                BackColor = Ui.Bg
            };
            Controls.Add(title);

            var subtitle = new Label
            {
                Text = "Установка программы · версия " + Cfg.Version,
                Location = new Point(74, 44),
                AutoSize = true,
                ForeColor = Ui.Muted,
                Font = new Font("Segoe UI", 8.5f),
                BackColor = Ui.Bg
            };
            Controls.Add(subtitle);

            Controls.Add(new Label
            {
                Text = "Папка установки",
                Location = new Point(20, 82),
                AutoSize = true,
                ForeColor = Ui.Muted,
                Font = new Font("Segoe UI", 8.5f),
                BackColor = Ui.Bg
            });

            var panel = new RoundPanel
            {
                Location = new Point(20, 102),
                Size = new Size(384, 30),
                Radius = 8,
                Fill = Ui.Field,
                BackColor = Ui.Bg
            };
            Controls.Add(panel);

            pathBox = new TextBox
            {
                Location = new Point(10, 7),
                Size = new Size(364, 18),
                BorderStyle = BorderStyle.None,
                BackColor = Ui.Field,
                ForeColor = Color.FromArgb(232, 233, 235),
                Font = new Font("Segoe UI", 9f)
            };
            panel.Controls.Add(pathBox);

            var browse = new FlatRoundButton
            {
                Text = "…",
                Location = new Point(412, 102),
                Size = new Size(48, 30),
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

            autoCheck = new CheckBox
            {
                Text = "Добавить в автозапуск Windows",
                Location = new Point(20, 150),
                AutoSize = true,
                ForeColor = Color.FromArgb(226, 227, 230),
                BackColor = Ui.Bg
            };
            Controls.Add(autoCheck);

            Controls.Add(new Label
            {
                Text = "Программа будет запускаться при входе в Windows.",
                Location = new Point(20, 176),
                AutoSize = true,
                ForeColor = Ui.Muted,
                Font = new Font("Segoe UI", 8f),
                BackColor = Ui.Bg
            });

            installBtn = new FlatRoundButton
            {
                Text = "Установить",
                Location = new Point(20, 230),
                Size = new Size(440, 48),
                Radius = 12,
                Font = new Font("Segoe UI Semibold", 11.5f),
                ForeColor = Color.White,
                BackColor = Ui.Bg
            };
            installBtn.Click += (s, e) => DoInstall();
            Controls.Add(installBtn);

            string installed = Reg.InstalledDir();
            update = !string.IsNullOrEmpty(installed) && Directory.Exists(installed);
            pathBox.Text = update ? installed : Cfg.DefaultDir;
            autoCheck.Checked = update ? Autostart.IsEnabled() : true;

            if (update)
            {
                subtitle.Text = "Обновление · версия " + Cfg.Version;
                installBtn.Text = "Обновить";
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

        void Browse()
        {
            using (var d = new FolderBrowserDialog())
            {
                d.Description = "Выберите папку, в которой будет создана папка ZapretToggle";
                d.SelectedPath = StartDir(pathBox.Text);
                if (d.ShowDialog(this) == DialogResult.OK)
                    pathBox.Text = WithAppFolder(d.SelectedPath);
            }
        }

        static string StartDir(string current)
        {
            current = (current ?? "").Trim().Trim('"').TrimEnd('\\');
            if (current.Length == 0) return "";
            if (Directory.Exists(current)) return current;
            string parent = Path.GetDirectoryName(current);
            if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent)) return parent;
            return current;
        }

        static string WithAppFolder(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return dir;

            string trimmed = dir.TrimEnd('\\');
            string name = Path.GetFileName(trimmed);
            if (string.Equals(name, Cfg.FolderName, StringComparison.OrdinalIgnoreCase))
                return trimmed;

            string root = Path.GetPathRoot(dir);
            if (!string.IsNullOrEmpty(root) &&
                string.Equals(root.TrimEnd('\\'), trimmed, StringComparison.OrdinalIgnoreCase))
                return Path.Combine(root, Cfg.FolderName);

            return Path.Combine(trimmed, Cfg.FolderName);
        }

        void DoInstall()
        {
            string dir = pathBox.Text.Trim();
            if (dir.Length == 0)
            {
                MessageBox.Show(this, "Укажите папку установки.", Cfg.AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                installBtn.Enabled = false;
                installBtn.Text = "Установка...";
                Cursor = Cursors.WaitCursor;
                Application.DoEvents();

                Installer.Install(dir, autoCheck.Checked);

                Cursor = Cursors.Default;
                MessageBox.Show(this, "Установка завершена.", Cfg.AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (OperationCanceledException)
            {
                Cursor = Cursors.Default;
                installBtn.Enabled = true;
                installBtn.Text = update ? "Обновить" : "Установить";
            }
            catch (Exception ex)
            {
                Cursor = Cursors.Default;
                installBtn.Enabled = true;
                installBtn.Text = update ? "Обновить" : "Установить";
                MessageBox.Show(this, "Не удалось установить:\n" + ex.Message, Cfg.AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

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
