using System;
using System.Windows.Forms;
using EasyConAlert;
public static class UiTest {
  [STAThread] public static void Main(string[] a) {
    AppPaths.OverrideDataDir("/tmp/t1");
    Application.EnableVisualStyles();
    var cfg = new AppConfig(); cfg.Smtp.Keywords = "闪光,Shiny"; cfg.Smtp.To = "me@qq.com";
    var f = new SettingsForm(cfg);
    var pm = new PopupManager();
    var t = new Timer { Interval = 800 };
    int n = 0;
    t.Tick += delegate {
      n++;
      if (n == 1) pm.Show(new AlertMessage { Title = "伊机控消息", Content = "找到闪光了！第 1234 次遭遇", RemoteIp = "192.168.1.23" }, 30, 3);
      if (n == 2) pm.Show(new AlertMessage { Title = "普通消息", Content = "一段比较长的内容，用来测试自动换行的效果。EasyCon 脚本 ALERT 推送过来的消息可能有好几行。\n第二行\n第三行", RemoteIp = "127.0.0.1" }, 30, 3);
      if (n == 3) pm.Show(new AlertMessage { Title = "第三条", Content = "short", RemoteIp = "" }, 30, 3);
      if (n == 4) pm.Show(new AlertMessage { Title = "第四条（应挤掉第一条）", Content = "超出上限 3", RemoteIp = "" }, 30, 3);
      if (n == 9) Application.Exit();
    };
    t.Start();
    f.StartPosition = FormStartPosition.Manual; f.Location = new System.Drawing.Point(10, 10);
    f.Show();
    Application.Run();
  }
}
