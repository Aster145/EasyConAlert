using System;
using System.Windows.Forms;
using EasyConAlert;
public static class UiTest {
  [STAThread] public static void Main(string[] a) {
    AppPaths.OverrideDataDir("/tmp/t1");
    Application.EnableVisualStyles();
    var cfg = new AppConfig(); cfg.Smtp.Keywords = "闪光,Shiny"; cfg.Smtp.To = "me@qq.com"; cfg.Smtp.User = "123@163.com"; cfg.Smtp.Host = "smtp.163.com";
    HistoryStore.Load();
    if (HistoryStore.Count == 0) {
      HistoryStore.Add(new AlertMessage { Title = "伊机控消息", Content = "找到闪光了！第 1234 次", RemoteIp = "192.168.1.23", Format = "POST表单" }, "已发送");
      HistoryStore.Add(new AlertMessage { Title = "伊机控消息", Content = "普通消息\n第二行", RemoteIp = "127.0.0.1", Format = "GET查询串" }, "未命中关键词");
      HistoryStore.Add(new AlertMessage { Title = "测试通知", Content = "这是测试", RemoteIp = "127.0.0.1", IsTest = true }, "未启用");
      HistoryStore.Add(new AlertMessage { Title = "伊机控消息", Content = "闪光 但发送失败", RemoteIp = "127.0.0.1" }, "失败：登录失败（请检查授权码）");
    }
    Form f = a.Length > 0 && a[0] == "history" ? (Form)new HistoryForm() : new SettingsForm(cfg, (t, c) => null, null);
    if (f is HistoryForm) { f.StartPosition = FormStartPosition.Manual; f.Location = new System.Drawing.Point(20, 20); }
    var t2 = new Timer { Interval = 4000 }; t2.Tick += delegate { Application.Exit(); }; t2.Start();
    f.Show(); Application.Run();
  }
}
