# FrameProtect for Windows（.NET / C#版）

TikTok等の規約変更（投稿動画がAI学習を含む取消不能ライセンスの対象になる等）への
対策として、動画に「AI学習禁止の宣言」と「来歴証明」を多層で付けるツールの
Windows版です。.NET 8 / C# / WinForms で実装し、単一exeで配布できます。

**これはAI学習を技術的に止めるものではありません。**
宣言カード・説明文による意思表示、再エンコード後も残る不可視ウォーターマーク
（カナリアID）による来歴証明、メタデータによる記録、の多層防御です。
限界の詳細は `../app/frameprotect/README.md` を読んでください。

## 出力仕様（全プラットフォーム共通）

| 項目 | 仕様 |
|---|---|
| 解像度 | 短辺720px（720p）、アスペクト維持。**720pより小さい動画は拡大せず元の解像度のまま**、1080p等は720pへ縮小（例: 1920x1080→1280x720、1080x1920→720x1280、640x360→640x360）。yuv420pのため両辺偶数に丸める |
| fps | 30 / 60 のみ。入力fps > 30 なら60、それ以外は30 |
| 映像 | H.264（libx264、CRF18、yuv420p） |
| 音声 | AAC 128kbps 固定 |
| 宣言カード | 冒頭3フレーム＋最後1秒（日英併記＋QRコード＋URL文字列） |
| ウォーターマーク | 全フレームに32bitカナリアID（投稿先ごとに変更可） |
| メタデータ | title/comment/description/ai_training=prohibited（`+use_metadata_tags`） |

回転メタデータ付き動画（スマホ撮影等）は表示向きに合わせて処理します。

## 使い方（GUI）

`FrameProtect.exe` を起動し、動画ファイルをドラッグ＆ドロップするか
「入力動画」を選択してください。作成者名・投稿先・強度・QR URLを設定して
「処理開始」。出力は既定で `元ファイル名_protected.mp4`（元ファイルは上書きしません）。
「フレーム画像から復号確認」で、動画から抜いた1フレームのID照合もできます。

## 使い方（CLI）

Python版 `protect.py` と同じオプションです。

```bat
FrameProtect.exe input.mp4 output.mp4 --creator あなたの名前 --platform tiktok
FrameProtect.exe input.mp4 out_yt.mp4 --creator あなたの名前 --platform youtube
FrameProtect.exe input.mp4 output.mp4 --creator 名前 --qr-url https://example.com/no-ai.html
FrameProtect.exe input.mp4 output.mp4 --creator 名前 --strength strong
FrameProtect.exe --decode frame.png --creator 名前 --platform tiktok
FrameProtect.exe --selftest
```

`--head-frames` / `--tail-seconds` / `--no-card` も使えます。

## 必要環境

- **self-contained版**: .NETランタイム導入不要（同梱）。ffmpegは同梱版があればそれを、
  なければPATH上のffmpegを使います。
- **framework-dependent版**: [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)
  が必要です。サイズは小さい代わりに、未導入PCでは起動時に案内が出ます。
- ffmpeg / ffprobe: 同梱されていない配布物では別途導入してPATHを通すか、
  exe隣の `ffmpeg\` フォルダに置いてください。
  環境変数 `FRAMEPROTECT_FFMPEG_DIR` でも指定できます。
  解決順: 環境変数 → exe隣 `ffmpeg\` → `vendor\ffmpeg\` → `_internal\ffmpeg\` → PATH。
- 署名なしのため初回起動時にSmartScreen警告が出る場合があります
  （「詳細情報」→「実行」で起動可）。コード署名は将来課題。

## ビルド方法

前提: [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

```bat
rem self-contained（配布用・推奨）と framework-dependent の両方に対応
build-windows-dotnet.bat self-contained
build-windows-dotnet.bat framework-dependent
```

または直接:

```bat
cd FrameProtect.Windows
dotnet publish -c Release -p:PublishProfile=self-contained
dotnet publish -c Release -p:PublishProfile=framework-dependent
```

成果物は `FrameProtect.Windows\bin\Release\net8.0-windows\publish\<profile>\FrameProtect.exe`
（単一exe。ffmpeg同梱時は `ffmpeg\` フォルダが隣に付きます）。

### GitHub Actions（自動ビルド）

`.github/workflows/build-windows-dotnet.yml`（リポジトリルート）:

- 手動実行（workflow_dispatch）→ self-contained / framework-dependent 両方のZIPが
  Artifacts に出ます（動作確認用）
- タグ `vX.Y.Z` をpush → 自動ビルドして **GitHub Releases にZIP添付**
- スモークテスト付き（`--selftest` → テスト動画生成 → CLI処理 → フレーム復号）

## ffmpeg同梱とライセンス

- 同梱する場合は BtbN/FFmpeg-Builds の Windows x64 **GPLビルド**の
  `ffmpeg.exe` / `ffprobe.exe` を `FrameProtect.Windows\vendor\ffmpeg\` に置くと、
  publish時に出力の `ffmpeg\` へコピーされます（Actionsワークフローは自動取得）。
- 本ツールはH.264エンコードにlibx264を使うためLGPLビルドでは足りません。
  libx264等のGPLライブラリを含むffmpegバイナリは **GPL（v3）として配布**されます。
- そのため配布ZIPには次を必ず含めてください:
  - ffmpeg同梱物の `LICENSE.txt` 等（消さないこと）
  - `FFMPEG-BUILD-INFO.txt`（取得元URL・SHA256。Actionsでは自動生成）
  - 対応するソースへの案内: FFmpeg https://ffmpeg.org/download.html 、
    ビルドスクリプト https://github.com/BtbN/FFmpeg-Builds
    （リリース時は取得ビルドを日付付きURLで固定し、その版のソース入手先を明記）
- FrameProtect本体はffmpegを**別プロセスとして実行**するだけでリンクしていません。
  同梱ffmpegのGPLはffmpeg側に適用され、本体コードのライセンスを直ちに決めるものでは
  ありませんが、配布物全体としては上記のGPL表記・ソース案内を維持してください。
  （nonfreeビルドは再配布不可なので使わないこと。法務判断が必要な場合は専門家に確認を。）
- QRコード生成には QRCoder（MIT）を使っています。

## Python版との互換性

- カナリアID生成（sha256先頭32bit）、ブロック平均差への埋め込み/復号、
  強度パラメータは Python版 `frameprotect_core.py` と同仕様です。
- ビット割当の `numpy.random.default_rng(7).permutation(n)` は、
  SeedSequence + PCG64 + shuffle のbounded乱数までC#で再現しました
  （`Core/NumpyPermutation.cs`）。Web版の事前計算テーブル方式と違い、
  **任意の解像度でPython版と復号互換**です。
- 検証済み（開発環境Linux、.NET SDK 8.0.428でコンパイル＋コア実測）:
  - NumPy照合: pool / generate_state / random_raw /
    permutation(n)（n=2,3,4,5,17,100,999,2304,4608,10368,18432,50000）全一致
  - C#で埋め込んだ動画をPython版 `--decode` で復号: 32/32bit一致
  - Python版で埋め込んだ動画をC#で復号: 32/32bit一致
  - 出力仕様: 1920x1080/30fps→1280x720/30、1080x1920/60fps→720x1280/60、
    640x360/24fps→640x360/30（拡大なし）、1280x720/120fps→1280x720/60、
    いずれもH.264 + AAC、メタデータ（ai_training含む）保持を確認
- 未確認: Windows実機でのGUI操作・単一exe起動・SmartScreenの出方・
  同梱ffmpegの実パス解決・宣言カードの見た目（フォント差）。
  Actions成果物またはWindows実機での確認が必要です。

## 構成

```
windows/
├─ README.md
├─ build-windows-dotnet.bat
└─ FrameProtect.Windows/
   ├─ FrameProtect.Windows.csproj   (.NET 8 / WinForms / 単一exe publish)
   ├─ Program.cs                    (GUI/CLIエントリ、Python版互換CLI)
   ├─ MainForm.cs                   (GUI: D&D、設定、進捗、キャンセル、復号確認)
   ├─ DeclarationCard.cs            (宣言カード描画 + QR)
   ├─ Core/
   │  ├─ FrameProtectCore.cs        (ID生成・埋め込み・復号)
   │  ├─ NumpyPermutation.cs        (NumPy default_rng(7).permutation 再現)
   │  ├─ OutputSpec.cs              (720p短辺・拡大なし / 30・60fps / CRF18 / AAC128k)
   │  ├─ FfmpegRunner.cs            (ffprobe/ffmpeg 外部プロセス連携)
   │  └─ SelfTest.cs                (--selftest の照合値)
   └─ Properties/PublishProfiles/
      ├─ self-contained.pubxml
      └─ framework-dependent.pubxml
```
