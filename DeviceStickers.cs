using SkiaSharp;

namespace DenoBattery;

// A 32 px cell leaves space for the paper edge and shadow inside a 34 px row.
// Rasterize at 4x so the wheel, key gaps and cushions survive at native size.
static class DeviceStickers
{
    const int Side = 32, Scale = 4;
    const uint Outline = 0xFF655387, Paper = 0xFFFFFFFF;
    // At most two immutable images per device kind.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<(DeviceKind Kind, bool Low), SKImage> images = new();

    public static void Draw(SKCanvas canvas, DeviceKind kind, int x, int y, bool low, bool christmas = false)
    {
        var image = images.GetOrAdd((kind, low), static key => Render(key.Kind, key.Low));
        using var paint = new SKPaint { FilterQuality = SKFilterQuality.Medium };
        // Swap the violet and green channels on the original stickers. Neutrals stay white.
        using var tint = christmas && !low ? SKColorFilter.CreateColorMatrix([
            0, 1, 0, 0, 0,
            0, 0, 1, 0, 0,
            .4f, 0, .6f, 0, 0,
            0, 0, 0, 1, 0]) : null;
        if (tint != null) paint.ColorFilter = tint;
        canvas.DrawImage(image, SKRect.Create(x - Side / 2, y - Side / 2, Side, Side), paint);
    }

    static SKImage Render(DeviceKind kind, bool low)
    {
        using var surface = SKSurface.Create(new SKImageInfo(Side * Scale, Side * Scale,
            SKColorType.Bgra8888, SKAlphaType.Premul));
        var c = surface.Canvas;
        c.Clear(SKColors.Transparent);
        c.Scale(Scale);
        c.RotateDegrees(kind switch { DeviceKind.Mouse => -13, DeviceKind.Keyboard => 6, _ => -7 }, 16, 16);
        using var p = new SKPaint { IsAntialias = true, StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round };
        uint accent = low ? 0xFFE06554 : 0xFF9073E1;
        switch (kind)
        {
            case DeviceKind.Mouse:
                Mouse(c, p, accent);
                break;
            case DeviceKind.Keyboard:
                c.Scale(.94f, .94f, 16, 16);
                Keyboard(c, p, accent);
                break;
            case DeviceKind.Gamepad:
                Gamepad(c, p, accent);
                break;
            case DeviceKind.SharedReceiver:
                using (var body=SKPath.ParseSvgPathData("M9 6 Q9 5 10 5 H22 Q23 5 23 6 V14 H26 V23 Q26 27 22 27 H10 Q6 27 6 23 V14 H9 Z"))
                {
                    Cutout(c,p,body);
                    Shade(c,p,body,0xffe9e5ff,0xffc1b4e9);
                    Detail(c,p,"M12 8 H14 V11 H12 Z M18 8 H20 V11 H18 Z",Outline);
                    Detail(c,p,"M7 15 H25 V23 Q25 26 22 26 H10 Q7 26 7 23 Z",accent);
                    Detail(c,p,"M13 20 H19",Paper,2);
                }
                break;
            case DeviceKind.Earbuds:
                Headphones(c, p, accent);
                break;
        }
        return surface.Snapshot();
    }

    static void Cutout(SKCanvas c, SKPaint p, SKPath shape)
    {
        p.Style = SKPaintStyle.StrokeAndFill;
        p.StrokeWidth = 4;
        using var shadow = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, .85f);
        p.MaskFilter = shadow;
        p.Color = new SKColor(0x78533F76);
        c.Save();
        c.Translate(.15f, .9f);
        c.DrawPath(shape, p);
        c.Restore();
        p.MaskFilter = null;
        p.Color = SKColors.White;
        c.DrawPath(shape, p);
        p.StrokeWidth = 1.35f;
        p.Color = new SKColor(Outline);
        c.DrawPath(shape, p);
        p.Style = SKPaintStyle.Fill;
    }

    static void Shade(SKCanvas c, SKPaint p, SKPath path, uint light, uint dark)
    {
        var r = path.Bounds;
        using var gradient = SKShader.CreateLinearGradient(new SKPoint(r.MidX - r.Width * .25f, r.Top),
            new SKPoint(r.MidX + r.Width * .25f, r.Bottom), [new SKColor(light), new SKColor(dark)],
            null, SKShaderTileMode.Clamp);
        p.Shader = gradient;
        c.DrawPath(path, p);
        p.Shader = null;
    }

    static void Detail(SKCanvas c, SKPaint p, string data, uint color, float stroke = 0)
    {
        using var path = SKPath.ParseSvgPathData(data);
        p.Color = new SKColor(color);
        p.Style = stroke > 0 ? SKPaintStyle.Stroke : SKPaintStyle.Fill;
        p.StrokeWidth = stroke;
        c.DrawPath(path, p);
        p.Style = SKPaintStyle.Fill;
    }

    static void Gamepad(SKCanvas c, SKPaint p, uint accent)
    {
        using var body = SKPath.ParseSvgPathData("M6 12 Q7 7 12 8 Q16 9 20 8 Q25 7 26 12 L28 21 C28.5 26 25 27 22 23 L19 20 H13 L10 23 C7 27 3.5 26 4 21 Z");
        Cutout(c, p, body);
        Shade(c, p, body, 0xFFE7DFFF, accent);
        Detail(c, p, "M7 14 Q7 8 12 9 Q16 10 20 9 Q25 8 25 14 Q25 18 21 18 H11 Q7 18 7 14", Paper);
        Detail(c, p, "M9 13.6 H14 M11.5 11.1 V16.1", Outline, 1.9f);
        p.Color = new SKColor(accent);
        c.DrawCircle(19.3f, 14.7f, 1.45f, p);
        c.DrawCircle(22.3f, 12.1f, 1.45f, p);
    }

    static void Mouse(SKCanvas c, SKPaint p, uint accent)
    {
        using var body = SKPath.ParseSvgPathData("M15 4 C21 4 24 8 24.6 15 C25.4 22 22.8 27.5 16 27.5 C9.4 27.5 6.9 23.2 7.4 16 C7.8 9.2 9.6 4 15 4Z");
        Cutout(c, p, body);
        Shade(c, p, body, 0xFFDCD0FC, accent);
        using var shell = SKPath.ParseSvgPathData("M15 4 C20 4 22.3 8.8 22.3 15.5 C22.3 21.9 20 25 14.9 25 C9.9 25 7.2 21.8 7.5 16 C7.8 9 10 4 15 4Z");
        Shade(c, p, shell, 0xFFFFFDF1, 0xFFE2D8F6);
        Detail(c, p, "M9.1 14 Q9.8 6 14.5 5.3 M16.7 5.6 Q19.2 6.4 20.2 9.5", Paper, 1.1f);
        Detail(c, p, "M15 4.3 L14.8 14.8 M7.9 14.4 Q14.9 16.6 22.1 14.4", 0xFF8875A9, .85f);
        p.Color = new SKColor(Outline);
        c.DrawRoundRect(12.9f, 6.4f, 3.9f, 6.8f, 1.95f, 1.95f, p);
        p.Color = new SKColor(accent);
        c.DrawRoundRect(13.6f, 6.9f, 2.5f, 5.1f, 1.25f, 1.25f, p);
        Detail(c, p, "M14.4 8 L14.4 9.4", 0xFFEFE8FF, .7f);
        Detail(c, p, "M16.2 16.9 L12.6 20.7 L14.8 20.7 L13.9 23.2 L17.8 19.1 L15.5 19.1Z", 0xFFE5994B);
    }

    static void Keyboard(SKCanvas c, SKPaint p, uint accent)
    {
        using var shell = SKPath.ParseSvgPathData("M7 8 H25 Q27 8 27.4 10 L28.6 20 Q28.9 23.6 25.8 23.6 H6.2 Q3.1 23.6 3.4 20 L4.6 10 Q5 8 7 8Z");
        Cutout(c, p, shell);
        Shade(c, p, shell, 0xFFC7B6FF, 0xFF7159AE);
        using var plate = SKPath.ParseSvgPathData("M7 8 H25 Q27 8 27.4 10 L28.4 18.6 Q28.6 21.2 25.9 21.2 H6.1 Q3.4 21.2 3.6 18.6 L4.6 10 Q5 8 7 8Z");
        Shade(c, p, plate, 0xFFB9A4F3, accent);
        void Key(float x, float y, float width, uint color)
        {
            p.Color = new SKColor(0xFF655195);
            c.DrawRoundRect(x, y + .65f, width, 2.6f, .65f, .65f, p);
            p.Color = new SKColor(color);
            c.DrawRoundRect(x, y, width, 2.55f, .65f, .65f, p);
        }
        for (int col = 0; col < 6; col++)
        {
            Key(6.1f + 3.4f * col, 9.6f, 2.65f, col == 0 ? 0xFFFFAA80 : 0xFFFFF8DF);
            Key(5.7f + 3.52f * col, 13.2f, 2.8f, col == 5 ? 0xFF94E3D0 : Paper);
        }
        Key(5.25f, 16.9f, 3, 0xFFFFF1D2);
        Key(9.1f, 16.9f, 10, 0xFFFFFAEC);
        Key(20, 16.9f, 2.9f, 0xFFFFC58E);
        Key(23.8f, 16.9f, 3, Paper);
        Detail(c, p, "M6.4 22 L15.5 22", 0xFFBEA4FE, .7f);
    }

    static void Headphones(SKCanvas c, SKPaint p, uint accent)
    {
        using var body = SKPath.ParseSvgPathData("M5.2 17 C3.8 8.1 9.1 4.5 16 4.5 C22.9 4.5 28.2 8.1 26.8 17 C29 21 27.1 25.6 23.5 26.3 L21.1 26.9 Q18 27.7 18.6 23.3 L20.1 16 Q20.5 14 23.2 14.6 C23.2 6.2 8.8 6.2 8.8 14.6 Q11.5 14 11.9 16 L13.4 23.3 Q14 27.7 10.9 26.9 L8.5 26.3 C4.9 25.6 3 21 5.2 17Z");
        Cutout(c, p, body);
        Shade(c, p, body, 0xFFE2D3FF, accent);
        Detail(c, p, "M6.4 14 C6.2 3.1 25.1 2.6 25.6 14", 0xFFFFF8FF, 1.05f);
        for (int side = 0; side < 2; side++)
        {
            c.Save();
            if (side == 1) { c.Translate(32, 0); c.Scale(-1, 1); }
            c.RotateDegrees(-12, 9, 20);
            p.Color = new SKColor(0xFF584675);
            c.DrawRoundRect(8.25f, 14.7f, 4, 12.3f, 2, 2, p);
            p.Color = new SKColor(0xFFAE90E1);
            c.DrawRoundRect(9.15f, 15.3f, 2.3f, 10.4f, 1.15f, 1.15f, p);
            p.Color = new SKColor(0xFFFFCD92);
            c.DrawRoundRect(6.3f, 13.2f, 2.3f, 3.8f, 1, 1, p);
            p.Color = new SKColor(0xFF7357AC);
            c.DrawRoundRect(4.65f, 15.5f, 4.8f, 10.2f, 2.4f, 2.4f, p);
            p.Color = new SKColor(0xFFD9C7FF);
            c.DrawRoundRect(4.8f, 15.7f, 3.85f, 8.2f, 1.9f, 1.9f, p);
            Detail(c, p, "M6.2 17.3 L6.2 20", Paper, .92f);
            c.Restore();
        }
    }
}
