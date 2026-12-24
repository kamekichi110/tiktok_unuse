"""FrameProtect core - プラットフォーム非依存の中核ロジック。

依存は numpy のみ。Web(JS移植)/Android(Kotlin移植)/Windows(exe化)/
YMM4プラグイン(C#移植)のいずれでも、このファイルのアルゴリズムを
そのまま移植すれば互換のウォーターマークを埋め込み/復号できる。

仕様:
  - ID: sha256("creator|platform") の先頭32bit（カナリアID）
  - 埋め込み: 20pxブロック(短辺360px未満は10px)の隣接ペア(横・縦)の
    平均輝度差を目標値 ±D に寄せる。適応強度(平坦部は弱く)。
  - 復号: ペア差をビットごとにソフト投票。符号のみ使うため
    YUV limited-range変換・圧縮・リサイズに強い。
  - ビット割当: seed=7 のシャッフルでスロット->ビットを対応付け。
"""
import hashlib
import numpy as np

NBITS = 32
STRENGTHS = {"weak": (6.0, 4.5), "normal": (8.0, 5.5), "strong": (10.0, 7.0)}  # (目標差D, 最大シフト)
FONT_CANDIDATES = [
    "/usr/share/fonts/opentype/noto/NotoSansCJK-Bold.ttc",
    "/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc",
    "/usr/share/fonts/truetype/noto/NotoSansCJK-Bold.ttc",
    "C:/Windows/Fonts/YuGothB.ttc", "C:/Windows/Fonts/meiryo.ttc",
    "/System/Library/Fonts/ヒラギノ角ゴシック W6.ttc",
]

def bits_of(creator, platform):
    h = hashlib.sha256(f"{creator}|{platform}".encode()).digest()
    return np.array([(h[i // 8] >> (7 - i % 8)) & 1 for i in range(NBITS)])

def id_hex(creator, platform):
    return hashlib.sha256(f"{creator}|{platform}".encode()).hexdigest()[:8]

def block_size(W, H):
    return 20 if min(W, H) >= 360 else 10

def _grid(lum, S):
    rows, cols = lum.shape[0] // S, lum.shape[1] // S
    b = lum[:rows*S, :cols*S].reshape(rows, S, cols, S)
    return b.mean(axis=(1, 3)), b.std(axis=(1, 3)), rows, cols

def _slots(rows, cols):
    """横ペア+縦ペアのスロット一覧と、ビットへの割当（固定シードでシャッフル）。"""
    pairs = []
    for r in range(rows):
        for c in range(0, cols - 1, 2):
            pairs.append((r, c, r, c + 1))
    for r in range(0, rows - 1, 2):
        for c in range(cols):
            pairs.append((r, c, r + 1, c))
    perm = np.random.default_rng(7).permutation(len(pairs))
    return pairs, perm

def embed_frame(rgb, bits, strength="normal"):
    D, ms = STRENGTHS[strength]
    H, W = rgb.shape[:2]; S = block_size(W, H)
    out = rgb.astype(float)
    lum = out.mean(2)
    mean, std, rows, cols = _grid(lum, S)
    pairs, perm = _slots(rows, cols)
    delta = np.zeros((rows, cols))
    for _ in range(2):  # 横・縦ペアの干渉を2周で均す
        cur = mean + delta
        step = np.zeros((rows, cols))
        for k, (r1, c1, r2, c2) in enumerate(pairs):
            target = D if bits[perm[k] % NBITS] else -D
            lim = ms * (0.35 + 0.65 * min(1.0, (std[r1, c1] + std[r2, c2]) / 50.0))
            adj = np.clip((target - (cur[r1, c1] - cur[r2, c2])) / 2, -lim, lim)
            step[r1, c1] += adj; step[r2, c2] -= adj
        # 1ブロックが複数ペアに参加するので平均化して適用
        delta += step / 2.0
    px = np.repeat(np.repeat(delta, S, axis=0), S, axis=1)
    out[:rows*S, :cols*S] += px[..., None]
    return np.clip(out, 0, 255).astype(np.uint8)

def decode_frame(rgb):
    H, W = rgb.shape[:2]; S = block_size(W, H)
    mean, _, rows, cols = _grid(rgb.astype(float).mean(2), S)
    pairs, perm = _slots(rows, cols)
    score = np.zeros(NBITS)
    for k, (r1, c1, r2, c2) in enumerate(pairs):
        score[perm[k] % NBITS] += mean[r1, c1] - mean[r2, c2]
    return (score > 0).astype(int), score


DECLARATION_JA = "この動画のデータはAI学習に利用しないでください"
DECLARATION_EN = "Do not use this video for AI training."
DEFAULT_QR_URL = "https://kamekichi110.github.io/tiktok_unuse/tiktok_unuse.html"
