namespace FrameProtect.Core;

/// <summary>
/// --selftest 用の自己検証。期待値は Python (numpy 1.26.4) で生成した値で、
/// SeedSequence / PCG64 / permutation / ID / 埋め込み→復号 / 出力仕様を照合する。
/// 失敗があれば例外を投げ、CLI は非0で終了する（CIスモークテスト用）。
/// </summary>
public static class SelfTest
{
    public static void Run(Action<string> log)
    {
        // SeedSequence(7).pool / generate_state(8)
        uint[] pool = NumpyPermutation.SeedPool(7);
        Expect(pool.SequenceEqual(new uint[] { 1898436647, 3671616036, 1028708257, 1005235980 }),
            "SeedSequence pool", log);
        uint[] state = NumpyPermutation.GenerateState(pool, 8);
        Expect(state.SequenceEqual(new uint[]
            { 2083679832, 3939563265, 4185785210, 142198000,
              1732601695, 1648004171, 1614310572, 3007594413 }),
            "SeedSequence generate_state", log);

        // PCG64 random_raw 先頭5個
        var rng = new NumpyPermutation.Pcg64(7);
        ulong[] raw = Enumerable.Range(0, 5).Select(_ => rng.Next64()).ToArray();
        Expect(raw.SequenceEqual(new ulong[]
            { 11530976094092348043UL, 16550673365885938325UL, 14308875409591826786UL,
              4154339397315733314UL, 5537090637313560901UL }),
            "PCG64 random_raw", log);

        // default_rng(7).permutation(20)
        int[] perm20 = NumpyPermutation.Permutation(20);
        Expect(perm20.SequenceEqual(new[]
            { 3, 8, 12, 13, 14, 16, 10, 15, 1, 6, 0, 7, 4, 18, 5, 19, 17, 2, 9, 11 }),
            "permutation(20)", log);

        // 大きい n でも先頭が一致すること（720x1280 のスロット数 2304 相当）
        int[] perm2304 = NumpyPermutation.Permutation(2304);
        Expect(perm2304.Take(8).SequenceEqual(ExpectedPerm2304Head),
            "permutation(2304) head", log);

        // ID: sha256("creator|tiktok") 先頭32bit
        Expect(FrameProtectCore.IdHex("creator", "tiktok") == ExpectedIdHex,
            $"id_hex creator|tiktok = {FrameProtectCore.IdHex("creator", "tiktok")}", log);

        // 出力仕様
        Expect(OutputSpec.OutputSize(1920, 1080) == (1280, 720), "1920x1080 -> 1280x720", log);
        Expect(OutputSpec.OutputSize(1080, 1920) == (720, 1280), "1080x1920 -> 720x1280", log);
        Expect(OutputSpec.OutputSize(640, 360) == (640, 360), "640x360 は拡大しない", log);
        Expect(OutputSpec.OutputSize(3840, 2160) == (1280, 720), "3840x2160 -> 1280x720", log);
        Expect(OutputSpec.OutputFps(24) == 30 && OutputSpec.OutputFps(30) == 30
            && OutputSpec.OutputFps(59.94) == 60 && OutputSpec.OutputFps(120) == 60,
            "fps 30/60 変換", log);

        // 合成フレーム 720x1280 へ埋め込み→復号で32bit一致
        const int w = 720, h = 1280;
        byte[] frame = SyntheticFrame(w, h);
        int[] bits = FrameProtectCore.BitsOf("creator", "tiktok");
        FrameProtectCore.EmbedFrame(frame, w, h, bits, "normal");
        var (dec, _) = FrameProtectCore.DecodeFrame(frame, w, h);
        int match = dec.Zip(bits, (a, b) => a == b ? 1 : 0).Sum();
        Expect(match == FrameProtectCore.NBits,
            $"embed/decode 720x1280 match {match}/{FrameProtectCore.NBits}", log);

        log("selftest: all passed");
    }

    // numpy default_rng(7).permutation(2304)[:8]
    private static readonly int[] ExpectedPerm2304Head =
        { 1976, 1650, 188, 612, 1230, 1594, 1009, 2117 };

    // sha256("creator|tiktok")[:4] の hex
    private const string ExpectedIdHex = "12484166";

    private static byte[] SyntheticFrame(int w, int h)
    {
        var rgb = new byte[w * h * 3];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 3;
                rgb[i] = (byte)(x * 255 / Math.Max(1, w - 1));
                rgb[i + 1] = (byte)(y * 255 / Math.Max(1, h - 1));
                rgb[i + 2] = (byte)((x + y) * 255 / Math.Max(1, w + h - 2));
            }
        return rgb;
    }

    private static void Expect(bool ok, string name, Action<string> log)
    {
        log($"selftest: {(ok ? "ok" : "FAIL")} {name}");
        if (!ok) throw new InvalidOperationException($"selftest failed: {name}");
    }
}
