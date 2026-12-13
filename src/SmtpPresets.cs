using System;
using System.Collections.Generic;

namespace EasyConAlert
{
    public class SmtpPreset
    {
        public string Name;
        public string Host;
        public int Port;
        public bool Ssl;
        public string[] Domains;
        public string Hint;   // 授权码获取提示

        public SmtpPreset(string name, string host, int port, bool ssl, string domains, string hint)
        {
            Name = name; Host = host; Port = port; Ssl = ssl;
            Domains = string.IsNullOrEmpty(domains) ? new string[0] : domains.Split(',');
            Hint = hint;
        }

        public override string ToString() { return Name; }
    }

    /// <summary>常用邮箱 SMTP 预设。选中后自动填服务器、端口、SSL；输入发件账号时按域名自动匹配。</summary>
    public static class SmtpPresets
    {
        public const string CustomName = "自定义";

        public static readonly List<SmtpPreset> All = new List<SmtpPreset>
        {
            new SmtpPreset("QQ 邮箱 / Foxmail", "smtp.qq.com", 465, true, "qq.com,foxmail.com,vip.qq.com",
                "QQ邮箱网页版 → 设置 → 账号与安全（旧版：账户）→ 开启 IMAP/SMTP 服务 → 生成授权码"),
            new SmtpPreset("网易 163 邮箱", "smtp.163.com", 465, true, "163.com",
                "163邮箱网页版 → 设置 → POP3/SMTP/IMAP → 开启 SMTP 服务 → 新增授权密码"),
            new SmtpPreset("网易 126 邮箱", "smtp.126.com", 465, true, "126.com",
                "126邮箱网页版 → 设置 → POP3/SMTP/IMAP → 开启 SMTP 服务 → 新增授权密码"),
            new SmtpPreset("网易 yeah.net", "smtp.yeah.net", 465, true, "yeah.net",
                "yeah.net 网页版 → 设置 → POP3/SMTP/IMAP → 开启 SMTP 服务 → 新增授权密码"),
            new SmtpPreset("网易 VIP 163", "smtp.vip.163.com", 465, true, "vip.163.com",
                "VIP 邮箱网页版 → 设置 → POP3/SMTP/IMAP → 开启服务并设置客户端授权码"),
            new SmtpPreset("腾讯企业邮箱", "smtp.exmail.qq.com", 465, true, "",
                "企业邮箱 → 设置 → 账户 → 开启安全登录后生成“客户端专用密码”"),
            new SmtpPreset("阿里企业邮箱", "smtp.qiye.aliyun.com", 465, true, "",
                "开启“三方客户端安全密码”时须填该密码，否则填登录密码"),
            new SmtpPreset("阿里邮箱（个人）", "smtp.aliyun.com", 465, true, "aliyun.com",
                "阿里邮箱网页版 → 设置 → 账户 → POP3/SMTP 开启"),
            new SmtpPreset("新浪邮箱", "smtp.sina.com", 465, true, "sina.com,sina.cn",
                "新浪邮箱网页版 → 设置 → 客户端 POP/IMAP/SMTP → 开启并获取授权码"),
            new SmtpPreset("中国移动 139 邮箱", "smtp.139.com", 465, true, "139.com",
                "139邮箱 → 设置 → 邮箱协议设置 → 开启 SMTP，按提示获取授权码"),
            new SmtpPreset("中国电信 189 邮箱", "smtp.189.cn", 465, true, "189.cn",
                "189邮箱 → 设置 → POP3/SMTP/IMAP → 开启并设置客户端授权码"),
            new SmtpPreset("Gmail", "smtp.gmail.com", 465, true, "gmail.com,googlemail.com",
                "需开启两步验证，在 Google 账号 → 安全 → 应用专用密码 中生成 16 位密码"),
            new SmtpPreset("iCloud 邮件", "smtp.mail.me.com", 587, true, "icloud.com,me.com,mac.com",
                "Apple ID 账号 → 登录与安全 → App 专用密码；发件账号填完整邮箱"),
            new SmtpPreset("Yahoo 邮箱", "smtp.mail.yahoo.com", 465, true, "yahoo.com,ymail.com",
                "Yahoo 账号安全 → 生成应用密码"),
        };

        /// <summary>按发件账号的邮箱域名匹配预设。</summary>
        public static SmtpPreset ByEmail(string email)
        {
            if (string.IsNullOrEmpty(email)) return null;
            string addr, name;
            Mailer.ParseFrom(email, out addr, out name);
            int at = addr.LastIndexOf('@');
            if (at < 0) return null;
            string domain = addr.Substring(at + 1).Trim().ToLowerInvariant();
            // 优先最长匹配（vip.163.com 优先于 163.com）
            SmtpPreset best = null; int bestLen = -1;
            foreach (var p in All)
                foreach (var d in p.Domains)
                    if (domain == d && d.Length > bestLen) { best = p; bestLen = d.Length; }
            return best;
        }

        /// <summary>按服务器地址反查预设（用于设置窗口打开时显示当前选择）。</summary>
        public static SmtpPreset ByHost(string host)
        {
            if (string.IsNullOrEmpty(host)) return null;
            foreach (var p in All)
                if (p.Host.Equals(host.Trim(), StringComparison.OrdinalIgnoreCase)) return p;
            return null;
        }
    }
}
