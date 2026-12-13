using System;
using System.Net;
using System.Text;

namespace EasyConAlert
{
    /// <summary>向本机监听端口真实发一条 HTTP 表单推送，完整走一遍“接收 → 弹窗/铃声 → 邮件规则 → 历史记录”。</summary>
    public static class TestSender
    {
        public const string TestHeader = "X-EasyConAlert-Test";

        /// <summary>同步发送（请在后台线程调用）。成功返回 null，失败返回错误信息。</summary>
        public static string Send(int port, string token, string title, string content)
        {
            try
            {
                var req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + port + "/alert");
                req.Method = "POST";
                req.Proxy = null;
                req.Timeout = 5000;
                req.ContentType = "application/x-www-form-urlencoded";
                req.Headers[TestHeader] = "1";
                string body = "title=" + Uri.EscapeDataString(title ?? "") +
                              "&content=" + Uri.EscapeDataString(content ?? "") +
                              (string.IsNullOrEmpty(token) ? "" : "&token=" + Uri.EscapeDataString(token));
                byte[] data = Encoding.UTF8.GetBytes(body);
                req.ContentLength = data.Length;
                using (var s = req.GetRequestStream()) s.Write(data, 0, data.Length);
                using (var resp = (HttpWebResponse)req.GetResponse()) { }
                return null;
            }
            catch (WebException ex)
            {
                var r = ex.Response as HttpWebResponse;
                if (r != null) return "HTTP " + (int)r.StatusCode + "（" + r.StatusDescription + "）";
                if (ex.Status == WebExceptionStatus.ConnectFailure) return "连接不上 127.0.0.1:" + port + "，监听可能没有启动（端口被占用？）";
                return ex.Message;
            }
            catch (Exception ex) { return ex.Message; }
        }
    }
}
