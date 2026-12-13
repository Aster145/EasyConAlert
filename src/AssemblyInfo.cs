using System.Reflection;
using System.Runtime.InteropServices;

[assembly: AssemblyTitle("EasyCon 推送接收器")]
[assembly: AssemblyDescription("EasyCon（伊机控）ALERT 本地推送接收器：弹窗 / 响铃 / 邮件")]
[assembly: AssemblyProduct("EasyConAlert")]
[assembly: AssemblyCopyright("MIT")]
[assembly: AssemblyVersion("1.0.1.0")]
[assembly: AssemblyFileVersion("1.0.1.0")]
[assembly: ComVisible(false)]

#if NETFX
// 用 Mono mcs 编译 .NET Framework 版时声明目标框架（.NET 9 版由 SDK 自动生成）
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.6.2", FrameworkDisplayName = ".NET Framework 4.6.2")]
#endif
