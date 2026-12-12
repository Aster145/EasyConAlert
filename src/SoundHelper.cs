using System;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;

namespace EasyConAlert
{
    /// <summary>
    /// 提示音：.wav 用 SoundPlayer；.mp3 等用 winmm 的 MCI（系统自带，零依赖）；
    /// 未配置或文件不存在时用系统提示音。每次调用只播放一次，不循环。须在 UI 线程调用。
    /// </summary>
    public static class SoundHelper
    {
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        private static extern int mciSendString(string command, StringBuilder ret, int retLen, IntPtr hwnd);

        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        private static extern bool mciGetErrorString(int err, StringBuilder buf, int len);

        private static SoundPlayer _wav;    // 保持引用，防止播放中被回收
        private static int _slot;
        private const int Slots = 4;        // 允许最多 4 段 mp3 重叠播放
        private static string _lastWarned;

        public static void Play(string file)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(file))
                {
                    SystemSounds.Asterisk.Play();
                    return;
                }
                if (!File.Exists(file))
                {
                    if (_lastWarned != file) { Logger.Warn("提示音文件不存在，改用系统提示音：" + file); _lastWarned = file; }
                    SystemSounds.Asterisk.Play();
                    return;
                }

                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext == ".wav")
                {
                    if (_wav != null) { try { _wav.Dispose(); } catch { } }
                    _wav = new SoundPlayer(file);
                    _wav.Play(); // 异步播放一次
                    return;
                }

                string alias = "ecalert" + (_slot++ % Slots);
                mciSendString("close " + alias, null, 0, IntPtr.Zero);
                int err = mciSendString("open \"" + file + "\" type mpegvideo alias " + alias, null, 0, IntPtr.Zero);
                if (err != 0)
                {
                    Logger.Warn("无法播放提示音（" + MciError(err) + "），改用系统提示音：" + file);
                    SystemSounds.Asterisk.Play();
                    return;
                }
                err = mciSendString("play " + alias, null, 0, IntPtr.Zero);
                if (err != 0)
                {
                    Logger.Warn("播放提示音失败（" + MciError(err) + "）：" + file);
                    SystemSounds.Asterisk.Play();
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("播放提示音异常：" + ex.Message);
                try { SystemSounds.Asterisk.Play(); } catch { }
            }
        }

        public static void StopAll()
        {
            try
            {
                if (_wav != null) _wav.Stop();
                for (int i = 0; i < Slots; i++) mciSendString("close ecalert" + i, null, 0, IntPtr.Zero);
            }
            catch { }
        }

        private static string MciError(int err)
        {
            var sb = new StringBuilder(256);
            try { if (mciGetErrorString(err, sb, sb.Capacity)) return sb.ToString(); } catch { }
            return "MCI 错误 " + err;
        }
    }
}
