using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace EasyConAlert
{
    /// <summary>右下角无边框置顶通知小窗：不抢焦点、点击关闭、到时淡出、鼠标悬停暂停计时。</summary>
    public class PopupForm : Form
    {
        private const int WS_EX_TOPMOST = 0x00000008;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOACTIVATE = 0x0010, SWP_SHOWWINDOW = 0x0040;
        private const int SW_SHOWNOACTIVATE = 4;

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int cmd);

        private static readonly Color Bg = Color.FromArgb(36, 38, 46);
        private static readonly Color Border = Color.FromArgb(70, 74, 88);
        private static readonly Color Accent = Color.FromArgb(79, 142, 247);
        private static readonly Color TitleColor = Color.White;
        private static readonly Color TextColor = Color.FromArgb(220, 223, 230);
        private static readonly Color MetaColor = Color.FromArgb(150, 155, 168);

        private readonly AlertMessage _msg;
        private readonly Timer _timer;
        private readonly Font _titleFont, _bodyFont, _metaFont;
        private Rectangle _titleRect, _bodyRect, _metaRect, _closeRect;
        private int _remainingMs;
        private bool _fading, _hover;
        private readonly float _s;

        public PopupForm(AlertMessage msg, int seconds)
        {
            _msg = msg;
            _remainingMs = Math.Max(1, seconds) * 1000;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Bg;
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            Text = "EasyCon 通知";

            using (var g = CreateGraphics()) _s = g.DpiX / 96f;
            string family = PickFont();
            _titleFont = new Font(family, 10.5f, FontStyle.Bold);
            _bodyFont = new Font(family, 9.75f);
            _metaFont = new Font(family, 8.25f);

            LayoutContent();

            _timer = new Timer { Interval = 50 };
            _timer.Tick += OnTick;

            MouseClick += delegate { CloseNow(); };
            MouseEnter += delegate { _hover = true; if (_fading) { _fading = false; Opacity = 1; } Invalidate(); };
            MouseLeave += delegate { _hover = false; Invalidate(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        private int S(float v) { return (int)Math.Round(v * _s); }

        private static string PickFont()
        {
            foreach (var f in new[] { "Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI" })
            {
                using (var t = new Font(f, 9f)) if (t.Name == f) return f;
            }
            return SystemFonts.MessageBoxFont.FontFamily.Name;
        }

        private void LayoutContent()
        {
            int width = S(360);
            int pad = S(14), left = S(18); // 左侧留出强调色条
            int inner = width - left - pad;
            var flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl;

            string title = Truncate(_msg.Title, 200);
            Size ts = TextRenderer.MeasureText(title, _titleFont, new Size(inner - S(18), int.MaxValue), flags);
            int titleH = Math.Min(ts.Height, _titleFont.Height * 2 + S(2));

            string body = Truncate(_msg.Content, 1000);
            Size bs = string.IsNullOrEmpty(body) ? Size.Empty : TextRenderer.MeasureText(body, _bodyFont, new Size(inner, int.MaxValue), flags);
            int maxBody = _bodyFont.Height * 8 + S(2);
            int bodyH = Math.Min(bs.Height, maxBody);

            int y = pad;
            _titleRect = new Rectangle(left, y, inner - S(18), titleH);
            _closeRect = new Rectangle(width - pad - S(14), y + S(1), S(14), S(14));
            y += titleH + S(6);
            _bodyRect = new Rectangle(left, y, inner, bodyH);
            if (bodyH > 0) y += bodyH + S(8);
            _metaRect = new Rectangle(left, y, inner, _metaFont.Height);
            y += _metaFont.Height + pad;

            ClientSize = new Size(width, y);
        }

        private static string Truncate(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= max ? s : s.Substring(0, max) + "…";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.None;
            using (var b = new SolidBrush(_hover ? Color.FromArgb(44, 47, 57) : Bg)) g.FillRectangle(b, ClientRectangle);
            using (var b = new SolidBrush(Accent)) g.FillRectangle(b, 0, 0, S(4), ClientSize.Height);
            using (var p = new Pen(Border)) g.DrawRectangle(p, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);

            var wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl | TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(g, Truncate(_msg.Title, 200), _titleFont, _titleRect, TitleColor, wrap);
            if (_bodyRect.Height > 0)
                TextRenderer.DrawText(g, Truncate(_msg.Content, 1000), _bodyFont, _bodyRect, TextColor, wrap);
            string meta = _msg.Time.ToString("yyyy-MM-dd HH:mm:ss") + (string.IsNullOrEmpty(_msg.RemoteIp) ? "" : "   来自 " + _msg.RemoteIp);
            TextRenderer.DrawText(g, meta, _metaFont, _metaRect, MetaColor, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

            // 关闭“×”
            using (var p = new Pen(_hover ? Color.White : MetaColor, Math.Max(1f, 1.4f * _s)))
            {
                int m = S(3);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.DrawLine(p, _closeRect.Left + m, _closeRect.Top + m, _closeRect.Right - m, _closeRect.Bottom - m);
                g.DrawLine(p, _closeRect.Right - m, _closeRect.Top + m, _closeRect.Left + m, _closeRect.Bottom - m);
            }
        }

        /// <summary>不激活地显示并置顶。</summary>
        public void ShowNoActivate()
        {
            Opacity = 0.97;
            try { ShowWindow(Handle, SW_SHOWNOACTIVATE); } catch { }
            Visible = true;
            try { SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW); }
            catch { TopMost = true; }
            _timer.Start();
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (_hover) return; // 悬停时暂停计时
            if (!_fading)
            {
                _remainingMs -= _timer.Interval;
                if (_remainingMs <= 0) _fading = true;
                return;
            }
            double o = Opacity - 0.08;
            if (o <= 0.05) CloseNow();
            else Opacity = o;
        }

        public void CloseNow()
        {
            _timer.Stop();
            if (!IsDisposed) Close();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
                _titleFont.Dispose();
                _bodyFont.Dispose();
                _metaFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>管理多条通知的堆叠：最新的在最下方，超出上限关闭最旧的。</summary>
    public class PopupManager
    {
        private readonly List<PopupForm> _list = new List<PopupForm>(); // 旧 → 新

        public void Show(AlertMessage msg, int seconds, int max)
        {
            max = Math.Max(1, max);
            while (_list.Count >= max)
            {
                var oldest = _list[0];
                _list.RemoveAt(0);
                oldest.CloseNow();
            }

            var f = new PopupForm(msg, seconds);
            f.FormClosed += delegate
            {
                _list.Remove(f);
                Relayout();
                f.Dispose();
            };
            _list.Add(f);
            Relayout();
            f.ShowNoActivate();
        }

        public void CloseAll()
        {
            foreach (var f in _list.ToArray()) f.CloseNow();
            _list.Clear();
        }

        private void Relayout()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int gap = 10;
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) gap = (int)Math.Round(10 * g.DpiX / 96f);
            int y = wa.Bottom - gap;
            for (int i = _list.Count - 1; i >= 0; i--)
            {
                var f = _list[i];
                y -= f.Height;
                if (y < wa.Top) y = wa.Top; // 超出屏幕顶部时贴顶（上限一般不会触发）
                f.Location = new Point(wa.Right - f.Width - gap, y);
                y -= gap;
            }
        }
    }
}
