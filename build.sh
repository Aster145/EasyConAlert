#!/bin/sh
# 用 Mono mcs 编译 .NET Framework 4.6.2 版（Linux/WSL 下也能编）
cd "$(dirname "$0")" && mkdir -p build && \
mcs -sdk:4.6.2 -langversion:7 -define:NETFX -target:winexe -platform:anycpu -optimize+ \
  -out:build/EasyConAlert.exe -win32icon:src/app.ico -resource:src/app.ico,EasyConAlert.app.ico \
  -r:System.Windows.Forms.dll -r:System.Drawing.dll -r:System.dll src/*.cs
