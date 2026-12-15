using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

namespace EasyConAlert
{
    /// <summary>准备好、可以直接放进邮件的图片。</summary>
    public class PreparedImage
    {
        public byte[] Data;
        public string Mime = "image/jpeg";
        public string Ext = ".jpg";
        public int Width, Height;              // 发送出去的尺寸
        public int OrigWidth, OrigHeight;      // 截图原始尺寸
        public long OrigBytes;                 // 截图原始大小（解码后的图片字节数）
        public string OrigFormat = "";         // PNG / JPEG / BMP
        public bool Compressed;
        public DateTime FileTime;              // 截图文件的修改时间

        /// <summary>例：1280×720 JPEG 156 KB（原图 1920×1080 PNG 2.3 MB）</summary>
        public string Summary
        {
            get
            {
                string fmt = Mime == "image/png" ? "PNG" : Mime == "image/bmp" ? "BMP" : "JPEG";
                string s = Width + "×" + Height + " " + fmt + " " + ShotImage.FormatSize(Data.Length);
                if (Compressed) s += "（原图 " + OrigWidth + "×" + OrigHeight + " " + OrigFormat + " " + ShotImage.FormatSize(OrigBytes) + "）";
                return s;
            }
        }
    }

    /// <summary>
    /// 读取伊机控写出的采集卡截图并按设置压缩。
    /// 伊机控 1.7 的 FRAME() 返回 PNG 的 Base64 文本，脚本用 WRITEFILE 写到文件；
    /// 这里同时兼容直接放进来的 .png / .jpg / .bmp 图片文件。
    /// </summary>
    public static class ShotImage
    {
        private const long MaxFileBytes = 64L * 1024 * 1024;
        private static readonly object Sync = new object();
        private static string _lastUsedKey; // 上次随邮件发出的截图（路径 + 修改时间 + 大小），避免同一张图重复发

        /// <summary>
        /// 为一条通知准备附图。返回 null 表示不附图，reason 说明原因。
        /// ignoreFreshness=true 时（测试邮件、设置里的「检查截图」）不检查有效期，也不记为“已发送过”。
        /// </summary>
        public static PreparedImage Prepare(SmtpConfig cfg, bool ignoreFreshness, out string reason)
        {
            reason = null;
            string path = (cfg.ImageFile ?? "").Trim().Trim('"');
            if (path.Length == 0) { reason = "未设置截图文件路径"; return null; }

            FileInfo fi;
            try
            {
                fi = new FileInfo(path);
                if (!fi.Exists) { reason = "截图文件不存在：" + path; return null; }
            }
            catch (Exception ex) { reason = "截图文件路径无效：" + ex.Message; return null; }

            if (fi.Length == 0) { reason = "截图文件是空的"; return null; }
            if (fi.Length > MaxFileBytes) { reason = "截图文件太大（" + FormatSize(fi.Length) + "）"; return null; }

            string key = fi.FullName + "|" + fi.LastWriteTimeUtc.Ticks + "|" + fi.Length;
            if (!ignoreFreshness)
            {
                double age = (DateTime.Now - fi.LastWriteTime).TotalSeconds;
                if (cfg.ImageMaxAge > 0 && age > cfg.ImageMaxAge)
                {
                    reason = string.Format("截图文件已 {0} 未更新（有效期 {1} 秒），未附带", FormatAge(age), cfg.ImageMaxAge);
                    return null;
                }
                lock (Sync)
                {
                    if (key == _lastUsedKey) { reason = "截图自上次发送后没有更新，未重复附带"; return null; }
                }
            }

            byte[] raw;
            try { raw = ReadShared(fi.FullName); }
            catch (Exception ex) { reason = "读取截图文件失败：" + ex.Message; return null; }

            string decodeErr;
            byte[] imageBytes = DecodeShot(raw, out decodeErr);
            if (imageBytes == null) { reason = decodeErr; return null; }

            PreparedImage img;
            try { img = Encode(imageBytes, cfg.ImageCompress, cfg.ImageMaxWidth, cfg.ImageQuality); }
            catch (Exception ex) { reason = "截图不是有效的图片：" + ex.Message; return null; }
            img.FileTime = fi.LastWriteTime;

            if (!ignoreFreshness) lock (Sync) _lastUsedKey = key;
            return img;
        }

        /// <summary>伊机控可能还在写文件，用共享读避免冲突。</summary>
        private static byte[] ReadShared(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var ms = new MemoryStream())
            {
                fs.CopyTo(ms);
                return ms.ToArray();
            }
        }

        /// <summary>文件内容 → 图片字节：图片文件原样返回；否则当作 Base64 文本（可带 data:image/png;base64, 前缀）。</summary>
        public static byte[] DecodeShot(byte[] raw, out string error)
        {
            error = null;
            if (IsImage(raw)) return raw;

            string text;
            try { text = Encoding.UTF8.GetString(raw); }
            catch { error = "截图文件既不是图片，也不是 Base64 文本"; return null; }
            text = text.Trim().TrimStart('﻿').Trim().Trim('"');

            int comma = text.IndexOf(',');
            if (text.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && comma > 0) text = text.Substring(comma + 1);

            var sb = new StringBuilder(text.Length);
            foreach (char ch in text)
                if (!char.IsWhiteSpace(ch)) sb.Append(ch);
            string b64 = sb.ToString();

            if (b64.Length == 0) { error = "截图文件是空的"; return null; }
            byte[] bytes = null;
            if (b64.Length >= 16 && IsBase64Chars(b64))
            {
                try { bytes = Convert.FromBase64String(b64); } catch { bytes = null; }
            }
            if (bytes == null || !IsImage(bytes))
            {
                // FRAME() 失败时返回的是“采集卡检查异常”之类的文字
                string preview = text.Length > 40 ? text.Substring(0, 40) + "…" : text;
                error = "截图内容不是图片（文件里是：" + Logger.OneLine(preview) + "）";
                return null;
            }
            return bytes;
        }

        private static bool IsBase64Chars(string s)
        {
            foreach (char c in s)
            {
                bool ok = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '+' || c == '/' || c == '=';
                if (!ok) return false;
            }
            return true;
        }

        public static string DetectFormat(byte[] b)
        {
            if (b == null || b.Length < 4) return null;
            if (b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return "PNG";
            if (b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return "JPEG";
            if (b[0] == 0x42 && b[1] == 0x4D) return "BMP";
            return null;
        }

        private static bool IsImage(byte[] b) { return DetectFormat(b) != null; }

        /// <summary>按设置缩放 + 转 JPEG；不压缩时原样发送（BMP 转成 PNG）。</summary>
        public static PreparedImage Encode(byte[] imageBytes, bool compress, int maxWidth, int quality)
        {
            string fmt = DetectFormat(imageBytes) ?? "?";
            using (var ms = new MemoryStream(imageBytes))
            using (var src = Image.FromStream(ms))
            {
                var img = new PreparedImage
                {
                    OrigWidth = src.Width,
                    OrigHeight = src.Height,
                    OrigBytes = imageBytes.Length,
                    OrigFormat = fmt,
                };

                if (!compress)
                {
                    img.Width = src.Width;
                    img.Height = src.Height;
                    if (fmt == "BMP")
                    {
                        img.Data = Save(src, ImageFormat.Png);
                        img.Mime = "image/png"; img.Ext = ".png";
                    }
                    else
                    {
                        img.Data = imageBytes;
                        img.Mime = fmt == "PNG" ? "image/png" : "image/jpeg";
                        img.Ext = fmt == "PNG" ? ".png" : ".jpg";
                    }
                    return img;
                }

                int w = src.Width, h = src.Height;
                if (maxWidth > 0 && w > maxWidth)
                {
                    h = Math.Max(1, (int)Math.Round(h * (double)maxWidth / w));
                    w = maxWidth;
                }
                using (var bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.Black);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.SmoothingMode = SmoothingMode.HighQuality;
                        g.CompositingQuality = CompositingQuality.HighQuality;
                        using (var ia = new ImageAttributes())
                        {
                            ia.SetWrapMode(WrapMode.TileFlipXY); // 避免缩放后边缘出现半透明黑边
                            g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
                        }
                    }
                    img.Data = SaveJpeg(bmp, quality);
                }
                img.Width = w;
                img.Height = h;
                img.Mime = "image/jpeg";
                img.Ext = ".jpg";
                img.Compressed = true;

                // 极少数情况下“压缩”后反而更大（例如原图本来就是小 JPEG），那就发原图
                if (img.Data.Length >= imageBytes.Length && w == src.Width && fmt != "BMP")
                {
                    img.Data = imageBytes;
                    img.Mime = fmt == "PNG" ? "image/png" : "image/jpeg";
                    img.Ext = fmt == "PNG" ? ".png" : ".jpg";
                    img.Compressed = false;
                }
                return img;
            }
        }

        private static byte[] Save(Image img, ImageFormat f)
        {
            using (var ms = new MemoryStream())
            {
                img.Save(ms, f);
                return ms.ToArray();
            }
        }

        private static byte[] SaveJpeg(Image img, int quality)
        {
            quality = Math.Max(10, Math.Min(100, quality));
            ImageCodecInfo codec = null;
            foreach (var c in ImageCodecInfo.GetImageEncoders())
                if (c.FormatID == ImageFormat.Jpeg.Guid) { codec = c; break; }
            if (codec == null) return Save(img, ImageFormat.Jpeg);
            using (var ps = new EncoderParameters(1))
            {
                ps.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)quality);
                using (var ms = new MemoryStream())
                {
                    img.Save(ms, codec, ps);
                    return ms.ToArray();
                }
            }
        }

        public static string FormatSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0") + " KB";
            return (bytes / 1024.0 / 1024.0).ToString("0.0") + " MB";
        }

        public static string FormatAge(double seconds)
        {
            if (seconds < 0) seconds = 0;
            if (seconds < 90) return ((int)seconds) + "秒";
            if (seconds < 5400) return ((int)(seconds / 60)) + "分钟";
            if (seconds < 172800) return ((int)(seconds / 3600)) + "小时";
            return ((int)(seconds / 86400)) + "天";
        }
    }
}
