#!/bin/bash
# Compila MiniKeyboard.exe (un solo archivo, .NET Framework 4.0) con Roslyn contra los ensamblados de referencia de .NET 4.0
set -e
cd "$(dirname "$0")"
REF=${REF:-/usr/lib/mono/4.0-api}
CSC=${CSC:-$(ls -d /usr/lib/dotnet/sdk/*/Roslyn/bincore/csc.dll 2>/dev/null | tail -1)}
mkdir -p out
dotnet "$CSC" -nologo -noconfig -nostdlib+ -target:winexe -platform:anycpu -optimize+ -deterministic+ -debug- \
  -langversion:latest -nullable:disable -warn:4 -nowarn:CS1591 \
  -win32icon:app.ico -win32manifest:app.manifest \
  -r:$REF/mscorlib.dll -r:$REF/System.dll -r:$REF/System.Core.dll -r:$REF/System.Drawing.dll -r:$REF/System.Windows.Forms.dll \
  -resource:logo.png,MiniKeyboard.logo.png \
  -out:out/MiniKeyboard.exe src/*.cs "$@"
ls -la out/MiniKeyboard.exe
