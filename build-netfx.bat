@echo off
chcp 65001 >nul
cd /d "%~dp0"
rem 用 Windows 自带的 .NET Framework 编译器构建（无需安装任何 SDK）
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist build mkdir build
"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /define:NETFX /out:build\EasyConAlert.exe /win32icon:src\app.ico /resource:src\app.ico,EasyConAlert.app.ico /r:System.Windows.Forms.dll /r:System.Drawing.dll src\*.cs || goto :err
echo 完成：build\EasyConAlert.exe
pause
exit /b 0
:err
echo 构建失败
pause
exit /b 1
