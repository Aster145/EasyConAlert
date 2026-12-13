using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace EasyConAlert
{
    public class HistoryEntry
    {
        public long Id;
        public DateTime Time;
        public string Title = "";
        public string Content = "";
        public string RemoteIp = "";
        public string Format = "";
        public string Mail = "";     // 邮件状态：未启用 / 未命中关键词 / 发送中… / 已发送 / 失败：…
        public bool IsTest;
    }

    /// <summary>
    /// 历史通知：内存列表 + history.json 持久化（exe 同目录），超过上限丢弃最旧的。线程安全。
    /// </summary>
    public static class HistoryStore
    {
        private static readonly object Sync = new object();
        private static readonly List<HistoryEntry> Items = new List<HistoryEntry>(); // 旧 → 新
        private static long _nextId = 1;
        private static int _max = 500;

        /// <summary>有新增、修改或清空时触发（可能在后台线程）。</summary>
        public static event Action Changed;

        public static string FilePath { get { return Path.Combine(AppPaths.DataDir, "history.json"); } }

        public static int MaxItems
        {
            get { return _max; }
            set
            {
                lock (Sync)
                {
                    _max = Math.Max(10, value);
                    if (Trim()) SaveLocked();
                }
            }
        }

        public static void Load()
        {
            lock (Sync)
            {
                Items.Clear();
                try
                {
                    if (!File.Exists(FilePath)) return;
                    var arr = Json.Parse(File.ReadAllText(FilePath, Encoding.UTF8)) as List<object>;
                    if (arr == null) return;
                    foreach (var o in arr)
                    {
                        var d = o as Dictionary<string, object>;
                        if (d == null) continue;
                        var e = new HistoryEntry
                        {
                            Id = _nextId++,
                            Title = Json.GetString(d, "title", ""),
                            Content = Json.GetString(d, "content", ""),
                            RemoteIp = Json.GetString(d, "ip", ""),
                            Format = Json.GetString(d, "format", ""),
                            Mail = Json.GetString(d, "mail", ""),
                            IsTest = Json.GetBool(d, "test", false),
                        };
                        DateTime t;
                        if (!DateTime.TryParseExact(Json.GetString(d, "time", ""), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t))
                            t = DateTime.MinValue;
                        e.Time = t;
                        if (e.Mail == "发送中…") e.Mail = "未知（程序退出时仍在发送）";
                        Items.Add(e);
                    }
                    Trim();
                }
                catch (Exception ex)
                {
                    Logger.Warn("读取历史记录失败（将重新开始记录）：" + ex.Message);
                }
            }
        }

        public static HistoryEntry Add(AlertMessage m, string mailStatus)
        {
            HistoryEntry e;
            lock (Sync)
            {
                e = new HistoryEntry
                {
                    Id = _nextId++,
                    Time = m.Time,
                    Title = m.Title ?? "",
                    Content = m.Content ?? "",
                    RemoteIp = m.RemoteIp ?? "",
                    Format = m.Format ?? "",
                    Mail = mailStatus ?? "",
                    IsTest = m.IsTest,
                };
                Items.Add(e);
                Trim();
                SaveLocked();
            }
            Raise();
            return e;
        }

        public static void UpdateMail(long id, string mailStatus)
        {
            bool found = false;
            lock (Sync)
            {
                foreach (var e in Items)
                    if (e.Id == id) { e.Mail = mailStatus; found = true; break; }
                if (found) SaveLocked();
            }
            if (found) Raise();
        }

        public static void Clear()
        {
            lock (Sync)
            {
                Items.Clear();
                SaveLocked();
            }
            Logger.Info("已清空历史通知");
            Raise();
        }

        /// <summary>返回副本，新 → 旧。</summary>
        public static List<HistoryEntry> Snapshot()
        {
            lock (Sync)
            {
                var list = new List<HistoryEntry>(Items.Count);
                for (int i = Items.Count - 1; i >= 0; i--)
                {
                    var s = Items[i];
                    list.Add(new HistoryEntry { Id = s.Id, Time = s.Time, Title = s.Title, Content = s.Content, RemoteIp = s.RemoteIp, Format = s.Format, Mail = s.Mail, IsTest = s.IsTest });
                }
                return list;
            }
        }

        public static int Count { get { lock (Sync) return Items.Count; } }

        private static bool Trim()
        {
            if (Items.Count <= _max) return false;
            Items.RemoveRange(0, Items.Count - _max);
            return true;
        }

        private static void SaveLocked()
        {
            try
            {
                var sb = new StringBuilder();
                sb.Append("[\n");
                for (int i = 0; i < Items.Count; i++)
                {
                    var e = Items[i];
                    sb.Append("  {\"time\":").Append(Json.Escape(e.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)))
                      .Append(",\"title\":").Append(Json.Escape(e.Title))
                      .Append(",\"content\":").Append(Json.Escape(e.Content))
                      .Append(",\"ip\":").Append(Json.Escape(e.RemoteIp))
                      .Append(",\"format\":").Append(Json.Escape(e.Format))
                      .Append(",\"mail\":").Append(Json.Escape(e.Mail))
                      .Append(",\"test\":").Append(e.IsTest ? "true" : "false")
                      .Append(i < Items.Count - 1 ? "},\n" : "}\n");
                }
                sb.Append("]\n");
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(tmp, FilePath);
            }
            catch (Exception ex)
            {
                Logger.Warn("保存历史记录失败：" + ex.Message);
            }
        }

        private static void Raise()
        {
            var h = Changed;
            if (h != null) { try { h(); } catch { } }
        }
    }
}
