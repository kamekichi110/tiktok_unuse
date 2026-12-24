package jp.ykr3.frameprotect

import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.Typeface
import com.google.zxing.BarcodeFormat
import com.google.zxing.qrcode.QRCodeWriter

/** 宣言カード生成（Python版 declaration_card と同じレイアウト方針）。 */
object DeclarationCard {

    fun create(w: Int, h: Int, creator: String, platform: String, qrUrl: String): Bitmap {
        val bmp = Bitmap.createBitmap(w, h, Bitmap.Config.ARGB_8888)
        val canvas = Canvas(bmp)
        canvas.drawColor(Color.rgb(18, 18, 24))
        val paint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
            color = Color.WHITE
            textAlign = Paint.Align.CENTER
            typeface = Typeface.DEFAULT_BOLD
        }
        val cx = w / 2f
        var y = h * 0.10f
        fun center(text: String, size: Float, dy: Float, color: Int = Color.WHITE) {
            paint.textSize = size; paint.color = color
            val fm = paint.fontMetrics
            canvas.drawText(text, cx, y - (fm.ascent + fm.descent) / 2f, paint)
            y += dy
        }
        center("この動画のデータは", maxOf(20f, w / 16f), h * 0.055f)
        center("AI学習に利用しないでください", maxOf(20f, w / 16f), h * 0.07f)
        center("Do not use this video", maxOf(16f, w / 22f), h * 0.04f, Color.rgb(200, 200, 210))
        center("for AI training.", maxOf(16f, w / 22f), h * 0.06f, Color.rgb(200, 200, 210))

        val qrPx = (minOf(w, h) * 0.62f).toInt()
        qrBitmap(qrUrl, qrPx)?.let { qr ->
            canvas.drawBitmap(qr, cx - qr.width / 2f, y, null)
            y += qr.height + h * 0.035f
            qr.recycle()
        }
        // URL文字列も必ず併記（QRが読めない環境・OCR用）
        var size = maxOf(14f, w / 26f)
        paint.typeface = Typeface.DEFAULT_BOLD
        while (size > 10f) {
            paint.textSize = size
            if (paint.measureText(qrUrl) <= w * 0.92f) break
            size -= 2f
        }
        center(qrUrl, size, h * 0.045f, Color.rgb(160, 200, 255))
        center(
            "Creator: $creator  /  $platform  /  ID: ${FrameProtectCore.idHex(creator, platform)}",
            maxOf(13f, w / 30f), h * 0.04f, Color.rgb(180, 180, 190)
        )
        return bmp
    }

    private fun qrBitmap(url: String, px: Int): Bitmap? = try {
        val matrix = QRCodeWriter().encode(url, BarcodeFormat.QR_CODE, px, px)
        val bmp = Bitmap.createBitmap(px, px, Bitmap.Config.ARGB_8888)
        val pixels = IntArray(px * px)
        for (yy in 0 until px) for (xx in 0 until px) {
            pixels[yy * px + xx] = if (matrix[xx, yy]) Color.BLACK else Color.WHITE
        }
        bmp.setPixels(pixels, 0, px, 0, 0, px, px)
        bmp
    } catch (e: Exception) {
        null
    }
}
