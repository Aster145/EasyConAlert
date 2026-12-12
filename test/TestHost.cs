using System;
using System.IO;
using System.Threading;
using EasyConAlert;

// 测试宿主：启动 HttpServer，把收到的通知写到 stdout 与 alerts.log；也可测试 SMTP 与关键词过滤。
public static class TestHost
{
    public static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        string mode = args.Length > 0 ? args[0] : "server";
        AppPaths.OverrideDataDir(Directory.GetCurrentDirectory());

        if (mode == "server")
        {
            int port = int.Parse(args[1]);
            string token = args.Length > 2 ? args[2] : "";
            string keywords = args.Length > 3 ? args[3] : "";
            var srv = new HttpServer();
            srv.TokenProvider = () => token;
            srv.AlertReceived += m =>
            {
                string matched;
                bool mail = KeywordFilter.ShouldSend(keywords, m.Title, m.Content, out matched);
                Logger.Info(string.Format("收到通知 来源={0} 格式={1} 标题={2} 内容={3}", m.RemoteIp, m.Format, m.Title, Logger.OneLine(m.Content)));
                Console.WriteLine("ALERT|" + m.Format + "|" + m.Title + "|" + m.Content + "|gb=" + m.BodyWasGb18030 + "|mail=" + mail + (matched != null ? "(" + matched + ")" : ""));
                Console.Out.Flush();
            };
            srv.Start("0.0.0.0", port);
            Console.WriteLine("LISTENING " + port);
            Console.Out.Flush();
            Thread.Sleep(Timeout.Infinite);
        }
        else if (mode == "smtp")
        {
            // smtp host port ssl user pass from to
            Mailer.InsecureSkipCertCheckForTests = true;
            var c = new SmtpConfig
            {
                Host = args[1], Port = int.Parse(args[2]), Ssl = args[3] == "1",
                User = args[4], Password = args[5], From = args[6], To = args[7]
            };
            var msg = new AlertMessage { Title = "找到闪光了", Content = "第 1234 次遭遇\n闪光宝可梦 ✨", RemoteIp = "127.0.0.1" };
            try
            {
                Mailer.Send(c, "[EasyCon] " + msg.Title, Mailer.BuildBody(msg));
                Console.WriteLine("SMTP OK");
                return 0;
            }
            catch (Exception ex) { Console.WriteLine("SMTP FAIL " + ex.Message); return 1; }
        }
        return 0;
    }
}
