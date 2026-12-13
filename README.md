# EasyCon 本地推送接收器（EasyConAlert）

给 [EasyCon（伊机控）](https://github.com/EasyConNS/EasyCon) 用的 Windows 本地推送接收器。
脚本里执行 `ALERT "消息"` 时，EasyCon 会把通知推送到这个程序。程序收到后会：

- 🪟 **弹窗**：屏幕右下角无边框置顶小窗，显示标题、内容和时间。弹窗不抢焦点，点击即关闭，到时自动淡出，多条会堆叠显示
- 🔔 **响铃**：每条通知响一次，提示音可以换成自己的 .wav / .mp3
- 📧 **发邮件**：按「触发关键词」过滤后，通过 SMTP 发邮件，例如只在「闪光」出现时发。内置 QQ、网易、Gmail 等常用邮箱的服务器参数
- 🕘 **历史通知**：所有收到的通知都会记下来，可以搜索、复制，并能看到每条的邮件发送结果
- 🧪 **测试通知**：自定义标题和内容发一条测试，完整走一遍弹窗、铃声、邮件规则
- 🖥 **常驻托盘**：没有主窗口，开机自启，单实例运行，零第三方依赖

---

## 一、下载与运行

到 [Releases](../../releases) 下载 `EasyConAlert-v1.1.0.zip`，解压后双击 **`EasyConAlert.exe`** 即可运行。

| 文件 | 说明 |
|---|---|
| `EasyConAlert.exe` | 约 140 KB，面向 .NET Framework 4.6.2。**Win10/11 系统自带该运行时，拷到任何 Win10/11 电脑都能直接运行**，不用另外安装 |
| `使用说明.txt` | 本说明 |

> 如果需要 .NET 9 版本（轻量版或约 100MB 的自包含版），见文末「自行构建」，源码里附带一键脚本。

**首次运行的注意事项：**

1. **SmartScreen 拦截**：exe 没有代码签名，Windows 可能提示「Windows 已保护你的电脑」。点「更多信息」→「仍要运行」即可。
2. **防火墙提示**：Windows 可能询问是否允许此程序访问网络。只在本机推送的话可以不管；要让**局域网里的其他设备**（例如另一台电脑、安卓版 EasyCon）推送进来，请勾选「专用网络」并点「允许」。
3. 程序启动后**没有窗口**，只在屏幕右下角托盘区出现一个蓝色铃铛图标（可能藏在 `^` 折叠区里）。
   - **左键单击或双击**图标：打开设置
   - **右键**图标：打开菜单（设置、历史通知、发送测试通知、打开日志、开机自启、退出）
4. 程序只能通过托盘菜单的「退出」结束，关闭设置窗口或弹窗都不会退出。重复启动会提示「已经在运行了」。

---

## 二、EasyCon 端对接配置

在 EasyCon 的推送配置界面，点「添加配置」，按下面填写（字段名就是 EasyCon 界面上的标签）：

| EasyCon 字段 | 填什么 |
|---|---|
| 推送名称* | 随便起，例如 `本地弹窗` |
| 开关 | 打开 |
| url* | `http://127.0.0.1:8090/alert`（EasyCon 在别的设备上时，换成设置窗口里显示的局域网地址） |
| token* | 本程序没设令牌时**留空**即可（EasyCon 只强制要求名称和 url）；设了令牌就填同一个值 |
| 请求方法(可选) | `POST` |
| headers(可选) | Key `Content-Type`，Value `application/x-www-form-urlencoded` |
| body(可选) | `title={{title}}&content={{content}}`；设了令牌时用 `title={{title}}&content={{content}}&token={{token}}` |
| 变量(可选) | 不用填 |

点「保存」后，在脚本里写 `ALERT "测试一下"` 运行即可。

> **更省事的做法**：EasyCon 自带的「自定义Webhook」模板（headers 为 `Authorization: Bearer {{token}}` 和 `Content-Type: application/json`，body 为 `{"msg":"{{content}}"}`）**本程序可以直接识别**，只需把 url 改成上面的地址，再把开关打开。这种方式的标题固定为「伊机控消息」。

注意事项：

- EasyCon **不填 Content-Type 时会一律按 `application/json` 发送**。从 v1.0.1 起，本程序会自动识别「声明为 JSON、实际内容是表单」的请求，不过还是建议按上表填写 header。
- headers 和变量这两栏，**Key 和 Value 都要填**，只填一边的行会被 EasyCon 丢掉。
- `{{title}}` 和 `{{content}}` 会被 EasyCon 做 UrlEncode，本程序会自动解码；`{{token}}` 和自定义变量则原样替换。
- EasyCon 每条推送的超时是 10 秒，只看 HTTP 状态码是否为 2xx。

### 支持的全部推送格式（URL 路径任意，例如 /alert）

| # | 格式 | 示例 |
|---|---|---|
| 1 | GET 查询串 | `GET http://127.0.0.1:8090/alert?title={{title}}&content={{content}}` |
| 2 | POST 表单（**推荐**） | `Content-Type: application/x-www-form-urlencoded`，body `title={{title}}&content={{content}}` |
| 3 | POST JSON | `Content-Type: application/json`，body `{"title":"{{title}}","content":"{{content}}"}` |
| 4 | Bark 风格路径 | `GET http://127.0.0.1:8090/{{token}}/{{title}}/{{content}}`，也支持 `/{token}/{content}` |

补充说明：

- **为什么推荐表单格式**：EasyCon 会先对 `{{title}}`、`{{content}}` 做 UrlEncode（空格变成 `+`，中文变成 `%XX`），表单解码正好把它还原。
- **JSON 格式**：内容字段除了 `content`，也认 `msg` / `message` / `text` / `body` / `desc`，标题字段认 `title` / `subject`。值如果是 URL 编码过的（含 `%XX`，或含 `+` 但没有空格），程序会自动解码一次。
- **令牌**可以通过以下任一方式携带：`token=` 参数或字段、Bark 路径的第一段、`Authorization: Bearer xxx` 请求头、`X-Token` 请求头。
- **编码**：请求体或查询串不是合法 UTF-8 时（部分 Windows 客户端会发 GBK），程序会自动按 **GB18030** 解码，中文不会乱码。
- **响应**：成功返回 `HTTP 200` 和 `{"code":200,"message":"success"}`。令牌错误返回 401，缺少标题和内容返回 400。直接用浏览器打开 `http://127.0.0.1:8090/` 会返回「running」，方便检查程序是否在运行。

---

## 三、设置说明

在托盘图标上右键，选「设置…」。

| 设置项 | 说明 |
|---|---|
| 本机推送地址 | 显示局域网地址和本机地址。局域网 IP 优先取 192.168 / 10 / 172.16–31 段，并跳过 VPN 虚拟网卡（198.18.x）和 169.254.x |
| 监听端口 | 默认 8090。修改后点「保存」会**自动重启监听**，不用重启程序 |
| 允许局域网其他设备推送 | 勾选时监听 0.0.0.0（默认）；取消则只监听 127.0.0.1 |
| 弹窗停留秒数 | 弹窗显示多久后开始淡出。鼠标悬停在弹窗上时暂停计时 |
| 弹窗堆叠上限 | 同时显示的弹窗数量上限，超出时关闭最旧的一条 |
| 历史保留条数 | 历史通知最多保留多少条，默认 500，超出时丢弃最旧的 |
| 令牌校验 | 留空表示不校验；填写后，推送必须携带相同 token，否则返回 401 |
| 响铃 / 提示音文件 | 可选 .wav / .mp3，可以「浏览…」选择、「试听」。留空则使用系统提示音 |
| 开机自动运行 | 与托盘菜单的「开机自启」是同一个开关 |
| 测试通知 | 自定义标题和内容，点「发送测试通知」。测试通知会完整走一遍流程（弹窗、铃声、邮件规则、历史记录），使用的是**已保存**的设置 |
| 邮件通知（SMTP） | 见下一节 |

---

## 四、邮件通知

### 内置邮箱预设

在「邮箱类型」下拉框里选择邮箱，**服务器、端口、SSL 会自动填好**，下方还会提示该邮箱的授权码在哪里获取。
也可以不选：在「发件账号」里填好邮箱地址后，程序会按域名自动识别（例如填 `xxx@163.com` 就会选中网易 163）。
如果你手动改过服务器、端口或 SSL，下拉框会显示「自定义」。

| 邮箱 | SMTP 服务器 | 端口 / 加密 |
|---|---|---|
| QQ 邮箱 / Foxmail | smtp.qq.com | 465 SSL |
| 网易 163 / 126 / yeah.net | smtp.163.com / smtp.126.com / smtp.yeah.net | 465 SSL |
| 网易 VIP 163 | smtp.vip.163.com | 465 SSL |
| 腾讯企业邮箱 | smtp.exmail.qq.com | 465 SSL |
| 阿里企业邮箱 | smtp.qiye.aliyun.com | 465 SSL |
| 阿里邮箱（个人） | smtp.aliyun.com | 465 SSL |
| 新浪邮箱 | smtp.sina.com | 465 SSL |
| 中国移动 139 / 中国电信 189 | smtp.139.com / smtp.189.cn | 465 SSL |
| Gmail | smtp.gmail.com | 465 SSL（需使用「应用专用密码」） |
| iCloud | smtp.mail.me.com | 587 STARTTLS（需使用「App 专用密码」） |
| Yahoo | smtp.mail.yahoo.com | 465 SSL（需使用「应用密码」） |

> **Outlook / Hotmail 个人邮箱用不了**：微软从 2024-09-16 起关闭了个人 Outlook.com 账号的密码（含应用密码）登录 SMTP，只支持 OAuth，所以没有内置。请改用上表中的其他邮箱发信。

### 填写示例（QQ 邮箱）

| 项 | 填写 |
|---|---|
| 启用邮件通知 | ✔ |
| 邮箱类型 | 选「QQ 邮箱 / Foxmail」（会自动填好服务器 `smtp.qq.com`、端口 465、SSL） |
| 发件账号 | `你的QQ号@qq.com` |
| 授权码 | 16 位授权码（**不是 QQ 密码**，获取方法见下） |
| 发件人 | 可以留空（与发件账号相同），也可以写成 `伊机控 <你的QQ号@qq.com>` |
| 收件人 | 可以填自己，多个地址用逗号分隔 |
| 触发关键词 | 例如 `闪光`。留空表示所有通知都发 |

填好后点「**发送测试邮件**」，程序会直接用当前表单里的值验证（不需要先保存）。

邮件主题为 `[EasyCon] 标题`，正文为通知内容和时间。发送失败只会写进日志，不会弹错误框。

> 端口规则：勾选 SSL 且端口为 465 时，使用 SSL 直连；勾选 SSL 且端口为 587 或 25 时，使用 STARTTLS；不勾选 SSL 时，使用明文连接。
> 163 邮箱：`smtp.163.com`，465 + SSL，同样需要使用授权码。

### QQ 邮箱授权码获取方法

1. 用电脑浏览器登录网页版 QQ 邮箱 <https://mail.qq.com>。
2. 点右上角「**设置**」，进入「**账号与安全**」→「**安全设置**」（旧版界面是「设置」→「**账户**」）。
3. 向下找到「**POP3/IMAP/SMTP/Exchange/CardDAV/CalDAV 服务**」，开启「**IMAP/SMTP 服务**」或「POP3/SMTP 服务」。
4. 按提示用密保手机发短信验证，验证后页面会显示一串 **16 位授权码**，复制下来填到「授权码」里。
5. 如果服务已开启但忘了授权码，点「生成授权码」重新获取即可。修改 QQ 密码后，旧授权码可能会失效。

### 触发关键词（邮件过滤）

- 可以填多个关键词，用逗号分隔（中英文逗号、分号、顿号都可以）。
- **标题或内容**包含任一关键词（不区分大小写）时才发邮件。
- **留空表示所有通知都发邮件**。
- 关键词只影响邮件，**弹窗和铃声不受影响**，每条通知照常弹窗、响铃。
- 没命中关键词时，日志里会记一行 `邮件未发送：标题/内容未命中触发关键词 [...]`，方便排查。

示例：关键词设为 `闪光` 时，推送「找到闪光了」会弹窗、响铃并发邮件；推送「普通消息」只弹窗和响铃，不发邮件。

---

## 五、历史通知

在托盘右键菜单选「**历史通知…**」（设置窗口里也有入口）打开历史窗口。

- 列出所有收到的通知（新的在最上面），包括时间、标题、内容、来源 IP 和**邮件状态**。邮件状态有：已发送、未命中关键词、未启用、发送中…、失败（附原因）。
- 窗口开着时，新通知会**实时出现**，邮件发送结果也会自动更新。
- 支持按标题、内容、IP、邮件状态**搜索**，可以隐藏测试通知；选中一条后，下方会显示完整内容。
- 可以复制选中的条目（支持 Ctrl+A、Ctrl+C），也可以「清空历史」。
- 记录保存在 exe 同目录的 `history.json`，重启后不会丢失，默认最多保留 500 条（可在设置里修改）。

## 六、开机自启

- 托盘右键勾选「**开机自启**」后，程序会写入注册表 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\EasyConAlertReceiver`。这是当前用户的自启项，不需要管理员权限。
- 也可以用命令行操作（加 `--quiet` 不弹提示框）：
  ```
  EasyConAlert.exe --install-autostart
  EasyConAlert.exe --remove-autostart
  ```
- 自启项记录的是 exe 的完整路径。**移动 exe 的位置后，请重新勾选一次。**

---

## 七、配置、日志与历史文件

二者都放在 exe 所在目录下：

- `config.json`：首次运行时自动生成默认值，在设置界面保存时会回写。也可以手动编辑，编辑后需要重启程序。
  ⚠ SMTP 授权码以明文保存在这个文件里，请不要把它发给别人。
- `alerts.log`：记录启动、每条通知（时间、来源 IP、标题、内容）以及邮件发送结果。超过 5MB 时会自动轮转为 `alerts.log.1`。
- `history.json`：历史通知记录（见上一节）。

如果 exe 所在目录没有写入权限（例如放在了 `C:\Program Files` 下），这两个文件会改存到 `%LOCALAPPDATA%\EasyConAlert`。

---

## 八、自测命令

Win10/11 自带 `curl.exe`，可以在 PowerShell 或 cmd 中执行：

```bat
:: 1. GET 查询串
curl.exe "http://127.0.0.1:8090/alert?title=test&content=hello+world"
:: 2. POST 表单（--data-urlencode 会帮你编码中文）
curl.exe http://127.0.0.1:8090/alert --data-urlencode "title=伊机控消息" --data-urlencode "content=找到闪光了"
:: 3. POST JSON
curl.exe http://127.0.0.1:8090/alert -H "Content-Type: application/json" -d "{\"title\":\"JSON\",\"content\":\"hello\"}"
:: 4. Bark 路径
curl.exe http://127.0.0.1:8090/anytoken/Title/Body
```

也可以直接用托盘菜单的「**发送测试通知**」，或者在设置窗口的「测试通知」里自定义标题和内容。它们都会真正走一遍 HTTP 推送流程，在历史里会标记为 [测试]。

---

## 九、常见问题

- **局域网设备推送不进来**：确认设置里勾选了「允许局域网其他设备推送」；确认 Windows 防火墙已放行本程序（控制面板 → Windows Defender 防火墙 → 允许应用通过防火墙）；确认两台设备在同一网段；如果开着代理或 VPN 的 TUN 模式，请使用设置里显示的那个 192.168.x.x 地址。
- **托盘提示「端口已被占用」**：说明端口被其他程序占用了，在设置里换一个端口（例如 8091），同时修改 EasyCon 端的 URL。
- **没有声音**：确认勾选了响铃，并且系统音量和「系统声音」没有静音。自定义的 mp3 无法播放时，日志里会有原因，程序会改用系统提示音。
- **邮件发不出去**：查看 `alerts.log` 里的「邮件发送失败」原因。常见原因有：授权码填成了 QQ 密码；端口和 SSL 设置不匹配；公司网络封锁了 465 端口。

---

## 十、自行构建

源码在 `src/`，零第三方依赖。代码同时兼容 .NET Framework 4.6.2+ 和 .NET 9。

| 方式 | 命令 | 产物 |
|---|---|---|
| Windows 自带编译器（不需要安装任何 SDK） | 双击 `build-netfx.bat` | `build\EasyConAlert.exe`（.NET Framework 版） |
| .NET 9 SDK | 双击 `build-net9.bat` | `publish\net9-light\EasyConAlert.exe`（依赖 .NET 9 桌面运行时，几百 KB）<br>`publish\net9-selfcontained\EasyConAlert.exe`（自包含，约 100MB） |
| Linux / WSL + Mono | `./build.sh` | `build/EasyConAlert.exe` |

### 代码结构

| 文件 | 作用 |
|---|---|
| `HttpServer.cs` | 基于 TcpListener 的极简 HTTP/1.1 服务器（支持 Content-Length、chunked、Expect: 100-continue）。没用 HttpListener，因为它在 Windows 上走 http.sys，非管理员无法监听 0.0.0.0 |
| `AlertParser.cs` | 四种推送格式的解析，以及令牌校验 |
| `TextDecode.cs` | UTF-8 严格解码，失败时回退 GB18030；URL 解码 |
| `SmtpPresets.cs` | 常用邮箱的 SMTP 预设，以及按域名自动识别 |
| `HistoryStore.cs` / `HistoryForm.cs` | 历史通知的存储（history.json）和历史窗口 |
| `TestSender.cs` | 测试通知（向本机端口真实发送一条 HTTP 推送） |
| `Mailer.cs` | 自带的 SMTP 客户端（支持 465 SSL 直连和 STARTTLS，`System.Net.Mail.SmtpClient` 不支持 465）以及关键词过滤 |
| `PopupForm.cs` | 右下角通知弹窗与堆叠管理 |
| `SettingsForm.cs` / `TrayApp.cs` / `Program.cs` | 设置界面、托盘、单实例与命令行 |

## 许可

MIT
