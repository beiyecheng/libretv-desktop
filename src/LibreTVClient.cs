using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace LibreTVClient
{
    class ServerHost
    {
        const string DEFAULT_PORT = "8080";
        const string DEFAULT_HOST = "127.0.0.1";
        public string Port = DEFAULT_PORT;
        public string Host = DEFAULT_HOST;
        public string AppDir;
        System.Collections.Generic.Dictionary<string, string> extra = new System.Collections.Generic.Dictionary<string, string>();
        // 界面自己的设置（窗口位置/是否最大化），不传给后台服务
        public System.Collections.Generic.Dictionary<string, string> ui = new System.Collections.Generic.Dictionary<string, string>();
        Process proc;

        public ServerHost(string appDir)
        {
            AppDir = appDir;
            LoadConfig();
        }

        void LoadConfig()
        {
            try
            {
                string cfg = Path.Combine(AppDir, "config.ini");
                if (!File.Exists(cfg)) return;
                string[] lines = File.ReadAllLines(cfg, System.Text.Encoding.Default);
                for (int i = 0; i < lines.Length; i++)
                {
                    string ln = lines[i].Trim();
                    if (ln.Length == 0 || ln.StartsWith("#") || ln.StartsWith(";")) continue;
                    int eq = ln.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = ln.Substring(0, eq).Trim().ToUpperInvariant();
                    string v = ln.Substring(eq + 1).Trim();
                    if (v.Length == 0) continue;
                    if (k == "PORT") Port = v;
                    else if (k == "HOST") Host = v;
                    else if (k.StartsWith("WINDOW_")) ui[k] = v;
                    else extra[k] = v;
                }
            }
            catch { }
        }

        // 只改/追加 config.ini 里的一行，其它内容（直播源那串 JSON 等）原样保留
        public void SaveUi(string key, string value)
        {
            try
            {
                string cfg = Path.Combine(AppDir, "config.ini");
                System.Text.Encoding enc = System.Text.Encoding.Default;   // GBK
                string[] lines = File.Exists(cfg) ? File.ReadAllLines(cfg, enc) : new string[0];
                bool hit = false;
                for (int i = 0; i < lines.Length; i++)
                {
                    string ln = lines[i].Trim();
                    int eq = ln.IndexOf('=');
                    if (eq <= 0) continue;
                    if (string.Equals(ln.Substring(0, eq).Trim(), key, StringComparison.OrdinalIgnoreCase))
                    {
                        lines[i] = key + "=" + value;
                        hit = true;
                        break;
                    }
                }
                if (!hit)
                {
                    string[] grown = new string[lines.Length + 1];
                    Array.Copy(lines, grown, lines.Length);
                    grown[lines.Length] = key + "=" + value;
                    lines = grown;
                }
                File.WriteAllLines(cfg, lines, enc);
                ui[key.ToUpperInvariant()] = value;
            }
            catch { }
        }

        public string Url { get { return "http://127.0.0.1:" + Port; } }

        public bool IsListening()
        {
            try
            {
                using (TcpClient c = new TcpClient())
                {
                    IAsyncResult ar = c.BeginConnect("127.0.0.1", int.Parse(Port), null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(500)) return false;
                    c.EndConnect(ar);
                    return true;
                }
            }
            catch { return false; }
        }

        public bool Start()
        {
            if (IsListening()) return true;
            string node = ResolveNode();
            if (node == null) return false;
            try { Directory.CreateDirectory(Path.Combine(AppDir, "logs")); } catch { }
            string log = Path.Combine(AppDir, @"logs\libretv.log");
            string args = "/c \"\"" + node + "\" server.js >> \"" + log + "\" 2>&1\"";
            ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", args);
            psi.WorkingDirectory = AppDir;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.EnvironmentVariables["PORT"] = Port;
            psi.EnvironmentVariables["HOSTNAME"] = Host;
            try { psi.EnvironmentVariables.Remove("PASSWORD"); } catch { }
            try { psi.EnvironmentVariables.Remove("PROXY_SECRET"); } catch { }
            foreach (System.Collections.Generic.KeyValuePair<string, string> kv in extra)
            {
                try { psi.EnvironmentVariables[kv.Key] = kv.Value; } catch { }
            }
            try { proc = Process.Start(psi); return true; }
            catch { return false; }
        }

        string ResolveNode()
        {
            string[] cand = new string[] {
                Path.Combine(AppDir, @"node\node.exe"),
                @"C:\Program Files\nodejs\node.exe",
                @"C:\Program Files (x86)\nodejs\node.exe",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\nodejs\node.exe")
            };
            for (int i = 0; i < cand.Length; i++) { try { if (File.Exists(cand[i])) return cand[i]; } catch { } }
            try
            {
                string pathVar = Environment.GetEnvironmentVariable("PATH");
                if (pathVar != null)
                {
                    string[] parts = pathVar.Split(';');
                    for (int i = 0; i < parts.Length; i++)
                    {
                        try
                        {
                            string p = Path.Combine(parts[i].Trim(), "node.exe");
                            if (File.Exists(p)) return p;
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return null;
        }

        public bool WaitReady(int timeoutMs)
        {
            int waited = 0;
            while (waited < timeoutMs)
            {
                if (IsListening()) return true;
                Thread.Sleep(300);
                waited += 300;
            }
            return IsListening();
        }

        public void Stop()
        {
            try
            {
                if (proc != null && !proc.HasExited)
                {
                    ProcessStartInfo psi = new ProcessStartInfo("taskkill", "/PID " + proc.Id + " /T /F");
                    psi.CreateNoWindow = true;
                    psi.UseShellExecute = false;
                    Process.Start(psi).WaitForExit(3000);
                }
            }
            catch { }
            proc = null;
        }

        public void Restart()
        {
            Stop();
            Thread.Sleep(1200);
            Start();
        }
    }

    class CaptionButton : Control
    {
        public int Kind;          // 0 最小化 1 最大化 2 关闭 3 还原
        public float DpiScale = 1f;
        bool hover;

        public CaptionButton(int kind)
        {
            Kind = kind;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            TabStop = false;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            Color bg;
            if (hover) bg = Kind == 2 ? Color.FromArgb(196, 43, 28) : Color.FromArgb(33, 43, 58);
            else bg = Color.FromArgb(19, 27, 40);
            using (SolidBrush b = new SolidBrush(bg)) g.FillRectangle(b, ClientRectangle);

            Color fg = (hover && Kind == 2) ? Color.White : Color.FromArgb(200, 210, 226);
            float s = DpiScale < 0.5f ? 1f : DpiScale;
            float cx = Width / 2f, cy = Height / 2f, r = 5f * s;
            float lw = Math.Max(1f, 1.15f * s);

            using (Pen p = new Pen(fg, lw))
            {
                if (Kind == 0) g.DrawLine(p, cx - r, cy, cx + r, cy);
                else if (Kind == 1) g.DrawRectangle(p, cx - r, cy - r, 2 * r, 2 * r);
                else if (Kind == 3)
                {
                    float o = 2.2f * s;
                    g.DrawRectangle(p, cx - r, cy - r + o, 2 * r - o, 2 * r - o);
                    g.DrawLines(p, new PointF[] {
                        new PointF(cx - r + o, cy - r + o),
                        new PointF(cx - r + o, cy - r),
                        new PointF(cx + r, cy - r),
                        new PointF(cx + r, cy + r - o)
                    });
                }
                else
                {
                    g.DrawLine(p, cx - r, cy - r, cx + r, cy + r);
                    g.DrawLine(p, cx - r, cy + r, cx + r, cy - r);
                }
            }
        }
    }

    class MainForm : Form, IMessageFilter
    {
        const int WM_NCCALCSIZE = 0x0083;
        const int WM_NCHITTEST = 0x0084;
        const int WM_GETMINMAXINFO = 0x0024;
        const int WM_NCLBUTTONDOWN = 0x00A1;
        const int WM_NCLBUTTONDBLCLK = 0x00A3;
        const int WM_SYSCOMMAND = 0x0112;
        const int WM_ACTIVATE = 0x0006;
        const int WM_NCACTIVATE = 0x0086;
        const int WM_DPICHANGED = 0x02E0;
        const int HTCLIENT = 1, HTCAPTION = 2, HTLEFT = 10, HTRIGHT = 11, HTTOP = 12;
        const int HTTOPLEFT = 13, HTTOPRIGHT = 14, HTBOTTOM = 15, HTBOTTOMLEFT = 16, HTBOTTOMRIGHT = 17;

        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, int flags);
        [DllImport("user32.dll", CharSet = CharSet.Auto)] static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll", CharSet = CharSet.Auto)] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr wp, IntPtr lp);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int idx);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int idx, int val);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);

        [StructLayout(LayoutKind.Sequential)]
        struct POINTI { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)]
        struct RECTI { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)]
        struct MONITORINFO { public int cbSize; public RECTI rcMonitor; public RECTI rcWork; public uint dwFlags; }
        [StructLayout(LayoutKind.Sequential)]
        struct MINMAXINFO { public POINTI ptReserved, ptMaxSize, ptMaxPosition, ptMinTrackSize, ptMaxTrackSize; }

        static readonly Color C_BG = Color.FromArgb(19, 27, 40);      // #131B28 与站点顶栏一致
        static readonly Color C_TITLE = Color.FromArgb(196, 206, 222);
        static readonly Color C_DIM = Color.FromArgb(120, 132, 152);

        WebView2 web;
        NotifyIcon tray;
        Label splash;
        ServerHost srv;
        CaptionButton bMin, bMax, bClose;
        float scale = 1f;
        bool exiting = false;
        bool fullscreen = false;
        bool placed = false;
        bool scrolledTop = false;
        bool maxed = false;                       // 自管的“最大化”状态（铺满工作区）
        bool wasMaxedBeforeFull = false;
        bool cursorHidden = false;
        Point lastCursorPos = Point.Empty;
        int idleTicks = 0;
        System.Windows.Forms.Timer cursorTimer;
        Rectangle savedNormal = Rectangle.Empty;   // 最大化前的窗口位置
        Rectangle savedFull = Rectangle.Empty;     // 全屏前的窗口位置

        int CaptionH { get { return fullscreen ? 0 : (int)Math.Round(36 * scale); } }

        // 保存下来的位置至少要有一块落在某个屏幕里，否则回默认位置
        static bool OnScreenEnough(Rectangle r)
        {
            foreach (Screen s in Screen.AllScreens)
            {
                Rectangle hit = Rectangle.Intersect(s.Bounds, r);
                if (hit.Width >= 120 && hit.Height >= 80) return true;
            }
            return false;
        }

        bool IsMaxed() { return maxed || fullscreen; }

        // 无边框窗口在“被激活”时，系统偶发会沿着顶部补画一条浅色系统标题栏（带图标/标题/三键），
        // 这里强制把 CAPTION/BORDER/DLGFRAME 样式抹掉、关掉 DWM 的非客户区渲染并让框架重算。
        void SyncFrame()
        {
            if (Handle == IntPtr.Zero) return;
            try
            {
                int st = GetWindowLong(Handle, -16);
                int clean = st & ~(0x00C00000 | 0x00800000 | 0x00400000);   // 去掉 WS_CAPTION / WS_BORDER / WS_DLGFRAME
                if (clean != st) SetWindowLong(Handle, -16, clean);
                int nc = 1;                                                  // DWMNCRP_DISABLED
                DwmSetWindowAttribute(Handle, 2, ref nc, 4);                 // DWMWA_NCRENDERING_POLICY
                SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0,
                    0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0020);             // NOSIZE|NOMOVE|NOZORDER|NOACTIVATE|FRAMECHANGED
                Invalidate(true);
            }
            catch { }
        }

        void MaximizeWindow()
        {
            if (maxed) return;
            savedNormal = Bounds;
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            Bounds = wa;
            maxed = true;
            LayoutChrome();
            SyncFrame();
        }

        void RestoreWindow()
        {
            if (!maxed) return;
            maxed = false;
            if (savedNormal.Width > 100) Bounds = savedNormal;
            LayoutChrome();
            SyncFrame();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.Style |= 0x00040000;   // WS_THICKFRAME  可缩放 / 贴靠 / 投影
                cp.Style |= 0x00020000;   // WS_MINIMIZEBOX
                cp.Style |= 0x00010000;   // WS_MAXIMIZEBOX
                cp.Style |= 0x00080000;   // WS_SYSMENU
                return cp;
            }
        }

        public MainForm()
        {
            string appDir = Path.GetDirectoryName(Application.ExecutablePath);
            srv = new ServerHost(appDir);

            Text = "LibreTV";
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            StartPosition = FormStartPosition.Manual;
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = true;
            MinimizeBox = true;
            BackColor = C_BG;
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);

            splash = new Label();
            splash.Text = "正在启动 LibreTV…";
            splash.ForeColor = Color.FromArgb(190, 195, 210);
            splash.Font = new Font("Microsoft YaHei", 12F, FontStyle.Regular);
            splash.TextAlign = ContentAlignment.MiddleCenter;
            splash.Dock = DockStyle.Fill;
            splash.BackColor = Color.FromArgb(14, 19, 29);
            Controls.Add(splash);

            web = new WebView2();
            web.Dock = DockStyle.Fill;
            web.Visible = false;
            web.DefaultBackgroundColor = Color.FromArgb(14, 19, 29);
            Controls.Add(web);

            bMin = new CaptionButton(0); bMax = new CaptionButton(1); bClose = new CaptionButton(2);
            bMin.Click += delegate { ShowWindow(Handle, 6); };   // SW_MINIMIZE（原生，避免尺寸漂移）
            bMax.Click += delegate { ToggleMaximize(); };
            bClose.Click += delegate { exiting = true; Close(); };
            Controls.Add(bMin); Controls.Add(bMax); Controls.Add(bClose);

            cursorTimer = new System.Windows.Forms.Timer();
            cursorTimer.Interval = 1000;
            cursorTimer.Tick += OnCursorTimerTick;
            cursorTimer.Start();
            Application.AddMessageFilter(this);

            SetupTray();
            KeyDown += OnKeyDown;
            FormClosing += OnFormClosing;
        }

        void ToggleMaximize()
        {
            if (IsMaxed()) RestoreWindow();
            else MaximizeWindow();
            LayoutChrome();
        }

        void SetupTray()
        {
            tray = new NotifyIcon();
            try { tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            tray.Text = "LibreTV";
            tray.Visible = true;
            ContextMenuStrip m = new ContextMenuStrip();
            ToolStripMenuItem miShow = new ToolStripMenuItem("显示窗口");
            miShow.Font = new Font(miShow.Font, FontStyle.Bold);
            miShow.Click += delegate { ShowWindow(); };
            ToolStripMenuItem miBrowser = new ToolStripMenuItem("在浏览器中打开");
            miBrowser.Click += delegate { try { Process.Start(srv.Url); } catch { } };
            ToolStripMenuItem miReload = new ToolStripMenuItem("刷新页面");
            miReload.Click += delegate { try { if (web.CoreWebView2 != null) web.CoreWebView2.Reload(); } catch { } };
            ToolStripMenuItem miRestart = new ToolStripMenuItem("重启后台服务");
            miRestart.Click += delegate { srv.Restart(); ReloadWhenReady(); };
            ToolStripMenuItem miLog = new ToolStripMenuItem("查看运行日志");
            miLog.Click += delegate
            {
                try
                {
                    string log = Path.Combine(srv.AppDir, @"logs\libretv.log");
                    if (File.Exists(log)) Process.Start("notepad.exe", "\"" + log + "\"");
                    else Process.Start("explorer.exe", Path.Combine(srv.AppDir, "logs"));
                }
                catch { }
            };
            ToolStripMenuItem miQuit = new ToolStripMenuItem("退出");
            miQuit.Click += delegate { exiting = true; Close(); };
            m.Items.Add(miShow);
            m.Items.Add(miBrowser);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(miReload);
            m.Items.Add(miRestart);
            m.Items.Add(miLog);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(miQuit);
            tray.ContextMenuStrip = m;
            tray.DoubleClick += delegate { ShowWindow(); };
        }

        void ShowWindow()
        {
            Show();
            if (Handle != IntPtr.Zero) ShowWindow(Handle, 9);   // SW_RESTORE
            Activate();
            BringToFront();
        }

        void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F5) { try { if (web.CoreWebView2 != null) web.CoreWebView2.Reload(); } catch { } }
            else if (e.KeyCode == Keys.F11) ToggleFullscreen();
        }

        void ToggleFullscreen()
        {
            if (!fullscreen) EnterFullscreen();
            else ExitFullscreen();
        }

        void EnterFullscreen()
        {
            if (fullscreen) return;
            savedFull = Bounds;
            wasMaxedBeforeFull = maxed;
            fullscreen = true;
            maxed = false;
            TopMost = true;                                  // 盖住任务栏
            Bounds = Screen.FromControl(this).Bounds;
            LayoutChrome();
            SyncFrame();
            try { web.Focus(); } catch { }
            ResetCursorTimer();
            try { Cursor.Show(); cursorHidden = false; } catch { }
        }

        void ExitFullscreen()
        {
            if (!fullscreen) return;
            fullscreen = false;
            TopMost = false;
            ShowCursorNow();
            if (savedFull.Width > 100) Bounds = savedFull;
            if (wasMaxedBeforeFull)
            {
                wasMaxedBeforeFull = false;
                savedNormal = Bounds;
                Bounds = Screen.FromControl(this).WorkingArea;
                maxed = true;
            }
            LayoutChrome();
            SyncFrame();
        }

        void ShowCursorNow()
        {
            if (cursorHidden)
            {
                try { Cursor.Show(); } catch { }
                cursorHidden = false;
            }
        }

        void ResetCursorTimer()
        {
            lastCursorPos = Cursor.Position;
            idleTicks = 0;
        }

        void OnCursorTimerTick(object sender, EventArgs e)
        {
            if (!fullscreen) { ShowCursorNow(); return; }
            Point p = Cursor.Position;
            if (p != lastCursorPos)
            {
                lastCursorPos = p;
                idleTicks = 0;
                ShowCursorNow();
                return;
            }
            idleTicks++;
            if (idleTicks >= 3 && !cursorHidden)
            {
                try { Cursor.Hide(); cursorHidden = true; } catch { }
            }
        }

        // Esc 退出沉浸全屏（页面自己占着全屏时交给页面处理）
        bool IMessageFilter.PreFilterMessage(ref Message m)
        {
            if (m.Msg == 0x0100 && m.WParam.ToInt32() == 27 && fullscreen)
            {
                bool pageFs = false;
                try { pageFs = web.CoreWebView2 != null && web.CoreWebView2.ContainsFullScreenElement; } catch { }
                if (pageFs) return false;
                ExitFullscreen();
                return true;
            }
            return false;
        }

        void LayoutChrome()
        {
            int h = CaptionH;
            Padding = new Padding(0, h, 0, 0);
            int bw = (int)Math.Round(46 * scale);
            int right = ClientSize.Width;
            bClose.Bounds = new Rectangle(right - bw, 0, bw, h);
            bMax.Bounds = new Rectangle(right - 2 * bw, 0, bw, h);
            bMin.Bounds = new Rectangle(right - 3 * bw, 0, bw, h);
            bClose.DpiScale = bMax.DpiScale = bMin.DpiScale = scale;
            bool vis = h > 0;
            bClose.Visible = bMax.Visible = bMin.Visible = vis;
            bMax.Kind = IsMaxed() ? 3 : 1;
            bMax.Invalidate();
            bMin.Invalidate();
            bClose.Invalidate();
            Invalidate();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { using (Graphics g = CreateGraphics()) scale = g.DpiX / 96f; }
            catch { scale = 1f; }
            if (scale <= 0.5f) scale = 1f;
            LayoutChrome();
            SyncFrame();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutChrome();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int h = CaptionH;
            if (h <= 0) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (SolidBrush b = new SolidBrush(C_BG)) g.FillRectangle(b, 0, 0, ClientSize.Width, h);

            float s = scale;
            int iconSz = (int)Math.Round(16 * s);
            int x = (int)Math.Round(13 * s);
            int cy = h / 2;
            try
            {
                if (Icon != null)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawIcon(new Icon(Icon, iconSz, iconSz), new Rectangle(x, cy - iconSz / 2, iconSz, iconSz));
                }
            }
            catch { }
            x += iconSz + (int)Math.Round(9 * s);

            using (Font f = new Font("Segoe UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point))
            using (SolidBrush tb = new SolidBrush(C_TITLE))
            {
                SizeF ts = g.MeasureString("LibreTV", f);
                g.DrawString("LibreTV", f, tb, x, cy - ts.Height / 2f + 1f);
                x += (int)ts.Width + (int)Math.Round(10 * s);
            }
            using (Font f2 = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point))
            using (SolidBrush db = new SolidBrush(C_DIM))
            {
                SizeF ts2 = g.MeasureString("· 本地影视", f2);
                g.DrawString("· 本地影视", f2, db, x, cy - ts2.Height / 2f + 1f);
            }
        }

        protected override void WndProc(ref Message m)
        {
            // 拖到别的显示器/换了缩放：按新 DPI 重算标题条高度和按钮尺寸，否则会糊或错位
            if (m.Msg == WM_DPICHANGED)
            {
                try
                {
                    int dpi = (int)(m.WParam.ToInt64() & 0xFFFF);
                    if (dpi >= 48) scale = dpi / 96f;
                    if (scale <= 0.5f) scale = 1f;
                    MinimumSize = new Size((int)Math.Round(880 * scale), (int)Math.Round(560 * scale));
                    if (!maxed && !fullscreen && m.LParam != IntPtr.Zero)
                    {
                        RECTI sug = (RECTI)Marshal.PtrToStructure(m.LParam, typeof(RECTI));
                        if (sug.R - sug.L > 200 && sug.B - sug.T > 150)
                            SetWindowPos(Handle, IntPtr.Zero, sug.L, sug.T, sug.R - sug.L, sug.B - sug.T, 0x0004 | 0x0010);
                    }
                    else if (fullscreen) Bounds = Screen.FromControl(this).Bounds;
                    else if (maxed) Bounds = Screen.FromControl(this).WorkingArea;
                    LayoutChrome();
                    SyncFrame();
                }
                catch { }
                return;
            }

            // 激活/取消激活时系统会尝试重画非客户区（那条浅色标题栏就是这么来的），直接接管掉
            if (m.Msg == WM_NCACTIVATE)
            {
                m.Result = (IntPtr)1;
                SyncFrame();
                return;
            }
            if (m.Msg == WM_ACTIVATE)
            {
                base.WndProc(ref m);
                SyncFrame();
                return;
            }

            if (m.Msg == WM_NCCALCSIZE && m.WParam != IntPtr.Zero)
            {
                m.Result = IntPtr.Zero;   // 去掉系统标题栏与非客户区，保留可缩放窗口样式
                return;
            }

            if (m.Msg == WM_GETMINMAXINFO)
            {
                base.WndProc(ref m);
                try
                {
                    IntPtr mon = MonitorFromWindow(Handle, 2);
                    MONITORINFO mi = new MONITORINFO();
                    mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                    if (GetMonitorInfo(mon, ref mi))
                    {
                        MINMAXINFO mmi = (MINMAXINFO)Marshal.PtrToStructure(m.LParam, typeof(MINMAXINFO));
                        mmi.ptMaxPosition.X = mi.rcWork.L - mi.rcMonitor.L;
                        mmi.ptMaxPosition.Y = mi.rcWork.T - mi.rcMonitor.T;
                        mmi.ptMaxSize.X = mi.rcWork.R - mi.rcWork.L;
                        mmi.ptMaxSize.Y = mi.rcWork.B - mi.rcWork.T;
                        Marshal.StructureToPtr(mmi, m.LParam, true);
                    }
                }
                catch { }
                return;
            }

            if (m.Msg == WM_SYSCOMMAND)
            {
                if (WindowState == FormWindowState.Minimized) { base.WndProc(ref m); return; }
                int cmd = m.WParam.ToInt32() & 0xFFF0;
                if (cmd == 0xF030) { MaximizeWindow(); return; }                 // SC_MAXIMIZE
                if (cmd == 0xF120) { if (fullscreen) ToggleFullscreen(); else RestoreWindow(); return; } // SC_RESTORE
            }

            if (m.Msg == WM_NCLBUTTONDBLCLK && m.WParam.ToInt64() == HTCAPTION)
            {
                ToggleMaximize();
                return;
            }

            if (m.Msg == WM_NCLBUTTONDOWN && m.WParam.ToInt64() == HTCAPTION && IsMaxed())
            {
                // 最大化状态下拖动标题栏 -> 还原成原尺寸并继续拖
                try
                {
                    Point sp = Cursor.Position;
                    Rectangle target = savedNormal.Width > 100 ? savedNormal : new Rectangle(sp.X - 400, sp.Y, 1280, 820);
                    double ratio = (double)(sp.X - Left) / Math.Max(1, Width);
                    ReleaseCapture();
                    if (fullscreen) ToggleFullscreen();
                    else RestoreWindow();
                    Bounds = new Rectangle(sp.X - (int)(target.Width * ratio), sp.Y - CaptionH / 2, target.Width, target.Height);
                    LayoutChrome();
                    SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
                }
                catch { }
                return;
            }

            if (m.Msg == WM_NCHITTEST)
            {
                base.WndProc(ref m);
                if (m.Result.ToInt64() != HTCLIENT) return;
                long lp = m.LParam.ToInt64();
                Point pt = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                int b = (int)Math.Round(6 * scale);

                if (!IsMaxed())
                {
                    bool left = pt.X < b, right = pt.X > ClientSize.Width - b;
                    bool top = pt.Y < b, bottom = pt.Y > ClientSize.Height - b;
                    int r = 0;
                    if (top && left) r = HTTOPLEFT;
                    else if (top && right) r = HTTOPRIGHT;
                    else if (bottom && left) r = HTBOTTOMLEFT;
                    else if (bottom && right) r = HTBOTTOMRIGHT;
                    else if (left) r = HTLEFT;
                    else if (right) r = HTRIGHT;
                    else if (top) r = HTTOP;
                    else if (bottom) r = HTBOTTOM;
                    if (r != 0) { m.Result = (IntPtr)r; return; }
                }
                if (CaptionH > 0 && pt.Y < CaptionH && pt.Y >= 0)
                {
                    m.Result = (IntPtr)HTCAPTION;
                    return;
                }
                return;
            }

            base.WndProc(ref m);
        }

        protected override async void OnLoad(EventArgs e)
        {
            base.OnLoad(e);

            if (!placed)
            {
                placed = true;
                try
                {
                    Rectangle wa = Screen.FromControl(this).WorkingArea;
                    MinimumSize = new Size((int)Math.Round(880 * scale), (int)Math.Round(560 * scale));

                    Rectangle want = Rectangle.Empty;
                    bool wantMaxed = false;
                    string s;
                    try
                    {
                        if (srv.ui.TryGetValue("WINDOW_BOUNDS", out s))
                        {
                            string[] p = s.Split(',');
                            if (p.Length == 4)
                                want = new Rectangle(int.Parse(p[0]), int.Parse(p[1]), int.Parse(p[2]), int.Parse(p[3]));
                        }
                        if (srv.ui.TryGetValue("WINDOW_MAXED", out s)) wantMaxed = s.Trim() == "1";
                    }
                    catch { want = Rectangle.Empty; }

                    bool useSaved = want.Width >= MinimumSize.Width && want.Height >= MinimumSize.Height && OnScreenEnough(want);
                    if (useSaved) Bounds = want;
                    else
                    {
                        int w = (int)Math.Round(1280 * scale);
                        int h = (int)Math.Round(820 * scale);
                        w = Math.Min(w, (int)(wa.Width * 0.94));
                        h = Math.Min(h, (int)(wa.Height * 0.94));
                        Size = new Size(w, h);
                        Location = new Point(wa.X + (wa.Width - w) / 2, wa.Y + (wa.Height - h) / 2);
                    }
                    LayoutChrome();

                    if (useSaved && wantMaxed)   // 上次退出时是最大化，接着最大化
                    {
                        savedNormal = Bounds;
                        Bounds = Screen.FromControl(this).WorkingArea;
                        maxed = true;
                        LayoutChrome();
                        SyncFrame();
                    }
                }
                catch { }
            }

            bool ok = await InitWebView();
            if (!srv.Start())
            {
                MessageBox.Show("未找到 Node.js，无法启动 LibreTV 服务。\n请安装 Node.js 后重试。", "LibreTV",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                exiting = true;
                Close();
                return;
            }
            bool ready = await Task.Run(delegate { return srv.WaitReady(60000); });
            if (!ready)
            {
                MessageBox.Show("服务启动超时，请查看 logs\\libretv.log。", "LibreTV",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            if (ok && web.CoreWebView2 != null) web.CoreWebView2.Navigate(srv.Url);
            else { try { Process.Start(srv.Url); } catch { } }
        }

        async Task<bool> InitWebView()
        {
            try
            {
                string udf = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LibreTV", "WebView2");
                Directory.CreateDirectory(udf);
                CoreWebView2EnvironmentOptions opt = null;
                string cdp = Environment.GetEnvironmentVariable("LIBRETV_CDP");
                if (!string.IsNullOrEmpty(cdp)) opt = new CoreWebView2EnvironmentOptions("--remote-debugging-port=" + cdp);
                CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, udf, opt);
                await web.EnsureCoreWebView2Async(env);
                web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
                web.CoreWebView2.Settings.IsStatusBarEnabled = false;
                web.CoreWebView2.Settings.AreDevToolsEnabled = true;

                // 播放器点全屏（HTML5 全屏）时，把窗口自己也切进真全屏，退出时还原
                web.CoreWebView2.ContainsFullScreenElementChanged += delegate
                {
                    try
                    {
                        if (web.CoreWebView2.ContainsFullScreenElement) EnterFullscreen();
                        else ExitFullscreen();
                    }
                    catch { }
                };

                web.CoreWebView2.NavigationCompleted += delegate
                {
                    splash.Visible = false;
                    web.Visible = true;
                    if (!scrolledTop)
                    {
                        scrolledTop = true;
                        try { web.CoreWebView2.ExecuteScriptAsync("window.scrollTo(0,0)"); } catch { }
                    }
                };
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show("内置浏览器初始化失败，将改用系统默认浏览器打开。\n\n" + ex.Message,
                    "LibreTV", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        void ReloadWhenReady()
        {
            Thread t = new Thread(delegate ()
            {
                if (srv.WaitReady(60000))
                {
                    try { BeginInvoke(new Action(delegate { if (web.CoreWebView2 != null) web.CoreWebView2.Navigate(srv.Url); })); }
                    catch { }
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            ShowCursorNow();
            // 记住窗口位置/大小/是否最大化，下次接着上次的用
            try
            {
                Rectangle b = (maxed || fullscreen) ? savedNormal : Bounds;
                if (b.Width < 400 || b.Height < 300) b = new Rectangle(160, 55, 1280, 820);
                srv.SaveUi("WINDOW_BOUNDS", b.X + "," + b.Y + "," + b.Width + "," + b.Height);
                srv.SaveUi("WINDOW_MAXED", (maxed || fullscreen) ? "1" : "0");
            }
            catch { }
            try { if (cursorTimer != null) { cursorTimer.Stop(); cursorTimer.Dispose(); } } catch { }
            tray.Visible = false;
            tray.Dispose();
            srv.Stop();
        }
    }

    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
        [DllImport("shcore.dll")] static extern int SetProcessDpiAwareness(int val);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        static void EnableDpiAwareness()
        {
            try { if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return; } catch { }
            try { if (SetProcessDpiAwareness(2) == 0) return; } catch { }
            try { SetProcessDPIAware(); } catch { }
        }

        [STAThread]
        static void Main()
        {
            bool created;
            Mutex mutex = new Mutex(true, "LibreTV_Desktop_SingleInstance", out created);
            if (!created)
            {
                MessageBox.Show("LibreTV 已经在运行了，看看任务栏或托盘。", "LibreTV",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            GC.KeepAlive(mutex);

            EnableDpiAwareness();   // 必须在创建任何窗口之前
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
