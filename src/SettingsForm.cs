using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace EasyConAlert
{
    /// <summary>设置窗口（模态）。全部用 TableLayoutPanel + AutoSize 布局，任何 DPI 下控件都完整可见。</summary>
    public class SettingsForm : Form
    {
        private readonly AppConfig _orig;
        private readonly Func<string, string, string> _sendTest;
        private readonly Action _showHistory;
        public AppConfig Result { get; private set; }
        public bool AutoStartResult { get; private set; }

        private float _s = 1f;
        private TextBox txtLanUrl, txtLocalUrl;
        private NumericUpDown numPort, numSeconds, numMax, numSmtpPort, numHistory;
        private ComboBox cboPreset;
        private Label lblPresetHint, lblTestStatus;
        private TextBox txtTestTitle, txtTestContent;
        private Button btnTest;
        private bool _applyingPreset;
        private CheckBox chkLan, chkSound, chkAutoStart, chkSmtp, chkSsl, chkShowPwd;
        private TextBox txtToken, txtSound, txtHost, txtUser, txtPwd, txtFrom, txtTo, txtKeywords;
        private Button btnTestMail;
        private Label lblMailStatus;
        private CheckBox chkImage, chkCompress;
        private TextBox txtImageFile;
        private NumericUpDown numImageAge, numMaxWidth, numQuality;
        private Button btnCheckImage;
        private Label lblImageStatus;

        public SettingsForm(AppConfig cfg, Func<string, string, string> sendTest, Action showHistory)
        {
            _orig = cfg.Clone();
            _sendTest = sendTest;
            _showHistory = showHistory;
            Text = "EasyCon 推送接收器 - 设置";
            Font = PickUiFont();
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None; // 尺寸已按 DPI 手动换算
            Padding = new Padding(0);
            using (var g = CreateGraphics()) _s = g.DpiX / 96f;
            try { Icon = TrayApp.AppIcon; } catch { }

            BuildUi();
            LoadValues(_orig);
        }

        private int S(int v) { return (int)Math.Round(v * _s); }

        private static Font PickUiFont()
        {
            foreach (var f in new[] { "Microsoft YaHei UI", "Microsoft YaHei" })
            {
                var t = new Font(f, 9f);
                if (t.Name == f) return t;
                t.Dispose();
            }
            return SystemFonts.MessageBoxFont;
        }

        // ---------------- 界面 ----------------
        private void BuildUi()
        {
            var root = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                Padding = new Padding(S(10)),
                Location = new Point(0, 0),
            };

            // ---- 顶部：本机推送 URL ----
            var urlBox = NewGroup("本机推送地址（填到 EasyCon 推送配置的 URL）");
            var urlGrid = NewGrid(3);
            txtLanUrl = new TextBox { ReadOnly = true, Width = S(420), Anchor = AnchorStyles.Left | AnchorStyles.Right };
            txtLocalUrl = new TextBox { ReadOnly = true, Width = S(420), Anchor = AnchorStyles.Left | AnchorStyles.Right };
            AddRow(urlGrid, "局域网：", txtLanUrl, CopyButton(txtLanUrl));
            AddRow(urlGrid, "本机：", txtLocalUrl, CopyButton(txtLocalUrl));
            urlBox.Controls.Add(urlGrid);

            var testBox = NewGroup("测试通知");
            var testGrid = NewGrid(3);
            txtTestTitle = new TextBox { Width = S(230), Text = "测试通知" };
            AddRow(testGrid, "标题：", txtTestTitle, null);
            txtTestContent = new TextBox { Width = S(230), Text = "找到闪光了！（这是一条测试通知）" };
            AddRow(testGrid, "内容：", txtTestContent, null);
            btnTest = new Button { Text = "发送测试通知", AutoSize = true, Margin = new Padding(0, S(2), S(4), S(2)) };
            btnTest.Click += OnSendTest;
            var btnHist = new Button { Text = "历史通知…", AutoSize = true, Margin = new Padding(0, S(2), 0, S(2)) };
            btnHist.Click += delegate { if (_showHistory != null) _showHistory(); };
            var testBtns = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(S(3), 0, 0, 0), Anchor = AnchorStyles.Left };
            testBtns.Controls.Add(btnTest);
            testBtns.Controls.Add(btnHist);
            AddRow(testGrid, "", testBtns, null, 2);
            testGrid.Controls.Add(new Label { AutoSize = true, Text = "", Margin = new Padding(0) });
            lblTestStatus = new Label { AutoSize = true, Text = "走完整流程：弹窗 + 铃声 + 邮件规则 + 历史记录（按已保存的设置）。含触发关键词时会真的发邮件，主题带 [测试]", ForeColor = SystemColors.GrayText, Margin = new Padding(S(3), 0, S(3), S(3)), MaximumSize = new Size(S(300), 0) };
            testGrid.Controls.Add(lblTestStatus);
            testGrid.SetColumnSpan(lblTestStatus, 2);
            testBox.Controls.Add(testGrid);
            root.Controls.Add(urlBox);

            // ---- 中部：左右两栏 ----
            var cols = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Margin = new Padding(0) };
            cols.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            cols.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var left = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Margin = new Padding(0), Anchor = AnchorStyles.Top | AnchorStyles.Left };
            left.Controls.Add(BuildGeneral());
            left.Controls.Add(testBox);
            cols.Controls.Add(left, 0, 0);
            var right = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Margin = new Padding(0), Anchor = AnchorStyles.Top | AnchorStyles.Left };
            right.Controls.Add(BuildMail());
            right.Controls.Add(BuildImage());
            cols.Controls.Add(right, 1, 0);
            root.Controls.Add(cols);

            // ---- 底部：按钮 ----
            var bottom = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Anchor = AnchorStyles.Right,
                Margin = new Padding(0, S(6), S(6), 0),
                WrapContents = false,
            };
            var btnCancel = new Button { Text = "取消", AutoSize = true, MinimumSize = new Size(S(88), S(30)), DialogResult = DialogResult.Cancel };
            var btnSave = new Button { Text = "保存", AutoSize = true, MinimumSize = new Size(S(88), S(30)) };
            btnSave.Click += OnSave;
            var lblCfg = new Label { Text = "配置文件：" + AppPaths.ConfigFile, AutoSize = true, ForeColor = SystemColors.GrayText, Anchor = AnchorStyles.Left, Margin = new Padding(0, S(9), S(20), 0) };
            bottom.Controls.Add(btnCancel);
            bottom.Controls.Add(btnSave);
            bottom.Controls.Add(lblCfg);
            root.Controls.Add(bottom);

            AcceptButton = btnSave;
            CancelButton = btnCancel;
            Controls.Add(root);
            _root = root;
            FitToContent();
        }

        private TableLayoutPanel _root;

        /// <summary>按内容首选尺寸设置窗口大小；超出屏幕工作区时出现滚动条。</summary>
        private void FitToContent()
        {
            _root.PerformLayout();
            Size pref = _root.GetPreferredSize(Size.Empty) + new Size(S(16), S(8)); // 留一点余量
            Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            Size chrome = SizeFromClientSize(Size.Empty);
            int w = Math.Min(pref.Width, wa.Width - chrome.Width);
            int h = Math.Min(pref.Height, wa.Height - chrome.Height);
            AutoScroll = w < pref.Width || h < pref.Height;
            ClientSize = new Size(w, h);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            FitToContent(); // 句柄创建后再算一次，字体度量更准确
            CenterToScreen();
        }

        private Control BuildGeneral()
        {
            var box = NewGroup("常规");
            var g = NewGrid(3);

            numPort = Num(1, 65535, S(110));
            AddRow(g, "监听端口：", numPort, null);
            chkLan = new CheckBox { Text = "允许局域网其他设备推送（监听 0.0.0.0）", AutoSize = true };
            AddRow(g, "", chkLan, null, 2);
            AddHint(g, "取消勾选则只监听 127.0.0.1，仅本机可推送");

            numSeconds = Num(1, 3600, S(110));
            AddRow(g, "弹窗停留秒数：", numSeconds, null);
            numMax = Num(1, 20, S(110));
            AddRow(g, "弹窗堆叠上限：", numMax, null);
            AddHint(g, "同时显示的弹窗超过上限时，自动关闭最旧的一条");
            numHistory = Num(10, 10000, S(110));
            AddRow(g, "历史保留条数：", numHistory, null);

            txtToken = new TextBox { Width = S(230) };
            AddRow(g, "令牌校验：", txtToken, null);
            AddHint(g, "留空=不校验；填写后推送须携带相同 token，否则返回 401");

            chkSound = new CheckBox { Text = "收到通知时响铃（每条响一次）", AutoSize = true };
            AddRow(g, "", chkSound, null, 2);

            txtSound = new TextBox { Width = S(230) };
            var soundBtns = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0), Anchor = AnchorStyles.Left };
            var btnBrowse = new Button { Text = "浏览…", AutoSize = true, MinimumSize = new Size(S(64), 0), Margin = new Padding(S(4), S(2), 0, S(2)) };
            var btnPreview = new Button { Text = "试听", AutoSize = true, MinimumSize = new Size(S(56), 0), Margin = new Padding(S(4), S(2), 0, S(2)) };
            btnBrowse.Click += OnBrowseSound;
            btnPreview.Click += delegate { SoundHelper.Play(txtSound.Text.Trim()); };
            soundBtns.Controls.Add(btnBrowse);
            soundBtns.Controls.Add(btnPreview);
            AddRow(g, "提示音文件：", txtSound, soundBtns);
            AddHint(g, "支持 .wav / .mp3；留空=使用系统提示音");

            chkAutoStart = new CheckBox { Text = "开机自动运行（当前用户，无需管理员）", AutoSize = true };
            AddRow(g, "", chkAutoStart, null, 2);

            box.Controls.Add(g);
            return box;
        }

        private Control BuildMail()
        {
            var box = NewGroup("邮件通知（SMTP）");
            var g = NewGrid(3);

            chkSmtp = new CheckBox { Text = "启用邮件通知", AutoSize = true };
            AddRow(g, "", chkSmtp, null, 2);

            cboPreset = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = S(230), MaxDropDownItems = 16 };
            cboPreset.Items.Add(SmtpPresets.CustomName);
            foreach (var p in SmtpPresets.All) cboPreset.Items.Add(p.Name);
            AddRow(g, "邮箱类型：", cboPreset, null);
            lblPresetHint = new Label { AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(S(3), 0, S(3), S(5)), MaximumSize = new Size(S(300), 0), Text = "选择后自动填写服务器、端口和 SSL；填写发件账号时也会自动识别" };
            g.Controls.Add(new Label { AutoSize = true, Text = "", Margin = new Padding(0) });
            g.Controls.Add(lblPresetHint);
            g.SetColumnSpan(lblPresetHint, 2);

            txtHost = new TextBox { Width = S(230) };
            AddRow(g, "SMTP 服务器：", txtHost, null);

            numSmtpPort = Num(1, 65535, S(110));
            chkSsl = new CheckBox { Text = "SSL/TLS", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(S(8), S(5), 0, 0) };
            var portRow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0), Anchor = AnchorStyles.Left };
            portRow.Controls.Add(numSmtpPort);
            portRow.Controls.Add(chkSsl);
            AddRow(g, "端口：", portRow, null);
            AddHint(g, "465=SSL 直连；587/25 勾选 SSL 时使用 STARTTLS");

            txtUser = new TextBox { Width = S(230) };
            AddRow(g, "发件账号：", txtUser, null);

            txtPwd = new TextBox { Width = S(230), UseSystemPasswordChar = true };
            chkShowPwd = new CheckBox { Text = "显示", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(S(4), S(5), 0, 0) };
            chkShowPwd.CheckedChanged += delegate { txtPwd.UseSystemPasswordChar = !chkShowPwd.Checked; };
            AddRow(g, "授权码：", txtPwd, chkShowPwd);
            AddHint(g, "QQ/163 邮箱填“授权码”，不是登录密码");

            txtFrom = new TextBox { Width = S(230) };
            AddRow(g, "发件人：", txtFrom, null);
            AddHint(g, "留空=同发件账号；可写成 伊机控 <xxx@qq.com>");

            txtTo = new TextBox { Width = S(230) };
            AddRow(g, "收件人：", txtTo, null);
            AddHint(g, "多个收件人用逗号分隔");

            txtKeywords = new TextBox { Width = S(230) };
            AddRow(g, "触发关键词：", txtKeywords, null);
            AddHint(g, "多个用逗号分隔；标题或内容含任一关键词才发邮件。留空=所有通知都发。弹窗和铃声不受此过滤影响");

            btnTestMail = new Button { Text = "发送测试邮件", AutoSize = true, MinimumSize = new Size(S(110), S(28)), Anchor = AnchorStyles.Left };
            btnTestMail.Click += OnTestMail;
            AddRow(g, "", btnTestMail, null, 2);
            lblMailStatus = new Label { AutoSize = true, MaximumSize = new Size(S(330), 0), Text = "", Anchor = AnchorStyles.Left, Margin = new Padding(S(3), 0, S(3), S(3)) };
            g.Controls.Add(new Label { AutoSize = true, Text = "" });
            g.Controls.Add(lblMailStatus);
            g.SetColumnSpan(lblMailStatus, 2);

            box.Controls.Add(g);
            return box;
        }

        private Control BuildImage()
        {
            var box = NewGroup("邮件附图（伊机控采集卡截图）");
            var g = NewGrid(3);

            chkImage = new CheckBox { Text = "发邮件时附带截图", AutoSize = true };
            AddRow(g, "", chkImage, null, 2);

            txtImageFile = new TextBox { Width = S(230) };
            var btnBrowse = new Button { Text = "浏览…", AutoSize = true, MinimumSize = new Size(S(64), 0), Margin = new Padding(S(4), S(2), 0, S(2)) };
            btnBrowse.Click += OnBrowseImage;
            AddRow(g, "截图文件：", txtImageFile, btnBrowse);
            AddHint(g, "伊机控脚本用 WRITEFILE 写出的截图文件（也可以是 .png / .jpg）");

            numImageAge = Num(0, 86400, S(80));
            AddRow(g, "有效期(秒)：", numImageAge, null);
            AddHint(g, "超过这么久没更新的截图不附带，防止发出旧图；0=不限制");

            chkCompress = new CheckBox { Text = "压缩", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, S(5), S(6), 0) };
            numMaxWidth = Num(0, 7680, S(70));
            numQuality = Num(10, 100, S(56));
            var compRow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(S(3), 0, 0, 0), Anchor = AnchorStyles.Left };
            compRow.Controls.Add(chkCompress);
            compRow.Controls.Add(new Label { Text = "最大宽度", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, S(6), S(2), 0) });
            compRow.Controls.Add(numMaxWidth);
            compRow.Controls.Add(new Label { Text = "质量", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(S(6), S(6), S(2), 0) });
            compRow.Controls.Add(numQuality);
            AddRow(g, "图片大小：", compRow, null, 2);
            AddHint(g, "缩小并转成 JPEG：1280 宽、质量 75 约 100~200 KB；宽度 0=不缩放");
            chkCompress.CheckedChanged += delegate { numMaxWidth.Enabled = numQuality.Enabled = chkCompress.Checked; };

            btnCheckImage = new Button { Text = "检查截图 / 压缩效果", AutoSize = true, MinimumSize = new Size(S(110), S(28)), Anchor = AnchorStyles.Left };
            btnCheckImage.Click += OnCheckImage;
            AddRow(g, "", btnCheckImage, null, 2);
            lblImageStatus = new Label { AutoSize = true, MaximumSize = new Size(S(330), 0), Text = "「发送测试邮件」也会带上当前截图（不检查有效期）", ForeColor = SystemColors.GrayText, Anchor = AnchorStyles.Left, Margin = new Padding(S(3), 0, S(3), S(3)) };
            g.Controls.Add(new Label { AutoSize = true, Text = "" });
            g.Controls.Add(lblImageStatus);
            g.SetColumnSpan(lblImageStatus, 2);

            box.Controls.Add(g);
            return box;
        }

        // ---------------- 布局辅助 ----------------
        /// <summary>分组：粗体标题 + 分隔线 + 内容（用 TableLayoutPanel 代替 GroupBox，自动尺寸更可靠）。</summary>
        private TableLayoutPanel NewGroup(string title)
        {
            var t = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                Margin = new Padding(S(6), S(4), S(6), S(4)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
            };
            t.Controls.Add(new Label
            {
                Text = title,
                AutoSize = true,
                Font = new Font(Font, FontStyle.Bold),
                ForeColor = Color.FromArgb(47, 110, 230),
                Margin = new Padding(0, 0, 0, S(2)),
            });
            var line = new Label { AutoSize = false, Height = 1, BackColor = Color.FromArgb(200, 205, 215), Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, S(4)) };
            t.Controls.Add(line);
            return t;
        }

        private TableLayoutPanel NewGrid(int cols)
        {
            var t = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = cols,
                Margin = new Padding(0),
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
            };
            for (int i = 0; i < cols; i++) t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            return t;
        }

        private void AddRow(TableLayoutPanel t, string label, Control main, Control extra, int span = 1)
        {
            var lbl = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Right, TextAlign = ContentAlignment.MiddleRight, Margin = new Padding(S(3), S(6), 0, S(3)) };
            if (main.Margin == new Padding(3)) main.Margin = new Padding(S(3)); // 默认边距按 DPI 放大
            t.Controls.Add(lbl);
            t.Controls.Add(main);
            if (span > 1) t.SetColumnSpan(main, span);
            else if (extra != null) t.Controls.Add(extra);
            else t.Controls.Add(new Label { AutoSize = true, Text = "", Margin = new Padding(0) });
        }

        private void AddHint(TableLayoutPanel t, string text)
        {
            t.Controls.Add(new Label { AutoSize = true, Text = "", Margin = new Padding(0) });
            var h = new Label
            {
                Text = text,
                AutoSize = true,
                ForeColor = SystemColors.GrayText,
                Margin = new Padding(S(3), 0, S(3), S(5)),
                MaximumSize = new Size(S(300), 0),
            };
            t.Controls.Add(h);
            t.SetColumnSpan(h, 2);
        }

        private NumericUpDown Num(int min, int max, int width)
        {
            return new NumericUpDown { Minimum = min, Maximum = max, Width = width, Anchor = AnchorStyles.Left, TextAlign = HorizontalAlignment.Left };
        }

        private Button CopyButton(TextBox src)
        {
            var b = new Button { Text = "复制", AutoSize = true, MinimumSize = new Size(S(56), 0), Margin = new Padding(S(4), S(2), 0, S(2)) };
            b.Click += delegate
            {
                if (string.IsNullOrEmpty(src.Text) || src.Text.StartsWith("(")) return;
                try { Clipboard.SetText(src.Text); b.Text = "已复制"; } catch { }
            };
            return b;
        }

        // ---------------- 数据 ----------------
        private void LoadValues(AppConfig c)
        {
            numPort.Value = c.Port;
            chkLan.Checked = c.AllowLan;
            numSeconds.Value = c.PopupSeconds;
            numMax.Value = c.MaxPopups;
            numHistory.Value = Math.Max(10, Math.Min(10000, c.HistoryMax));
            txtToken.Text = c.Token;
            chkSound.Checked = c.SoundEnabled;
            txtSound.Text = c.SoundFile;
            chkAutoStart.Checked = AutoStart.IsEnabled();

            chkSmtp.Checked = c.Smtp.Enabled;
            txtHost.Text = c.Smtp.Host;
            numSmtpPort.Value = c.Smtp.Port;
            chkSsl.Checked = c.Smtp.Ssl;
            txtUser.Text = c.Smtp.User;
            txtPwd.Text = c.Smtp.Password;
            txtFrom.Text = c.Smtp.From;
            txtTo.Text = c.Smtp.To;
            txtKeywords.Text = c.Smtp.Keywords;
            chkImage.Checked = c.Smtp.AttachImage;
            txtImageFile.Text = c.Smtp.ImageFile;
            numImageAge.Value = Math.Max(0, Math.Min(86400, c.Smtp.ImageMaxAge));
            chkCompress.Checked = c.Smtp.ImageCompress;
            numMaxWidth.Value = Math.Max(0, Math.Min(7680, c.Smtp.ImageMaxWidth));
            numQuality.Value = Math.Max(10, Math.Min(100, c.Smtp.ImageQuality));
            numMaxWidth.Enabled = numQuality.Enabled = chkCompress.Checked;

            SyncPresetFromFields();
            cboPreset.SelectedIndexChanged += delegate { OnPresetChanged(); };
            txtHost.TextChanged += delegate { if (!_applyingPreset) SyncPresetFromFields(); };
            numSmtpPort.ValueChanged += delegate { if (!_applyingPreset) SyncPresetFromFields(); };
            chkSsl.CheckedChanged += delegate { if (!_applyingPreset) SyncPresetFromFields(); };
            txtUser.Leave += delegate { AutoDetectPreset(); };

            numPort.ValueChanged += delegate { RefreshUrls(); };
            chkLan.CheckedChanged += delegate { RefreshUrls(); };
            RefreshUrls();
        }

        private void RefreshUrls()
        {
            int port = (int)numPort.Value;
            string lan = chkLan.Checked ? NetUtil.LanUrl(port) : null;
            txtLanUrl.Text = lan ?? (chkLan.Checked ? "(未找到局域网 IP)" : "(已关闭局域网推送)");
            txtLocalUrl.Text = NetUtil.LocalUrl(port);
        }

        private AppConfig CollectValues()
        {
            var c = _orig.Clone();
            c.Port = (int)numPort.Value;
            c.AllowLan = chkLan.Checked;
            c.PopupSeconds = (int)numSeconds.Value;
            c.MaxPopups = (int)numMax.Value;
            c.HistoryMax = (int)numHistory.Value;
            c.Token = txtToken.Text.Trim();
            c.SoundEnabled = chkSound.Checked;
            c.SoundFile = txtSound.Text.Trim().Trim('"');
            c.Smtp.Enabled = chkSmtp.Checked;
            c.Smtp.Host = txtHost.Text.Trim();
            c.Smtp.Port = (int)numSmtpPort.Value;
            c.Smtp.Ssl = chkSsl.Checked;
            c.Smtp.User = txtUser.Text.Trim();
            c.Smtp.Password = txtPwd.Text;
            c.Smtp.From = txtFrom.Text.Trim();
            c.Smtp.To = txtTo.Text.Trim();
            c.Smtp.Keywords = txtKeywords.Text.Trim();
            c.Smtp.AttachImage = chkImage.Checked;
            c.Smtp.ImageFile = txtImageFile.Text.Trim().Trim('"');
            c.Smtp.ImageMaxAge = (int)numImageAge.Value;
            c.Smtp.ImageCompress = chkCompress.Checked;
            c.Smtp.ImageMaxWidth = (int)numMaxWidth.Value;
            c.Smtp.ImageQuality = (int)numQuality.Value;
            return c;
        }

        // ---------------- SMTP 预设 ----------------
        private void OnPresetChanged()
        {
            if (_applyingPreset) return;
            int idx = cboPreset.SelectedIndex - 1;
            var p = idx >= 0 && idx < SmtpPresets.All.Count ? SmtpPresets.All[idx] : null;
            if (p == null) { lblPresetHint.Text = "自定义：手动填写服务器、端口和 SSL"; return; }
            _applyingPreset = true;
            txtHost.Text = p.Host;
            numSmtpPort.Value = p.Port;
            chkSsl.Checked = p.Ssl;
            _applyingPreset = false;
            lblPresetHint.Text = "授权码：" + p.Hint;
        }

        /// <summary>根据当前服务器/端口/SSL 反选下拉框（手动改了参数就显示“自定义”）。</summary>
        private void SyncPresetFromFields()
        {
            var p = SmtpPresets.ByHost(txtHost.Text);
            bool exact = p != null && p.Port == (int)numSmtpPort.Value && p.Ssl == chkSsl.Checked;
            _applyingPreset = true;
            cboPreset.SelectedIndex = exact ? SmtpPresets.All.IndexOf(p) + 1 : 0;
            _applyingPreset = false;
            lblPresetHint.Text = exact ? "授权码：" + p.Hint
                : (txtHost.Text.Trim().Length == 0 ? "选择后自动填写服务器、端口和 SSL；填写发件账号时也会自动识别" : "自定义：手动填写服务器、端口和 SSL");
        }

        /// <summary>发件账号失去焦点时按域名自动选择预设（服务器为空或仍是某个预设的默认值时才覆盖）。</summary>
        private void AutoDetectPreset()
        {
            var p = SmtpPresets.ByEmail(txtUser.Text);
            if (p == null) return;
            string host = txtHost.Text.Trim();
            if (host.Length > 0 && SmtpPresets.ByHost(host) == null) return; // 用户填了自定义服务器，不覆盖
            int want = SmtpPresets.All.IndexOf(p) + 1;
            if (cboPreset.SelectedIndex == want) return;
            cboPreset.SelectedIndex = want; // 触发 OnPresetChanged 填写参数
        }

        // ---------------- 测试通知 ----------------
        private void OnSendTest(object sender, EventArgs e)
        {
            if (_sendTest == null) return;
            string title = txtTestTitle.Text.Trim();
            string content = txtTestContent.Text.Trim();
            if (title.Length == 0 && content.Length == 0) { content = "测试"; txtTestContent.Text = content; }
            btnTest.Enabled = false;
            lblTestStatus.ForeColor = SystemColors.GrayText;
            lblTestStatus.Text = "正在发送…";
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = _sendTest(title, content);
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        btnTest.Enabled = true;
                        lblTestStatus.ForeColor = err == null ? Color.FromArgb(0, 128, 0) : Color.FromArgb(200, 0, 0);
                        lblTestStatus.Text = err == null
                            ? "✔ 已发送，右下角应出现弹窗并响铃；邮件是否发送可在「历史通知」里查看"
                            : "✘ 发送失败：" + err;
                    });
                }
                catch { }
            });
        }

        private void OnBrowseSound(object sender, EventArgs e)
        {
            using (var dlg = new OpenFileDialog
            {
                Title = "选择提示音文件",
                Filter = "音频文件 (*.wav;*.mp3)|*.wav;*.mp3|所有文件 (*.*)|*.*",
                CheckFileExists = true,
            })
            {
                try
                {
                    string cur = txtSound.Text.Trim();
                    if (cur.Length > 0 && File.Exists(cur)) dlg.InitialDirectory = Path.GetDirectoryName(cur);
                    else dlg.InitialDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media");
                }
                catch { }
                if (dlg.ShowDialog(this) == DialogResult.OK) txtSound.Text = dlg.FileName;
            }
        }

        private void OnTestMail(object sender, EventArgs e)
        {
            var c = CollectValues().Smtp;
            if (string.IsNullOrEmpty(c.Host) || string.IsNullOrEmpty(c.To))
            {
                SetMailStatus("请先填写 SMTP 服务器和收件人", false);
                return;
            }
            btnTestMail.Enabled = false;
            SetMailStatus("正在发送…", true);
            var msg = new AlertMessage { Title = "测试邮件", Content = "这是一封来自 EasyCon 本地推送接收器的测试邮件。\r\n收到说明 SMTP 配置正确。", RemoteIp = "" };
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = null;
                PreparedImage img = null;
                string note = null;
                if (c.AttachImage)
                {
                    string reason;
                    try { img = ShotImage.Prepare(c, true, out reason); }
                    catch (Exception ex) { reason = ex.Message; }
                    note = img != null ? img.Summary : "未附带（" + reason + "）";
                }
                try { Mailer.Send(c, "[EasyCon] " + msg.Title, Mailer.BuildBody(msg, note), img); }
                catch (Exception ex) { err = ex.Message; }
                if (err == null) Logger.Info("测试邮件发送成功 → " + c.To + (note != null ? "  截图：" + note : ""));
                else Logger.Error("测试邮件发送失败：" + err);
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        btnTestMail.Enabled = true;
                        SetMailStatus(err == null
                            ? "✔ 发送成功，请查收 " + c.To + (note != null ? "\n截图：" + note : "")
                            : "✘ 发送失败：" + err, err == null);
                    });
                }
                catch { } // 窗口已关闭
            });
        }

        private void OnBrowseImage(object sender, EventArgs e)
        {
            using (var dlg = new OpenFileDialog
            {
                Title = "选择伊机控写出的截图文件",
                Filter = "截图文件 (*.txt;*.png;*.jpg;*.jpeg;*.bmp)|*.txt;*.png;*.jpg;*.jpeg;*.bmp|所有文件 (*.*)|*.*",
                CheckFileExists = false,
            })
            {
                try
                {
                    string cur = txtImageFile.Text.Trim().Trim('"');
                    string dir = cur.Length > 0 ? Path.GetDirectoryName(cur) : null;
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) { dlg.InitialDirectory = dir; dlg.FileName = Path.GetFileName(cur); }
                }
                catch { }
                if (dlg.ShowDialog(this) == DialogResult.OK) txtImageFile.Text = dlg.FileName;
            }
        }

        /// <summary>按当前表单（未保存也可以）读取截图并压缩一次，显示尺寸和大小。</summary>
        private void OnCheckImage(object sender, EventArgs e)
        {
            var c = CollectValues().Smtp;
            btnCheckImage.Enabled = false;
            SetImageStatus("正在读取…", Color.Gray);
            ThreadPool.QueueUserWorkItem(delegate
            {
                string text;
                bool ok = false;
                try
                {
                    string reason;
                    var img = ShotImage.Prepare(c, true, out reason);
                    if (img == null) text = "✘ " + reason;
                    else
                    {
                        ok = true;
                        double age = (DateTime.Now - img.FileTime).TotalSeconds;
                        text = "✔ 将发送：" + img.Summary + "\n截图文件 " + ShotImage.FormatAge(age) + "前更新" +
                               (c.ImageMaxAge > 0 && age > c.ImageMaxAge ? "（已超过有效期，收到推送时不会附带）" : "");
                    }
                }
                catch (Exception ex) { text = "✘ 处理截图出错：" + ex.Message; }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        btnCheckImage.Enabled = true;
                        SetImageStatus(text, ok ? Color.FromArgb(0, 128, 0) : Color.FromArgb(200, 0, 0));
                    });
                }
                catch { }
            });
        }

        private void SetImageStatus(string text, Color color)
        {
            lblImageStatus.Text = text;
            lblImageStatus.ForeColor = color;
        }

        private void SetMailStatus(string text, bool ok)
        {
            lblMailStatus.Text = text;
            lblMailStatus.ForeColor = ok ? Color.FromArgb(0, 128, 0) : Color.FromArgb(200, 0, 0);
        }

        private void OnSave(object sender, EventArgs e)
        {
            var c = CollectValues();
            if (c.Smtp.Enabled && (string.IsNullOrEmpty(c.Smtp.Host) || string.IsNullOrEmpty(c.Smtp.To)))
            {
                MessageBox.Show(this, "已启用邮件通知，请填写 SMTP 服务器和收件人。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (c.Smtp.Enabled && c.Smtp.AttachImage && c.Smtp.ImageFile.Length == 0)
            {
                MessageBox.Show(this, "已勾选「发邮件时附带截图」，请填写截图文件路径。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (c.SoundFile.Length > 0 && !File.Exists(c.SoundFile))
            {
                if (MessageBox.Show(this, "提示音文件不存在，将使用系统提示音。仍要保存吗？", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;
            }
            Result = c;
            AutoStartResult = chkAutoStart.Checked;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
