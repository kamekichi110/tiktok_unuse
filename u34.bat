@echo off
rem FrameProtect for Windows (.NET) ビルドスクリプト
rem 使い方: build-windows-dotnet.bat [framework-dependent|self-contained]
rem 前提: .NET 8 SDK が導入済みであること (https://dotnet.microsoft.com/download)
setlocal
cd /d %~dp0FrameProtect.Windows

set PROFILE=%1
if "%PROFILE%"=="" set PROFILE=self-contained
if not "%PROFILE%"=="framework-dependent" if not "%PROFILE%"=="self-contained" (
  echo usage: build-windows-dotnet.bat [framework-dependent^|self-contained]
  exit /b 1
)

echo === publish (%PROFILE%, single exe) ===
dotnet publish -c Release -p:PublishProfile=%PROFILE%
if errorlevel 1 exit /b 1

echo === selftest ===
"bin\Release\net8.0-windows\publish\%PROFILE%\FrameProtect.exe" --selftest
if errorlevel 1 exit /b 1

echo.
echo done: bin\Release\net8.0-windows\publish\%PROFILE%\FrameProtect.exe
if "%PROFILE%"=="framework-dependent" (
  echo 注意: 実行には .NET 8 Desktop Runtime が必要です。
) else (
  echo .NET ランタイム同梱のため、利用者PCへのランタイム導入は不要です。
)
echo ffmpeg を同梱する場合は vendor\ffmpeg\ に ffmpeg.exe / ffprobe.exe /
echo LICENSE 等を置いてから再実行してください（README のライセンス節参照）。
endlocal
