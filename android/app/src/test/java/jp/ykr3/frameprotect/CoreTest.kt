package jp.ykr3.frameprotect

import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

class CoreTest {
    @Test
    fun embedDecodeRoundTrip720x1280() {
        val tablesFile = File("src/main/assets/perm-tables.txt")
        val tables = FrameProtectCore.PermTables.parse(
            if (tablesFile.exists()) tablesFile.readText()
            else File("app/src/main/assets/perm-tables.txt").readText())
        val w = 720; val h = 1280
        val pixels = IntArray(w * h) { i ->
            val x = i % w; val y = i / w
            val v = 90 + (x * 60 / w) + (y * 40 / h)
            (0xFF shl 24) or (v shl 16) or (v shl 8) or v
        }
        val bits = FrameProtectCore.bitsOf("creator", "tiktok")
        val compat = FrameProtectCore.embedFrame(
            pixels, w, h, bits, FrameProtectCore.Strength.NORMAL, tables)
        assertTrue("720x1280は互換テーブル内のはず", compat)
        val (decoded, _) = FrameProtectCore.decodeFrame(pixels, w, h, tables)
        assertArrayEquals(bits, decoded)
    }

    @Test
    fun outputSize() {
        assertEquals(720 to 1280, Transcoder.outputSize(1080, 1920))
        assertEquals(1280 to 720, Transcoder.outputSize(1920, 1080))
        assertEquals(480 to 854, Transcoder.outputSize(480, 854)) // 拡大しない
        assertEquals(720 to 720, Transcoder.outputSize(1080, 1080))
    }
}
