# FrameProtect キット v0.2

TikTok等の規約変更（投稿動画がAI学習を含む取消不能ライセンスの対象になる等）への
対策として、動画に「AI学習禁止の宣言」と「来歴証明」を多層で付けるツールです。

## ⚠ 最初に読んでください（限界）

**これはAI学習を技術的に止めるものではありません。**
学習パイプラインには「宣言を読んで止まる門番」がいないため、
フレームに何を埋めても、プラットフォームが学習に使うこと自体は止められません。
このキットができるのは次の3つです。

1. **意思表示** — 宣言カード・説明文で、人間とデータ選別フィルター／OCRに
   「学習禁止」を明示する。選別段階で除外される可能性は上がりますが、保証はありません。
2. **来歴証明** — 不可視ウォーターマーク（カナリアID）が再エンコード後も残るので、
   流出・無断利用が疑われる動画から「自分の・どの投稿先向けの動画か」を示せます。
3. **記録** — メタデータと宣言ページへのリンクで、表明した事実を残せます。

敵対的摂動（Glaze/Nightshade式）について: モデルごとの転移性が低く、
プラットフォームの再エンコード（圧縮・リサイズ）で微細な摂動は消えます。
圧縮に耐える強さにすると目に見えて画質が落ちるため、本キットには入れていません。
「全AI対応」とは、特定モデルを騙すことではなく、
**どのAI・どのプラットフォームでも通用する意思表示＋来歴証明の多層防御**という意味です。

素材（立ち絵・BGM等）を使っている場合、投稿者が与えられるライセンスは自分の権利の
範囲だけです。本キットは素材規約との衝突を解消するものではありません。
詳しくは同梱の `tiktok-creator-rescue-kit.md`（緊急ガイド）を参照してください。

## 多層防御の構成

| 層 | 内容 | 狙い |
|---|---|---|
| (a) 宣言カード | 冒頭3フレーム＋最後1秒、日英併記＋QRコード＋URL文字列 | 人間・OCR・選別フィルターへの意思表示 |
| (b) 不可視ウォーターマーク | 全フレームに32bitカナリアID（投稿先ごとに変更可） | 来歴証明・流出元特定 |
| (c) メタデータ | title/comment/description/ai_training タグ | 表明の記録（剥がされる前提） |
| (d) 説明欄・固定コメント | `templates.txt` の宣言文 | 人間・クローラーへの意思表示 |

QRの飛び先は、素材規約ページ直行よりも**作成者自身の宣言ページ**
（AI学習禁止宣言＋素材規約リンク＋東方ガイドラインリンクをまとめたページ）を推奨します。
既定値は https://kamekichi110.github.io/tiktok_unuse/tiktok_unuse.html （同梱 `tiktok_unuse.html` がその本体。
自分のページを作る場合はそれを雛形にしてください）。
はるか式立ち絵の規約の正本は、dairi氏（ニコニコでは「はるか」名義）のpixivプロフィール
https://www.pixiv.net/en/users/4920496/illustrations の
「フリー素材に関する利用規約」と各作品キャプションです。

## 使い方（現行版: Python + ffmpeg）

必要: Python 3、numpy、Pillow、ffmpeg（PATHに通っていること）。QR生成用segnoは同梱済み。

```bash
# 基本（宣言カード＋ウォーターマーク＋メタデータ）
python3 protect.py input.mp4 output.mp4 --creator あなたの名前 --platform tiktok

# 投稿先ごとにIDを変える（流出元特定用）
python3 protect.py input.mp4 out_yt.mp4 --creator あなたの名前 --platform youtube

# QRの飛び先を自分の宣言ページに変える
python3 protect.py input.mp4 output.mp4 --creator 名前 --qr-url https://example.com/no-ai.html

# 強度: weak（画質優先）/ normal（既定）/ strong（耐性優先）
python3 protect.py input.mp4 output.mp4 --creator 名前 --strength strong

# 復号確認（動画から1フレーム抜いて）
ffmpeg -ss 1.5 -i output.mp4 -frames:v 1 frame.png
python3 protect.py --decode frame.png --creator 名前 --platform tiktok
```

注意:
- 出力は再エンコード（CRF18）されます。元ファイルは上書きされません。
- 冒頭3フレーム＋最後1秒に宣言カードが付く分、尺が約1.1秒伸びます（音声は追従）。
- 平坦な画面ではウォーターマークが薄く見えることがあります（`--strength weak` で軽減）。
- 切り抜き（クロップ）や左右反転をされると復号できません。リサイズ・圧縮には耐えます。

実測値は `RESULTS.md` を参照してください。

## 対応先の設計（Web / Android / Windows / YMM4）

中核ロジックは `frameprotect_core.py`（numpyのみ依存）に切り分け済みです。
ID生成・埋め込み・復号の仕様は同ファイル冒頭に明記してあるので、
各プラットフォームへはアルゴリズムをそのまま移植すれば互換になります。

| 対応先 | 実装方針 | 実現可能性 | 工数見積り | 優先度 |
|---|---|---|---|---|
| Windows exe | 現行Python版をPyInstallerで固め、ffmpegを同梱。GUIはファイル選択＋名前入力程度 | 高（実績のある構成） | 0.5〜1日（署名なし。SmartScreen警告は出る） | **1（最速で配れる）** |
| Web（ブラウザ内） | ffmpeg.wasmでデコード/エンコード、埋め込みはJS（Canvas/ImageData）へ移植。アップロードなしで完結 | 中〜高。ffmpeg.wasmは約30MB・処理は遅い（実時間の数倍）。長尺動画は厳しい | 2〜4日 | **2（配布のしやすさは最強）** |
| Android | MediaCodecでデコード/エンコード、埋め込みはKotlin移植（ブロック平均演算は軽い）。FFmpeg系ライブラリは容量・ライセンス面でMediaCodec優先 | 中。端末差・権限まわりの検証が要る | 3〜5日 | 3 |
| YMM4出力プラグイン | YMM4は出力プラグインAPI（.NET）を持つため、フレーム取得後にC#移植した埋め込みを適用する形が想定できる。ただしAPI仕様の確認と実機検証が前提 | 未検証。APIでフレーム単位の加工ができるか要確認 | 調査1日＋実装2〜4日（不確実性高） | 4（調査から） |

推奨順序: まずWindows exeで配布し、次にWeb版（インストール不要で活動者がすぐ使える）。
AndroidとYMM4は需要を見てから。いずれも中核仕様が共通なので、IDの互換性は保てます。

## 同梱物

- `protect.py` — 本体（CLI）
- `frameprotect_core.py` — 中核ロジック（移植用仕様書を兼ねる）
- `segno/` + `LICENSE-segno` — QR生成ライブラリ（BSDライセンス）
- `tiktok_unuse.html` — 宣言ページ雛形（QR既定値の飛び先本体）
- `templates.txt` — 説明欄・固定コメント用宣言文
- `RESULTS.md` — 実測結果
- `tiktok-creator-rescue-kit.md` — TikTok活動者向け緊急ガイド

## Windows版exeとffmpeg同梱

Windows版は `gui.py`（tkinter製GUI：ドラッグ＆ドロップ／ファイル選択、
作成者名・投稿先・強度・QR URL入力、進捗バー＋ログ）を
PyInstallerで固めた onedir 形式です。`FrameProtect.exe --cli ...` で
従来CLIとしても動きます。

### ビルド方法

- **GitHub Actions（推奨）**: `.github/workflows/build-windows.yml`
  - 手動実行（workflow_dispatch）→ Artifacts にZIP
  - タグ `vX.Y.Z` をpush → 自動ビルドして **GitHub Releases にZIP添付**
- **手元Windows**: `build-windows.bat`（Python 3.11〜3.12 64bit 前提。
  仮想環境作成→依存導入→ffmpeg取得→PyInstaller まで自動）
- LinuxではWindows exeは作れません（PyInstallerはクロスビルド不可）。
  開発側の検証は構文チェック＋CLI/GUIロジックのヘッドレステストまでで、
  実機確認はActions成果物またはWindows実機で行ってください。
- 署名なしのため初回起動時にSmartScreen警告が出ます
  （「詳細情報」→「実行」で起動可）。コード署名は将来課題。

### ffmpeg同梱方針とライセンス

- 同梱するのは BtbN/FFmpeg-Builds の Windows x64 **GPLビルド**
  （`fetch_ffmpeg.py` が取得し `vendor/ffmpeg/` へ配置。specが
  `ffmpeg/` として同梱し、`protect.py` が同梱版を優先して使う）。
- 本ツールは H.264 エンコードに libx264 を使うため、LGPLビルドでは
  足りません。libx264等のGPLライブラリを含むffmpegバイナリは
  **GPL（v3）として配布**されます（FFmpeg本体はLGPL v2.1+でも、
  `--enable-gpl` 構成では全体がGPLになります）。
- そのため配布ZIPには次を必ず含めます:
  - ffmpeg同梱物の `LICENSE.txt` 等（specが自動同梱。消さないこと）
  - `FFMPEG-BUILD-INFO.txt`（取得元URL・SHA256。fetch時に自動生成）
  - 対応するソースへの案内: FFmpeg https://ffmpeg.org/download.html 、
    ビルドスクリプト https://github.com/BtbN/FFmpeg-Builds
    （GPLの「対応ソース」提供として、リリース時は取得ビルドを
    日付付きURLで固定し、その版のソース入手先を明記すること）
- FrameProtect本体はffmpegを**別プロセスとして実行**するだけで、
  ライブラリとしてリンクしていません。同梱ffmpegのGPLはffmpeg側に
  適用され、本体コードのライセンスを直ちに決めるものではありませんが、
  配布物全体としては上記のGPL表記・ソース案内を維持してください。
  （法務判断が必要な場合は専門家に確認を。nonfreeビルドは再配布不可
  なので使わないこと。）
- 同梱なしで配る場合は `vendor/ffmpeg/` を空にすれば、利用者PCの
  PATH上のffmpegを使います（要ffmpeg別途導入）。

### Windows版の追加ファイル

- `gui.py` — GUI（exeエントリ。`--cli` でCLI互換）
- `FrameProtect.spec` — PyInstaller設定（onedir、UPXなし）
- `build-windows.bat` — 手元Windows用ビルド
- `fetch_ffmpeg.py` — 同梱ffmpeg取得（`FFMPEG_URL` で固定可）
- `requirements.txt` / `requirements-build.txt` — 依存（numpy/Pillow、
  任意でtkinterdnd2、ビルド用PyInstaller）
- `../../.github/workflows/build-windows.yml` — Actions自動ビルド＋Releases添付
