using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace EasyConAlert
{
    /// <summary>
    /// 基于 TcpListener 的极简 HTTP/1.1 服务器。
    /// 不用 HttpListener：它在 Windows 上走 http.sys，非管理员无法绑定 0.0.0.0。
    /// </summary>
    public class HttpServer
    {
        private const int MaxHeaderBytes = 64 * 1024;
        private const int MaxBodyBytes = 1024 * 1024;
        private const int IoTimeoutMs = 15000;

        private TcpListener _listener;
        private Thread _acceptThread;
        private volatile bool _running;

        /// <summary>取当前令牌（每个请求都实时读取，改设置后立即生效）。</summary>
        public Func<string> TokenProvider = delegate { return ""; };
        /// <summary>收到合法通知时回调（在后台线程触发）。</summary>
        public event Action<AlertMessage> AlertReceived;

        public int Port { get; private set; }
        public string Address { get; private set; }
        public bool IsRunning { get { return _running; } }

        public void Start(string address, int port)
        {
            Stop();
            IPAddress ip = address == "127.0.0.1" ? IPAddress.Loopback : IPAddress.Any;
            var l = new TcpListener(ip, port);
            // 不设 ExclusiveAddressUse：Windows 上它会让程序重启后因 TIME_WAIT 连接而在数分钟内无法重新监听。
            // 也不在 Windows 上设 ReuseAddress（那会允许别的程序抢占同一端口）。
            // 非 Windows（仅用于开发测试）打开 ReuseAddress，避免 Linux 上 TIME_WAIT 阻止重绑。
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
                l.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            l.Start(100); // 端口被占用会在这里抛 SocketException
            _listener = l;
            Port = port;
            Address = address;
            _running = true;
            _acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "HttpAccept" };
            _acceptThread.Start();
        }

        public void Stop()
        {
            _running = false;
            var l = _listener;
            _listener = null;
            if (l != null)
            {
                try { l.Stop(); } catch { }
            }
            var t = _acceptThread;
            _acceptThread = null;
            if (t != null && t != Thread.CurrentThread)
            {
                try { t.Join(2000); } catch { }
            }
        }

        private void AcceptLoop()
        {
            var l = _listener;
            while (_running && l != null)
            {
                TcpClient client;
                try { client = l.AcceptTcpClient(); }
                catch
                {
                    if (!_running) break;
                    Thread.Sleep(50);
                    continue;
                }
                ThreadPool.QueueUserWorkItem(delegate { HandleClient(client); });
            }
        }

        private void HandleClient(TcpClient client)
        {
            string remote = "";
            try
            {
                using (client)
                {
                    client.ReceiveTimeout = IoTimeoutMs;
                    client.SendTimeout = IoTimeoutMs;
                    var ep = client.Client.RemoteEndPoint as IPEndPoint;
                    if (ep != null)
                    {
                        var addr = ep.Address;
                        if (addr.IsIPv4MappedToIPv6) addr = addr.MapToIPv4();
                        remote = addr.ToString();
                    }
                    NetworkStream ns = client.GetStream();
                    HttpRequestData req;
                    string err;
                    int status = ReadRequest(ns, remote, out req, out err);
                    if (status != 0)
                    {
                        WriteJson(ns, status, 400, err ?? "bad request");
                        return;
                    }
                    Handle(ns, req);
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("处理请求出错 来源=" + remote + "：" + ex.Message);
            }
        }

        private void Handle(NetworkStream ns, HttpRequestData req)
        {
            string method = req.Method.ToUpperInvariant();
            if (method == "OPTIONS")
            {
                WriteRaw(ns, 204, "No Content", "text/plain", new byte[0]);
                return;
            }
            if (method != "GET" && method != "POST" && method != "PUT" && method != "HEAD")
            {
                WriteJson(ns, 405, 405, "method not allowed");
                return;
            }

            AlertMessage msg;
            string err;
            ParseResult r = AlertParser.Parse(req, out msg, out err);

            if (r == ParseResult.Ignored) { WriteJson(ns, 404, 404, "not found"); return; }
            if (r == ParseResult.BadRequest)
            {
                Logger.Warn(string.Format("拒绝请求 来源={0} {1} {2}：{3}", req.RemoteIp, req.Method, req.Path, err));
                WriteJson(ns, 400, 400, err);
                return;
            }

            if (!AlertParser.CheckToken(TokenProvider(), msg.Token))
            {
                Logger.Warn(string.Format("令牌校验失败(401) 来源={0} {1} {2}", req.RemoteIp, req.Method, req.Path));
                WriteJson(ns, 401, 401, "invalid token");
                return;
            }

            if (r == ParseResult.Empty)
            {
                if ((req.Path == "/" || req.Path == "") && method == "GET")
                {
                    WriteJson(ns, 200, 200, "EasyCon alert receiver is running");
                    return;
                }
                WriteJson(ns, 400, 400, "missing title/content");
                return;
            }

            WriteJson(ns, 200, 200, "success");

            var h = AlertReceived;
            if (h != null)
            {
                try { h(msg); }
                catch (Exception ex) { Logger.Error("通知处理异常：" + ex); }
            }
        }

        // ---------------- 请求读取 ----------------

        /// <summary>返回 0 表示成功，否则返回应答状态码。</summary>
        private static int ReadRequest(Stream s, string remote, out HttpRequestData req, out string err)
        {
            req = null;
            err = null;
            var buf = new MemoryStream();
            byte[] one = new byte[4096];
            int headerEnd = -1;
            while (headerEnd < 0)
            {
                int n = s.Read(one, 0, one.Length);
                if (n <= 0) { err = "connection closed"; return 400; }
                buf.Write(one, 0, n);
                headerEnd = IndexOfCrlfCrlf(buf.GetBuffer(), (int)buf.Length);
                if (headerEnd < 0 && buf.Length > MaxHeaderBytes) { err = "header too large"; return 431; }
            }

            byte[] all = buf.ToArray();
            Encoding latin1 = Encoding.GetEncoding(28591);
            string head = latin1.GetString(all, 0, headerEnd);
            string[] lines = head.Split(new[] { "\r\n" }, StringSplitOptions.None);
            string[] first = lines[0].Split(' ');
            if (first.Length < 2) { err = "bad request line"; return 400; }

            req = new HttpRequestData { Method = first[0], RemoteIp = remote };
            string target = AlertParser.EscapeHighBytes(first[1]);
            // 绝对 URI 形式（代理风格）只取路径部分
            if (target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || target.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                int p = target.IndexOf('/', target.IndexOf("//", StringComparison.Ordinal) + 2);
                target = p < 0 ? "/" : target.Substring(p);
            }
            req.RawTarget = target;
            int qm = target.IndexOf('?');
            req.Path = qm < 0 ? target : target.Substring(0, qm);
            req.Query = qm < 0 ? "" : target.Substring(qm + 1);
            int hash = req.Query.IndexOf('#');
            if (hash >= 0) req.Query = req.Query.Substring(0, hash);

            for (int i = 1; i < lines.Length; i++)
            {
                int c = lines[i].IndexOf(':');
                if (c <= 0) continue;
                string k = lines[i].Substring(0, c).Trim();
                string v = lines[i].Substring(c + 1).Trim();
                // 头部值按 UTF-8 还原（若是合法 UTF-8）
                v = TextDecode.Bytes(latin1.GetBytes(v));
                req.Headers[k] = v;
            }

            int bodyStart = headerEnd + 4;
            var body = new MemoryStream();
            body.Write(all, bodyStart, all.Length - bodyStart);

            string te = req.Header("Transfer-Encoding");
            string cl = req.Header("Content-Length");
            string expect = req.Header("Expect");
            bool hasBody = (te != null && te.IndexOf("chunked", StringComparison.OrdinalIgnoreCase) >= 0) || (cl != null && cl.Trim() != "0");
            if (hasBody && expect != null && expect.Equals("100-continue", StringComparison.OrdinalIgnoreCase) && body.Length == 0)
            {
                byte[] cont = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");
                s.Write(cont, 0, cont.Length);
            }

            if (te != null && te.IndexOf("chunked", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                byte[] decoded;
                if (!ReadChunked(s, body, out decoded, out err)) return err == "body too large" ? 413 : 400;
                req.Body = decoded;
            }
            else if (cl != null)
            {
                long len;
                if (!long.TryParse(cl.Trim(), out len) || len < 0) { err = "bad content-length"; return 400; }
                if (len > MaxBodyBytes) { err = "body too large"; return 413; }
                while (body.Length < len)
                {
                    int n = s.Read(one, 0, (int)Math.Min(one.Length, len - body.Length));
                    if (n <= 0) break;
                    body.Write(one, 0, n);
                }
                byte[] b = body.ToArray();
                if (b.Length > len) Array.Resize(ref b, (int)len);
                req.Body = b;
            }
            else
            {
                req.Body = new byte[0];
            }
            return 0;
        }

        private static bool ReadChunked(Stream s, MemoryStream initial, out byte[] result, out string err)
        {
            result = null;
            err = null;
            var src = new BufferedSource(initial.ToArray(), s);
            var outMs = new MemoryStream();
            while (true)
            {
                string sizeLine = src.ReadLine();
                if (sizeLine == null) { err = "bad chunk"; return false; }
                int semi = sizeLine.IndexOf(';');
                if (semi >= 0) sizeLine = sizeLine.Substring(0, semi);
                int size;
                if (!int.TryParse(sizeLine.Trim(), System.Globalization.NumberStyles.HexNumber, null, out size) || size < 0) { err = "bad chunk size"; return false; }
                if (size == 0)
                {
                    // 读掉 trailer
                    string t;
                    while ((t = src.ReadLine()) != null && t.Length > 0) { }
                    break;
                }
                if (outMs.Length + size > MaxBodyBytes) { err = "body too large"; return false; }
                byte[] chunk = src.ReadExact(size);
                if (chunk == null) { err = "chunk truncated"; return false; }
                outMs.Write(chunk, 0, chunk.Length);
                src.ReadLine(); // 块后的 CRLF
            }
            result = outMs.ToArray();
            return true;
        }

        private class BufferedSource
        {
            private byte[] _buf;
            private int _pos;
            private readonly Stream _s;
            public BufferedSource(byte[] initial, Stream s) { _buf = initial; _pos = 0; _s = s; }

            private bool Fill()
            {
                byte[] tmp = new byte[4096];
                int n = _s.Read(tmp, 0, tmp.Length);
                if (n <= 0) return false;
                int remain = _buf.Length - _pos;
                byte[] nb = new byte[remain + n];
                Buffer.BlockCopy(_buf, _pos, nb, 0, remain);
                Buffer.BlockCopy(tmp, 0, nb, remain, n);
                _buf = nb; _pos = 0;
                return true;
            }

            public string ReadLine()
            {
                while (true)
                {
                    for (int i = _pos; i + 1 < _buf.Length; i++)
                    {
                        if (_buf[i] == '\r' && _buf[i + 1] == '\n')
                        {
                            string line = Encoding.ASCII.GetString(_buf, _pos, i - _pos);
                            _pos = i + 2;
                            return line;
                        }
                    }
                    if (_buf.Length - _pos > 8192) return null;
                    if (!Fill()) return null;
                }
            }

            public byte[] ReadExact(int n)
            {
                while (_buf.Length - _pos < n) if (!Fill()) return null;
                byte[] r = new byte[n];
                Buffer.BlockCopy(_buf, _pos, r, 0, n);
                _pos += n;
                return r;
            }
        }

        private static int IndexOfCrlfCrlf(byte[] b, int len)
        {
            for (int i = 0; i + 3 < len; i++)
                if (b[i] == '\r' && b[i + 1] == '\n' && b[i + 2] == '\r' && b[i + 3] == '\n') return i;
            return -1;
        }

        // ---------------- 应答 ----------------

        private static void WriteJson(Stream s, int status, int code, string msg)
        {
            string json = "{\"code\":" + code + ",\"message\":" + Json.Escape(msg) + "}";
            WriteRaw(s, status, Reason(status), "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json));
        }

        private static void WriteRaw(Stream s, int status, string reason, string contentType, byte[] body)
        {
            var sb = new StringBuilder();
            sb.Append("HTTP/1.1 ").Append(status).Append(' ').Append(reason).Append("\r\n");
            sb.Append("Content-Type: ").Append(contentType).Append("\r\n");
            sb.Append("Content-Length: ").Append(body.Length).Append("\r\n");
            sb.Append("Access-Control-Allow-Origin: *\r\n");
            sb.Append("Access-Control-Allow-Headers: *\r\n");
            sb.Append("Server: EasyConAlert\r\n");
            sb.Append("Connection: close\r\n\r\n");
            byte[] head = Encoding.ASCII.GetBytes(sb.ToString());
            try
            {
                s.Write(head, 0, head.Length);
                if (body.Length > 0) s.Write(body, 0, body.Length);
                s.Flush();
            }
            catch { }
        }

        private static string Reason(int status)
        {
            switch (status)
            {
                case 200: return "OK";
                case 204: return "No Content";
                case 400: return "Bad Request";
                case 401: return "Unauthorized";
                case 404: return "Not Found";
                case 405: return "Method Not Allowed";
                case 413: return "Payload Too Large";
                case 431: return "Request Header Fields Too Large";
                default: return "Error";
            }
        }
    }
}
