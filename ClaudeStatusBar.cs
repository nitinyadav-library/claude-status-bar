using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.0")]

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

    // ── Win32 helpers ────────────────────────────────────────────────────────
    static class Win32
    {
        public const int GWL_EXSTYLE   = -20;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_TOPMOST    = 0x00000008;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const int SWP_NOMOVE       = 0x0002;
        public const int SWP_NOSIZE       = 0x0001;
        public const int SWP_NOACTIVATE   = 0x0010;
        public const int HWND_TOPMOST     = -1;

        [DllImport("user32.dll")] public static extern int  GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll")] public static extern int  SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
    }

    // ── Token state ──────────────────────────────────────────────────────────
    class TokenState
    {
        public long InputTokens;
        public long OutputTokens;
        public long CacheRead;
        public long CacheCreated;
        public string SessionId = "";
        public string LastFile  = "";
        public DateTime LastCheck = DateTime.MinValue;
    }

    // ── Main form ────────────────────────────────────────────────────────────
    class StatusBarForm : Form
    {
        const int BAR_HEIGHT   = 38;
        const int WM_HOTKEY    = 0x0312;
        const int HOTKEY_HIDE  = 1;

        // Detected at runtime from ~/.claude/settings.json or transcript
        int    _contextWindow = 200000;
        string _plan          = "Claude";

        TokenState _state = new TokenState();
        System.Windows.Forms.Timer _timer;
        NotifyIcon _tray;
        bool _visible = true;

        // Colors
        static readonly Color BG1       = Color.FromArgb(255, 10, 10, 14);
        static readonly Color BG2       = Color.FromArgb(255,  6,  6, 10);
        static readonly Color Border    = Color.FromArgb(20, 255, 255, 255);
        static readonly Color DimText   = Color.FromArgb(70, 255, 255, 255);
        static readonly Color BrightTxt = Color.FromArgb(220, 255, 255, 255);
        static readonly Color Accent    = Color.FromArgb(255, 224, 138, 60);
        static readonly Color Green     = Color.FromArgb(255,  74, 222, 128);
        static readonly Color Amber     = Color.FromArgb(255, 251, 191,  36);
        static readonly Color Orange    = Color.FromArgb(255, 249, 115,  22);
        static readonly Color Red       = Color.FromArgb(255, 239,  68,  68);

        public StatusBarForm()
        {
            SetupForm();
            SetupTray();
            DetectPlan();
            SetupTimer();
            RefreshData();
            Win32.RegisterHotKey(Handle, HOTKEY_HIDE, 0, (uint)Keys.Pause); // Pause key toggles
        }

        void SetupForm()
        {
            Text            = "Claude Status";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar   = false;
            TopMost         = true;
            DoubleBuffered  = true;
            BackColor       = BG1;
            Height          = BAR_HEIGHT;
            PositionBar();

            Paint       += OnPaint;
            MouseClick  += OnClick;
            Shown       += (s,e) => StayTopmost();
            SystemEvents.DisplaySettingsChanged += (s,e) => PositionBar();
        }

        void PositionBar()
        {
            Rectangle screen = Screen.PrimaryScreen.WorkingArea;
            SetBounds(screen.Left, screen.Top + screen.Height - BAR_HEIGHT, screen.Width, BAR_HEIGHT);
        }

        void StayTopmost()
        {
            Win32.SetWindowPos(Handle, new IntPtr(Win32.HWND_TOPMOST), 0, 0, 0, 0,
                Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
            int ex = Win32.GetWindowLong(Handle, Win32.GWL_EXSTYLE);
            Win32.SetWindowLong(Handle, Win32.GWL_EXSTYLE,
                ex | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE);
        }

        void SetupTray()
        {
            _tray = new NotifyIcon
            {
                Text    = "Claude Status Bar",
                Visible = true,
                Icon    = SystemIcons.Application,
            };
            var menu = new ContextMenu(new[]
            {
                new MenuItem("Toggle Visible", (s,e) => ToggleVisible()),
                new MenuItem("Reset Tokens",   (s,e) => { ResetState(); Invalidate(); }),
                new MenuItem("-"),
                new MenuItem("Exit",           (s,e) => { _tray.Visible=false; Application.Exit(); }),
            });
            _tray.ContextMenu    = menu;
            _tray.DoubleClick   += (s,e) => ToggleVisible();
        }

        void SetupTimer()
        {
            _timer = new System.Windows.Forms.Timer { Interval = 10000 };
            _timer.Tick += (s,e) => { RefreshData(); StayTopmost(); };
            _timer.Start();
        }

        void ToggleVisible()
        {
            _visible = !_visible;
            Visible  = _visible;
        }

        void ResetState()
        {
            _state.InputTokens = _state.OutputTokens = _state.CacheRead = _state.CacheCreated = 0;
        }

        // ── Plan detection ───────────────────────────────────────────────────
        void DetectPlan()
        {
            try
            {
                string settingsPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    ".claude", "settings.json");

                if (!File.Exists(settingsPath)) return;

                string json = File.ReadAllText(settingsPath);

                // Detect model tier from settings or known markers
                if (json.Contains("claude-opus") || json.Contains("opus"))
                { _plan = "Claude Max"; _contextWindow = 200000; }
                else if (json.Contains("max"))
                { _plan = "Claude Max"; _contextWindow = 200000; }
                else if (json.Contains("pro"))
                { _plan = "Claude Pro"; _contextWindow = 200000; }
                else
                { _plan = "Claude"; _contextWindow = 200000; }

                // Also check ~/.claude/auth.json or known profile files
                string[] profilePaths = {
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", ".credentials.json"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "auth.json"),
                };
                foreach (string p in profilePaths)
                {
                    if (!File.Exists(p)) continue;
                    string auth = File.ReadAllText(p);
                    if (auth.Contains("claude_max") || auth.Contains("max_")) { _plan = "Claude Max"; break; }
                    if (auth.Contains("claude_pro") || auth.Contains("pro_")) { _plan = "Claude Pro"; break; }
                }
            }
            catch { }
        }

        // ── Token data reader ────────────────────────────────────────────────
        void RefreshData()
        {
            try
            {
                string projectsDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    ".claude", "projects");

                if (!Directory.Exists(projectsDir)) return;

                // Find most-recently-written jsonl
                var files = Directory.GetFiles(projectsDir, "*.jsonl", SearchOption.AllDirectories);
                if (files.Length == 0) return;

                string latest = files.OrderByDescending(f => new FileInfo(f).LastWriteTime).First();
                if (latest == _state.LastFile && (DateTime.Now - _state.LastCheck).TotalSeconds < 8) return;

                _state.LastFile  = latest;
                _state.LastCheck = DateTime.Now;

                long inTok = 0, outTok = 0, cacheR = 0, cacheC = 0;

                foreach (string line in SafeReadLines(latest))
                {
                    if (!line.Contains("\"assistant\"")) continue;
                    inTok  = Math.Max(inTok,  ExtractLong(line, "input_tokens"));
                    outTok = Math.Max(outTok, ExtractLong(line, "output_tokens"));
                    cacheR = Math.Max(cacheR, ExtractLong(line, "cache_read_input_tokens"));
                    cacheC = Math.Max(cacheC, ExtractLong(line, "cache_creation_input_tokens"));
                }

                _state.InputTokens  = inTok;
                _state.OutputTokens = outTok;
                _state.CacheRead    = cacheR;
                _state.CacheCreated = cacheC;

                Invalidate();
            }
            catch { }
        }

        string[] SafeReadLines(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sr = new StreamReader(fs))
                    return sr.ReadToEnd().Split('\n');
            }
            catch { return new string[0]; }
        }

        static readonly Regex _numRx = new Regex(@"""(\w+)""\s*:\s*(\d+)");
        long ExtractLong(string json, string key)
        {
            // Simple key:value extraction without full JSON parse
            int idx = json.IndexOf("\"" + key + "\"");
            if (idx < 0) return 0;
            int colon = json.IndexOf(':', idx + key.Length + 2);
            if (colon < 0) return 0;
            int start = colon + 1;
            while (start < json.Length && json[start] == ' ') start++;
            int end = start;
            while (end < json.Length && char.IsDigit(json[end])) end++;
            if (end == start) return 0;
            long v; long.TryParse(json.Substring(start, end - start), out v);
            return v;
        }

        // ── Paint ────────────────────────────────────────────────────────────
        void OnPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode     = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            int W = Width, H = Height;

            // Background gradient
            using (var brush = new LinearGradientBrush(
                new Point(0,0), new Point(0,H), BG1, BG2))
                g.FillRectangle(brush, 0, 0, W, H);

            // Top border line
            using (var pen = new Pen(Color.FromArgb(18, 255, 255, 255)))
                g.DrawLine(pen, 0, 0, W, 0);

            // Compute metrics
            long total   = _state.InputTokens + _state.OutputTokens + _state.CacheRead;
            double pct   = Math.Min(100.0, (double)total / _contextWindow * 100.0);
            long remain  = Math.Max(0, _contextWindow - total);
            Color barCol = pct < 50 ? Green : pct < 75 ? Amber : pct < 90 ? Orange : Red;

            // Fonts
            var fMono   = new Font("Cascadia Code",  8f, FontStyle.Regular);
            var fMonoBd = new Font("Cascadia Code",  8f, FontStyle.Bold);
            var fSmall  = new Font("Cascadia Code",  7f, FontStyle.Regular);
            if (!FontInstalled("Cascadia Code"))
            {
                fMono   = new Font("Consolas", 8f);
                fMonoBd = new Font("Consolas", 8f, FontStyle.Bold);
                fSmall  = new Font("Consolas", 7f);
            }

            int x = 16, cy = H / 2;

            // ── Plan badge ──
            DrawDot(g, x + 3, cy, Accent);
            x += 12;
            DrawText(g, _plan, fMonoBd, Accent, x, cy);
            x += MeasureW(g, _plan, fMonoBd) + 18;

            // Separator
            DrawSep(g, x, H); x += 18;

            // ── Progress bar ──
            int barW = 110, barH = 5;
            int barY = cy - barH / 2;
            // Track
            using (var b = new SolidBrush(Color.FromArgb(25, 255, 255, 255)))
                g.FillRectangle(b, x, barY, barW, barH);
            // Fill
            int filled = (int)(pct / 100.0 * barW);
            if (filled > 0)
            {
                using (var gb = new LinearGradientBrush(
                    new Rectangle(x, barY, Math.Max(1,filled), barH),
                    Color.FromArgb(200, barCol), barCol, LinearGradientMode.Horizontal))
                    g.FillRectangle(gb, x, barY, filled, barH);
            }
            x += barW + 10;

            // Pct label
            string pctStr = pct.ToString("0.0") + "%";
            DrawText(g, pctStr, fMonoBd, BrightTxt, x, cy);
            x += MeasureW(g, pctStr, fMonoBd) + 6;
            string ctxLabel = "/ " + Fmt(_contextWindow) + " ctx";
            DrawText(g, ctxLabel, fSmall, DimText, x, cy);
            x += MeasureW(g, ctxLabel, fSmall) + 18;

            // Separator
            DrawSep(g, x, H); x += 18;

            // ── Metrics row ──
            x = DrawMetric(g, fMonoBd, fSmall, x, cy, Fmt(total),              "used",  BrightTxt);
            x += 4; DrawSep(g, x, H); x += 14;
            x = DrawMetric(g, fMonoBd, fSmall, x, cy, Fmt(_state.InputTokens), "in",    DimText);
            x += 4; DrawSep(g, x, H); x += 14;
            x = DrawMetric(g, fMonoBd, fSmall, x, cy, Fmt(_state.OutputTokens),"out",   DimText);
            x += 4; DrawSep(g, x, H); x += 14;
            x = DrawMetric(g, fMonoBd, fSmall, x, cy, Fmt(_state.CacheRead),   "cache", DimText);

            // ── Remaining (right-aligned) ──
            string remStr = Fmt(remain) + " left";
            int remW = MeasureW(g, remStr, fMonoBd) + 32;
            DrawSep(g, W - remW - 8, H);
            int rx = W - remW + 4;
            DrawDot(g, rx, cy, barCol);
            rx += 10;
            DrawText(g, remStr, fMonoBd, barCol, rx, cy);

            fMono.Dispose(); fMonoBd.Dispose(); fSmall.Dispose();
        }

        // ── Draw helpers ─────────────────────────────────────────────────────
        void DrawText(Graphics g, string s, Font f, Color c, int x, int cy)
        {
            SizeF sz = g.MeasureString(s, f);
            using (var b = new SolidBrush(c))
                g.DrawString(s, f, b, x, cy - sz.Height / 2);
        }

        int DrawMetric(Graphics g, Font fVal, Font fLbl, int x, int cy, string val, string lbl, Color vc)
        {
            SizeF sv = g.MeasureString(val, fVal);
            SizeF sl = g.MeasureString(lbl, fLbl);
            int colW = (int)Math.Max(sv.Width, sl.Width);
            int mid  = x + colW / 2;

            using (var bv = new SolidBrush(vc))
                g.DrawString(val, fVal, bv, mid - sv.Width / 2, cy - sv.Height - 1);
            using (var bl = new SolidBrush(DimText))
                g.DrawString(lbl, fLbl, bl, mid - sl.Width / 2, cy + 1);

            return x + colW + 12;
        }

        void DrawSep(Graphics g, int x, int H)
        {
            using (var p = new Pen(Color.FromArgb(18, 255, 255, 255)))
                g.DrawLine(p, x, 6, x, H - 6);
        }

        void DrawDot(Graphics g, int x, int cy, Color c)
        {
            using (var b = new SolidBrush(Color.FromArgb(180, c)))
                g.FillEllipse(b, x - 3, cy - 3, 6, 6);
            // glow
            using (var b2 = new SolidBrush(Color.FromArgb(40, c)))
                g.FillEllipse(b2, x - 5, cy - 5, 10, 10);
        }

        int MeasureW(Graphics g, string s, Font f)
        {
            return (int)g.MeasureString(s, f).Width;
        }

        bool FontInstalled(string name)
        {
            var fc = new System.Drawing.Text.InstalledFontCollection();
            return fc.Families.Any(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        }

        static string Fmt(long n)
        {
            if (n >= 1000) return (n / 1000.0).ToString("0.#") + "k";
            return n.ToString();
        }

        void OnClick(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
                _tray.ContextMenu.Show(this, e.Location);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_HIDE)
                ToggleVisible();
            base.WndProc(ref m);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            Win32.UnregisterHotKey(Handle, HOTKEY_HIDE);
            _tray.Visible = false;
            base.OnFormClosed(e);
        }

        // Don't steal focus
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
    }
}
