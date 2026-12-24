#!/usr/bin/env python3
"""FrameProtect v0.2 - 多層防御キット（宣言カード＋不可視ウォーターマーク＋メタデータ）

使い方:
  python3 protect.py input.mp4 output.mp4 --creator 名前 [--platform tiktok]
                     [--qr-url URL] [--strength weak|normal|strong]
  python3 protect.py --decode frame.png --creator 名前 [--platform tiktok]

重要: これはAI学習を技術的に止めるものではありません。
  - 宣言カード/説明文: 人間と、選別フィルター・OCRへの意思表示
  - 不可視ウォーターマーク: 再エンコード後も残る来歴証明（カナリアID）
  - メタデータ: 表明の記録（プラットフォームで剥がされることが多い）
の多層防御です。詳細と限界は README.md を読んでください。

ウォーターマーク方式 (v0.2):
  32bit IDを、20pxブロックの隣接ペア（横・縦）の平均輝度差に符号化。
  差の符号はYUV変換・圧縮・リサイズで保たれやすく、ソフト投票で復号。
  実測: testsrc2/合成画像とも CRF28+0.75倍/0.5倍、CRF33+0.75倍で100%復号
        (normal強度、PSNR 34.4〜37.1dB)。詳細は RESULTS.md。
"""
import argparse, hashlib, os, subprocess, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))  # 同梱segno用
from frameprotect_core import (NBITS, STRENGTHS, bits_of, id_hex, embed_frame,
                               decode_frame, DEFAULT_QR_URL)

def _tool(name):
    """ffmpeg/ffprobe の実行ファイル解決。

    優先順: 環境変数 FRAMEPROTECT_FFMPEG_DIR → PyInstaller同梱
    (sys._MEIPASS/ffmpeg) → exe/スクリプト隣の ffmpeg/・vendor/ffmpeg/
    → PATH上の名前。Windows exe版は同梱ffmpegを使うための仕掛け。
    """
    exe = name + (".exe" if os.name == "nt" else "")
    dirs = []
    if os.environ.get("FRAMEPROTECT_FFMPEG_DIR"):
        dirs.append(os.environ["FRAMEPROTECT_FFMPEG_DIR"])
    if getattr(sys, "_MEIPASS", None):
        dirs.append(os.path.join(sys._MEIPASS, "ffmpeg"))
    base = os.path.dirname(os.path.abspath(
        sys.executable if getattr(sys, "frozen", False) else __file__))
    dirs += [os.path.join(base, "ffmpeg"),
             os.path.join(base, "vendor", "ffmpeg"),
             os.path.join(base, "_internal", "ffmpeg")]
    for d in dirs:
        p = os.path.join(d, exe)
        if os.path.isfile(p):
            return p
    return name

_NO_WINDOW = {"creationflags": subprocess.CREATE_NO_WINDOW} if os.name == "nt" else {}

FONT_CANDIDATES = [
    "/usr/share/fonts/opentype/noto/NotoSansCJK-Bold.ttc",
    "/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc",
    "/usr/share/fonts/truetype/noto/NotoSansCJK-Bold.ttc",
    "C:/Windows/Fonts/YuGothB.ttc", "C:/Windows/Fonts/meiryo.ttc",
    "/System/Library/Fonts/ヒラギノ角ゴシック W6.ttc",
]

def _font(size):
    for p in FONT_CANDIDATES:
        if os.path.exists(p):
            try: return ImageFont.truetype(p, size)
            except Exception: pass
    return ImageFont.load_default()

def _qr_image(url, px):
    """segno（同梱）があればQR画像、なければNone。"""
    try:
        import segno
    except ImportError:
        return None
    qr = segno.make(url, error="m")
    matrix = [list(row) for row in qr.matrix]
    n = len(matrix); quiet = 4
    scale = max(1, px // (n + quiet * 2))
    size = (n + quiet * 2) * scale
    im = Image.new("RGB", (size, size), (255, 255, 255))
    d = ImageDraw.Draw(im)
    for y, row in enumerate(matrix):
        for x, v in enumerate(row):
            if v:
                d.rectangle([(x+quiet)*scale, (y+quiet)*scale,
                             (x+quiet+1)*scale - 1, (y+quiet+1)*scale - 1], fill=(0, 0, 0))
    return im

def declaration_card(W, H, creator, platform, qr_url):
    im = Image.new("RGB", (W, H), (18, 18, 24)); d = ImageDraw.Draw(im)
    cx = W // 2; y = int(H * 0.10)
    def center(text, size, dy, color=(255, 255, 255)):
        nonlocal y
        d.text((cx, y), text, font=_font(size), fill=color, anchor="mm"); y += dy
    center("この動画のデータは", max(20, W // 16), int(H * 0.055))
    center("AI学習に利用しないでください", max(20, W // 16), int(H * 0.07))
    center("Do not use this video", max(16, W // 22), int(H * 0.04), (200, 200, 210))
    center("for AI training.", max(16, W // 22), int(H * 0.06), (200, 200, 210))
    qr = _qr_image(qr_url, int(min(W, H) * 0.62))
    if qr is not None:
        im.paste(qr, (cx - qr.width // 2, y)); y += qr.height + int(H * 0.035)
    # URL文字列も必ず併記（QRが読めない環境・OCR用）
    url = qr_url
    size = max(14, W // 26)
    while d.textlength(url, font=_font(size)) > W * 0.92 and size > 10:
        size -= 2
    center(url, size, int(H * 0.045), (160, 200, 255))
    center(f"Creator: {creator}  /  {platform}  /  ID: {id_hex(creator, platform)}",
           max(13, W // 30), int(H * 0.04), (180, 180, 190))
    return np.asarray(im)

def probe(src):
    out = subprocess.check_output(
        [_tool("ffprobe"), "-v", "error", "-show_entries",
         "stream=codec_type,width,height,r_frame_rate", "-show_entries", "format=duration",
         "-of", "default=noprint_wrappers=1", src]).decode()
    info = {"audio": "codec_type=audio" in out}
    for line in out.splitlines():
        k, _, v = line.partition("=")
        if k in ("width", "height") and k not in info: info[k] = int(v)
        elif k == "r_frame_rate" and "fps" not in info:
            n, d = v.split("/"); info["fps"] = float(n) / float(d) if float(d) else 30.0
        elif k == "duration": info["duration"] = float(v)
    return info

def main():
    ap = argparse.ArgumentParser(description="FrameProtect v0.2")
    ap.add_argument("input", nargs="?"); ap.add_argument("output", nargs="?")
    ap.add_argument("--creator", default="creator", help="作成者名（カナリアIDの種）")
    ap.add_argument("--platform", default="tiktok",
                    help="投稿先名。プラットフォームごとに変えると流出元を特定できる")
    ap.add_argument("--qr-url", default=DEFAULT_QR_URL, help="宣言カードのQR/URL")
    ap.add_argument("--strength", choices=list(STRENGTHS), default="normal")
    ap.add_argument("--head-frames", type=int, default=3, help="冒頭の宣言カードのフレーム数")
    ap.add_argument("--tail-seconds", type=float, default=1.0, help="最後の宣言カードの秒数")
    ap.add_argument("--no-card", action="store_true", help="宣言カードを付けない")
    ap.add_argument("--decode", metavar="FRAME.png", help="フレーム画像からIDを復号して終了")
    a = ap.parse_args()

    bits = bits_of(a.creator, a.platform)
    if a.decode:
        fr = np.asarray(Image.open(a.decode).convert("RGB"))
        dec, score = decode_frame(fr)
        print(f"decoded ID : {''.join(map(str, dec))}")
        print(f"expected   : {''.join(map(str, bits))}  (creator={a.creator} platform={a.platform} id={id_hex(a.creator, a.platform)})")
        print(f"match      : {(dec == bits).mean()*100:.1f}%  ({(dec == bits).sum()}/{NBITS} bits)")
        return
    if not a.input or not a.output:
        ap.error("input と output が必要です（復号は --decode）")

    info = probe(a.input); W, H, fps = info["width"], info["height"], info.get("fps", 30.0)
    # 出力仕様: 720p（短辺720、アスペクト維持）/ 30fps・60fpsのみ
    scale = min(1.0, 720 / min(W, H))  # 小さい動画は拡大しない
    W = max(2, int(round(W * scale)) // 2 * 2); H = max(2, int(round(H * scale)) // 2 * 2)
    fps = 60.0 if fps > 30 else 30.0
    head = 0 if a.no_card else a.head_frames
    tail = 0 if a.no_card else int(round(fps * a.tail_seconds))
    total = info.get("duration", 0) + (head + tail) / fps
    decl = (f"Do not use this video for AI training. / AI学習利用禁止 "
            f"Creator: {a.creator} Platform: {a.platform} ID: {id_hex(a.creator, a.platform)} {a.qr_url}")

    dec_p = subprocess.Popen([_tool("ffmpeg"), "-v", "error", "-i", a.input,
                              "-vf", f"scale={W}:{H},fps={fps:g}",
                              "-f", "rawvideo", "-pix_fmt", "rgb24", "-"], stdout=subprocess.PIPE, **_NO_WINDOW)
    enc_cmd = [_tool("ffmpeg"), "-y", "-v", "error", "-f", "rawvideo", "-pix_fmt", "rgb24",
               "-s", f"{W}x{H}", "-r", str(fps), "-i", "-", "-i", a.input,
               "-map", "0:v"]
    if info["audio"]:
        delay_ms = int(head / fps * 1000)
        enc_cmd += ["-map", "1:a", "-af", f"adelay={delay_ms}:all=1,apad"]
    enc_cmd += ["-c:v", "libx264", "-crf", "18", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "128k",
                "-metadata", f"title={decl}", "-metadata", f"comment={decl}",
                "-metadata", f"description={decl}", "-metadata", "ai_training=prohibited",
                "-movflags", "+use_metadata_tags", "-t", f"{total:.3f}", a.output]
    enc_p = subprocess.Popen(enc_cmd, stdin=subprocess.PIPE, **_NO_WINDOW)

    card = None if a.no_card else embed_frame(
        declaration_card(W, H, a.creator, a.platform, a.qr_url), bits, a.strength)
    for _ in range(head):
        enc_p.stdin.write(card.tobytes())
    n = 0
    while True:
        raw = dec_p.stdout.read(W * H * 3)
        if len(raw) < W * H * 3:
            break
        fr = np.frombuffer(raw, np.uint8).reshape(H, W, 3)
        enc_p.stdin.write(embed_frame(fr, bits, a.strength).tobytes()); n += 1
    for _ in range(tail):
        enc_p.stdin.write(card.tobytes())
    enc_p.stdin.close(); enc_p.wait(); dec_p.wait()
    if enc_p.returncode != 0:
        sys.exit(f"ffmpeg encode failed (rc={enc_p.returncode})")
    print(f"done: {n} frames + head {head}f + tail {tail}f -> {a.output}")
    print(f"canary ID: {id_hex(a.creator, a.platform)} (creator={a.creator} platform={a.platform}) QR: {a.qr_url}")

if __name__ == "__main__":
    main()
