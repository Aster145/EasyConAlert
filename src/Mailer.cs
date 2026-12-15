using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Threading;

namespace EasyConAlert
{
    /// <summary>邮件关键词过滤：留空=全部发送；否则标题或内容包含任一关键词（不区分大小写）才发送。</summary>
    public static class KeywordFilter
    {
        public static List<string> Split(string keywords)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(keywords)) return list;
            foreach (var k in keywords.Split(new[] { ',', '，', ';', '；', '\r', '\n', '、' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string t = k.Trim();
                if (t.Length > 0 && !list.Contains(t)) list.Add(t);
            }
            return list;
        }

        /// <summary>返回是否需要发邮件；matched 为命中的关键词（留空时为 null）。</summary>
        public static bool ShouldSend(string keywords, string title, string content, out string matched)
        {
            matched = null;
            var list = Split(keywords);
            if (list.Count == 0) return true;
            foreach (var k in list)
            {
                if ((title ?? "").IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (content ?? "").IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    matched = k;
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>
    /// 零依赖 SMTP 客户端。
    /// 说明：System.Net.Mail.SmtpClient 不支持 465 端口的隐式 SSL（QQ/163 邮箱常用），
    /// 因此这里用 TcpClient + SslStream 自行实现，同时支持：
    ///   · SSL 勾选 + 端口 465 → 隐式 SSL（连上即 TLS）
    ///   · SSL 勾选 + 其他端口（587/25）→ STARTTLS
    ///   · SSL 不勾选 → 明文
    /// </summary>
    public static class Mailer
    {
        /// <summary>测试用：跳过证书校验（正式运行时始终为 false）。</summary>
        public static bool InsecureSkipCertCheckForTests = false;

        /// <summary>
        /// 发送一条通知邮件（同步，调用方放到后台线程）。img 为附图（可为 null），
        /// imageNote 写进正文，说明附图信息或没附图的原因（可为 null）。失败抛异常。
        /// </summary>
        public static void SendAlert(SmtpConfig cfg, AlertMessage msg, PreparedImage img, string imageNote)
        {
            string subject = "[EasyCon] " + (msg.IsTest ? "[测试] " : "") + msg.Title;
            Send(cfg, subject, BuildBody(msg, imageNote), img);
            Logger.Info(string.Format("邮件发送成功 → {0}  主题={1}{2}", cfg.To, Logger.OneLine(subject),
                img != null ? "  附图=" + img.Summary : ""));
        }

        public static string BuildBody(AlertMessage msg) { return BuildBody(msg, null); }

        public static string BuildBody(AlertMessage msg, string imageNote)
        {
            return msg.Content + "\r\n\r\n时间：" + msg.Time.ToString("yyyy-MM-dd HH:mm:ss") +
                   (string.IsNullOrEmpty(msg.RemoteIp) ? "" : "\r\n来源：" + msg.RemoteIp) +
                   (string.IsNullOrEmpty(imageNote) ? "" : "\r\n截图：" + imageNote) +
                   "\r\n\r\n—— EasyCon 本地推送接收器";
        }

        public static void Send(SmtpConfig cfg, string subject, string body) { Send(cfg, subject, body, null); }

        public static void Send(SmtpConfig cfg, string subject, string body, PreparedImage img)
        {
            if (string.IsNullOrWhiteSpace(cfg.Host)) throw new InvalidOperationException("未填写 SMTP 服务器");
            var rcpts = KeywordFilter.Split((cfg.To ?? "").Replace(' ', ','));
            if (rcpts.Count == 0) throw new InvalidOperationException("未填写收件人");

            string fromAddr, fromName;
            ParseFrom(string.IsNullOrWhiteSpace(cfg.From) ? cfg.User : cfg.From, out fromAddr, out fromName);
            if (string.IsNullOrEmpty(fromAddr)) throw new InvalidOperationException("未填写发件人/发件账号");

            using (var tcp = new TcpClient())
            {
                var ar = tcp.BeginConnect(cfg.Host.Trim(), cfg.Port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(15000)) throw new TimeoutException("连接 SMTP 服务器超时：" + cfg.Host + ":" + cfg.Port);
                tcp.EndConnect(ar);
                tcp.Client.Blocking = true;
                tcp.ReceiveTimeout = 30000;
                tcp.SendTimeout = 30000;

                Stream stream = tcp.GetStream();
                bool implicitSsl = cfg.Ssl && cfg.Port == 465;
                if (implicitSsl) stream = WrapSsl(stream, cfg.Host.Trim());

                var io = new SmtpIo(stream);
                io.Expect(220);
                string ehloName = "EasyConAlert";
                List<string> caps = io.CommandMulti("EHLO " + ehloName, 250);

                if (cfg.Ssl && !implicitSsl)
                {
                    if (!HasCap(caps, "STARTTLS")) throw new InvalidOperationException("服务器不支持 STARTTLS；若用 465 端口请确认端口填写正确，或取消勾选 SSL");
                    io.Command("STARTTLS", 220);
                    stream = WrapSsl(stream, cfg.Host.Trim());
                    io = new SmtpIo(stream);
                    caps = io.CommandMulti("EHLO " + ehloName, 250);
                }

                if (!string.IsNullOrEmpty(cfg.User))
                {
                    string user = cfg.User.Trim();
                    string pass = cfg.Password ?? "";
                    string authLine = FindCap(caps, "AUTH") ?? "AUTH LOGIN PLAIN";
                    try
                    {
                        if (authLine.ToUpperInvariant().Contains("PLAIN"))
                        {
                            string token = Convert.ToBase64String(Encoding.UTF8.GetBytes("\0" + user + "\0" + pass));
                            io.Command("AUTH PLAIN " + token, 235);
                        }
                        else
                        {
                            io.Command("AUTH LOGIN", 334);
                            io.Command(Convert.ToBase64String(Encoding.UTF8.GetBytes(user)), 334);
                            io.Command(Convert.ToBase64String(Encoding.UTF8.GetBytes(pass)), 235);
                        }
                    }
                    catch (SmtpReplyException ex)
                    {
                        throw new InvalidOperationException("登录失败（请检查发件账号与授权码，QQ 邮箱需用授权码而非 QQ 密码）：" + ex.Message);
                    }
                }

                io.Command("MAIL FROM:<" + fromAddr + ">", 250);
                foreach (var r in rcpts)
                {
                    string addr, name;
                    ParseFrom(r, out addr, out name);
                    io.Command("RCPT TO:<" + addr + ">", 250, 251);
                }
                io.Command("DATA", 354);
                io.WriteRaw(BuildMime(fromAddr, fromName, rcpts, subject, body, img));
                io.Command(".", 250); // BuildMime 已以 CRLF 结尾
                try { io.Command("QUIT", 221); } catch { }
            }
        }

        private static Stream WrapSsl(Stream inner, string host)
        {
            RemoteCertificateValidationCallback cb = null;
            if (InsecureSkipCertCheckForTests) cb = delegate { return true; };
            var ssl = new SslStream(inner, false, cb);
            // 显式启用 TLS1.2（.NET Framework 4.6 默认可能不含 1.2）
            const SslProtocols tls12 = (SslProtocols)3072;
            const SslProtocols tls11 = (SslProtocols)768;
            const SslProtocols tls10 = (SslProtocols)192;
            ssl.AuthenticateAsClient(host, null, tls12 | tls11 | tls10, false);
            return ssl;
        }

        private static string BuildMime(string fromAddr, string fromName, List<string> rcpts, string subject, string body, PreparedImage img)
        {
            var sb = new StringBuilder();
            sb.Append("From: ").Append(string.IsNullOrEmpty(fromName) ? "" : EncodeWord(fromName) + " ").Append('<').Append(fromAddr).Append(">\r\n");
            sb.Append("To: ").Append(string.Join(", ", rcpts.ConvertAll(r => { string a, n; ParseFrom(r, out a, out n); return "<" + a + ">"; }).ToArray())).Append("\r\n");
            sb.Append("Subject: ").Append(EncodeWord(subject)).Append("\r\n");
            sb.Append("Date: ").Append(DateTime.Now.ToString("ddd, dd MMM yyyy HH:mm:ss ", CultureInfo.InvariantCulture))
              .Append(TimeZoneOffset()).Append("\r\n");
            string domain = fromAddr.Contains("@") ? fromAddr.Substring(fromAddr.IndexOf('@') + 1) : "localhost";
            sb.Append("Message-ID: <").Append(Guid.NewGuid().ToString("N")).Append('@').Append(domain).Append(">\r\n");
            sb.Append("MIME-Version: 1.0\r\n");
            sb.Append("X-Mailer: EasyConAlert\r\n");
            if (img == null || img.Data == null || img.Data.Length == 0)
            {
                sb.Append("Content-Type: text/plain; charset=utf-8\r\n");
                sb.Append("Content-Transfer-Encoding: base64\r\n\r\n");
                AppendBase64(sb, Encoding.UTF8.GetBytes(body ?? ""));
                return sb.ToString();
            }

            // 图片放在正文里：multipart/related 包一份 HTML 正文（<img src="cid:...">）和图片本身；
            // 另附纯文本正文给不显示 HTML 的邮箱客户端。
            //   multipart/related
            //     multipart/alternative
            //       text/plain
            //       text/html   ← 正文文字 + 截图
            //     image/jpeg    ← Content-ID 被 HTML 引用
            string related = "=_EasyConAlert_rel_" + Guid.NewGuid().ToString("N");
            string alt = "=_EasyConAlert_alt_" + Guid.NewGuid().ToString("N");
            string cid = "shot_" + Guid.NewGuid().ToString("N") + "@easyconalert";
            string fileName = "screenshot_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + img.Ext;

            sb.Append("Content-Type: multipart/related; type=\"multipart/alternative\"; boundary=\"").Append(related).Append("\"\r\n\r\n");
            sb.Append("This is a multi-part message in MIME format.\r\n\r\n");

            sb.Append("--").Append(related).Append("\r\n");
            sb.Append("Content-Type: multipart/alternative; boundary=\"").Append(alt).Append("\"\r\n\r\n");

            sb.Append("--").Append(alt).Append("\r\n");
            sb.Append("Content-Type: text/plain; charset=utf-8\r\n");
            sb.Append("Content-Transfer-Encoding: base64\r\n\r\n");
            AppendBase64(sb, Encoding.UTF8.GetBytes(body ?? ""));

            sb.Append("--").Append(alt).Append("\r\n");
            sb.Append("Content-Type: text/html; charset=utf-8\r\n");
            sb.Append("Content-Transfer-Encoding: base64\r\n\r\n");
            AppendBase64(sb, Encoding.UTF8.GetBytes(BuildHtml(body, cid, img)));
            sb.Append("--").Append(alt).Append("--\r\n\r\n");

            sb.Append("--").Append(related).Append("\r\n");
            sb.Append("Content-Type: ").Append(img.Mime).Append("; name=\"").Append(fileName).Append("\"\r\n");
            sb.Append("Content-Transfer-Encoding: base64\r\n");
            sb.Append("Content-ID: <").Append(cid).Append(">\r\n");
            sb.Append("Content-Disposition: inline; filename=\"").Append(fileName).Append("\"\r\n\r\n");
            AppendBase64(sb, img.Data);
            sb.Append("--").Append(related).Append("--\r\n");
            return sb.ToString();
        }

        /// <summary>HTML 正文：通知文字（保留换行）+ 截图（宽度自适应，手机上也不会撑出屏幕）。</summary>
        private static string BuildHtml(string body, string cid, PreparedImage img)
        {
            string text = HtmlEncode(body ?? "").Replace("\r\n", "\n").Replace("\n", "<br>\r\n");
            return "<!DOCTYPE html>\r\n<html><head><meta charset=\"utf-8\"></head>\r\n" +
                   "<body style=\"font-family:'Microsoft YaHei',sans-serif;font-size:14px;line-height:1.6;color:#222\">\r\n" +
                   "<div>" + text + "</div>\r\n" +
                   "<div style=\"margin-top:12px\"><img src=\"cid:" + cid + "\" alt=\"截图\" width=\"" + img.Width + "\"" +
                   " style=\"max-width:100%;height:auto;border:1px solid #ccc\"></div>\r\n" +
                   "</body></html>\r\n";
        }

        private static string HtmlEncode(string s)
        {
            var sb = new StringBuilder(s.Length + 16);
            foreach (char c in s)
            {
                switch (c)
                {
                    case '&': sb.Append("&amp;"); break;
                    case '<': sb.Append("&lt;"); break;
                    case '>': sb.Append("&gt;"); break;
                    case '"': sb.Append("&quot;"); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }

        private static void AppendBase64(StringBuilder sb, byte[] data)
        {
            string b64 = Convert.ToBase64String(data);
            for (int i = 0; i < b64.Length; i += 76)
                sb.Append(b64, i, Math.Min(76, b64.Length - i)).Append("\r\n");
        }

        private static string TimeZoneOffset()
        {
            TimeSpan off = TimeZoneInfo.Local.GetUtcOffset(DateTime.Now);
            return (off < TimeSpan.Zero ? "-" : "+") + Math.Abs(off.Hours).ToString("00") + Math.Abs(off.Minutes).ToString("00");
        }

        /// <summary>RFC 2047 编码，按字符切块，避免切断多字节字符。</summary>
        private static string EncodeWord(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            bool ascii = true;
            foreach (char c in s) if (c > 126 || c < 32) { ascii = false; break; }
            if (ascii && s.Length < 70) return s;
            var parts = new List<string>();
            var cur = new StringBuilder();
            int curBytes = 0;
            for (int i = 0; i < s.Length; i++)
            {
                string ch = char.IsHighSurrogate(s[i]) && i + 1 < s.Length ? s.Substring(i++, 2) : s[i].ToString();
                int nb = Encoding.UTF8.GetByteCount(ch);
                if (curBytes + nb > 45)
                {
                    parts.Add(cur.ToString());
                    cur.Length = 0; curBytes = 0;
                }
                cur.Append(ch); curBytes += nb;
            }
            if (cur.Length > 0) parts.Add(cur.ToString());
            var enc = parts.ConvertAll(p => "=?UTF-8?B?" + Convert.ToBase64String(Encoding.UTF8.GetBytes(p)) + "?=");
            return string.Join("\r\n ", enc.ToArray());
        }

        /// <summary>解析 "名字 &lt;addr@x.com&gt;" 或 "addr@x.com"。</summary>
        public static void ParseFrom(string s, out string addr, out string name)
        {
            s = (s ?? "").Trim();
            int lt = s.IndexOf('<'), gt = s.LastIndexOf('>');
            if (lt >= 0 && gt > lt)
            {
                addr = s.Substring(lt + 1, gt - lt - 1).Trim();
                name = s.Substring(0, lt).Trim().Trim('"');
            }
            else { addr = s; name = ""; }
        }

        private static bool HasCap(List<string> caps, string cap) { return FindCap(caps, cap) != null; }

        private static string FindCap(List<string> caps, string cap)
        {
            foreach (var c in caps)
            {
                string u = c.ToUpperInvariant();
                if (u == cap || u.StartsWith(cap + " ") || u.StartsWith(cap + "=")) return c;
            }
            return null;
        }

        // ---------------- SMTP 收发 ----------------
        private class SmtpReplyException : Exception
        {
            public SmtpReplyException(string m) : base(m) { }
        }

        private class SmtpIo
        {
            private readonly Stream _s;
            private readonly byte[] _buf = new byte[4096];
            private int _len, _pos;

            public SmtpIo(Stream s) { _s = s; }

            public void WriteRaw(string text)
            {
                // 正文中以 "." 开头的行需要加点转义（base64 不会出现，但保险起见）
                text = text.Replace("\r\n.", "\r\n..");
                byte[] b = Encoding.UTF8.GetBytes(text);
                _s.Write(b, 0, b.Length);
                _s.Flush();
            }

            public void Command(string cmd, params int[] ok)
            {
                Send(cmd);
                Expect(ok);
            }

            public List<string> CommandMulti(string cmd, int ok)
            {
                Send(cmd);
                return Expect(ok);
            }

            private void Send(string cmd)
            {
                byte[] b = Encoding.UTF8.GetBytes(cmd + "\r\n");
                _s.Write(b, 0, b.Length);
                _s.Flush();
            }

            /// <summary>读取（可能多行的）应答，返回各行去掉状态码后的文本。</summary>
            public List<string> Expect(params int[] ok)
            {
                var lines = new List<string>();
                int code = 0;
                string all = "";
                while (true)
                {
                    string line = ReadLine();
                    if (line == null) throw new IOException("SMTP 服务器断开连接");
                    all += line + " ";
                    if (line.Length < 3 || !int.TryParse(line.Substring(0, 3), out code)) throw new IOException("SMTP 应答格式错误：" + line);
                    lines.Add(line.Length > 4 ? line.Substring(4) : "");
                    if (line.Length == 3 || line[3] == ' ') break;
                }
                foreach (int o in ok) if (o == code) return lines;
                throw new SmtpReplyException(all.Trim());
            }

            private string ReadLine()
            {
                var ms = new MemoryStream();
                while (true)
                {
                    if (_pos >= _len)
                    {
                        _len = _s.Read(_buf, 0, _buf.Length);
                        _pos = 0;
                        if (_len <= 0) return ms.Length > 0 ? Encoding.UTF8.GetString(ms.ToArray()) : null;
                    }
                    byte b = _buf[_pos++];
                    if (b == '\n')
                    {
                        string line = Encoding.UTF8.GetString(ms.ToArray());
                        return line.TrimEnd('\r');
                    }
                    ms.WriteByte(b);
                }
            }
        }
    }
}
