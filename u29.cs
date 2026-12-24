using FrameProtect.Core;

namespace FrameProtect.Windows;

/// <summary>
/// WinForms GUI（コードのみ、デザイナ不使用）。
/// ファイル選択 / ドラッグ＆ドロップ、作成者名・投稿先・強度・QR URL、
/// 進捗表示、キャンセル、復号確認。
/// </summary>
public sealed class MainForm : Form
{
    private readonly TextBox _input = new();
    private readonly TextBox _output = new();
    private readonly TextBox _creator = new() { Text = "creator" };
    private readonly ComboBox _platform = new()
    {
        DropDownStyle = ComboBoxStyle.DropDown,
        Text = "tiktok",
    };
    private readonly ComboBox _strength = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
    };
    private readonly TextBox _qrUrl = new() { Text = FrameProtectCore.DefaultQrUrl };
    private readonly CheckBox _noCard = new() { Text = "宣言カードを付けない" };
    private readonly Button _run = new() { Text = "処理開始" };
    private readonly Button _cancel = new() { Text = "キャンセル", Enabled = false };
    private readonly Button _decode = new() { Text = "フレーム画像から復号確認" };
    private readonly ProgressBar _progress = new()
    {
        Minimum = 0, Maximum = 1000, Style = ProgressBarStyle.Continuous,
    };
    private readonly TextBox _log = new()
    {
        Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
    };
    private CancellationTokenSource? _cts;

    public MainForm()
    {
        Text = "FrameProtect for Windows (.NET)";
        Width = 760;
        Height = 560;
        MinimumSize = new Size(640, 480);
        AllowDrop = true;
        _platform.Items.AddRange(new object[] { "tiktok", "youtube", "niconico", "x" });
        _strength.Items.AddRange(new object[] { "weak", "normal", "strong" });
        _strength.SelectedItem = "normal";

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            Padding = new Padding(10),
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));

        int row = 0;
        void AddRow(string label, Control control, Control? button = null)
        {
            layout.Controls.Add(new Label
            {
                Text = label, Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
            }, 0, row);
            control.Dock = DockStyle.Fill;
            layout.Controls.Add(control, 1, row);
            if (button is not null)
            {
                button.Dock = DockStyle.Fill;
                layout.Controls.Add(button, 2, row);
            }
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            row++;
        }

        AddRow("入力動画", _input, MakeButton("選択...", ChooseInput));
        AddRow("出力動画", _output, MakeButton("選択...", ChooseOutput));
        AddRow("作成者名", _creator);
        AddRow("投稿先", _platform);
        AddRow("強度", _strength);
        AddRow("QR URL", _qrUrl);
        AddRow("", _noCard);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill };
        buttons.Controls.AddRange(new Control[] { _run, _cancel, _decode });
        layout.Controls.Add(buttons, 1, row);
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        row++;

        _progress.Dock = DockStyle.Fill;
        layout.Controls.Add(_progress, 0, row);
        layout.SetColumnSpan(_progress, 3);
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        row++;

        _log.Dock = DockStyle.Fill;
        layout.Controls.Add(_log, 0, row);
        layout.SetColumnSpan(_log, 3);
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        Controls.Add(layout);

        _run.Click += async (_, _) => await RunAsync();
        _cancel.Click += (_, _) => _cts?.Cancel();
        _decode.Click += (_, _) => DecodeImage();

        DragEnter += (_, e) =>
        {
            if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
                e.Effect = DragDropEffects.Copy;
        };
        DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
                SetInput(files[0]);
        };

        Log("動画ファイルをドラッグ＆ドロップするか、入力動画を選択してください。");
        Log("出力仕様: 720p短辺（拡大なし）/ 30・60fps / H.264 CRF18 + AAC 128kbps");
        Log("これはAI学習を技術的に止めるものではありません（宣言＋来歴証明の多層防御）。");
    }

    private static Button MakeButton(string text, Action onClick)
    {
        var b = new Button { Text = text };
        b.Click += (_, _) => onClick();
        return b;
    }

    private void Log(string message)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => Log(message));
            return;
        }
        _log.AppendText(message + Environment.NewLine);
    }

    private void SetInput(string path)
    {
        _input.Text = path;
        string dir = Path.GetDirectoryName(path) ?? "";
        string name = Path.GetFileNameWithoutExtension(path);
        _output.Text = Path.Combine(dir, name + "_protected.mp4");
    }

    private void ChooseInput()
    {
        using var dlg = new OpenFileDialog
        {
            Filter = "動画ファイル|*.mp4;*.mov;*.mkv;*.webm;*.avi;*.m4v|すべてのファイル|*.*",
        };
        if (dlg.ShowDialog(this) == DialogResult.OK) SetInput(dlg.FileName);
    }

    private void ChooseOutput()
    {
        using var dlg = new SaveFileDialog
        {
            Filter = "MP4|*.mp4",
            FileName = Path.GetFileName(_output.Text),
        };
        if (dlg.ShowDialog(this) == DialogResult.OK) _output.Text = dlg.FileName;
    }

    private async Task RunAsync()
    {
        if (string.IsNullOrWhiteSpace(_input.Text) || !File.Exists(_input.Text))
        {
            MessageBox.Show(this, "入力動画を選択してください。", "FrameProtect");
            return;
        }
        if (string.IsNullOrWhiteSpace(_output.Text))
        {
            MessageBox.Show(this, "出力動画を指定してください。", "FrameProtect");
            return;
        }
        if (Path.GetFullPath(_input.Text) == Path.GetFullPath(_output.Text))
        {
            MessageBox.Show(this, "入力と出力が同じファイルです。元ファイルは上書きしません。",
                "FrameProtect");
            return;
        }

        string creator = _creator.Text.Trim();
        string platform = _platform.Text.Trim();
        string qrUrl = _qrUrl.Text.Trim();
        string strength = _strength.SelectedItem?.ToString() ?? "normal";
        var opt = new ProtectOptions(
            Input: _input.Text, Output: _output.Text,
            Creator: creator, Platform: platform, QrUrl: qrUrl,
            Strength: strength, NoCard: _noCard.Checked);

        _cts = new CancellationTokenSource();
        _run.Enabled = false;
        _cancel.Enabled = true;
        _progress.Value = 0;
        var started = DateTime.Now;
        try
        {
            ProbeInfo info = await FfmpegRunner.ProbeAsync(opt.Input, _cts.Token);
            var (dispW, dispH) = info.DisplaySize;
            var (outW, outH) = OutputSpec.OutputSize(dispW, dispH);
            Log($"入力: {dispW}x{dispH} {info.Fps:F2}fps {info.Duration:F1}s " +
                $"→ 出力: {outW}x{outH} {OutputSpec.OutputFps(info.Fps)}fps");

            var progress = new Progress<double>(p =>
                _progress.Value = Math.Clamp((int)(p * 1000), 0, 1000));
            ProtectResult r = await Task.Run(() => FfmpegRunner.ProtectAsync(opt,
                (w, h) => DeclarationCard.CreateRgb24(w, h, creator, platform, qrUrl),
                progress, _cts.Token), _cts.Token);
            Log($"done: {r.Frames} frames + head {r.HeadFrames}f + tail {r.TailFrames}f " +
                $"-> {opt.Output} ({r.OutWidth}x{r.OutHeight} {r.OutFps}fps)");
            Log($"canary ID: {r.IdHex} (creator={creator} platform={platform}) " +
                $"経過 {(DateTime.Now - started).TotalSeconds:F1}s");
        }
        catch (OperationCanceledException)
        {
            Log("キャンセルしました。");
        }
        catch (Exception ex)
        {
            Log($"error: {ex.Message}");
            MessageBox.Show(this, ex.Message, "FrameProtect", MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        finally
        {
            _run.Enabled = true;
            _cancel.Enabled = false;
            _cts.Dispose();
            _cts = null;
        }
    }

    private void DecodeImage()
    {
        using var dlg = new OpenFileDialog
        {
            Filter = "画像ファイル|*.png;*.jpg;*.jpeg;*.bmp|すべてのファイル|*.*",
            Title = "復号するフレーム画像を選択",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            string creator = _creator.Text.Trim();
            string platform = _platform.Text.Trim();
            var (rgb, w, h) = DeclarationCard.LoadRgb24(dlg.FileName);
            var (dec, _) = FrameProtectCore.DecodeFrame(rgb, w, h);
            int[] bits = FrameProtectCore.BitsOf(creator, platform);
            int match = dec.Zip(bits, (a, b) => a == b ? 1 : 0).Sum();
            Log($"decoded ID : {string.Concat(dec)}");
            Log($"expected   : {string.Concat(bits)} " +
                $"(creator={creator} platform={platform} id={FrameProtectCore.IdHex(creator, platform)})");
            Log($"match      : {(double)match / FrameProtectCore.NBits * 100:F1}% " +
                $"({match}/{FrameProtectCore.NBits} bits)");
        }
        catch (Exception ex)
        {
            Log($"error: {ex.Message}");
        }
    }
}
