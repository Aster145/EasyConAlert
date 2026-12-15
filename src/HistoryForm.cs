using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace EasyConAlert
{
    /// <summary>历史通知窗口（非模态，可一直开着，新通知实时出现）。</summary>
    public class HistoryForm : Form
    {
        private readonly ListView _list;
        private readonly TextBox _search, _detail;
        private readonly Label _count;
        private readonly CheckBox _hideTest, _onlyMail;
        private readonly PictureBox _pic;
        private readonly Label _picInfo;
        private readonly Button _btnOpenPic;
        private string _picPath;
        private readonly Timer _debounce;
        private List<HistoryEntry> _shown = new List<HistoryEntry>();
        private float _s = 1f;

        public HistoryForm()
        {
            Text = "EasyCon 推送接收器 - 历史通知";
            Font = PickUiFont();
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            try { Icon = TrayApp.AppIcon; } catch { }
            using (var g = CreateGraphics()) _s = g.DpiX / 96f;
            Size = new Size(S(1000), S(640));
            MinimumSize = new Size(S(560), S(360));

            // ---- 顶部工具栏 ----
            var bar = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 9, Padding = new Padding(S(8), S(8), S(8), S(4)) };
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(180)));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.Controls.Add(new Label { Text = "搜索：", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, S(6), 0, 0) });
            _search = new TextBox { Dock = DockStyle.Fill, Margin = new Padding(0, S(2), S(8), S(2)) };
            bar.Controls.Add(_search);
            _hideTest = new CheckBox { Text = "隐藏测试通知", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, S(5), S(8), 0) };
            bar.Controls.Add(_hideTest);
            _onlyMail = new CheckBox { Text = "只看发过邮件的", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, S(5), S(8), 0) };
            bar.Controls.Add(_onlyMail);
            _count = new Label { AutoSize = false, Dock = DockStyle.Bottom, Height = S(24), ForeColor = SystemColors.GrayText, Padding = new Padding(S(10), S(4), 0, 0) };
            bar.Controls.Add(new Label { AutoSize = true, Text = "" });
            var btnCopy = new Button { Text = "复制选中", AutoSize = true, Margin = new Padding(S(4), S(1), 0, S(1)) };
            var btnExport = new Button { Text = "打开记录文件", AutoSize = true, Margin = new Padding(S(4), S(1), 0, S(1)) };
            var btnPicDir = new Button { Text = "截图文件夹", AutoSize = true, Margin = new Padding(S(4), S(1), 0, S(1)) };
            var btnClear = new Button { Text = "清空历史", AutoSize = true, Margin = new Padding(S(4), S(1), 0, S(1)) };
            bar.Controls.Add(btnCopy);
            bar.Controls.Add(btnExport);
            bar.Controls.Add(btnPicDir);
            bar.Controls.Add(btnClear);

            // ---- 列表 + 详情 ----
            var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, Panel1MinSize = S(120), Panel2MinSize = S(60) };
            _list = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                HideSelection = false,
                MultiSelect = true,
                GridLines = true,
            };
            _list.Columns.Add("时间", S(150));
            _list.Columns.Add("标题", S(150));
            _list.Columns.Add("内容", S(230));
            _list.Columns.Add("来源", S(105));
            _list.Columns.Add("邮件", S(110));
            _list.Columns.Add("截图", S(200));
            _detail = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = SystemColors.Window };

            // 详情区右侧：截图预览（双击或点按钮用系统看图软件打开）
            var picPanel = new TableLayoutPanel { Dock = DockStyle.Right, Width = S(300), ColumnCount = 1, RowCount = 3, Padding = new Padding(S(8), 0, 0, 0) };
            picPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            picPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            picPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _pic = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(32, 32, 32), BorderStyle = BorderStyle.FixedSingle, Cursor = Cursors.Hand, Margin = new Padding(0) };
            _picInfo = new Label { Dock = DockStyle.Fill, AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(0, S(3), 0, 0), MaximumSize = new Size(S(290), 0) };
            _btnOpenPic = new Button { Text = "打开截图", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, S(3), 0, 0), Enabled = false };
            picPanel.Controls.Add(_pic, 0, 0);
            picPanel.Controls.Add(_picInfo, 0, 1);
            picPanel.Controls.Add(_btnOpenPic, 0, 2);

            split.Panel1.Controls.Add(_list);
            split.Panel2.Controls.Add(_detail);
            split.Panel2.Controls.Add(picPanel);
            split.Panel1.Padding = new Padding(S(8), 0, S(8), S(2));
            split.Panel2.Padding = new Padding(S(8), S(2), S(8), S(8));

            Controls.Add(split);
            Controls.Add(bar);
            Controls.Add(_count);
            Shown += delegate { try { split.SplitterDistance = Math.Max(S(120), split.Height - S(220)); } catch { } };

            _debounce = new Timer { Interval = 200 };
            _debounce.Tick += delegate { _debounce.Stop(); Reload(); };
            _search.TextChanged += delegate { _debounce.Stop(); _debounce.Start(); };
            _hideTest.CheckedChanged += delegate { Reload(); };
            _onlyMail.CheckedChanged += delegate { Reload(); };
            _pic.DoubleClick += delegate { OpenPicture(); };
            _btnOpenPic.Click += delegate { OpenPicture(); };
            _list.DoubleClick += delegate { OpenPicture(); };
            btnPicDir.Click += delegate
            {
                try
                {
                    System.IO.Directory.CreateDirectory(HistoryStore.ImagesDir);
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(HistoryStore.ImagesDir) { UseShellExecute = true });
                }
                catch (Exception ex) { MessageBox.Show(this, "无法打开：" + HistoryStore.ImagesDir + "\n" + ex.Message, Text); }
            };
            _list.SelectedIndexChanged += delegate { ShowDetail(); };
            _list.KeyDown += (s, e) => { if (e.Control && e.KeyCode == Keys.C) CopySelected(); if (e.Control && e.KeyCode == Keys.A) SelectAll(); };
            btnCopy.Click += delegate { CopySelected(); };
            btnExport.Click += delegate
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(HistoryStore.FilePath) { UseShellExecute = true }); }
                catch (Exception ex) { MessageBox.Show(this, "无法打开：" + HistoryStore.FilePath + "\n" + ex.Message, Text); }
            };
            btnClear.Click += delegate
            {
                if (HistoryStore.Count == 0) return;
                if (MessageBox.Show(this, "确定清空全部 " + HistoryStore.Count + " 条历史通知吗？此操作不可恢复。", Text,
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                    HistoryStore.Clear();
            };

            HistoryStore.Changed += OnStoreChanged;
            Reload();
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

        private void OnStoreChanged()
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke((Action)Reload); } catch { }
        }

        private void Reload()
        {
            if (IsDisposed) return;
            long selectedId = _list.SelectedItems.Count > 0 ? ((HistoryEntry)_list.SelectedItems[0].Tag).Id : -1;
            string q = _search.Text.Trim();
            var all = HistoryStore.Snapshot();
            _shown = new List<HistoryEntry>();
            foreach (var e in all)
            {
                if (_hideTest.Checked && e.IsTest) continue;
                if (_onlyMail.Checked && !e.MailAttempted) continue;
                if (q.Length > 0 &&
                    e.Title.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    e.Content.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    e.RemoteIp.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    e.Mail.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    e.ImageInfo.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                _shown.Add(e);
            }

            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (var e in _shown)
            {
                var it = new ListViewItem(e.Time == DateTime.MinValue ? "" : e.Time.ToString("yyyy-MM-dd HH:mm:ss"));
                it.SubItems.Add((e.IsTest ? "[测试] " : "") + e.Title);
                it.SubItems.Add(OneLine(e.Content, 200));
                it.SubItems.Add(e.RemoteIp);
                it.SubItems.Add(e.Mail);
                it.SubItems.Add(ImageColumn(e));
                it.Tag = e;
                if (e.IsTest) it.ForeColor = SystemColors.GrayText;
                else if (e.Mail.StartsWith("失败")) it.ForeColor = Color.FromArgb(200, 0, 0);
                else if (e.Mail == "已发送") it.ForeColor = Color.FromArgb(0, 110, 0);
                if (e.Id == selectedId) it.Selected = true;
                _list.Items.Add(it);
            }
            _list.EndUpdate();
            _count.Text = q.Length > 0 || _hideTest.Checked || _onlyMail.Checked
                ? string.Format("显示 {0} / 共 {1} 条", _shown.Count, all.Count)
                : string.Format("共 {0} 条（最多保留 {1} 条）", all.Count, HistoryStore.MaxItems);
            ShowDetail();
        }

        private static string OneLine(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("\r\n", " ⏎ ").Replace("\n", " ⏎ ").Replace("\r", " ");
            return s.Length > max ? s.Substring(0, max) + "…" : s;
        }

        private static string ImageColumn(HistoryEntry e)
        {
            if (!string.IsNullOrEmpty(e.Image)) return "🖼 " + e.ImageInfo;
            return e.ImageInfo ?? "";
        }

        private static string Describe(HistoryEntry e)
        {
            var sb = new StringBuilder();
            sb.Append("标题：").Append(e.Title).Append(e.IsTest ? "（测试通知）" : "").Append("\r\n");
            sb.Append("时间：").Append(e.Time.ToString("yyyy-MM-dd HH:mm:ss"));
            if (!string.IsNullOrEmpty(e.RemoteIp)) sb.Append("    来源：").Append(e.RemoteIp);
            if (!string.IsNullOrEmpty(e.Format)) sb.Append("    格式：").Append(e.Format);
            sb.Append("    邮件：").Append(string.IsNullOrEmpty(e.Mail) ? "-" : e.Mail).Append("\r\n");
            if (!string.IsNullOrEmpty(e.ImageInfo)) sb.Append("截图：").Append(e.ImageInfo).Append("\r\n");
            sb.Append("\r\n");
            sb.Append((e.Content ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n"));
            return sb.ToString();
        }

        private void ShowDetail()
        {
            if (_list.SelectedItems.Count == 0)
            {
                _detail.Text = _shown.Count == 0 ? "（暂无记录）" : "（选中一条查看完整内容，Ctrl+C 复制；有截图的记录双击可打开大图）";
                ShowPicture(null);
                return;
            }
            var e = (HistoryEntry)_list.SelectedItems[0].Tag;
            _detail.Text = Describe(e);
            ShowPicture(e);
        }

        /// <summary>右侧预览这条记录随邮件发出的截图。图片读进内存，不占用文件。</summary>
        private void ShowPicture(HistoryEntry e)
        {
            string path = e != null ? e.ImagePath : null;
            if (path == _picPath && path != null) return; // 同一张，不重复加载（列表刷新时避免闪烁）
            var old = _pic.Image;
            _pic.Image = null;
            if (old != null) old.Dispose();
            _picPath = null;
            _btnOpenPic.Enabled = false;

            if (e == null) { _picInfo.Text = ""; return; }
            if (path == null)
            {
                _picInfo.Text = string.IsNullOrEmpty(e.ImageInfo) ? "这条通知没有附带截图" : "没有截图：" + e.ImageInfo;
                return;
            }
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                using (var ms = new MemoryStream(bytes))
                using (var img = Image.FromStream(ms))
                    _pic.Image = new Bitmap(img);
                _picPath = path;
                _btnOpenPic.Enabled = true;
                _picInfo.Text = e.ImageInfo + "（双击打开大图）";
            }
            catch (Exception ex)
            {
                _picInfo.Text = File.Exists(path) ? "截图无法显示：" + ex.Message : "截图文件已被删除：" + Path.GetFileName(path);
            }
        }

        private void OpenPicture()
        {
            if (_picPath == null || !File.Exists(_picPath)) return;
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_picPath) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show(this, "无法打开：" + _picPath + "\n" + ex.Message, Text); }
        }

        private void SelectAll()
        {
            _list.BeginUpdate();
            foreach (ListViewItem it in _list.Items) it.Selected = true;
            _list.EndUpdate();
        }

        private void CopySelected()
        {
            if (_list.SelectedItems.Count == 0) return;
            var sb = new StringBuilder();
            foreach (ListViewItem it in _list.SelectedItems)
            {
                if (sb.Length > 0) sb.Append("\r\n\r\n------------------------------\r\n\r\n");
                sb.Append(Describe((HistoryEntry)it.Tag));
            }
            try { Clipboard.SetText(sb.ToString()); } catch { }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            HistoryStore.Changed -= OnStoreChanged;
            _debounce.Dispose();
            if (_pic.Image != null) { _pic.Image.Dispose(); _pic.Image = null; }
            base.OnFormClosed(e);
        }
    }
}
