#!/bin/sh
# Builds Map Collector for Windows (.NET Framework 4.8, included in Windows 10/11).
# The WebView2 libraries from the Microsoft.Web.WebView2 package must be in lib/.
set -e
rm -rf out && mkdir -p out
res=""; for f in ui/*; do res="$res -resource:$f,$(basename $f)"; done
# Compile against the real .NET Framework 4.7.2 API, not Mono's newer library,
# so the program can only bind to methods that exist on Windows.
API="${NETFX_API:-/usr/lib/mono/4.7.2-api}"
mcs -nostdlib -noconfig -target:winexe -platform:x64 -optimize -win32icon:assets/icon.ico -out:out/MapCollector.exe src/*.cs $res \
  -r:$API/mscorlib.dll -r:$API/System.dll -r:$API/System.Core.dll -r:$API/System.Windows.Forms.dll -r:$API/System.Drawing.dll -r:$API/System.Web.Extensions.dll -r:$API/System.IO.Compression.dll -r:$API/System.IO.Compression.FileSystem.dll \
  -r:lib/Microsoft.Web.WebView2.Core.dll -r:lib/Microsoft.Web.WebView2.WinForms.dll
cp lib/*.dll THIRD-PARTY.txt out/
