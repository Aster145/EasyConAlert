using System;
using System.IO;
using System.Text;

namespace EasyConAlert
{
    /// <summary>alerts.log 追加写入，超过 5MB 轮转为 alerts.log.1（保留一份旧日志）。</summary>
    public static class Logger
    {
        private const long MaxBytes = 5L * 1024 * 1024;
        private static readonly object Sync = new object();
        private static readonly Encoding Utf8Bom = new UTF8Encoding(true);

        public static void Info(string msg) { Write("INFO ", msg); }
        public static void Warn(string msg) { Write("WARN ", msg); }
        public static void Error(string msg) { Write("ERROR", msg); }

        public static void Write(string level, string msg)
        {
            string line = string.Format("[{0:yyyy-MM-dd HH:mm:ss}] {1} {2}{3}", DateTime.Now, level, msg, Environment.NewLine);
            lock (Sync)
            {
                try
                {
                    string path = AppPaths.LogFile;
                    var fi = new FileInfo(path);
                    if (fi.Exists && fi.Length > MaxBytes)
                    {
                        string old = path + ".1";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(path, old);
                        fi.Refresh();
                    }
                    bool isNew = !fi.Exists;
                    using (var fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                    {
                        if (isNew)
                        {
                            byte[] bom = Utf8Bom.GetPreamble();
                            fs.Write(bom, 0, bom.Length); // 带 BOM，老版本记事本打开也不乱码
                        }
                        byte[] data = Encoding.UTF8.GetBytes(line);
                        fs.Write(data, 0, data.Length);
                    }
                }
                catch
                {
                    // 日志失败不影响主流程
                }
            }
        }

        /// <summary>把多行内容压成一行，便于日志阅读。</summary>
        public static string OneLine(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\r\n", "\\n").Replace("\n", "\\n").Replace("\r", "\\n");
        }
    }
}
