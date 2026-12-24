# FrameProtect Android版

JDK（Kotlin / Android SDK）実装。Native FFmpegは使わず、
`MediaExtractor` / `MediaCodec` / `MediaMuxer` の標準APIのみで構成する
（AndroidX不使用、外部依存はQR生成のZXing coreのみ）。

## 出力仕様（全プラットフォーム共通）

- 解像度: **720p（短辺720）**。1080p等は短辺720へ縮小（アスペクト維持、偶数寸法）。
  **720pより小さい動画は拡大せず元の解像度のまま**（例: 480x854 → 480x854、縦720x1280）。
- fps: **30 / 60 のみ**（入力fps>30なら60、それ以外30）。フレーム複製/間引きで変換。
- 映像: H.264 (AVC) VBR。音声: **AAC-LC 128kbps固定**（音声なし入力でも無音AACを付ける）。
- 宣言カード: 冒頭3フレーム + 最後1秒（Canvas描画、QRはZXing、URL文字列併記）。
  QR既定: https://kamekichi110.github.io/tiktok_unuse/tiktok_unuse.html
- ウォーターマーク: 差分ブロック平均32bit ID（Python版/Web版と互換）。
  ビット割当は `app/src/main/assets/perm-tables.txt`
  （numpy `default_rng(7).permutation(N)%32` 事前計算、Web版 `perm-tables.js` と同一）。
  テーブル外のスロット数では決定的シャッフルにフォールバックし互換性が失われるが、
  720p固定出力の通常解像度はテーブル内にある。互換でない場合は画面に警告表示。
- 音声は冒頭カード分（3フレーム）遅延し、末尾1秒は無音。

## 構成

```
android/
  settings.gradle.kts / build.gradle.kts   (AGP 8.5.2 / Kotlin 2.0.20)
  app/
    build.gradle.kts                       (minSdk 28 / compileSdk・targetSdk 34)
    src/main/
      AndroidManifest.xml
      assets/perm-tables.txt
      java/jp/ykr3/frameprotect/
        MainActivity.kt       UI（動画選択・作成者名・投稿先・強度・進捗・保存）
        Transcoder.kt         MediaCodecトランスコード本体
        FrameProtectCore.kt   ウォーターマーク中核（移植）
        DeclarationCard.kt    宣言カード生成（Canvas + ZXing QR）
    src/test/.../CoreTest.kt  埋め込み/復号・出力寸法のユニットテスト
```

## ビルド手順

JDK 17 と Android SDK（platform 34 / build-tools 34）が要る。

```bash
cd android
# Gradle Wrapperが無い場合は手元のGradle 8.7で:
gradle :app:assembleDebug
# APK: app/build/outputs/apk/debug/app-debug.apk
gradle :app:testDebugUnitTest   # ユニットテスト
```

Android Studioで `android/` を開いてもよい。署名はデバッグ鍵（サイドロード用）。
リリース配布時は正式な署名鍵で `assembleRelease` すること。

## 制限

- コーデック依存: 入力は端末のMediaCodecデコーダが対応する形式のみ
  （H.264/H.265/VP9等は端末次第）。出力H.264エンコーダの品質・上限解像度も端末依存。
- フレーム処理はYUV→RGB→YUVをCPUで行うため、長尺・高fps動画は時間がかかる。
  音声PCMはメモリ上に全量保持するため、長尺ではメモリ使用量に注意（数分程度を想定）。
- 回転メタデータは焼き込む。HDR・10bit入力は8bit SDRへ落ちる。
- 音声は最大48kHz・2chへ変換（線形補間）。5.1ch等はステレオ化。
- メタデータ（title/comment/ai_training）はMediaMuxerに付与APIが無いため未付与。
  宣言はカード（QR+URL）とウォーターマーク、投稿文テンプレートで担保する。
- 可変フレームレート入力はPTS基準で30/60fpsへ整形する。
