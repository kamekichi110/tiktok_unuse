# FrameProtect Web（試作）

動画をアップロードせず、ブラウザ内だけで処理するReEncoder試作。
不可視ウォーターマーク（カナリアID）＋宣言カード（冒頭3フレーム＋最後1秒、QR＋URL併記）を付与します。
2つの版があります。

| 版 | ファイル | 出力 | 追加ダウンロード | 備考 |
|---|---|---|---|---|
| Canvas版 | `index.html` | WebM | なし（QRライブラリのみ） | 実時間再生方式。軽い |
| ffmpeg.wasm版 | `ffmpeg.html` + `ffmpeg-app.js` | **MP4**（H.264+AAC、メタデータ付き） | 初回コア約31MB | シングルスレッド。遅いがTikTok等へ直接投稿しやすい |

## 使い方（Canvas版）
1. `index.html` をブラウザで開く（GitHub Pages配信でも、ローカルファイルでも可）
2. 動画ファイル・作成者名・投稿先・強度・QR URLを指定して「処理開始」
3. 実時間再生方式のため、動画の長さ＋約1.1秒かかります。処理中はタブを前面に置いてください
4. 完了後にWebMをダウンロード

## 使い方（ffmpeg.wasm版）
1. `ffmpeg.html` をブラウザで開く（https推奨。`crypto.subtle` がセキュアコンテキスト必須のため）
2. 動画ファイル・作成者名・投稿先・強度・QR URLを指定して「処理開始」
3. 初回のみffmpeg.wasmコア約31MBをCDN（jsDelivr）からダウンロードします。動画自体は外部送信されません
4. 進捗バーとフェーズ表示を見ながら待つ。キャンセルも可能（次回はコア再読込）
5. 完了後にMP4をダウンロード

処理の流れ: フレーム抽出（rgb24 raw）→ `frameprotect.js` でウォーターマーク埋め込み →
libx264（CRF18）再エンコード、をチャンク単位（raw最大約48MB/チャンク）で繰り返し、
最後にconcat結合＋元音声を冒頭カード分遅延して合成＋メタデータ
（title/comment/description/ai_training=prohibited）付与。
宣言カードは冒頭3フレーム＋最後1秒で、カード自体にもウォーターマークが入ります。

### バージョン固定とWorker制約
- `@ffmpeg/ffmpeg@0.12.10` / `@ffmpeg/util@0.12.1` / `@ffmpeg/core@0.12.6`（シングルスレッド）
  をjsDelivrから読み込み、コアは `toBlobURL` で同一オリジン化します。
- シングルスレッド版はSharedArrayBuffer / COOP / COEP が不要なため、
  GitHub Pagesでも、Safariでも動作する構成です（マルチスレッド版は不可）。
- ただし `@ffmpeg/ffmpeg` はWeb Workerを生成するため、公式ドキュメントでは
  CDNからの直接importは不可とされています。本実装はWorkerチャンク
  （`814.ffmpeg.js`、0.12.10固有のファイル名）をblob化する回避策＋
  失敗時のフォールバック＋60秒タイムアウトを入れていますが、
  **実ブラウザでの読込成否は未確認**です。
- 確実にする場合は、`ffmpeg.js` と `814.ffmpeg.js`（計約7KB）を
  このフォルダに同梱して同一オリジンから読み込んでください（コア約31MBはCDNのままで可）。
  バージョンを上げる場合はWorkerチャンク名の変更確認が必須です。

### メモリ・速度の注意
- 入力動画・セグメント・出力がすべてブラウザメモリ（MEMFS）上に載ります。
  **短い動画推奨（目安3分以内）**。長尺・高解像度ではメモリ不足で失敗する場合があります。
- 特にiOS Safariはメモリ回収が厳しく、タブが落ちる可能性があります。
  その場合はCanvas版かPython版を使ってください。
- シングルスレッドのため再エンコードは遅めです（実時間より遅い場合あり）。

## 構成の検討結果
- **Canvas + MediaRecorder**（`captureStream`）: 追加ダウンロードなしで即動く。
  出力はWebM（VP9/VP8）。TikTok等へ直接投稿できない場合がある。
- **ffmpeg.wasmシングルスレッド**: MP4出力・音声合成・メタデータ付与が可能。
  約31MBダウンロードと低速・メモリ制限が代償。COOP/COEP不要なので
  GitHub Pages / Safari でも使える見込み（実ブラウザ未確認）。
- **ffmpeg.wasmマルチスレッド**: COOP/COEPヘッダが必要でGitHub Pagesでは設定不可のため不採用。
- **WebCodecs**: 高速だがブラウザ対応と実装量の面で試作段階では見送り。

## ウォーターマーク互換性
- 方式はPython版 `app/frameprotect/frameprotect_core.py` と同一
  （差分ブロック平均、32bit ID = sha256("作成者|投稿先") 先頭32bit）。
- ビット割当に使う numpy `default_rng(7).permutation(N)` はJSで再現が難しいため、
  よくある解像度のスロット数について `perm-tables.js` に事前計算テーブルを同梱
  （生成: `tools/gen_perm_tables.py`）。テーブル内解像度ではPython版と相互復号可能
  （720x1280で双方向32/32bit一致をNode+Pythonで検証済み）。
- テーブル外解像度では決定的シャッフルにフォールバックし、Web版同士では復号できるが
  Python版とは非互換（画面ログに警告表示）。解像度を追加したい場合は生成スクリプトに足す。
- 回転メタデータ付き動画はffmpegのautorotateに合わせて寸法を入れ替えて処理します
  （奇数寸法は偶数へ切り捨て）。VFR動画は平均fpsのCFRとして扱います。

## プライバシー / オフライン
- 動画データは外部送信されません（処理はすべてブラウザ内）。
- ただしQR生成ライブラリとffmpeg.wasmコアをCDN（jsDelivr）から読み込みます。
  QRが読み込めない場合はQRなしでURL文字列のみのカードになります。
  完全オフライン化する場合は各ライブラリ／コアの同梱が必要です。

## 対応ブラウザ / 制限
- Canvas版: Chrome / Edge / Firefox（MediaRecorder + captureStream 対応）。Safariは未検証・おそらく不可。
  音声は `captureStream` 対応時のみ合成、失敗時は無音出力。メタデータ付与なし。
- ffmpeg.wasm版: WASM対応ブラウザ全般（Safari含む想定）。**実ブラウザ確認は未実施**で、
  Node＋システムffmpegによるパイプライン検証（下記）まで。
- これはAI学習を技術的に止めるものではありません。

## 検証
- `node tools/test-ffmpeg-app.mjs`（要ffmpeg/ffprobe）:
  `ffmpeg-app.js` のprobe解析・チャンク計画・引数生成・RGB変換を使い、
  システムffmpegで実パイプライン（抽出→埋め込み→チャンクエンコード→concat→
  音声合成→メタデータ）を実行して検証します。
  2026-12-24実測: 720x1280/30fps/2秒+音声で13項目全通過
  （出力3.1秒、H.264+AAC、ai_trainingメタデータ保持、再エンコード後復号32/32bit）。
  ※MP4の未知メタデータ保持には `-movflags +use_metadata_tags` が必要
  （Python版は未対応のため ai_training が落ちる可能性あり）。
- 未確認: 実ブラウザでのwasm読込（CDN/Worker回避策）、Safari/iOS実機、
  長尺動画のメモリ挙動、回転・VFR動画の実ファイル。
