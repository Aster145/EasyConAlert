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
        public string Image = "";     // 随邮件发出的截图（history_images 目录下的文件名），空=没有附图
        public string ImageInfo = ""; // 附图说明：尺寸/大小，或没附图的原因

        /// <summary>截图文件的完整路径；没有附图时为 null。</summary>
        public string ImagePath { get { return string.IsNullOrEmpty(Image) ? null : Path.Combine(HistoryStore.ImagesDir, Image); } }

        /// <summary>是否走过发邮件流程（已发送 / 失败 / 发送中 / 未知）。</summary>
        public bool MailAttempted
        {
            get { return Mail == "已发送" || Mail == "发送中…" || Mail.StartsWith("失败") || Mail.StartsWith("未知"); }
        }

        public HistoryEntry Copy() { return (HistoryEntry)MemberwiseClone(); }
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

        /// <summary>随邮件发出的截图保存在这里，历史记录被淘汰或清空时一起删除。</summary>
        public static string ImagesDir { get { return Path.Combine(AppPaths.DataDir, "history_images"); } }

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
                            Image = Json.GetString(d, "image", ""),
                            ImageInfo = Json.GetString(d, "imageInfo", ""),
                        };
                        DateTime t;
                        if (!DateTime.TryParseExact(Json.GetString(d, "time", ""), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t))
                            t = DateTime.MinValue;
                        e.Time = t;
                        if (e.Mail == "发送中…") e.Mail = "未知（程序退出时仍在发送）";
                        if (e.ImageInfo == "处理中…") e.ImageInfo = "";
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

        public static HistoryEntry Add(AlertMessage m, string mailStatus) { return Add(m, mailStatus, ""); }

        public static HistoryEntry Add(AlertMessage m, string mailStatus, string imageInfo)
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
                    ImageInfo = imageInfo ?? "",
                };
                Items.Add(e);
                Trim();
                SaveLocked();
            }
            Raise();
            return e;
        }

        /// <summary>把随邮件发出的截图存进 history_images，返回文件名；失败返回 null。</summary>
        public static string SaveImage(PreparedImage img, DateTime time)
        {
            if (img == null || img.Data == null || img.Data.Length == 0) return null;
            try
            {
                Directory.CreateDirectory(ImagesDir);
                string name = time.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + "_" + Guid.NewGuid().ToString("N").Substring(0, 6) + img.Ext;
                File.WriteAllBytes(Path.Combine(ImagesDir, name), img.Data);
                return name;
            }
            catch (Exception ex)
            {
                Logger.Warn("保存历史截图失败：" + ex.Message);
                return null;
            }
        }

        public static void UpdateImage(long id, string image, string imageInfo)
        {
            bool found = false;
            lock (Sync)
            {
                foreach (var e in Items)
                    if (e.Id == id) { e.Image = image ?? ""; e.ImageInfo = imageInfo ?? ""; found = true; break; }
                if (found) SaveLocked();
            }
            if (found) Raise();
            else DeleteImages(new List<string> { image }); // 记录已被淘汰，图片也不用留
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
            List<string> images;
            lock (Sync)
            {
                images = ImagesOf(Items);
                Items.Clear();
                SaveLocked();
            }
            DeleteImages(images);
            // 顺手清掉目录里没有记录引用的旧图片
            try
            {
                if (Directory.Exists(ImagesDir))
                    foreach (var f in Directory.GetFiles(ImagesDir)) { try { File.Delete(f); } catch { } }
            }
            catch { }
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
                    list.Add(Items[i].Copy());
                }
                return list;
            }
        }

        public static int Count { get { lock (Sync) return Items.Count; } }

        private static bool Trim()
        {
            if (Items.Count <= _max) return false;
            int n = Items.Count - _max;
            DeleteImages(ImagesOf(Items.GetRange(0, n)));
            Items.RemoveRange(0, n);
            return true;
        }

        private static List<string> ImagesOf(List<HistoryEntry> list)
        {
            var r = new List<string>();
            foreach (var e in list) if (!string.IsNullOrEmpty(e.Image)) r.Add(e.Image);
            return r;
        }

        private static void DeleteImages(List<string> names)
        {
            foreach (var n in names)
            {
                if (string.IsNullOrEmpty(n) || n.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) continue;
                try { File.Delete(Path.Combine(ImagesDir, n)); } catch { }
            }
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
                      .Append(",\"image\":").Append(Json.Escape(e.Image))
                      .Append(",\"imageInfo\":").Append(Json.Escape(e.ImageInfo))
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
