#!/usr/bin/env python3
"""同梱用 ffmpeg（Windows x64, GPLビルド）を取得して vendor/ffmpeg/ に置く。

取得元: BtbN/FFmpeg-Builds（ffmpeg.org が案内する Windows ビルド提供元の一つ）
  https://github.com/BtbN/FFmpeg-Builds/releases
既定は master 最新の win64 gpl（libx264 含むため GPL）。再現性のため、
リリース時は環境変数 FFMPEG_URL に日付付きビルドのURLを指定して固定し、
vendor/ffmpeg/FFMPEG-BUILD-INFO.txt（取得URL・SHA256・ffmpeg -version）を
配布物に含めること。ライセンス方針は README 参照。
"""
import hashlib
import os
import shutil
import sys
import urllib.request
import zipfile

DEFAULT_URL = ("https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/"
               "ffmpeg-master-latest-win64-gpl.zip")
HERE = os.path.dirname(os.path.abspath(__file__))
DEST = os.path.join(HERE, "vendor", "ffmpeg")
KEEP = {"ffmpeg.exe", "ffprobe.exe", "license.txt", "readme.txt", "copying.gplv3"}


def main():
    url = os.environ.get("FFMPEG_URL", DEFAULT_URL)
    os.makedirs(DEST, exist_ok=True)
    archive = os.path.join(DEST, "_ffmpeg.zip")
    print(f"downloading {url}")
    urllib.request.urlretrieve(url, archive)
    sha = hashlib.sha256(open(archive, "rb").read()).hexdigest()
    print(f"sha256 {sha}")
    with zipfile.ZipFile(archive) as z:
        for info in z.infolist():
            name = os.path.basename(info.filename)
            if name.lower() in KEEP and not info.is_dir():
                with z.open(info) as src, open(os.path.join(DEST, name), "wb") as dst:
                    shutil.copyfileobj(src, dst)
                print("extracted", name)
    os.remove(archive)
    missing = [n for n in ("ffmpeg.exe", "ffprobe.exe")
               if not os.path.isfile(os.path.join(DEST, n))]
    if missing:
        sys.exit(f"missing in archive: {missing}")
    with open(os.path.join(DEST, "FFMPEG-BUILD-INFO.txt"), "w", encoding="utf-8") as f:
        f.write("Bundled FFmpeg build info\n"
                f"source: {url}\nsha256: {sha}\n"
                "license: GPL (libx264 等のGPLライブラリを含むビルド)\n"
                "FFmpeg source: https://ffmpeg.org/download.html / "
                "build scripts: https://github.com/BtbN/FFmpeg-Builds\n")
    print("done:", DEST)


if __name__ == "__main__":
    main()
