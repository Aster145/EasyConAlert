using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace EasyConAlert
{
    /// <summary>字节→文本解码（UTF-8 优先，非法时回退 GB18030）以及 URL 解码。</summary>
    public static class TextDecode
    {
        private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private static Encoding _gb;
        private static readonly Regex PctHex = new Regex("%[0-9A-Fa-f]{2}", RegexOptions.Compiled);

        public static Encoding Gb18030
        {
            get
            {
                if (_gb != null) return _gb;
                try
                {
#if NETCOREAPP
                    Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
#endif
                    _gb = Encoding.GetEncoding(54936);
                }
                catch
                {
                    try { _gb = Encoding.GetEncoding("GB18030"); } catch { _gb = Encoding.UTF8; }
                }
                return _gb;
            }
        }

        /// <summary>按 UTF-8 严格解码，失败则按 GB18030 解码。</summary>
        public static string Bytes(byte[] data, int offset, int count, out bool usedGb)
        {
            usedGb = false;
            if (data == null || count <= 0) return "";
            // 跳过 UTF-8 BOM
            if (count >= 3 && data[offset] == 0xEF && data[offset + 1] == 0xBB && data[offset + 2] == 0xBF) { offset += 3; count -= 3; }
            try { return StrictUtf8.GetString(data, offset, count); }
            catch (DecoderFallbackException)
            {
                usedGb = true;
                return Gb18030.GetString(data, offset, count);
            }
        }

        public static string Bytes(byte[] data)
        {
            bool gb;
            return Bytes(data, 0, data == null ? 0 : data.Length, out gb);
        }

        /// <summary>URL 解码：%XX → 字节，'+' → 空格（plusAsSpace），再按 UTF-8/GB18030 解码。</summary>
        public static string UrlDecode(string s, bool plusAsSpace)
        {
            if (string.IsNullOrEmpty(s)) return s ?? "";
            if (s.IndexOf('%') < 0 && (!plusAsSpace || s.IndexOf('+') < 0)) return s;
            var ms = new MemoryStream(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '+' && plusAsSpace) { ms.WriteByte((byte)' '); continue; }
                if (c == '%' && i + 2 < s.Length && IsHex(s[i + 1]) && IsHex(s[i + 2]))
                {
                    ms.WriteByte((byte)((HexVal(s[i + 1]) << 4) | HexVal(s[i + 2])));
                    i += 2;
                    continue;
                }
                // 非 ASCII 字符原样按 UTF-8 写入
                byte[] b = Encoding.UTF8.GetBytes(c.ToString());
                if (char.IsHighSurrogate(c) && i + 1 < s.Length)
                {
                    b = Encoding.UTF8.GetBytes(s.Substring(i, 2));
                    i++;
                }
                ms.Write(b, 0, b.Length);
            }
            byte[] arr = ms.ToArray();
            return Bytes(arr);
        }

        /// <summary>
        /// JSON 字段值可能仍是 EasyCon 模板 UrlEncode 后的结果：
        /// 含 %XX → 解码一次（'+' 视为空格）；无 %XX 但含 '+' 且无空白 → 把 '+' 还原为空格。
        /// </summary>
        public static string MaybeUrlDecoded(string s)
        {
            if (string.IsNullOrEmpty(s)) return s ?? "";
            if (PctHex.IsMatch(s)) return UrlDecode(s, true);
            if (s.IndexOf('+') >= 0 && !HasWhitespace(s)) return s.Replace('+', ' ');
            return s;
        }

        /// <summary>解析 a=1&amp;b=2 形式（查询串或表单），键大小写不敏感，后出现的覆盖先出现的。</summary>
        public static Dictionary<string, string> ParseQuery(string q)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(q)) return d;
            if (q[0] == '?') q = q.Substring(1);
            foreach (string part in q.Split('&'))
            {
                if (part.Length == 0) continue;
                int eq = part.IndexOf('=');
                string k = eq < 0 ? part : part.Substring(0, eq);
                string v = eq < 0 ? "" : part.Substring(eq + 1);
                k = UrlDecode(k, true).Trim();
                if (k.Length == 0) continue;
                d[k] = UrlDecode(v, true);
            }
            return d;
        }

        private static bool HasWhitespace(string s)
        {
            foreach (char c in s) if (char.IsWhiteSpace(c)) return true;
            return false;
        }

        private static bool IsHex(char c) { return (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'); }
        private static int HexVal(char c) { return c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10; }
    }
}
