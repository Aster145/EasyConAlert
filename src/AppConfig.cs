using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace EasyConAlert
{
    public class SmtpConfig
    {
        public bool Enabled = false;
        public string Host = "smtp.qq.com";
        public int Port = 465;
        public bool Ssl = true;
        public string User = "";
        public string Password = "";
        public string From = "";
        public string To = "";
        public string Keywords = "";

        public SmtpConfig Clone() { return (SmtpConfig)MemberwiseClone(); }
    }

    public class AppConfig
    {
        public int Port = 8090;
        public bool AllowLan = true;          // true=0.0.0.0，false=仅 127.0.0.1
        public int PopupSeconds = 8;
        public int MaxPopups = 5;
        public string Token = "";
        public bool SoundEnabled = true;
        public string SoundFile = "";
        public int HistoryMax = 500;
        public SmtpConfig Smtp = new SmtpConfig();

        public AppConfig Clone()
        {
            var c = (AppConfig)MemberwiseClone();
            c.Smtp = Smtp.Clone();
            return c;
        }

        public string ListenAddress { get { return AllowLan ? "0.0.0.0" : "127.0.0.1"; } }

        // ---------------- 读写 ----------------
        public static AppConfig Load(string path, out bool created)
        {
            created = false;
            var cfg = new AppConfig();
            if (!File.Exists(path))
            {
                created = true;
                cfg.Save(path);
                return cfg;
            }
            string text = File.ReadAllText(path, Encoding.UTF8);
            var root = Json.Parse(text) as Dictionary<string, object>;
            if (root == null) throw new FormatException("config.json 顶层必须是对象");

            cfg.Port = Clamp(Json.GetInt(root, "port", cfg.Port), 1, 65535);
            string listen = Json.GetString(root, "listenAddress", "0.0.0.0").Trim();
            cfg.AllowLan = listen != "127.0.0.1" && !listen.Equals("localhost", StringComparison.OrdinalIgnoreCase);
            cfg.PopupSeconds = Clamp(Json.GetInt(root, "popupSeconds", cfg.PopupSeconds), 1, 3600);
            cfg.MaxPopups = Clamp(Json.GetInt(root, "maxPopups", cfg.MaxPopups), 1, 20);
            cfg.Token = Json.GetString(root, "token", "");
            cfg.SoundEnabled = Json.GetBool(root, "soundEnabled", true);
            cfg.SoundFile = Json.GetString(root, "soundFile", "");
            cfg.HistoryMax = Clamp(Json.GetInt(root, "historyMax", cfg.HistoryMax), 10, 10000);

            var s = Json.GetObject(root, "smtp");
            if (s != null)
            {
                cfg.Smtp.Enabled = Json.GetBool(s, "enabled", false);
                cfg.Smtp.Host = Json.GetString(s, "host", cfg.Smtp.Host);
                cfg.Smtp.Port = Clamp(Json.GetInt(s, "port", cfg.Smtp.Port), 1, 65535);
                cfg.Smtp.Ssl = Json.GetBool(s, "ssl", true);
                cfg.Smtp.User = Json.GetString(s, "user", "");
                cfg.Smtp.Password = Json.GetString(s, "password", "");
                cfg.Smtp.From = Json.GetString(s, "from", "");
                cfg.Smtp.To = Json.GetString(s, "to", "");
                cfg.Smtp.Keywords = Json.GetString(s, "keywords", "");
            }
            return cfg;
        }

        public void Save(string path)
        {
            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"port\": " + Port + ",");
            sb.AppendLine("  \"listenAddress\": " + Json.Escape(ListenAddress) + ",");
            sb.AppendLine("  \"popupSeconds\": " + PopupSeconds + ",");
            sb.AppendLine("  \"maxPopups\": " + MaxPopups + ",");
            sb.AppendLine("  \"token\": " + Json.Escape(Token ?? "") + ",");
            sb.AppendLine("  \"soundEnabled\": " + (SoundEnabled ? "true" : "false") + ",");
            sb.AppendLine("  \"soundFile\": " + Json.Escape(SoundFile ?? "") + ",");
            sb.AppendLine("  \"historyMax\": " + HistoryMax + ",");
            sb.AppendLine("  \"smtp\": {");
            sb.AppendLine("    \"enabled\": " + (Smtp.Enabled ? "true" : "false") + ",");
            sb.AppendLine("    \"host\": " + Json.Escape(Smtp.Host ?? "") + ",");
            sb.AppendLine("    \"port\": " + Smtp.Port + ",");
            sb.AppendLine("    \"ssl\": " + (Smtp.Ssl ? "true" : "false") + ",");
            sb.AppendLine("    \"user\": " + Json.Escape(Smtp.User ?? "") + ",");
            sb.AppendLine("    \"password\": " + Json.Escape(Smtp.Password ?? "") + ",");
            sb.AppendLine("    \"from\": " + Json.Escape(Smtp.From ?? "") + ",");
            sb.AppendLine("    \"to\": " + Json.Escape(Smtp.To ?? "") + ",");
            sb.AppendLine("    \"keywords\": " + Json.Escape(Smtp.Keywords ?? ""));
            sb.AppendLine("  }");
            sb.AppendLine("}");

            // 先写临时文件再替换，避免写一半断电导致配置损坏
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        private static int Clamp(int v, int min, int max) { return v < min ? min : (v > max ? max : v); }
    }
}
