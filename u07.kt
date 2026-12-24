package jp.ykr3.frameprotect

import android.app.Activity
import android.content.Intent
import android.net.Uri
import android.os.Bundle
import android.view.ViewGroup
import android.widget.ArrayAdapter
import android.widget.Button
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.ProgressBar
import android.widget.ScrollView
import android.widget.Spinner
import android.widget.TextView
import java.io.File
import kotlin.concurrent.thread

/**
 * FrameProtect Android版 UI（標準APIのみ、AndroidX不使用）。
 * 動画選択 -> 作成者名/投稿先/強度 -> 処理 -> MP4保存。
 * 出力仕様: 720p（短辺720、720未満は原寸）/ 30・60fps / H.264 + AAC 128kbps。
 */
class MainActivity : Activity() {

    private var inputUri: Uri? = null
    private var transcoder: Transcoder? = null
    private var pendingOutput: File? = null

    private lateinit var status: TextView
    private lateinit var progress: ProgressBar
    private lateinit var creatorInput: EditText
    private lateinit var platformInput: EditText
    private lateinit var strengthSpinner: Spinner
    private lateinit var startButton: Button
    private lateinit var cancelButton: Button

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val pad = (16 * resources.displayMetrics.density).toInt()
        val root = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(pad, pad, pad, pad)
        }
        fun label(text: String) = TextView(this).apply { this.text = text }
        fun field(hint: String, value: String) = EditText(this).apply {
            this.hint = hint; setText(value)
            layoutParams = LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
        }

        root.addView(TextView(this).apply {
            text = "FrameProtect"
            textSize = 24f
        })
        root.addView(label("宣言カード＋不可視ウォーターマークを付けて再エンコードします。\n" +
            "出力: 720p（短辺720・720未満は原寸）/ 30・60fps / H.264 + AAC 128kbps"))
        root.addView(Button(this).apply {
            text = "動画を選択"
            setOnClickListener {
                startActivityForResult(
                    Intent(Intent.ACTION_OPEN_DOCUMENT).apply {
                        addCategory(Intent.CATEGORY_OPENABLE)
                        type = "video/*"
                    }, REQ_PICK)
            }
        })
        root.addView(label("作成者名"))
        creatorInput = field("作成者名", "creator"); root.addView(creatorInput)
        root.addView(label("投稿先（カナリアID用）"))
        platformInput = field("tiktok など", "tiktok"); root.addView(platformInput)
        root.addView(label("強度"))
        strengthSpinner = Spinner(this).apply {
            adapter = ArrayAdapter(
                this@MainActivity, android.R.layout.simple_spinner_dropdown_item,
                listOf("弱い (weak)", "標準 (normal)", "強い (strong)"))
            setSelection(1)
        }
        root.addView(strengthSpinner)
        startButton = Button(this).apply {
            text = "処理開始"
            setOnClickListener { startProcessing() }
        }
        root.addView(startButton)
        cancelButton = Button(this).apply {
            text = "キャンセル"
            isEnabled = false
            setOnClickListener { transcoder?.cancelled = true }
        }
        root.addView(cancelButton)
        progress = ProgressBar(this, null, android.R.attr.progressBarStyleHorizontal).apply {
            max = 1000
        }
        root.addView(progress)
        status = label("動画を選択してください")
        root.addView(status)
        setContentView(ScrollView(this).apply { addView(root) })
    }

    private fun startProcessing() {
        val input = inputUri
        if (input == null) {
            status.text = "先に動画を選択してください"
            return
        }
        val creator = creatorInput.text.toString().ifBlank { "creator" }
        val platform = platformInput.text.toString().ifBlank { "tiktok" }
        val strength = when (strengthSpinner.selectedItemPosition) {
            0 -> FrameProtectCore.Strength.WEAK
            2 -> FrameProtectCore.Strength.STRONG
            else -> FrameProtectCore.Strength.NORMAL
        }
        startButton.isEnabled = false
        cancelButton.isEnabled = true
        status.text = "処理中…"
        thread {
            try {
                val tables = FrameProtectCore.PermTables.parse(
                    assets.open("perm-tables.txt").bufferedReader().readText())
                val outFile = File(cacheDir, "frameprotect_out.mp4")
                val tc = Transcoder(this, tables)
                transcoder = tc
                val result = tc.transcode(
                    input, outFile,
                    Transcoder.Options(creator, platform, strength)
                ) { p, phase ->
                    runOnUiThread {
                        progress.progress = (p * 1000).toInt()
                        status.text = "$phase ${(p * 100).toInt()}%"
                    }
                }
                pendingOutput = outFile
                runOnUiThread {
                    status.text = "完了: ${result.outWidth}x${result.outHeight} / ${result.outFps}fps" +
                        " / ID ${result.canaryId}" +
                        if (result.compat) "" else "（注意: この解像度は互換テーブル外）"
                    startActivityForResult(
                        Intent(Intent.ACTION_CREATE_DOCUMENT).apply {
                            addCategory(Intent.CATEGORY_OPENABLE)
                            type = "video/mp4"
                            putExtra(Intent.EXTRA_TITLE, "frameprotect_${result.canaryId}.mp4")
                        }, REQ_SAVE)
                }
            } catch (e: Exception) {
                runOnUiThread { status.text = "エラー: ${e.message}" }
            } finally {
                runOnUiThread {
                    startButton.isEnabled = true
                    cancelButton.isEnabled = false
                }
            }
        }
    }

    @Deprecated("標準APIのみで構成するためActivity Result APIは使わない")
    override fun onActivityResult(requestCode: Int, resultCode: Int, data: Intent?) {
        super.onActivityResult(requestCode, resultCode, data)
        if (resultCode != RESULT_OK) return
        when (requestCode) {
            REQ_PICK -> {
                inputUri = data?.data
                inputUri?.let {
                    runCatching {
                        contentResolver.takePersistableUriPermission(
                            it, Intent.FLAG_GRANT_READ_URI_PERMISSION)
                    }
                    status.text = "選択済み: $it"
                }
            }
            REQ_SAVE -> {
                val dest = data?.data; val src = pendingOutput
                if (dest != null && src != null) {
                    thread {
                        try {
                            contentResolver.openOutputStream(dest)?.use { out ->
                                src.inputStream().use { it.copyTo(out) }
                            }
                            runOnUiThread { status.text = "保存しました" }
                        } catch (e: Exception) {
                            runOnUiThread { status.text = "保存エラー: ${e.message}" }
                        }
                    }
                }
            }
        }
    }

    companion object {
        private const val REQ_PICK = 1
        private const val REQ_SAVE = 2
    }
}
