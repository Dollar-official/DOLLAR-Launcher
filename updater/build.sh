#!/bin/bash
# Builds BigDollarUpdater.exe with the C# compiler of the .NET 8 SDK against .NET Framework 4.8.
cd "$(dirname "$0")"; W='C:\Windows\Microsoft.NET\Framework64\v4.0.30319'; O="${1:-../out/BigDollarUpdater.exe}"; R=()
for d in mscorlib System System.Core System.IO.Compression System.IO.Compression.FileSystem; do R+=("-r:$W\\$d.dll"); done
exec dotnet "$(cygpath -w "$(ls -d /c/Program\ Files/dotnet/sdk/8.*/Roslyn/bincore/csc.dll | tail -1)")" -nologo -noconfig -nostdlib+ -langversion:latest -warn:3 -optimize+ -platform:x64 -target:winexe -win32icon:../launcher/bigdollar.ico "${R[@]}" -out:"$(cygpath -w "$O")" UpdateHelper.cs
