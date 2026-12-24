# tiktok_unuse

TikTok規約変更（2027-01-14発効、第4.8条でAI学習含む取消不能ライセンス）への対策一式。

- 宣言ページ: https://kamekichi110.github.io/tiktok_unuse/tiktok_unuse.html （ルートのHTML/TXT/JSON、GitHub Pages配信）
- アプリ: `app/frameprotect/`（不可視ウォーターマーク＋宣言カード付与ツール）
- ガイド: `docs/creator-rescue-guide.md`（活動者向け緊急ガイド）

バージョン履歴は CHANGELOG.md を参照。

## ソフトウェア / プラグイン

| 対応先 | 形式 | 状態 |
|---|---|---|
| Windows | exe（PyInstaller） | 設計済み・未実装（優先度1） |
| Web | ブラウザ内ReEncoder（ffmpeg.wasm、アップロードなし） | 設計済み・未実装（優先度2） |
| Android | Native FFmpeg / MediaCodec | 設計済み・未実装 |
| YMM4 | 出力系プラグイン（出力時に宣言カード＋ウォーターマーク自動付与） | API調査から |
| Python | `app/frameprotect/protect.py` | **v0.2.0 利用可** |

リリースは GitHub Releases で配布し、バージョンは CHANGELOG.md とタグ（vX.Y.Z）で管理します。

## 使い方（Python版）

```bash
python3 app/frameprotect/protect.py input.mp4 output.mp4 作成者名
# オプション: --platform tiktok（投稿先ごとにカナリアID変更）
#             --qr-url URL（宣言カードのQR飛び先、既定はGitHub Pagesの宣言ページ）
```

詳しくは `app/frameprotect/README.md` を参照。学習を技術的に止めるものではなく、
宣言・来歴証明・選別フィルターへの訴求を組み合わせた多層防御です。
