namespace DenoBattery;

static class IconPreview
{
    private const int Size = TrayGlyph.Size;

    // A Win32 RT_ICON bitmap has bottom-up BGRA rows followed by a 1-bit AND mask.
    public static byte[] IconBitmap(uint[] pixels)
    {
        using var bytes = new MemoryStream();
        using var writer = new BinaryWriter(bytes);
        writer.Write(40);
        writer.Write(Size);
        writer.Write(Size * 2);
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write(new byte[24]);

        for (int row = Size - 1; row >= 0; row--)
        for (int column = 0; column < Size; column++)
            writer.Write(pixels[row * Size + column]);

        for (int row = Size - 1; row >= 0; row--)
        {
            for (int group = 0; group < Size; group += 8)
            {
                byte mask = 0;
                for (int bit = 0; bit < 8; bit++)
                    if (pixels[row * Size + group + bit] == 0)
                        mask |= (byte)(0x80 >> bit);
                writer.Write(mask);
            }
            writer.Write((ushort)0); // Each mask row is padded to 32 bits.
        }
        return bytes.ToArray();
    }

    public static void Save(string path)
    {
        const int width = 514;
        const int height = 128;
        const int scale = 4;
        int?[] examples = [59, 45, 100, 0, null];
        const uint dark = 0x192840;
        const uint light = 0xEAF0F7;
        var canvas = new uint[width * height];
        Array.Fill(canvas, dark, 0, width * height / 2);
        Array.Fill(canvas, light, width * height / 2, width * height / 2);
        for (int theme = 0; theme < 2; theme++)
        {
            int top = theme * height / 2;
            for (int index = 0; index < examples.Length; index++)
            {
                uint[] pixels = TrayGlyph.Draw(true, examples[index], theme == 1);
                Paint(pixels, 18 + index * 23, top + 24, 1);
                Paint(pixels, 145 + index * 74, top, scale);
            }
        }

        using var file = File.Create(path);
        using var writer = new BinaryWriter(file);
        writer.Write(System.Text.Encoding.ASCII.GetBytes($"P6\n{width} {height}\n255\n"));
        foreach (uint pixel in canvas)
        {
            writer.Write((byte)(pixel >> 16));
            writer.Write((byte)(pixel >> 8));
            writer.Write((byte)pixel);
        }

        void Paint(uint[] pixels, int x, int y, int zoom)
        {
            for (int row = 0; row < Size; row++)
            for (int column = 0; column < Size; column++)
            {
                uint pixel = pixels[row * Size + column];
                if (pixel == 0)
                    continue;
                for (int dy = 0; dy < zoom; dy++)
                for (int dx = 0; dx < zoom; dx++)
                {
                    int index = (y + row * zoom + dy) * width + x + column * zoom + dx;
                    canvas[index] = Blend(pixel, canvas[index]);
                }
            }
        }
    }

    private static uint Blend(uint foreground, uint background)
    {
        uint alpha = foreground >> 24;
        uint result = 0;
        for (int shift = 0; shift < 24; shift += 8)
        {
            uint front = (foreground >> shift) & 255;
            uint back = (background >> shift) & 255;
            result |= ((front * alpha + back * (255 - alpha) + 127) / 255) << shift;
        }
        return result;
    }
}
