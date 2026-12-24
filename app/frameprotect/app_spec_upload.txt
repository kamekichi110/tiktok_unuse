# -*- mode: python ; coding: utf-8 -*-
"""PyInstaller spec — FrameProtect Windows版（onedir）

ビルド（Windows上、または GitHub Actions の windows-latest）:
  pyinstaller FrameProtect.spec --noconfirm
成果物: dist/FrameProtect/FrameProtect.exe（フォルダごとZIP配布を想定）

ffmpeg 同梱: vendor/ffmpeg/ に ffmpeg.exe / ffprobe.exe / LICENSE.txt 等が
あれば ffmpeg/ として同梱する。無ければ同梱なし（PATH上のffmpegを使う）。
ライセンス方針は README「Windows版exeとffmpeg同梱」を参照。
"""
import os

HERE = os.path.abspath(SPECPATH)

datas = [
    (os.path.join(HERE, "templates.txt"), "."),
    (os.path.join(HERE, "LICENSE-segno"), "."),
    (os.path.join(HERE, "README.md"), "."),
    (os.path.join(HERE, "RESULTS.md"), "."),
]
binaries = []

vendor = os.path.join(HERE, "vendor", "ffmpeg")
if os.path.isdir(vendor):
    for name in sorted(os.listdir(vendor)):
        path = os.path.join(vendor, name)
        if not os.path.isfile(path):
            continue
        if name.lower().endswith(".exe"):
            binaries.append((path, "ffmpeg"))
        else:  # LICENSE.txt / README.txt 等はそのまま同梱（GPL表記維持）
            datas.append((path, "ffmpeg"))

a = Analysis(
    [os.path.join(HERE, "gui.py")],
    pathex=[HERE],
    binaries=binaries,
    datas=datas,
    hiddenimports=["protect", "frameprotect_core", "segno", "tkinterdnd2"],
    hookspath=[],
    hooksconfig={},
    runtime_hooks=[],
    excludes=[],
    noarchive=False,
)
pyz = PYZ(a.pure)

exe = EXE(
    pyz,
    a.scripts,
    [],
    exclude_binaries=True,
    name="FrameProtect",
    debug=False,
    bootloader_ignore_signals=False,
    strip=False,
    upx=False,  # 誤検知・起動トラブル回避のため圧縮しない
    console=False,  # GUIアプリ（--cli 時もコンソールは出ない点に注意）
    disable_windowed_traceback=False,
    argv_emulation=False,
    target_arch=None,
    codesign_identity=None,
    entitlements_file=None,
    # icon="frameprotect.ico",  # アイコンを用意したら有効化
)
coll = COLLECT(
    exe,
    a.binaries,
    a.datas,
    strip=False,
    upx=False,
    upx_exclude=[],
    name="FrameProtect",
)
