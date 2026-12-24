@echo off
rem FrameProtect Windows版ビルド（Windows 10 22H2以降 / 64bit想定）
rem 前提: Python 3.11〜3.12 (64bit) が py ランチャーで使えること
setlocal
cd /d %~dp0

where py >nul 2>nul || (echo Python launcher ^(py^) が見つかりません & exit /b 1)

if not exist .venv-build (
  py -3.12 -m venv .venv-build || py -3 -m venv .venv-build || exit /b 1
)
call .venv-build\Scripts\activate.bat
python -m pip install --upgrade pip || exit /b 1
python -m pip install -r requirements-build.txt || exit /b 1

rem 同梱ffmpeg取得（既に vendor\ffmpeg\ffmpeg.exe があればスキップ）
if not exist vendor\ffmpeg\ffmpeg.exe (
  python fetch_ffmpeg.py || exit /b 1
)

python -m PyInstaller FrameProtect.spec --noconfirm || exit /b 1

echo.
echo ビルド完了: dist\FrameProtect\FrameProtect.exe
echo 配布は dist\FrameProtect フォルダごとZIP化してください
echo （ffmpegのLICENSE類が _internal\ffmpeg 配下に同梱されています）。
echo 署名なしのため初回起動時にSmartScreen警告が出ます。
endlocal
