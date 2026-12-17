namespace DenoBattery;

static class TrayGlyph
{
    public const int Size = 16;
    private const int MissingLevel = 101;

    // Each entry is a 16×16 coverage mask rendered from a proportional system font.
    // Keep the masks platform-independent so the preview uses the same glyphs as Windows.
    private static readonly byte[] Coverage = LoadCoverage();

    public static uint[] Draw(bool hasDevice, int? percent, bool light)
    {
        var pixels = new uint[Size * Size];
        uint foreground = light ? 0x15191FU : 0xFFFFFFU;
        if (!hasDevice)
        {
            string[] bolt = ["00001000", "00011000", "00110000", "01111100",
                "00011000", "00110000", "00100000"];
            for (int y = 0; y < bolt.Length; y++)
            for (int x = 0; x < bolt[y].Length; x++)
                if (bolt[y][x] == '1')
                    pixels[(y + 4) * Size + x + 4] = 0xFF000000U | foreground;
            return pixels;
        }

        int label = percent is >= 0 and <= 100 ? percent.Value : MissingLevel;
        int start = label * pixels.Length;
        for (int i = 0; i < pixels.Length; i++)
        {
            uint alpha = Coverage[start + i];
            if (alpha != 0)
                pixels[i] = alpha << 24 | foreground;
        }
        return pixels;
    }

    private static byte[] LoadCoverage()
    {
        using var data = typeof(TrayGlyph).Assembly.GetManifestResourceStream("DenoBattery.TrayDigits")!;
        byte[] coverage = new byte[(MissingLevel + 1) * Size * Size];
        data.ReadExactly(coverage);
        return coverage;
    }
}
