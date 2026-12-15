using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace EasyConAlert
{
    /// <summary>托盘常驻程序：无主窗口，关闭任何子窗口都不退出，只有托盘菜单「退出」结束进程。</summary>
    public class TrayApp : ApplicationContext
    {
        public const string AppName = "EasyCon 推送接收器";
        public static readonly string Version = typeof(TrayApp).Assembly.GetName().Version.ToString(3);

        private static Icon _icon;
        public static Icon AppIcon
        {
            get
            {
                if (_icon != null) return _icon;
                try
                {
                    using (var s = typeof(TrayApp).Assembly.GetManifestResourceStream("EasyConAlert.app.ico"))
                        if (s != null) _icon = new Icon(s, SystemInformation.SmallIconSize);
                }
                catch { }
                if (_icon == null)
                {
                    try { _icon = Icon.ExtractAssociatedIcon(AppPaths.ExePath); } catch { }
                }
                return _icon ?? SystemIcons.Information;
            }
        }

        private readonly NotifyIcon _tray;
        private readonly Control _invoker;
        private readonly HttpServer _server = new HttpServer();
        private readonly PopupManager _popups = new PopupManager();
        private volatile AppConfig _cfg;
        private SettingsForm _settings;
        private HistoryForm _history;
        private ToolStripMenuItem _miUrl, _miAutoStart, _miStatus;
        private string _listenError;

        public TrayApp(bool fromAutostart)
        {
            // 用于把后台线程的事件封送回 UI 线程
            _invoker = new Control();
            _invoker.CreateControl();
            var h = _invoker.Handle;

            _cfg = LoadConfig();
            Logger.Info(string.Format("===== 程序启动 v{0}{1}  数据目录={2}", Version, fromAutostart ? "（开机自启）" : "", AppPaths.DataDir));
            HistoryStore.MaxItems = _cfg.HistoryMax;
            HistoryStore.Load();

            _tray = new NotifyIcon
            {
                Icon = AppIcon,
                Text = AppName,
                Visible = true,
                ContextMenuStrip = BuildMenu(),
            };
            _tray.DoubleClick += delegate { ShowSettings(); };
            _tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowSettings(); };

            _server.TokenProvider = () => _cfg.Token;
            _server.AlertReceived += OnAlertReceived;
            StartServer(true);
        }

        // ---------------- 配置 ----------------
        private static AppConfig LoadConfig()
        {
            string path = AppPaths.ConfigFile;
            try
            {
                bool created;
                var c = AppConfig.Load(path, out created);
                if (created) Logger.Info("首次运行，已生成默认配置：" + path);
                return c;
            }
            catch (Exception ex)
            {
                string bad = path + ".bad";
                try { if (File.Exists(bad)) File.Delete(bad); File.Move(path, bad); } catch { }
                Logger.Error("配置文件读取失败（已备份为 config.json.bad 并改用默认值）：" + ex.Message);
                MessageBox.Show("配置文件 config.json 格式有误，已备份为 config.json.bad 并改用默认配置。\n\n错误：" + ex.Message,
                    AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                var c = new AppConfig();
                try { c.Save(path); } catch { }
                return c;
            }
        }

        // ---------------- 监听 ----------------
        private void StartServer(bool initial)
        {
            var c = _cfg;
            try
            {
                _server.Start(c.ListenAddress, c.Port);
                _listenError = null;
                Logger.Info(string.Format("开始监听 {0}:{1}（局域网地址 {2}）", c.ListenAddress, c.Port, NetUtil.LanUrl(c.Port) ?? "无"));
                _tray.Text = Trim63(AppName + " - 端口 " + c.Port);
                if (!initial) _tray.ShowBalloonTip(3000, AppName, "已在端口 " + c.Port + " 重新开始监听", ToolTipIcon.Info);
            }
            catch (SocketException ex)
            {
                _listenError = ex.SocketErrorCode == SocketError.AddressAlreadyInUse || ex.SocketErrorCode == SocketError.AccessDenied
                    ? "端口 " + c.Port + " 已被占用或无权限"
                    : "监听失败：" + ex.Message;
                Logger.Error(_listenError + "（" + ex.SocketErrorCode + "）");
                _tray.Text = Trim63(AppName + " - 未监听！");
                _tray.ShowBalloonTip(8000, AppName, _listenError + "\n请在「设置」中更换端口。", ToolTipIcon.Error);
            }
            catch (Exception ex)
            {
                _listenError = "监听失败：" + ex.Message;
                Logger.Error(_listenError);
                _tray.ShowBalloonTip(8000, AppName, _listenError, ToolTipIcon.Error);
            }
        }

        private static string Trim63(string s) { return s.Length > 63 ? s.Substring(0, 63) : s; }

        // ---------------- 通知处理 ----------------
        private void OnAlertReceived(AlertMessage msg)
        {
            var c = _cfg;
            // 后台线程：写日志、判断邮件
            Logger.Info(string.Format("收到{5}通知 来源={0} 格式={1}{2} 标题={3} 内容={4}",
                msg.RemoteIp, msg.Format, msg.BodyWasGb18030 ? "(GB18030)" : "", Logger.OneLine(msg.Title), Logger.OneLine(msg.Content), msg.IsTest ? "测试" : ""));

            string mailStatus;
            bool sendMail = false;
            if (!c.Smtp.Enabled) mailStatus = "未启用";
            else
            {
                string matched;
                if (KeywordFilter.ShouldSend(c.Smtp.Keywords, msg.Title, msg.Content, out matched))
                {
                    if (matched != null) Logger.Info("命中邮件关键词「" + matched + "」，准备发送邮件");
                    mailStatus = "发送中…";
                    sendMail = true;
                }
                else
                {
                    mailStatus = "未命中关键词";
                    Logger.Info("邮件未发送：标题/内容未命中触发关键词 [" + c.Smtp.Keywords + "]");
                }
            }

            bool withImage = sendMail && c.Smtp.AttachImage;
            var entry = HistoryStore.Add(msg, mailStatus, withImage ? "处理中…" : "");
            if (sendMail)
            {
                long id = entry.Id;
                var smtp = c.Smtp.Clone();
                ThreadPool.QueueUserWorkItem(delegate { SendMailWithImage(smtp, msg, id, withImage); });
            }

            // UI 线程：弹窗 + 铃声（不受关键词过滤影响）
            try
            {
                _invoker.BeginInvoke((Action)delegate
                {
                    try
                    {
                        _popups.Show(msg, c.PopupSeconds, c.MaxPopups);
                        if (c.SoundEnabled) SoundHelper.Play(c.SoundFile);
                    }
                    catch (Exception ex) { Logger.Error("显示通知失败：" + ex); }
                });
            }
            catch (Exception ex) { Logger.Error("封送通知到界面线程失败：" + ex.Message); }
        }

        /// <summary>后台线程：读取并压缩截图 → 存进历史 → 发邮件 → 回写邮件状态。</summary>
        private static void SendMailWithImage(SmtpConfig smtp, AlertMessage msg, long historyId, bool withImage)
        {
            PreparedImage img = null;
            string note = null;
            if (withImage)
            {
                string reason;
                try { img = ShotImage.Prepare(smtp, false, out reason); }
                catch (Exception ex) { img = null; reason = "处理截图出错：" + ex.Message; }
                if (img != null)
                {
                    note = img.Summary;
                    string saved = HistoryStore.SaveImage(img, msg.Time);
                    HistoryStore.UpdateImage(historyId, saved, note);
                    Logger.Info("已附带截图：" + note);
                }
                else
                {
                    note = "未附带（" + reason + "）";
                    HistoryStore.UpdateImage(historyId, null, note);
                    Logger.Warn("邮件未附带截图：" + reason);
                }
            }

            string err = null;
            try { Mailer.SendAlert(smtp, msg, img, note); }
            catch (Exception ex)
            {
                err = ex.Message;
                Logger.Error("邮件发送失败：" + ex.Message);
            }
            HistoryStore.UpdateMail(historyId, err == null ? "已发送" : "失败：" + err);
        }

        // ---------------- 托盘菜单 ----------------
        private ContextMenuStrip BuildMenu()
        {
            var m = new ContextMenuStrip();
            var header = new ToolStripMenuItem(AppName + "  v" + Version) { Enabled = false };
            _miStatus = new ToolStripMenuItem("") { Enabled = false };
            _miUrl = new ToolStripMenuItem("");
            _miUrl.Click += delegate
            {
                string url = CurrentUrl();
                try { Clipboard.SetText(url); _tray.ShowBalloonTip(2000, AppName, "已复制：" + url, ToolTipIcon.Info); } catch { }
            };
            var miSettings = new ToolStripMenuItem("设置…");
            miSettings.Font = new Font(miSettings.Font, FontStyle.Bold);
            miSettings.Click += delegate { ShowSettings(); };
            var miHistory = new ToolStripMenuItem("历史通知…");
            miHistory.Click += delegate { ShowHistory(); };
            var miTest = new ToolStripMenuItem("发送测试通知");
            miTest.Click += delegate { SendTestAlert(); };
            var miLog = new ToolStripMenuItem("打开日志");
            miLog.Click += delegate { OpenPath(AppPaths.LogFile); };
            var miDir = new ToolStripMenuItem("打开程序目录");
            miDir.Click += delegate { OpenPath(AppPaths.DataDir); };
            _miAutoStart = new ToolStripMenuItem("开机自启");
            _miAutoStart.Click += delegate { ToggleAutoStart(); };
            var miExit = new ToolStripMenuItem("退出");
            miExit.Click += delegate { ExitApp(); };

            m.Items.AddRange(new ToolStripItem[]
            {
                header, _miStatus, _miUrl, new ToolStripSeparator(),
                miSettings, miHistory, miTest, new ToolStripSeparator(), miLog, miDir, new ToolStripSeparator(),
                _miAutoStart, new ToolStripSeparator(), miExit
            });
            m.Opening += delegate { RefreshMenu(); };
            return m;
        }

        private string CurrentUrl()
        {
            var c = _cfg;
            return (c.AllowLan ? NetUtil.LanUrl(c.Port) : null) ?? NetUtil.LocalUrl(c.Port);
        }

        private void RefreshMenu()
        {
            var c = _cfg;
            _miStatus.Text = _listenError != null ? "⚠ " + _listenError : "● 监听中 " + c.ListenAddress + ":" + c.Port;
            _miUrl.Text = CurrentUrl() + "  （点击复制）";
            _miAutoStart.Checked = AutoStart.IsEnabled();
        }

        private void ToggleAutoStart()
        {
            try
            {
                if (AutoStart.IsEnabled()) AutoStart.Disable();
                else AutoStart.Enable();
                _tray.ShowBalloonTip(2000, AppName, AutoStart.IsEnabled() ? "已开启开机自启" : "已关闭开机自启", ToolTipIcon.Info);
            }
            catch (Exception ex)
            {
                Logger.Error("切换开机自启失败：" + ex.Message);
                MessageBox.Show("切换开机自启失败：" + ex.Message, AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static void OpenPath(string path)
        {
            try
            {
                if (!File.Exists(path) && !Directory.Exists(path)) Logger.Info("（创建日志文件）");
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex) { MessageBox.Show("无法打开：" + path + "\n" + ex.Message, AppName); }
        }

        /// <summary>真正走一遍 HTTP：向自己 POST 一条测试通知，用于验证监听、弹窗、铃声与邮件规则。</summary>
        private void SendTestAlert()
        {
            var c = _cfg;
            int port = _server.IsRunning ? _server.Port : c.Port;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = TestSender.Send(port, c.Token, "测试通知", "这是一条测试通知，时间 " + DateTime.Now.ToString("HH:mm:ss"));
                if (err == null) return;
                Logger.Error("发送测试通知失败：" + err);
                try { _invoker.BeginInvoke((Action)delegate { _tray.ShowBalloonTip(5000, AppName, "测试通知失败：" + err, ToolTipIcon.Error); }); } catch { }
            });
        }

        /// <summary>给设置窗口用：按当前运行中的监听端口与已保存令牌发送。</summary>
        private string SendTestFromSettings(string title, string content)
        {
            var c = _cfg;
            int port = _server.IsRunning ? _server.Port : c.Port;
            return TestSender.Send(port, c.Token, title, content);
        }

        private void ShowHistory()
        {
            if (_history != null && !_history.IsDisposed)
            {
                if (_history.WindowState == FormWindowState.Minimized) _history.WindowState = FormWindowState.Normal;
                _history.Activate();
                return;
            }
            _history = new HistoryForm();
            _history.FormClosed += delegate { _history = null; };
            _history.Show();
            _history.Activate();
        }

        // ---------------- 设置 ----------------
        private void ShowSettings()
        {
            if (_settings != null && !_settings.IsDisposed)
            {
                _settings.WindowState = FormWindowState.Normal;
                _settings.Activate();
                return;
            }
            var old = _cfg;
            using (_settings = new SettingsForm(old, SendTestFromSettings, ShowHistory))
            {
                bool wasAuto = AutoStart.IsEnabled();
                if (_settings.ShowDialog() == DialogResult.OK && _settings.Result != null)
                {
                    var nc = _settings.Result;
                    try
                    {
                        nc.Save(AppPaths.ConfigFile);
                        Logger.Info("设置已保存");
                    }
                    catch (Exception ex)
                    {
                        Logger.Error("保存配置失败：" + ex.Message);
                        MessageBox.Show("保存配置失败：" + ex.Message, AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    _cfg = nc;
                    HistoryStore.MaxItems = nc.HistoryMax;

                    try
                    {
                        if (_settings.AutoStartResult && !wasAuto) AutoStart.Enable();
                        else if (!_settings.AutoStartResult && wasAuto) AutoStart.Disable();
                    }
                    catch (Exception ex) { Logger.Error("设置开机自启失败：" + ex.Message); }

                    if (nc.Port != old.Port || nc.AllowLan != old.AllowLan || !_server.IsRunning)
                    {
                        Logger.Info(string.Format("监听参数变更 {0}:{1} → {2}:{3}，重启监听", old.ListenAddress, old.Port, nc.ListenAddress, nc.Port));
                        StartServer(false);
                    }
                }
            }
            _settings = null;
        }

        private void ExitApp()
        {
            Logger.Info("用户退出程序");
            try { _server.Stop(); } catch { }
            try { _popups.CloseAll(); } catch { }
            try { if (_history != null) _history.Close(); } catch { }
            SoundHelper.StopAll();
            _tray.Visible = false;
            _tray.Dispose();
            ExitThread();
        }
    }
}
