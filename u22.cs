using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace FrameProtect.Core;

public sealed record ProtectOptions(
    string Input,
    string Output,
    string Creator = "creator",
    string Platform = "tiktok",
    string QrUrl = FrameProtectCore.DefaultQrUrl,
    string Strength = "normal",
    int HeadFrames = 3,
    double TailSeconds = 1.0,
    bool NoCard = false);

public sealed record ProbeInfo(
    int Width, int Height, double Fps, double Duration, bool HasAudio, int Rotation)
{
    /// <summary>回転メタデータ適用後の寸法（ffmpeg は既定で autorotate する）。</summary>
    public (int Width, int Height) DisplaySize =>
        Rotation is 90 or 270 or -90 or -270 ? (Height, Width) : (Width, Height);
}

public sealed record ProtectResult(
    long Frames, int HeadFrames, int TailFrames,
    int OutWidth, int OutHeight, int OutFps, string IdHex);

/// <summary>
/// ffmpeg / ffprobe を外部プロセスとして呼び出す処理本体。
/// デコード（720p縮小・fps変換込み）→ RGB24 フレームへ埋め込み →
/// エンコード（H.264 CRF18 + AAC 128kbps）までをパイプでつなぐ。
/// 宣言カード画像の生成は呼び出し側（GUI/CLI）からデリゲートで受ける
/// （System.Drawing 依存をコアから切り離すため）。
/// </summary>
public static class FfmpegRunner
{
    /// <summary>
    /// ffmpeg/ffprobe の解決。優先順は Python版 _tool() と同じ:
    /// 環境変数 FRAMEPROTECT_FFMPEG_DIR → exe隣の ffmpeg/ → vendor/ffmpeg/
    /// → _internal/ffmpeg/ → PATH。
    /// </summary>
    public static string ToolPath(string name)
    {
        string exe = OperatingSystem.IsWindows() ? name + ".exe" : name;
        var dirs = new List<string>();
        string? env = Environment.GetEnvironmentVariable("FRAMEPROTECT_FFMPEG_DIR");
        if (!string.IsNullOrEmpty(env)) dirs.Add(env);
        string baseDir = AppContext.BaseDirectory;
        dirs.Add(Path.Combine(baseDir, "ffmpeg"));
        dirs.Add(Path.Combine(baseDir, "vendor", "ffmpeg"));
        dirs.Add(Path.Combine(baseDir, "_internal", "ffmpeg"));
        foreach (string d in dirs)
        {
            string p = Path.Combine(d, exe);
            if (File.Exists(p)) return p;
        }
        return name;
    }

    public static async Task<ProbeInfo> ProbeAsync(string src, CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo(ToolPath("ffprobe"))
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (string a in new[]
        {
            "-v", "error",
            "-show_entries", "stream=codec_type,width,height,r_frame_rate,avg_frame_rate",
            "-show_entries", "stream_tags=rotate",
            "-show_entries", "stream_side_data=rotation",
            "-show_entries", "format=duration",
            "-of", "default=noprint_wrappers=1",
            src,
        }) psi.ArgumentList.Add(a);

        using var proc = Process.Start(psi)
            ?? throw new InvalidOperationException("ffprobe を起動できませんでした");
        string outText = await proc.StandardOutput.ReadToEndAsync(ct);
        string errText = await proc.StandardError.ReadToEndAsync(ct);
        await proc.WaitForExitAsync(ct);
        if (proc.ExitCode != 0)
            throw new InvalidOperationException(
                $"ffprobe が失敗しました (rc={proc.ExitCode}): {Tail(errText)}");

        int width = 0, height = 0, rotation = 0;
        double fps = 0, duration = 0;
        bool hasAudio = false, seenVideo = false;
        foreach (string line in outText.Split('\n'))
        {
            string[] kv = line.Trim().Split('=', 2);
            if (kv.Length != 2) continue;
            string k = kv[0], v = kv[1];
            switch (k)
            {
                case "codec_type" when v == "audio": hasAudio = true; break;
                case "codec_type" when v == "video": seenVideo = true; break;
                case "width" when width == 0: int.TryParse(v, out width); break;
                case "height" when height == 0: int.TryParse(v, out height); break;
                case "r_frame_rate" when fps == 0: fps = ParseRate(v); break;
                case "avg_frame_rate" when fps == 0: fps = ParseRate(v); break;
                case "duration":
                    double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out duration);
                    break;
                case "TAG:rotate":
                    int.TryParse(v, out rotation);
                    break;
                case "rotation":
                    // side_data の rotation は表示回転と符号が逆（ffmpeg仕様）
                    if (int.TryParse(v, out int r)) rotation = -r;
                    break;
            }
        }
        if (!seenVideo || width <= 0 || height <= 0)
            throw new InvalidOperationException("映像ストリームが見つかりませんでした");
        if (fps <= 0) fps = 30;
        rotation = ((rotation % 360) + 360) % 360;
        return new ProbeInfo(width, height, fps, duration, hasAudio, rotation);
    }

    private static double ParseRate(string v)
    {
        string[] parts = v.Split('/');
        if (parts.Length == 2
            && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double n)
            && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double d)
            && d != 0)
            return n / d;
        return 0;
    }

    /// <summary>
    /// 処理本体。cardFactory は (出力幅, 出力高) → RGB24 宣言カードを返す。
    /// progress は 0.0〜1.0（推定総フレーム数に対する処理済み割合）。
    /// </summary>
    public static async Task<ProtectResult> ProtectAsync(
        ProtectOptions opt,
        Func<int, int, byte[]>? cardFactory,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        ProbeInfo info = await ProbeAsync(opt.Input, ct);
        var (dispW, dispH) = info.DisplaySize;
        var (outW, outH) = OutputSpec.OutputSize(dispW, dispH);
        int outFps = OutputSpec.OutputFps(info.Fps);
        int head = opt.NoCard ? 0 : opt.HeadFrames;
        int tail = opt.NoCard ? 0 : (int)Math.Round(outFps * opt.TailSeconds);
        double totalSeconds = info.Duration + (double)(head + tail) / outFps;
        long estFrames = Math.Max(1, (long)Math.Round(info.Duration * outFps));

        int[] bits = FrameProtectCore.BitsOf(opt.Creator, opt.Platform);
        string idHex = FrameProtectCore.IdHex(opt.Creator, opt.Platform);
        string decl = "Do not use this video for AI training. / AI学習利用禁止 " +
                      $"Creator: {opt.Creator} Platform: {opt.Platform} ID: {idHex} {opt.QrUrl}";

        byte[]? card = null;
        if (!opt.NoCard)
        {
            if (cardFactory is null)
                throw new ArgumentNullException(nameof(cardFactory),
                    "宣言カード生成デリゲートが必要です（--no-card の場合を除く）");
            card = cardFactory(outW, outH);
            FrameProtectCore.EmbedFrame(card, outW, outH, bits, opt.Strength);
        }

        // デコード: autorotate（既定）→ 720p縮小（拡大なし）→ fps変換 → RGB24
        string vf = $"scale={outW}:{outH}:flags=lanczos,fps={outFps},setsar=1";
        using var dec = StartTool(ToolPath("ffmpeg"), new[]
        {
            "-v", "error", "-i", opt.Input,
            "-map", "0:v:0", "-vf", vf,
            "-f", "rawvideo", "-pix_fmt", "rgb24", "-",
        }, stdin: false);
        Task<string> decErr = dec.StandardError.ReadToEndAsync();

        var encArgs = new List<string>
        {
            "-y", "-v", "error",
            "-f", "rawvideo", "-pix_fmt", "rgb24",
            "-s", $"{outW}x{outH}", "-r", outFps.ToString(CultureInfo.InvariantCulture),
            "-i", "-", "-i", opt.Input,
            "-map", "0:v",
        };
        if (info.HasAudio)
        {
            int delayMs = (int)(head * 1000.0 / outFps);
            encArgs.AddRange(new[]
            {
                "-map", "1:a:0", "-af", $"adelay={delayMs}:all=1,apad",
            });
        }
        encArgs.AddRange(new[]
        {
            "-c:v", "libx264", "-crf", OutputSpec.Crf.ToString(CultureInfo.InvariantCulture),
            "-pix_fmt", "yuv420p",
            "-c:a", "aac", "-b:a", OutputSpec.AudioBitrate,
            "-metadata", $"title={decl}",
            "-metadata", $"comment={decl}",
            "-metadata", $"description={decl}",
            "-metadata", "ai_training=prohibited",
            "-movflags", "+use_metadata_tags",
            "-t", totalSeconds.ToString("F3", CultureInfo.InvariantCulture),
            opt.Output,
        });
        using var enc = StartTool(ToolPath("ffmpeg"), encArgs, stdin: true);
        Task<string> encErr = enc.StandardError.ReadToEndAsync();

        long frames = 0;
        try
        {
            Stream encIn = enc.StandardInput.BaseStream;
            Stream decOut = dec.StandardOutput.BaseStream;
            if (card is not null)
                for (int i = 0; i < head; i++)
                    await encIn.WriteAsync(card, ct);

            int frameBytes = outW * outH * 3;
            byte[] buf = new byte[frameBytes];
            while (true)
            {
                int read = await ReadExactAsync(decOut, buf, ct);
                if (read < frameBytes) break;
                FrameProtectCore.EmbedFrame(buf, outW, outH, bits, opt.Strength);
                await encIn.WriteAsync(buf, ct);
                frames++;
                progress?.Report(Math.Min(1.0, (double)frames / estFrames));
            }
            if (card is not null)
                for (int i = 0; i < tail; i++)
                    await encIn.WriteAsync(card, ct);
            encIn.Close();
        }
        catch
        {
            TryKill(dec);
            TryKill(enc);
            throw;
        }

        await enc.WaitForExitAsync(ct);
        await dec.WaitForExitAsync(ct);
        string encErrText = await encErr;
        _ = await decErr;
        if (enc.ExitCode != 0)
            throw new InvalidOperationException(
                $"ffmpeg encode failed (rc={enc.ExitCode}): {Tail(encErrText)}");
        progress?.Report(1.0);
        return new ProtectResult(frames, head, tail, outW, outH, outFps, idHex);
    }

    private static Process StartTool(string tool, IEnumerable<string> args, bool stdin)
    {
        var psi = new ProcessStartInfo(tool)
        {
            RedirectStandardInput = stdin,
            RedirectStandardOutput = !stdin,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (string a in args) psi.ArgumentList.Add(a);
        return Process.Start(psi)
            ?? throw new InvalidOperationException($"{tool} を起動できませんでした");
    }

    private static async Task<int> ReadExactAsync(Stream s, byte[] buf, CancellationToken ct)
    {
        int total = 0;
        while (total < buf.Length)
        {
            int n = await s.ReadAsync(buf.AsMemory(total), ct);
            if (n == 0) break;
            total += n;
        }
        return total;
    }

    private static void TryKill(Process p)
    {
        try { if (!p.HasExited) p.Kill(entireProcessTree: true); }
        catch { /* 終了済み等は無視 */ }
    }

    private static string Tail(string s) =>
        s.Length <= 500 ? s.Trim() : s[^500..].Trim();
}
