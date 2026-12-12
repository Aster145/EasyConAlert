using System;
using Microsoft.Win32;

namespace EasyConAlert
{
    /// <summary>开机自启：写/删 HKCU\Software\Microsoft\Windows\CurrentVersion\Run（无需管理员）。</summary>
    public static class AutoStart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string ValueName = "EasyConAlertReceiver";

        public static string Command { get { return "\"" + AppPaths.ExePath + "\" --autostart"; } }

        /// <summary>注册表里有本程序的自启项（且指向当前 exe）。</summary>
        public static bool IsEnabled()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    var v = k == null ? null : k.GetValue(ValueName) as string;
                    if (string.IsNullOrEmpty(v)) return false;
                    return v.IndexOf(AppPaths.ExePath, StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch { return false; }
        }

        /// <summary>存在自启项但指向的不是当前 exe（程序被移动过）。</summary>
        public static bool PointsElsewhere()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    var v = k == null ? null : k.GetValue(ValueName) as string;
                    return !string.IsNullOrEmpty(v) && v.IndexOf(AppPaths.ExePath, StringComparison.OrdinalIgnoreCase) < 0;
                }
            }
            catch { return false; }
        }

        public static void Enable()
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                k.SetValue(ValueName, Command, RegistryValueKind.String);
            }
            Logger.Info("已开启开机自启：HKCU\\" + RunKey + "\\" + ValueName + " = " + Command);
        }

        public static void Disable()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true))
            {
                if (k != null && k.GetValue(ValueName) != null) k.DeleteValue(ValueName, false);
            }
            Logger.Info("已关闭开机自启");
        }
    }
}
