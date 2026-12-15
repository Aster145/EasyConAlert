using System;
using System.IO;
using EasyConAlert;

// 截图附件自测：mono ImageTest.exe <目录，内含 shot.txt / shot.png / bad.txt>
// 编译：mcs -sdk:4.6.2 -define:NETFX -r:System.Windows.Forms.dll -r:System.Drawing.dll -main:ImageTest -out:ImageTest.exe src/*.cs test/ImageTest.cs
public static class ImageTest
{
    static int _fail;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) _fail++;
    }

    public static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        string dir = args.Length > 0 ? args[0] : ".";
        AppPaths.OverrideDataDir(dir);
        string reason;

        var cfg = new SmtpConfig { AttachImage = true, ImageFile = Path.Combine(dir, "shot.txt"), ImageMaxAge = 60, ImageCompress = true, ImageMaxWidth = 1280, ImageQuality = 75 };
        File.SetLastWriteTime(cfg.ImageFile, DateTime.Now);

        // 1. Base64 文本 → 压缩成 1280 宽 JPEG
        var img = ShotImage.Prepare(cfg, false, out reason);
        Check(img != null, "Base64 截图可以读取 " + (img != null ? img.Summary : reason));
        if (img != null)
        {
            Check(img.Width == 1280 && img.Height == 720, "缩放到 1280×720");
            Check(img.Mime == "image/jpeg" && ShotImage.DetectFormat(img.Data) == "JPEG", "输出为 JPEG");
            Check(img.Data.Length < img.OrigBytes, "压缩后变小 " + img.Data.Length + " < " + img.OrigBytes);
            File.WriteAllBytes(Path.Combine(dir, "out_compressed.jpg"), img.Data);
        }

        // 2. 同一张图不重复附带
        var again = ShotImage.Prepare(cfg, false, out reason);
        Check(again == null && reason.Contains("没有更新"), "同一张截图第二次不附带：" + reason);

        // 3. 文件更新后可以再次附带
        File.SetLastWriteTime(cfg.ImageFile, DateTime.Now.AddSeconds(1));
        again = ShotImage.Prepare(cfg, false, out reason);
        Check(again != null, "截图更新后再次附带");

        // 4. 超过有效期不附带；测试模式忽略有效期
        File.SetLastWriteTime(cfg.ImageFile, DateTime.Now.AddMinutes(-5));
        again = ShotImage.Prepare(cfg, false, out reason);
        Check(again == null && reason.Contains("未更新"), "过期截图不附带：" + reason);
        again = ShotImage.Prepare(cfg, true, out reason);
        Check(again != null, "测试模式忽略有效期");

        // 5. 不压缩：原样 PNG
        var raw = new SmtpConfig { ImageFile = cfg.ImageFile, ImageCompress = false };
        again = ShotImage.Prepare(raw, true, out reason);
        Check(again != null && again.Mime == "image/png" && again.Width == 1920 && !again.Compressed, "不压缩时原样发送 PNG " + (again != null ? again.Summary : reason));

        // 6. 直接给 PNG 图片文件
        var png = new SmtpConfig { ImageFile = Path.Combine(dir, "shot.png"), ImageCompress = true, ImageMaxWidth = 960, ImageQuality = 60 };
        again = ShotImage.Prepare(png, true, out reason);
        Check(again != null && again.Width == 960, "直接读取 PNG 文件并缩放到 960 宽 " + (again != null ? again.Summary : reason));

        // 7. FRAME() 失败时写出的文字
        var bad = new SmtpConfig { ImageFile = Path.Combine(dir, "bad.txt") };
        again = ShotImage.Prepare(bad, true, out reason);
        Check(again == null && reason.Contains("采集卡检查异常"), "识别伊机控截图失败的文字：" + reason);

        // 8. 文件不存在
        var none = new SmtpConfig { ImageFile = Path.Combine(dir, "nope.txt") };
        again = ShotImage.Prepare(none, true, out reason);
        Check(again == null && reason.Contains("不存在"), "文件不存在：" + reason);

        // 9. data: 前缀 + 换行
        string b64 = File.ReadAllText(cfg.ImageFile);
        string wrapped = "data:image/png;base64," + b64.Substring(0, 100) + "\r\n" + b64.Substring(100) + "\n";
        string pfx = Path.Combine(dir, "prefixed.txt");
        File.WriteAllText(pfx, wrapped);
        again = ShotImage.Prepare(new SmtpConfig { ImageFile = pfx, ImageCompress = true, ImageMaxWidth = 1280, ImageQuality = 75 }, true, out reason);
        Check(again != null, "支持 data:image/png;base64, 前缀和换行");

        // 10. 历史记录：保存截图、淘汰时删除图片
        HistoryStore.MaxItems = 10;
        HistoryStore.Load();
        HistoryStore.Clear();
        var first = HistoryStore.Add(new AlertMessage { Title = "t0", Content = "c" }, "已发送", "处理中…");
        string firstName = HistoryStore.SaveImage(img, DateTime.Now);
        HistoryStore.UpdateImage(first.Id, firstName, img.Summary);
        string firstPath = Path.Combine(HistoryStore.ImagesDir, firstName);
        Check(File.Exists(firstPath), "截图存进 history_images：" + firstName);
        HistoryStore.Load(); // 重新读 history.json
        var snap = HistoryStore.Snapshot();
        Check(snap.Count == 1 && snap[0].Image == firstName && snap[0].ImageInfo == img.Summary, "history.json 记录了截图文件名和说明");
        for (int i = 1; i <= 10; i++) HistoryStore.Add(new AlertMessage { Title = "t" + i, Content = "c" }, "未启用");
        Check(!File.Exists(firstPath), "记录被淘汰后截图文件一起删除");

        Console.WriteLine(_fail == 0 ? "ALL PASS" : _fail + " FAILED");
        return _fail == 0 ? 0 : 1;
    }
}
