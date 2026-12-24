using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using FrameProtect.Core;
using QRCoder;

namespace FrameProtect.Windows;

/// <summary>
/// 宣言カード生成。Python版 declaration_card() と同じレイアウト:
/// 冒頭3フレーム＋最後1秒に表示する日英宣言＋QRコード＋URL文字列＋作成者/ID。
/// </summary>
public static class DeclarationCard
{
    public static byte[] CreateRgb24(int width, int height,
        string creator, string platform, string qrUrl)
    {
        using var bmp = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.FromArgb(18, 18, 24));
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            float cx = width / 2f;
            float y = height * 0.10f;

            void Center(string text, float size, float dy, Color color)
            {
                using var font = MakeFont(size);
                using var brush = new SolidBrush(color);
                var sf = new StringFormat
                {
                    Alignment = StringAlignment.Center,
                    LineAlignment = StringAlignment.Center,
                };
                g.DrawString(text, font, brush, cx, y, sf);
                y += dy;
            }

            Center("この動画のデータは", Math.Max(20, width / 16f),
                height * 0.055f, Color.White);
            Center("AI学習に利用しないでください", Math.Max(20, width / 16f),
                height * 0.07f, Color.White);
            Center("Do not use this video", Math.Max(16, width / 22f),
                height * 0.04f, Color.FromArgb(200, 200, 210));
            Center("for AI training.", Math.Max(16, width / 22f),
                height * 0.06f, Color.FromArgb(200, 200, 210));

            using Bitmap? qr = QrBitmap(qrUrl, (int)(Math.Min(width, height) * 0.62));
            if (qr is not null)
            {
                g.DrawImage(qr, cx - qr.Width / 2f, y - qr.Height / 2f);
                y += qr.Height + height * 0.035f;
            }

            // URL文字列も必ず併記（QRが読めない環境・OCR用）。幅に収まるまで縮小。
            float urlSize = Math.Max(14, width / 26f);
            while (urlSize > 10)
            {
                using var f = MakeFont(urlSize);
                if (g.MeasureString(qrUrl, f).Width <= width * 0.92f) break;
                urlSize -= 2;
            }
            Center(qrUrl, urlSize, height * 0.045f, Color.FromArgb(160, 200, 255));
            Center($"Creator: {creator}  /  {platform}  /  ID: {FrameProtectCore.IdHex(creator, platform)}",
                Math.Max(13, width / 30f), height * 0.04f, Color.FromArgb(180, 180, 190));
        }
        return ToRgb24(bmp);
    }

    private static Font MakeFont(float size)
    {
        // 日本語フォント優先。無ければ既定のサンセリフにフォールバック。
        foreach (string name in new[] { "Yu Gothic UI", "Meiryo UI", "Yu Gothic", "Meiryo" })
        {
            try
            {
                var font = new Font(name, size, FontStyle.Bold, GraphicsUnit.Pixel);
                if (font.Name == name) return font;
                font.Dispose();
            }
            catch { /* 次の候補へ */ }
        }
        return new Font(FontFamily.GenericSansSerif, size, FontStyle.Bold, GraphicsUnit.Pixel);
    }

    private static Bitmap? QrBitmap(string url, int targetPx)
    {
        try
        {
            using var gen = new QRCodeGenerator();
            using QRCodeData data = gen.CreateQrCode(url, QRCodeGenerator.ECCLevel.M);
            using var code = new QRCode(data);
            int modules = data.ModuleMatrix.Count;
            int scale = Math.Max(1, targetPx / modules);
            // drawQuietZones: true で4モジュール分の余白付き（segno版と同じ）
            return code.GetGraphic(scale, Color.Black, Color.White, drawQuietZones: true);
        }
        catch
        {
            return null; // QR生成失敗時はURL文字列のみで続行（Python版と同じ）
        }
    }

    public static byte[] ToRgb24(Bitmap bmp)
    {
        int w = bmp.Width, h = bmp.Height;
        var rgb = new byte[w * h * 3];
        BitmapData data = bmp.LockBits(
            new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            // Format24bppRgb はメモリ上 BGR 順。RGB へ入れ替える。
            unsafe
            {
                byte* src = (byte*)data.Scan0;
                for (int y = 0; y < h; y++)
                {
                    byte* row = src + y * data.Stride;
                    int dstRow = y * w * 3;
                    for (int x = 0; x < w; x++)
                    {
                        int si = x * 3, di = dstRow + x * 3;
                        rgb[di] = row[si + 2];
                        rgb[di + 1] = row[si + 1];
                        rgb[di + 2] = row[si];
                    }
                }
            }
        }
        finally
        {
            bmp.UnlockBits(data);
        }
        return rgb;
    }

    /// <summary>画像ファイル（PNG等）から RGB24 と寸法を読む（--decode 用）。</summary>
    public static (byte[] Rgb, int Width, int Height) LoadRgb24(string path)
    {
        using var src = new Bitmap(path);
        using var bmp = new Bitmap(src.Width, src.Height, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(bmp))
            g.DrawImage(src, 0, 0, src.Width, src.Height);
        return (ToRgb24(bmp), bmp.Width, bmp.Height);
    }
}
