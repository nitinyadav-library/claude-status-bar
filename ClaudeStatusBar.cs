using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ClaudeStatusBar
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new StatusBarForm());
        }
    }

    // ── Win32 ────────────────────────────────────────────────────────────────
    static class Win32
    {
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr h, System.Text.StringBuilder s, int n);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int idx, int val);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int idx);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int sz);

        public const int GWL_EXSTYLE    = -20;
        public const int WS_EX_TOOLWINDOW  = 0x80;
        public const int WS_EX_NOACTIVATE  = 0x08000000;
        public const int WS_EX_TOPMOST     = 0x8;
        public const uint SWP_NOMOVE       = 0x2;
        public const uint SWP_NOSIZE       = 0x1;
        public const uint SWP_NOACTIVATE   = 0x10;
        public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
    }

    // ── Theme ─────────────────────────────────────────────────────────────────
    struct Theme
    {
        public Color Bg, BgGrad, Border, PlanColor, PlanDot;
        public Color TextBright, TextDim, TextMid;
        public Color Green, Amber, Orange, Red;
        public bool IsDark;

        public static Theme Dark()
        {
            return new Theme
            {
                IsDark     = true,
                Bg         = Color.FromArgb(255, 34, 37, 46),   // lighter slate charcoal
                BgGrad     = Color.FromArgb(255, 26, 29, 37),   // subtle depth
                Border     = Color.FromArgb(70, 255, 255, 255), // brighter top edge
                PlanColor  = Color.FromArgb(255, 255, 168, 92), // brighter amber
                PlanDot    = Color.FromArgb(255, 255, 168, 92),
                TextBright = Color.FromArgb(255, 255, 255, 255),// full-contrast white
                TextMid    = Color.FromArgb(220, 235, 238, 245),// high-contrast mid
                TextDim    = Color.FromArgb(150, 200, 205, 218),// readable dim (labels)
                Green  = Color.FromArgb(255, 92, 240, 146),
                Amber  = Color.FromArgb(255, 255, 205, 70),
                Orange = Color.FromArgb(255, 255, 140, 60),
                Red    = Color.FromArgb(255, 255, 95, 95),
            };
        }

        public static Theme Light()
        {
            return new Theme
            {
                IsDark     = false,
                Bg         = Color.FromArgb(255, 248, 248, 250),
                BgGrad     = Color.FromArgb(255, 240, 240, 245),
                Border     = Color.FromArgb(40, 0, 0, 0),
                PlanColor  = Color.FromArgb(255, 180, 90, 10),
                PlanDot    = Color.FromArgb(255, 200, 100, 20),
                TextBright = Color.FromArgb(240, 10, 10, 20),
                TextMid    = Color.FromArgb(140, 10, 10, 20),
                TextDim    = Color.FromArgb(80,  10, 10, 20),
                Green  = Color.FromArgb(255, 22, 160, 70),
                Amber  = Color.FromArgb(255, 200, 130, 0),
                Orange = Color.FromArgb(255, 210, 80, 0),
                Red    = Color.FromArgb(255, 200, 40, 40),
            };
        }
    }

    // ── Token state ───────────────────────────────────────────────────────────
    class TokenState
    {
        public long Input, Output, CacheRead, CacheCreated;
        public string LastFile = "";
        public DateTime LastCheck = DateTime.MinValue;
    }

    // ── Main form ─────────────────────────────────────────────────────────────
    class StatusBarForm : Form
    {
        const int BAR_H = 36;
        const int CTX   = 200000;

        TokenState _tok   = new TokenState();
        Theme      _theme = Theme.Dark();
        bool       _darkMode   = true;
        bool       _manualShow = false; // user manually toggled
        string     _plan       = "Claude";
        int        _ctx        = CTX;

        System.Windows.Forms.Timer _timer;
        NotifyIcon _tray;
        ToolStripMenuItem _themeItem;

        // Font cache
        Font _fBold, _fReg, _fSm;

        public StatusBarForm()
        {
            BuildFonts();
            SetupForm();
            SetupTray();
            DetectPlan();
            LoadThemePref();

            Visible = false;
            SetupTimer();
            PollClaude();
            RefreshTokens();
        }

        // ── Fonts ─────────────────────────────────────────────────────────────
        void BuildFonts()
        {
            string[] mono = { "Cascadia Code", "JetBrains Mono", "Consolas", "Courier New" };
            string chosen = mono.FirstOrDefault(f => FontExists(f)) ?? "Consolas";
            _fBold = new Font(chosen, 8.5f, FontStyle.Bold);
            _fReg  = new Font(chosen, 8f,   FontStyle.Regular);
            _fSm   = new Font(chosen, 7f,   FontStyle.Regular);
        }

        bool FontExists(string name)
        {
            var fc = new InstalledFontCollection();
            return fc.Families.Any(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        }

        // ── Form setup ────────────────────────────────────────────────────────
        void SetupForm()
        {
            Text            = "Claude Status";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar   = false;
            TopMost         = true;
            DoubleBuffered  = true;
            StartPosition   = FormStartPosition.Manual;   // don't let WinForms auto-place
            Height          = BAR_H;

            PositionBar();
            Paint         += OnPaint;
            MouseClick    += OnMouseClick;
            HandleCreated += (s, e) => PositionBar();     // reposition once handle exists
            Shown         += (s, e) => { PositionBar(); PinTopmost(); };
            VisibleChanged += (s, e) => { if (Visible) { PositionBar(); PinTopmost(); } };
            SystemEvents.DisplaySettingsChanged += (s, e) => PositionBar();
        }

        void PositionBar()
        {
            // Bottom of WorkingArea = just above taskbar
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Rectangle sc = Screen.PrimaryScreen.Bounds;
            int y = wa.Y + wa.Height - BAR_H;
            Action place = () => SetBounds(sc.X, y, sc.Width, BAR_H);
            // Only marshal via Invoke once the handle exists AND we're on another thread
            if (IsHandleCreated && InvokeRequired)
                Invoke(place);
            else
                place();
        }

        void PinTopmost()
        {
            Win32.SetWindowPos(Handle, Win32.HWND_TOPMOST, 0, 0, 0, 0,
                Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
            int ex = Win32.GetWindowLong(Handle, Win32.GWL_EXSTYLE);
            Win32.SetWindowLong(Handle, Win32.GWL_EXSTYLE,
                ex | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE);
        }

        // ── Tray ──────────────────────────────────────────────────────────────
        void SetupTray()
        {
            _tray = new NotifyIcon { Text = "Claude Status Bar", Visible = true, Icon = SystemIcons.Application };
            _themeItem = new ToolStripMenuItem("Switch to Light Mode", null, OnToggleTheme);

            var menu = new ContextMenuStrip();
            menu.Items.Add("Reset Tokens",        null, (s,e) => { ResetTokens(); Invalidate(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(_themeItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, (s,e) => { _tray.Visible = false; Application.Exit(); });

            _tray.ContextMenuStrip = menu;
            _tray.DoubleClick += (s,e) => { _manualShow = !Visible; Visible = !Visible; };
        }

        void OnToggleTheme(object s, EventArgs e)
        {
            _darkMode = !_darkMode;
            _theme    = _darkMode ? Theme.Dark() : Theme.Light();
            _themeItem.Text = _darkMode ? "Switch to Light Mode" : "Switch to Dark Mode";
            SaveThemePref();
            BackColor = _theme.Bg;
            Invalidate();
        }

        void LoadThemePref()
        {
            try
            {
                var key = Registry.CurrentUser.OpenSubKey("Software\\ClaudeStatusBar");
                if (key != null)
                {
                    _darkMode = (int)key.GetValue("DarkMode", 1) == 1;
                    _theme    = _darkMode ? Theme.Dark() : Theme.Light();
                    _themeItem.Text = _darkMode ? "Switch to Light Mode" : "Switch to Dark Mode";
                }
            }
            catch { }
            BackColor = _theme.Bg;
        }

        void SaveThemePref()
        {
            try
            {
                var key = Registry.CurrentUser.CreateSubKey("Software\\ClaudeStatusBar");
                key.SetValue("DarkMode", _darkMode ? 1 : 0);
            }
            catch { }
        }

        // ── Claude detection ──────────────────────────────────────────────────
        void SetupTimer()
        {
            _timer = new System.Windows.Forms.Timer { Interval = 2500 };
            _timer.Tick += (s,e) => { PollClaude(); RefreshTokens(); };
            _timer.Start();
        }

        static readonly int _selfPid = System.Diagnostics.Process.GetCurrentProcess().Id;

        bool IsClaudeProcess(System.Diagnostics.Process p)
        {
            try
            {
                if (p.Id == _selfPid) return false;               // never count ourselves
                string n = p.ProcessName.ToLower();
                if (n.Contains("claudestatusbar")) return false;  // exclude this app
                if (n == "claude") return true;
                if (n.StartsWith("claude")) return true;
                if (n == "electron")
                {
                    var sb = new System.Text.StringBuilder(512);
                    Win32.GetWindowText(p.MainWindowHandle, sb, 512);
                    return sb.ToString().ToLower().Contains("claude");
                }
            }
            catch { }
            return false;
        }

        void PollClaude()
        {
            if (_manualShow) return;

            // Check if Claude window is the FOREGROUND (active) window
            IntPtr fg = Win32.GetForegroundWindow();
            bool claudeActive = false;

            if (fg != IntPtr.Zero)
            {
                uint pid;
                Win32.GetWindowThreadProcessId(fg, out pid);
                try
                {
                    var proc = System.Diagnostics.Process.GetProcessById((int)pid);
                    claudeActive = IsClaudeProcess(proc);
                }
                catch { }
            }

            // Also show if any Claude process is running (so bar stays when switching
            // between Claude windows, not just the very top one)
            if (!claudeActive)
            {
                claudeActive = System.Diagnostics.Process.GetProcesses().Any(IsClaudeProcess);
            }

            if (Visible != claudeActive)
            {
                Visible = claudeActive;
                if (claudeActive) PinTopmost();
            }
        }

        // ── Token reader ──────────────────────────────────────────────────────
        void RefreshTokens()
        {
            try
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    ".claude", "projects");
                if (!Directory.Exists(dir)) return;

                var files = Directory.GetFiles(dir, "*.jsonl", SearchOption.AllDirectories);
                if (files.Length == 0) return;

                string latest = files.OrderByDescending(f => new FileInfo(f).LastWriteTime).First();
                if (latest == _tok.LastFile && (DateTime.Now - _tok.LastCheck).TotalSeconds < 6) return;

                _tok.LastFile  = latest;
                _tok.LastCheck = DateTime.Now;

                long i = 0, o = 0, cr = 0, cc = 0;
                foreach (string line in ReadLines(latest))
                {
                    if (!line.Contains("\"assistant\"")) continue;
                    i  = Math.Max(i,  Pluck(line, "input_tokens"));
                    o  = Math.Max(o,  Pluck(line, "output_tokens"));
                    cr = Math.Max(cr, Pluck(line, "cache_read_input_tokens"));
                    cc = Math.Max(cc, Pluck(line, "cache_creation_input_tokens"));
                }
                _tok.Input = i; _tok.Output = o; _tok.CacheRead = cr; _tok.CacheCreated = cc;
                if (IsHandleCreated) BeginInvoke(new Action(Invalidate));
            }
            catch { }
        }

        string[] ReadLines(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sr = new StreamReader(fs))
                    return sr.ReadToEnd().Split('\n');
            }
            catch { return new string[0]; }
        }

        long Pluck(string json, string key)
        {
            int i = json.IndexOf("\"" + key + "\""); if (i < 0) return 0;
            int c = json.IndexOf(':', i + key.Length + 2); if (c < 0) return 0;
            int s = c + 1; while (s < json.Length && json[s] == ' ') s++;
            int e = s; while (e < json.Length && char.IsDigit(json[e])) e++;
            if (e == s) return 0;
            long v; long.TryParse(json.Substring(s, e - s), out v); return v;
        }

        void ResetTokens() { _tok.Input = _tok.Output = _tok.CacheRead = _tok.CacheCreated = 0; }

        // ── Plan detection ────────────────────────────────────────────────────
        void DetectPlan()
        {
            try
            {
                string p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "settings.json");
                if (!File.Exists(p)) return;
                string j = File.ReadAllText(p);
                if (j.Contains("max") || j.Contains("opus")) { _plan = "Claude Max"; _ctx = 200000; }
                else if (j.Contains("pro"))                   { _plan = "Claude Pro"; _ctx = 200000; }
                else                                          { _plan = "Claude";     _ctx = 200000; }
            }
            catch { }
        }

        // ── Paint ─────────────────────────────────────────────────────────────
        void OnPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode     = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            int W = Width, H = Height;
            Theme t = _theme;

            // Background
            using (var br = new LinearGradientBrush(new Rectangle(0,0,W,H), t.Bg, t.BgGrad, 90f))
                g.FillRectangle(br, 0, 0, W, H);

            // Top border
            using (var p = new Pen(t.Border, 1))
                g.DrawLine(p, 0, 0, W, 0);

            // Metrics
            long total  = _tok.Input + _tok.Output + _tok.CacheRead;
            double pct  = Math.Min(100.0, (double)total / _ctx * 100.0);
            long remain = Math.Max(0, _ctx - total);

            Color barCol = pct < 50 ? t.Green : pct < 75 ? t.Amber : pct < 90 ? t.Orange : t.Red;

            int x  = 14;
            int cy = H / 2;

            // ── Plan badge ──────────────────────────────────────────────
            // Dot with glow
            using (var b = new SolidBrush(Color.FromArgb(35, t.PlanDot)))
                g.FillEllipse(b, x - 1, cy - 5, 10, 10);
            using (var b = new SolidBrush(t.PlanDot))
                g.FillEllipse(b, x + 1, cy - 3, 6, 6);
            x += 14;

            DrawStr(g, _plan, _fBold, t.PlanColor, x, cy);
            x += StrW(g, _plan, _fBold) + 16;

            // Separator
            Sep(g, x, H, t); x += 16;

            // ── Progress bar ─────────────────────────────────────────────
            int bw = 100, bh = 6, by = cy - 3;

            // Track
            using (var b = new SolidBrush(Color.FromArgb(t.IsDark ? 55 : 35, t.IsDark ? Color.White : Color.Black)))
            {
                var rr = new Rectangle(x, by, bw, bh);
                g.FillRectangle(b, rr);
            }

            // Fill with gradient
            int filled = Math.Max(1, (int)(pct / 100.0 * bw));
            if (filled > 0)
            {
                Color c1 = Color.FromArgb(180, barCol);
                Color c2 = barCol;
                using (var lb = new LinearGradientBrush(new Rectangle(x, by, filled, bh), c1, c2, 0f))
                    g.FillRectangle(lb, x, by, filled, bh);

                // Bright tip
                using (var tb = new SolidBrush(Color.FromArgb(200, 255, 255, 255)))
                    g.FillRectangle(tb, x + filled - 2, by, 2, bh);
            }
            x += bw + 10;

            // Pct
            string ps = pct.ToString("0.0") + "%";
            DrawStr(g, ps, _fBold, t.TextBright, x, cy);
            x += StrW(g, ps, _fBold) + 6;

            string ctxL = "/ " + Fmt(_ctx) + " ctx";
            DrawStr(g, ctxL, _fSm, t.TextDim, x, cy);
            x += StrW(g, ctxL, _fSm) + 16;

            Sep(g, x, H, t); x += 16;

            // ── Metrics ──────────────────────────────────────────────────
            x = Metric(g, x, cy, Fmt(total),       "used",  t.TextBright, t);
            Sep(g, x+2, H, t); x += 16;
            x = Metric(g, x, cy, Fmt(_tok.Input),  "in",    t.TextMid, t);
            Sep(g, x+2, H, t); x += 16;
            x = Metric(g, x, cy, Fmt(_tok.Output), "out",   t.TextMid, t);
            Sep(g, x+2, H, t); x += 16;
            x = Metric(g, x, cy, Fmt(_tok.CacheRead),"cache", t.TextMid, t);

            // ── Remaining (right side) ───────────────────────────────────
            string remS  = Fmt(remain) + " left";
            int    remW  = StrW(g, remS, _fBold) + StrW(g, " ●", _fBold) + 30;
            int    rx    = W - remW;

            Sep(g, rx, H, t); rx += 14;

            // Dot
            using (var b = new SolidBrush(Color.FromArgb(40, barCol)))
                g.FillEllipse(b, rx - 1, cy - 5, 10, 10);
            using (var b = new SolidBrush(barCol))
                g.FillEllipse(b, rx + 1, cy - 3, 6, 6);
            rx += 14;

            DrawStr(g, remS, _fBold, barCol, rx, cy);
        }

        // ── Draw helpers ──────────────────────────────────────────────────────
        void DrawStr(Graphics g, string s, Font f, Color c, int x, int cy)
        {
            SizeF sz = g.MeasureString(s, f);
            using (var b = new SolidBrush(c))
                g.DrawString(s, f, b, x, cy - sz.Height / 2f);
        }

        int StrW(Graphics g, string s, Font f) { return (int)g.MeasureString(s, f).Width; }

        void Sep(Graphics g, int x, int H, Theme t)
        {
            using (var p = new Pen(Color.FromArgb(t.IsDark ? 40 : 35, t.IsDark ? Color.White : Color.Black)))
                g.DrawLine(p, x, 6, x, H - 6);
        }

        int Metric(Graphics g, int x, int cy, string val, string lbl, Color vc, Theme t)
        {
            int vw = StrW(g, val, _fBold);
            int lw = StrW(g, lbl, _fSm);
            int w  = Math.Max(vw, lw);
            int mx = x + w / 2;

            SizeF vs = g.MeasureString(val, _fBold);
            SizeF ls = g.MeasureString(lbl, _fSm);

            using (var b = new SolidBrush(vc))
                g.DrawString(val, _fBold, b, mx - vs.Width / 2f, cy - vs.Height - 0.5f);
            using (var b = new SolidBrush(_theme.TextDim))
                g.DrawString(lbl, _fSm,  b, mx - ls.Width / 2f, cy + 1f);

            return x + w + 14;
        }

        static string Fmt(long n)
        {
            if (n >= 1000) return (n / 1000.0).ToString("0.#") + "k";
            return n.ToString();
        }

        // ── Misc ──────────────────────────────────────────────────────────────
        void OnMouseClick(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
                _tray.ContextMenuStrip.Show(this, e.Location);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW;
                return p;
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _tray.Visible = false;
            _fBold.Dispose(); _fReg.Dispose(); _fSm.Dispose();
            base.OnFormClosed(e);
        }
    }
}
