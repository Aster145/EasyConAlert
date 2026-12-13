using System;
using System.Collections.Generic;
using System.Text;

namespace EasyConAlert
{
    public class HttpRequestData
    {
        public string Method = "GET";
        public string RawTarget = "/";      // 原始请求目标（已把非 ASCII 字节转为 %XX）
        public string Path = "/";           // 未解码路径
        public string Query = "";           // 未解码查询串（不含 ?）
        public Dictionary<string, string> Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public byte[] Body = new byte[0];
        public string RemoteIp = "";

        public string Header(string name)
        {
            string v;
            return Headers.TryGetValue(name, out v) ? v : null;
        }
    }

    public class AlertMessage
    {
        public string Title = "";
        public string Content = "";
        public string Token;          // 推送携带的 token（可能为 null）
        public string Format = "";    // GET查询串 / POST表单 / POST JSON / Bark路径 / 纯文本
        public string RemoteIp = "";
        public bool BodyWasGb18030;
        public bool IsTest;           // 来自本程序“发送测试通知”
        public DateTime Time = DateTime.Now;
    }

    public enum ParseResult { Ok, Empty, Ignored, BadRequest }

    /// <summary>把 HTTP 请求解析为通知，兼容 EasyCon 的 GET / 表单 / JSON / Bark 路径四种形式。</summary>
    public static class AlertParser
    {
        public const string DefaultTitle = "伊机控消息";

        private static readonly string[] TitleKeys = { "title", "subject" };
        private static readonly string[] ContentKeys = { "content", "msg", "message", "text", "body", "desc", "description" };

        public static ParseResult Parse(HttpRequestData req, out AlertMessage msg, out string error)
        {
            msg = new AlertMessage { RemoteIp = req.RemoteIp };
            error = null;

            string path = req.Path ?? "/";
            if (path.Equals("/favicon.ico", StringComparison.OrdinalIgnoreCase) || path.Equals("/robots.txt", StringComparison.OrdinalIgnoreCase))
                return ParseResult.Ignored;

            // 1) 查询串
            var fields = TextDecode.ParseQuery(req.Query);
            string fmt = fields.Count > 0 ? "GET查询串" : "";

            // 2) 请求体（POST/PUT 等）
            if (req.Body != null && req.Body.Length > 0)
            {
                bool gb;
                string bodyText = TextDecode.Bytes(req.Body, 0, req.Body.Length, out gb);
                msg.BodyWasGb18030 = gb;
                string ct = (req.Header("Content-Type") ?? "").ToLowerInvariant();
                string trimmed = bodyText.TrimStart();

                bool looksJson = trimmed.StartsWith("{");
                // EasyCon 不填 Content-Type 时一律按 application/json 发送；
                // 若声明是 JSON 但内容其实是 a=1&b=2 表单，按表单处理
                bool looksForm = !looksJson && bodyText.Contains("=") && !bodyText.Contains("\n");
                if (ct.Contains("json") && looksForm) ct = "application/x-www-form-urlencoded";
                if (ct.Contains("json") || (ct.Length == 0 || ct.Contains("text/plain")) && looksJson)
                {
                    object root;
                    if (Json.TryParse(bodyText, out root) && root is Dictionary<string, object>)
                    {
                        var d = (Dictionary<string, object>)root;
                        foreach (var kv in d)
                        {
                            if (kv.Value == null || kv.Value is Dictionary<string, object> || kv.Value is List<object>) continue;
                            string v = Json.GetString(d, kv.Key, "");
                            // JSON 值可能仍是 UrlEncode 过的（EasyCon 模板会编码 title/content）
                            fields[kv.Key] = IsTitleOrContent(kv.Key) ? TextDecode.MaybeUrlDecoded(v) : v;
                        }
                        fmt = "POST JSON";
                    }
                    else // 声明 JSON 但解析失败：当作纯文本显示，宁可多弹也不丢消息
                    {
                        fields["content"] = bodyText.Trim();
                        fmt = "纯文本";
                    }
                }
                else if (ct.Contains("x-www-form-urlencoded") || (ct.Length == 0 && bodyText.Contains("=") && !bodyText.Contains("\n")))
                {
                    // 表单：对原始字节做 URL 解码，GBK 编码的 %XX 也能正确回退
                    string raw = Encoding.GetEncoding(28591).GetString(req.Body); // Latin1 保留原始字节
                    var form = TextDecode.ParseQuery(EscapeHighBytes(raw));
                    foreach (var kv in form) fields[kv.Key] = kv.Value;
                    fmt = "POST表单";
                }
                else if (ct.Contains("multipart/"))
                {
                    error = "不支持 multipart/form-data，请改用 application/x-www-form-urlencoded";
                    return ParseResult.BadRequest;
                }
                else
                {
                    fields["content"] = bodyText.Trim();
                    fmt = "纯文本";
                }
            }

            string title = Pick(fields, TitleKeys);
            string content = Pick(fields, ContentKeys);
            string token;
            fields.TryGetValue("token", out token);
            if (token == null) fields.TryGetValue("key", out token);

            // 3) Bark 风格路径：/{token}/{title}/{content} 或 /{token}/{content}
            if (title == null && content == null)
            {
                var segs = SplitPath(path);
                if (segs.Count >= 2)
                {
                    token = segs[0];
                    if (segs.Count == 2) content = segs[1];
                    else
                    {
                        title = segs[1];
                        content = segs[segs.Count - 1];
                        if (segs.Count > 3) // /{token}/{title}/{subtitle}/{content}
                            content = string.Join(" / ", segs.GetRange(2, segs.Count - 2));
                    }
                    fmt = "Bark路径";
                }
            }

            // 4) 头部携带的 token
            if (token == null)
            {
                string auth = req.Header("Authorization");
                if (!string.IsNullOrEmpty(auth))
                    token = auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? auth.Substring(7).Trim() : auth.Trim();
                else
                    token = req.Header("X-Token");
            }

            msg.Token = token;
            msg.IsTest = req.Header(TestSender.TestHeader) == "1";
            msg.Format = fmt;

            if (string.IsNullOrEmpty(title) && string.IsNullOrEmpty(content))
                return ParseResult.Empty;

            msg.Title = string.IsNullOrEmpty(title) ? DefaultTitle : title.Trim();
            msg.Content = content ?? "";
            return ParseResult.Ok;
        }

        /// <summary>令牌校验：配置为空则放行；否则必须一致。</summary>
        public static bool CheckToken(string configured, string provided)
        {
            if (string.IsNullOrEmpty(configured)) return true;
            if (provided == null) return false;
            return FixedTimeEquals(configured, provided.Trim());
        }

        private static bool FixedTimeEquals(string a, string b)
        {
            if (a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }

        private static bool IsTitleOrContent(string key)
        {
            foreach (var k in TitleKeys) if (k.Equals(key, StringComparison.OrdinalIgnoreCase)) return true;
            foreach (var k in ContentKeys) if (k.Equals(key, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static string Pick(Dictionary<string, string> d, string[] keys)
        {
            foreach (var k in keys)
            {
                string v;
                if (d.TryGetValue(k, out v) && v != null) return v;
            }
            return null;
        }

        private static List<string> SplitPath(string path)
        {
            var list = new List<string>();
            foreach (var s in path.Split('/'))
            {
                if (s.Length == 0) continue;
                list.Add(TextDecode.UrlDecode(s, true));
            }
            return list;
        }

        /// <summary>把 Latin1 保留的原始字节中 ≥0x80 的部分转成 %XX，交给 URL 解码统一处理。</summary>
        public static string EscapeHighBytes(string latin1)
        {
            if (latin1 == null) return "";
            StringBuilder sb = null;
            for (int i = 0; i < latin1.Length; i++)
            {
                char c = latin1[i];
                if (c >= 0x80 && c <= 0xFF)
                {
                    if (sb == null) { sb = new StringBuilder(latin1.Length + 16); sb.Append(latin1, 0, i); }
                    sb.Append('%').Append(((int)c).ToString("X2"));
                }
                else if (sb != null) sb.Append(c);
            }
            return sb == null ? latin1 : sb.ToString();
        }
    }
}
