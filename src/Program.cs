using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace EasyConAlert
{
    internal static class Program
    {
        private const string MutexName = "Local\\EasyConAlertReceiver_SingleInstance_7F3A9C";

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static int Main(string[] args)
        {
            bool quiet = false, fromAutostart = false;
            string action = null;
            foreach (var a in args)
            {
                string x = a.Trim().ToLowerInvariant();
                if (x == "--quiet" || x == "-q") quiet = true;
                else if (x == "--autostart") fromAutostart = true;
                else if (x == "--install-autostart" || x == "--remove-autostart") action = x;
            }

            // 命令行开关：只改注册表然后退出，不受单实例限制
            if (action != null)
            {
                try
                {
                    if (action == "--install-autostart") AutoStart.Enable();
                    else AutoStart.Disable();
                    if (!quiet)
                        MessageBox.Show(action == "--install-autostart" ? "已开启开机自启：\n" + AutoStart.Command : "已关闭开机自启。",
                            TrayApp.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }
                catch (Exception ex)
                {
                    if (!quiet) MessageBox.Show("操作失败：" + ex.Message, TrayApp.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
            }

            bool createdNew;
            using (var mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("EasyCon 推送接收器已经在运行了。\n\n请在屏幕右下角的托盘区找到它的图标（可能在 ^ 折叠区里），右键可打开设置或退出。",
                        TrayApp.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 2;
                }

#if NETCOREAPP
                Application.SetHighDpiMode(HighDpiMode.SystemAware);
#else
                try { SetProcessDPIAware(); } catch { }
#endif
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += (s, e) => Logger.Error("界面线程未处理异常：" + e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Logger.Error("未处理异常：" + e.ExceptionObject);

                Application.Run(new TrayApp(fromAutostart));
                GC.KeepAlive(mutex);
            }
            return 0;
        }
    }
}
