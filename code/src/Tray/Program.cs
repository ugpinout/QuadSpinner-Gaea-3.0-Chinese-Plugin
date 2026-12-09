// Gaea 3 中文启动器（托盘 + 可拖动悬浮窗）
// 必须放在 Gaea 安装目录（与 Gaea.exe 同一文件夹）下运行。
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace GaeaTray
{
    static class Program
    {
        static string s_dir;
        static string s_gaea;
        static string s_hook;
        static string s_langFile;
        static string s_nodeFile;
        static NotifyIcon s_tray;
        static FloatingWidget s_widget;
        static Process s_proc;

        [STAThread]
        static void Main()
        {
            bool created;
            using (var mutex = new Mutex(true, "Gaea3ChineseLauncher_SingleInstance", out created))
            {
                if (!created) return;

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                s_dir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
                s_gaea = Path.Combine(s_dir, "Gaea.exe");
                s_hook = Path.Combine(s_dir, "Gaea3ChineseHook.dll");
                s_langFile = Path.Combine(s_dir, "ui_lang.txt");
                s_nodeFile = Path.Combine(s_dir, "node_lang.txt");

                // 找不到程序文件就报错
                if (!File.Exists(s_gaea))
                {
                    MessageBox.Show(
                        "没有找到 Gaea.exe。\r\n\r\n请把本程序（Gaea3中文.exe）放到 Gaea 安装目录下，" +
                        "与 Gaea.exe 放在同一个文件夹里再运行。\r\n\r\n当前目录：" + s_dir,
                        "Gaea 3 中文启动器", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                if (!File.Exists(s_hook))
                {
                    MessageBox.Show(
                        "没有找到翻译组件 Gaea3ChineseHook.dll。\r\n\r\n请把 Gaea3ChineseHook.dll 和 translations.json " +
                        "与本程序放在同一文件夹（Gaea 安装目录）里。\r\n\r\n当前目录：" + s_dir,
                        "Gaea 3 中文启动器", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                if (!File.Exists(s_langFile)) WriteLang("zh");
                if (!File.Exists(s_nodeFile)) WriteNode("on");

                BuildTray();
                BuildWidget();
                LaunchGaea();

                Application.Run();
            }
        }

        static void WriteLang(string lang)
        {
            try { File.WriteAllText(s_langFile, lang, new UTF8Encoding(false)); } catch { }
        }

        static Icon LoadIcon()
        {
            try
            {
                var ico = Icon.ExtractAssociatedIcon(s_gaea);
                if (ico != null) return ico;
            }
            catch { }
            return SystemIcons.Application;
        }

        static void BuildTray()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add(MenuItem("打开 Gaea", (s, e) => LaunchGaea()));
            menu.Items.Add(MenuItem("重新启动 Gaea", (s, e) => RestartGaea()));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(MenuItem("换成中文界面", (s, e) => SwitchLang("zh")));
            menu.Items.Add(MenuItem("还原英文界面", (s, e) => SwitchLang("en")));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(MenuItem("给节点名加翻译（中文/English）", (s, e) => SwitchNode(true)));
            menu.Items.Add(MenuItem("去掉节点名翻译（保持英文）", (s, e) => SwitchNode(false)));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(MenuItem("显示 / 隐藏悬浮窗", (s, e) => ToggleWidget()));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(MenuItem("退出", (s, e) => Quit()));

            s_tray = new NotifyIcon
            {
                Icon = LoadIcon(),
                Text = "Gaea 3 中文（右键切换中英文）",
                ContextMenuStrip = menu,
                Visible = true
            };
            s_tray.DoubleClick += (s, e) => ToggleWidget();
            s_tray.BalloonTipTitle = "Gaea 3 中文已就绪";
            s_tray.BalloonTipText = "界面已汉化。右键托盘图标可切换中英文或退出。";
            s_tray.ShowBalloonTip(2500);
        }

        static ToolStripMenuItem MenuItem(string text, EventHandler onClick)
        {
            var item = new ToolStripMenuItem(text);
            item.Click += onClick;
            return item;
        }

        static void BuildWidget()
        {
            s_widget = new FloatingWidget();
            s_widget.Show();
        }

        static void ToggleWidget()
        {
            if (s_widget == null) return;
            s_widget.Visible = !s_widget.Visible;
        }

        static void WriteNode(string v)
        {
            try { File.WriteAllText(s_nodeFile, v, new UTF8Encoding(false)); } catch { }
        }

        internal static void SwitchNode(bool on)
        {
            WriteNode(on ? "on" : "off");
            if (s_tray != null)
            {
                s_tray.BalloonTipTitle = on ? "节点名已加中文" : "节点名已还原英文";
                s_tray.BalloonTipText = on ? "节点显示为 中文/English 形式。" : "节点只显示英文原名。";
                s_tray.ShowBalloonTip(1800);
            }
            if (s_widget != null) s_widget.RefreshNodeState();
        }

        internal static void SwitchLang(string lang)
        {
            WriteLang(lang);
            var tip = lang == "zh" ? "已切换为中文界面" : "已还原为英文界面";
            if (s_tray != null)
            {
                s_tray.BalloonTipTitle = tip;
                s_tray.BalloonTipText = IsGaeaRunning() ? "正在运行的 Gaea 会在一秒内自动刷新。" : "下次启动 Gaea 生效。";
                s_tray.ShowBalloonTip(2000);
            }
            if (s_widget != null) s_widget.SetMode(lang);
        }

        static bool IsGaeaRunning()
        {
            try { return Process.GetProcessesByName("Gaea").Length > 0; } catch { return false; }
        }

        internal static void LaunchGaea()
        {
            try
            {
                var psi = new ProcessStartInfo(s_gaea)
                {
                    WorkingDirectory = s_dir,
                    UseShellExecute = false
                };
                psi.Environment["DOTNET_STARTUP_HOOKS"] = s_hook;
                s_proc = Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show("启动 Gaea 失败：" + ex.Message, "Gaea 3 中文启动器",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        static void RestartGaea()
        {
            try
            {
                foreach (var p in Process.GetProcessesByName("Gaea"))
                {
                    try { p.Kill(); p.WaitForExit(4000); } catch { }
                }
            }
            catch { }
            LaunchGaea();
        }

        internal static void Quit()
        {
            if (s_tray != null) { s_tray.Visible = false; s_tray.Dispose(); }
            if (s_widget != null) { s_widget.Close(); s_widget.Dispose(); }
            Application.Exit();
        }
    }

    // 桌面上的可拖动小悬浮窗
    class FloatingWidget : Form
    {
        Label _label;
        ContextMenuStrip _menu;
        bool _dragging;
        Point _start;

        public FloatingWidget()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            ShowInTaskbar = false;
            BackColor = Color.FromArgb(24, 24, 26);
            Size = new Size(196, 62);
            DoubleBuffered = true;

            var wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - 24, wa.Bottom - Height - 24);

            _label = new Label
            {
                AutoSize = false,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Color.FromArgb(255, 196, 66),
                BackColor = Color.Transparent,
                Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold),
                Text = "Gaea 中文\n拖动我"
            };
            Controls.Add(_label);

            SetMode(ReadLang());

            _menu = new ContextMenuStrip();
            _menu.Items.Add(Item("换成中文界面", () => { Program.SwitchLang("zh"); }));
            _menu.Items.Add(Item("还原英文界面", () => { Program.SwitchLang("en"); }));
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(Item("给节点名加翻译（中文/English）", () => { Program.SwitchNode(true); }));
            _menu.Items.Add(Item("去掉节点名翻译（保持英文）", () => { Program.SwitchNode(false); }));
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(Item("打开 Gaea", () => { Launch(); }));
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(Item("隐藏浮窗", () => { Visible = false; }));
            _menu.Items.Add(Item("退出", () => { Program.Quit(); }));

            foreach (Control c in new Control[] { this, _label })
            {
                c.MouseDown += OnDown;
                c.MouseMove += OnMove;
                c.MouseUp += OnUp;
                c.MouseClick += OnClickMenu;
            }
        }

        static string ReadLang()
        {
            try
            {
                var p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ui_lang.txt");
                if (File.Exists(p)) return File.ReadAllText(p).Trim().ToLowerInvariant();
            }
            catch { }
            return "zh";
        }

        static void Launch()
        {
            Program.LaunchGaea();
        }

        static ToolStripMenuItem Item(string text, Action act)
        {
            var it = new ToolStripMenuItem(text);
            it.Click += (s, e) => act();
            return it;
        }

        static string ReadNode()
        {
            try
            {
                var p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "node_lang.txt");
                if (File.Exists(p)) return File.ReadAllText(p).Trim().ToLowerInvariant();
            }
            catch { }
            return "on";
        }

        public void RefreshNodeState()
        {
            SetMode(ReadLang());
        }

        public void SetMode(string lang)
        {
            var nodeOn = ReadNode() == "on";
            _label.Text = (lang == "en" ? "Gaea English" : "Gaea 中文") + (nodeOn ? " +节点" : "") + "\n拖动我";
            _label.ForeColor = lang == "en" ? Color.FromArgb(150, 200, 255) : Color.FromArgb(255, 196, 66);
        }

        void OnDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { _dragging = true; _start = e.Location; }
        }

        void OnMove(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            var sp = PointToScreen(e.Location);
            Location = new Point(sp.X - _start.X, sp.Y - _start.Y);
        }

        void OnUp(object sender, MouseEventArgs e)
        {
            _dragging = false;
        }

        void OnClickMenu(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) _menu.Show(this, e.Location);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Color.FromArgb(255, 196, 66), 1.4f))
            {
                var r = new Rectangle(0, 0, Width - 1, Height - 1);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = Rounded(r, 10))
                {
                    using (var b = new SolidBrush(BackColor)) e.Graphics.FillPath(b, path);
                    e.Graphics.DrawPath(pen, path);
                }
            }
        }

        static GraphicsPath Rounded(Rectangle r, int rad)
        {
            var p = new GraphicsPath();
            int d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }
}