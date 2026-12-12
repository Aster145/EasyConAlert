@echo off
chcp 65001 >nul
cd /d "%~dp0"
echo === 构建 .NET 9 轻量版（依赖本机 .NET 9 桌面运行时）===
dotnet publish EasyConAlert.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish\net9-light || goto :err
echo.
echo === 构建 .NET 9 自包含版（约 100MB，任何 Win10/11 直接运行）===
dotnet publish EasyConAlert.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish\net9-selfcontained || goto :err
echo.
echo 完成：publish\net9-light\EasyConAlert.exe 与 publish\net9-selfcontained\EasyConAlert.exe
pause
exit /b 0
:err
echo 构建失败，请确认已安装 .NET 9 SDK：https://dotnet.microsoft.com/download/dotnet/9.0
pause
exit /b 1
