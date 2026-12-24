using System.Runtime.InteropServices;
using FrameProtect.Core;

namespace FrameProtect.Windows;

/// <summary>
/// エントリポイント。引数なし（または --gui）で WinForms GUI、
/// 引数ありで Python版 protect.py 互換の CLI として動く。
///
/// CLI:
///   FrameProtect.exe input.mp4 output.mp4 --creator 名前 [--platform tiktok]
///                    [--qr-url URL] [--strength weak|normal|strong]
///                    [--head-frames 3] [--tail-seconds 1.0] [--no-card]
///   FrameProtect.exe --decode frame.png --creator 名前 [--platform tiktok]
///   FrameProtect.exe --selftest
/// 出力仕様は共通仕様（720p短辺・拡大なし / 30・60fps / H.264 CRF18 + AAC 128kbps）。
/// </summary>
internal static class Program
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId);
    private const int AttachParentProcess = -1;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 0 || args[0] == "--gui")
        {
            ApplicationConfiguration.Initialize();
            Application.Run(new MainForm());
            return 0;
        }

        // WinExe でも親コンソールへ出力できるようにする
        if (OperatingSystem.IsWindows()) AttachConsole(AttachParentProcess);
        try
        {
            return RunCliAsync(args).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static async Task<int> RunCliAsync(string[] args)
    {
        var positional = new List<string>();
        string creator = "creator", platform = "tiktok";
        string qrUrl = FrameProtectCore.DefaultQrUrl, strength = "normal";
        int headFrames = 3;
        double tailSeconds = 1.0;
        bool noCard = false;
        string? decodePath = null;

        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            string Next() => i + 1 < args.Length
                ? args[++i]
                : throw new ArgumentException($"{a} には値が必要です");
            switch (a)
            {
                case "--cli": break; // Python版GUI互換の受け付け
                case "--selftest":
                    SelfTest.Run(Console.WriteLine);
                    return 0;
                case "--creator": creator = Next(); break;
                case "--platform": platform = Next(); break;
                case "--qr-url": qrUrl = Next(); break;
                case "--strength": strength = Next(); break;
                case "--head-frames": headFrames = int.Parse(Next()); break;
                case "--tail-seconds":
                    tailSeconds = double.Parse(Next(),
                        System.Globalization.CultureInfo.InvariantCulture);
                    break;
                case "--no-card": noCard = true; break;
                case "--decode": decodePath = Next(); break;
                case "--help" or "-h":
                    Console.WriteLine(
                        "usage: FrameProtect.exe input.mp4 output.mp4 --creator 名前 " +
                        "[--platform tiktok] [--qr-url URL] [--strength weak|normal|strong] " +
                        "[--head-frames 3] [--tail-seconds 1.0] [--no-card]\n" +
                        "       FrameProtect.exe --decode frame.png --creator 名前 [--platform tiktok]\n" +
                        "       FrameProtect.exe --selftest");
                    return 0;
                default:
                    if (a.StartsWith("--"))
                        throw new ArgumentException($"unknown option: {a}");
                    positional.Add(a);
                    break;
            }
        }

        if (!FrameProtectCore.Strengths.ContainsKey(strength))
            throw new ArgumentException($"--strength は weak|normal|strong: {strength}");

        int[] bits = FrameProtectCore.BitsOf(creator, platform);
        if (decodePath is not null)
        {
            var (rgb, w, h) = DeclarationCard.LoadRgb24(decodePath);
            var (dec, _) = FrameProtectCore.DecodeFrame(rgb, w, h);
            int match = dec.Zip(bits, (x, y) => x == y ? 1 : 0).Sum();
            Console.WriteLine($"decoded ID : {string.Concat(dec)}");
            Console.WriteLine($"expected   : {string.Concat(bits)}  " +
                $"(creator={creator} platform={platform} id={FrameProtectCore.IdHex(creator, platform)})");
            Console.WriteLine($"match      : {(double)match / FrameProtectCore.NBits * 100:F1}%  " +
                $"({match}/{FrameProtectCore.NBits} bits)");
            return 0;
        }

        if (positional.Count != 2)
            throw new ArgumentException("input と output が必要です（復号は --decode）");

        var opt = new ProtectOptions(
            Input: positional[0], Output: positional[1],
            Creator: creator, Platform: platform, QrUrl: qrUrl,
            Strength: strength, HeadFrames: headFrames,
            TailSeconds: tailSeconds, NoCard: noCard);

        var progress = new Progress<double>(p =>
            Console.Write($"\rprocessing... {p * 100:F0}%"));
        ProtectResult r = await FfmpegRunner.ProtectAsync(opt,
            (w, h) => DeclarationCard.CreateRgb24(w, h, creator, platform, qrUrl),
            progress);
        Console.WriteLine();
        Console.WriteLine($"done: {r.Frames} frames + head {r.HeadFrames}f + tail {r.TailFrames}f " +
            $"-> {opt.Output} ({r.OutWidth}x{r.OutHeight} {r.OutFps}fps H.264 CRF{OutputSpec.Crf} + AAC {OutputSpec.AudioBitrate})");
        Console.WriteLine($"canary ID: {r.IdHex} (creator={creator} platform={platform}) QR: {qrUrl}");
        return 0;
    }
}
