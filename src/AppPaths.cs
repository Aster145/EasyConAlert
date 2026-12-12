using System;
using System.IO;

namespace EasyConAlert
{
    /// <summary>
    /// 配置与日志放在 exe 同目录；若该目录不可写（例如放进了 Program Files），
    /// 回退到 %LOCALAPPDATA%\EasyConAlert。
    /// </summary>
    public static class AppPaths
    {
        private static string _dataDir;

        public static string ExePath
        {
            get
            {
                try
                {
#if NETCOREAPP
                    var p = Environment.ProcessPath;
#else
                    var p = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
#endif
                    if (!string.IsNullOrEmpty(p) && p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return p;
                }
                catch { }
                var asm = System.Reflection.Assembly.GetEntryAssembly();
                return asm != null ? asm.Location : "EasyConAlert.exe";
            }
        }

        public static string ExeDir
        {
            get
            {
                // AppContext.BaseDirectory 对单文件发布同样正确
                string d = AppDomain.CurrentDomain.BaseDirectory;
                return d.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
        }

        public static string DataDir
        {
            get
            {
                if (_dataDir != null) return _dataDir;
                string d = ExeDir;
                if (IsWritable(d)) { _dataDir = d; return d; }
                string alt = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EasyConAlert");
                try { Directory.CreateDirectory(alt); } catch { }
                _dataDir = alt;
                return alt;
            }
        }

        /// <summary>测试用：手动指定数据目录。</summary>
        public static void OverrideDataDir(string dir) { _dataDir = dir; }

        public static string ConfigFile { get { return Path.Combine(DataDir, "config.json"); } }
        public static string LogFile { get { return Path.Combine(DataDir, "alerts.log"); } }

        private static bool IsWritable(string dir)
        {
            try
            {
                string probe = Path.Combine(dir, ".write_test_" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, "x");
                File.Delete(probe);
                return true;
            }
            catch { return false; }
        }
    }
}
