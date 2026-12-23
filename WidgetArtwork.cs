using System.Globalization;
using SkiaSharp;

namespace DenoBattery;

// The native layered window and the portable previews use the same premultiplied pixels.
static partial class WidgetArtwork
{
    public const int Width = 376;
    const int Top = 52, Divider = 160, RowHeight = 34, FirstRow = Divider + 23;
    const int NameX = 64, NameWidth = 110, BarX = 186, ValueX = 344;
    public const int PortraitSize = 160;
    const int PortraitX = 204, PortraitY = 4;
    const uint Ink = 0xFF242031, Text = 0xFF3B3846, Muted = 0xFF706B81;
    const uint Violet = 0xFF6E5DB8, Low = 0xFFBC493E, Track = 0xFFE8E5F0;
    public const int TwoRowHeight = Divider + 12 + RowHeight * 2 + 10 + 9;
    public static int HeightFor(WidgetState state) => HeightForRows(state.Rows.Length);
    internal static int HeightForRows(int rows) => TwoRowHeight + RowHeight * (rows - 2);

    internal readonly record struct NameTip(SKRect Bounds, string Text, bool Inline);

    static List<string> WrapName(SKPaint text, string name, float maxWidth)
    {
        var lines = new List<string>();
        string line = "";
        var elements = StringInfo.GetTextElementEnumerator(name);
        while (elements.MoveNext())
        {
            string next = elements.GetTextElement();
            if (text.MeasureText(line + next) > maxWidth)
            {
                int space = line.LastIndexOf(' ');
                int split = space > line.Length / 2 && text.MeasureText(line.Substring(space + 1) + next) <= maxWidth
                    ? space + 1 : line.Length;
                lines.Add(line.Substring(0, split).TrimEnd());
                line = line.Substring(split);
            }
            line += next;
        }
        lines.Add(line);
        return lines;
    }

    // Fit typical full model names into the row. Longer tips open above the list.
    internal static void DrawNameTip(SKCanvas canvas, NameTip tip)
    {
        using var text = Font(12, 500);
        const int left = NameX - 6, width = ValueX - 44 - left, maxWidth = width - 14;
        if (text.MeasureText(tip.Text) <= maxWidth * 12f / 11f)
            LimitWidth(text, tip.Text, maxWidth - 1);
        var lines = WrapName(text, tip.Text, maxWidth);
        float height = lines.Count * 16 + 10;
        float bottom = tip.Inline && lines.Count == 1 ? tip.Bounds.MidY + 13 : FirstRow - 14;
        float scale = Math.Min(1, (bottom - Top - 6) / height);
        canvas.Save();
        canvas.Translate(left, bottom - height * scale);
        canvas.Scale(scale);
        using var p = new SKPaint { IsAntialias = true, Color = new SKColor(0xFF373148) };
        canvas.DrawRoundRect(0, 0, width, height, 8, 8, p);
        for (int i = 0; i < lines.Count; i++)
            Label(canvas, text, lines[i], 7, 13 + 16 * i, 0xFFFFFFFF);
        canvas.Restore();
    }

    static void DrawStatusName(SKCanvas canvas, SKPaint names, string name, int y, float room, List<NameTip>? tips)
    {
        float width = names.MeasureText(name);
        if (width <= room)
        {
            Label(canvas, names, name, NameX, y, Text);
            return;
        }

        // Allow a modest adjustment for font metrics across Windows and the preview.
        using var compact = Font(12, 500);
        compact.TextSize = Math.Max(12, names.TextSize * room / width);
        float scale = room / compact.MeasureText(name);
        if (scale >= 0.9f)
        {
            compact.TextScaleX = Math.Min(1, scale);
            Label(canvas, compact, name, NameX, y, Text);
            return;
        }

        var lines = WrapName(compact, name, room);
        Label(canvas, compact, lines[0], NameX, y - 7, Text);
        Label(canvas, compact, lines[1], NameX, y + 7, Text);
        if (lines.Count > 2)
            tips?.Add(new NameTip(SKRect.Create(NameX, y - 14, room, 28), name, false));
    }

    public static SKBitmap Render(WidgetState state, bool demo, bool reading, int scale = 1,
        bool panelOnly = false, UiText ui = default, List<NameTip>? tips = null,
        WidgetSkin skin = WidgetSkin.Original)
    {
        bool christmas = skin == WidgetSkin.Christmas;
        int height = HeightFor(state);
        var image = new SKBitmap(Width * scale, height * scale, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var c = new SKCanvas(image);
        c.Clear(SKColors.Transparent);
        c.Scale(scale);
        using var p = new SKPaint { IsAntialias = true };
        var body = new SKRect(8, Top, Width - 8, height - 9);
        using var frame = new SKRoundRect(body, 20, 20);
        using (var shadow = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 3))
        {
            p.MaskFilter = shadow;
            p.Color = new SKColor(christmas ? 0x333F5B50u : 0x33503C8Cu);
            c.DrawRoundRect(new SKRect(9, Top + 3, Width - 9, body.Bottom + 3), 20, 20, p);
            p.MaskFilter = null;
        }

        c.Save();
        c.ClipRoundRect(frame, SKClipOperation.Intersect, true);
        using (var sky = SKShader.CreateLinearGradient(new SKPoint(60, Top), new SKPoint(110, body.Bottom),
                   [new SKColor(christmas ? 0xFFFFFAEF : 0xFFF9F7FC),
                    new SKColor(christmas ? 0xFFE3F2EA : 0xFFEEEAF8)], null, SKShaderTileMode.Clamp))
        {
            p.Color = SKColors.White;
            p.Shader = sky;
            c.DrawRect(body,p);
            p.Shader = null;
        }
        using (var glow = SKShader.CreateRadialGradient(new SKPoint(271, 108), 150,
                   [new SKColor(christmas ? 0xFFACD6C9 : 0xFFD4BFF4),
                    new SKColor(christmas ? 0x00ACD6C9u : 0x00D4BFF4u)], null, SKShaderTileMode.Clamp))
        {
            p.Shader = glow;
            c.DrawRect(body,p);
            p.Shader = null;
        }
        var card = new SKRect(18, Divider, Width - 18, body.Bottom - 10);
        using (var shadow = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 5))
        {
            p.MaskFilter = shadow;
            p.Color = new SKColor(0x16503C8C);
            c.DrawRoundRect(card.Left, card.Top + 3, card.Width, card.Height, 15, 15, p);
            p.MaskFilter = null;
        }
        p.Color = SKColors.White;
        c.DrawRoundRect(card, 15, 15, p);
        c.Restore();
        p.Style = SKPaintStyle.Stroke;
        p.StrokeWidth = 1;
        p.Color = new SKColor(0xCCFFFFFF);
        c.DrawRoundRect(frame,p);
        p.Style = SKPaintStyle.Fill;

        if (christmas) WinterLights(c);
        else DrawOrbit(c);
        using (var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 2))
        {
            p.MaskFilter = blur;
            p.Color = new SKColor(0x35745680);
            c.DrawOval(278, Divider+2, 67, 2.3f, p);
            p.MaskFilter = null;
        }
        if (!panelOnly)
        {
            if (christmas)
            {
                using var actor = new Companion(skin);
                actor.SetMood(state.Mood, 0);
                actor.Draw(c, 800);
            }
            else
            {
                using var portrait = LoadPortrait(state.Mood);
                DrawPortrait(c, portrait, PortraitX, PortraitY);
                if (state.Mood == Mood.Low) DrawAlert(c);
            }
        }

        using var heading = Font(27, 600, ui.English);
        using var names = Font(14, 500);
        using var numbers = Font(15, 600, true);
        using var note = Font(13, 500, ui.English);
        string title = ui.Title(state.Mood, reading);
        if (!reading && state.Mood == Mood.Unknown)
        {
            if (state.Rows.Any(d => !d.Live)) title = ui.History;
            else if (state.OnlineCount > 0) title = ui.Connected;
        }
        LimitWidth(heading, title, 148);
        Label(c, heading, title, 34, demo ? 94 : 106, christmas ? 0xFF17483D : Ink);
        if (demo) Label(c, note, ui.Demo, 35, 124, christmas ? 0xFF9B3142 : Violet);

        string unavailable = ui.Reading(reading);
        LimitWidth(note, unavailable, 64);
        float barWidth = ValueX - BarX - 52;
        tips?.Clear();
        for (int i = 0; i < state.Rows.Length; i++)
        {
            var device = state.Rows[i];
            int y = FirstRow + RowHeight * i;
            bool low = device.Low;
            if (i > 0)
            {
                p.Color = new SKColor(0xFFECE9F2);
                c.DrawRect(NameX, y - RowHeight / 2, ValueX - NameX, 1, p);
            }
            DeviceStickers.Draw(c, device.Kind, 41, y, low, christmas);
            string name = ui.DeviceName(device);
            string? status = device.Percent == null ? ui.ConnectionLabel(device)
                : !device.Live ? $"{ui.Last} {device.Level(device.Percent.Value)}" : null;
            if (status != null)
            {
                float room = ValueX - NameX - note.MeasureText(status) - 12;
                DrawStatusName(c, names, name, y, room, tips);
                Label(c, note, status, ValueX, y, low ? Low : device.Band.HasValue ? Ink : Muted, true);
                continue;
            }
            string shown = Fit(names, name, NameWidth);
            Label(c, names, shown, NameX, y, Text);
            if (shown != name && tips != null)
            {
                bool inline = device.Percent.HasValue || note.MeasureText(unavailable) <= 38;
                tips.Add(new NameTip(SKRect.Create(NameX, y - 12, names.MeasureText(shown), 24), name, inline));
            }
            if (device.Percent is int percent)
            {
                BatteryBar(c, p, y, device.Estimated ? barWidth - 10 : barWidth, percent, low, christmas);
                Label(c, numbers, device.Level(percent), ValueX, y, low ? Low : Ink, true);
            }
            else
            {
                using var dashes = SKPathEffect.CreateDash([3, 4], 0);
                p.PathEffect = dashes;
                p.Style = SKPaintStyle.Stroke;
                p.StrokeWidth = 2;
                p.StrokeCap = SKStrokeCap.Round;
                p.Color = new SKColor(0xFFD3CEDF);
                c.DrawLine(BarX + 1, y, ValueX - Math.Max(52, note.MeasureText(unavailable) + 12), y, p);
                p.PathEffect = null;
                p.Style = SKPaintStyle.Fill;
                Label(c, note, unavailable, ValueX, y, Muted, true);
            }
        }
        c.Flush();
        return image;
    }

    static void WinterLights(SKCanvas c)
    {
        using var paint = new SKPaint { IsAntialias = true, Color = new SKColor(0xCCB99B61),
            Style = SKPaintStyle.Stroke, StrokeWidth = 1, StrokeCap = SKStrokeCap.Round };
        using var wire = SKPath.ParseSvgPathData("M22 56 Q106 86 186 53");
        c.DrawPath(wire, paint);
        foreach (var (x,y,color) in new[] { (39,61,0xFFB83F4B), (68,67,0xFFE0A144),
            (101,69,0xFF428571), (135,66,0xFFB83F4B), (166,60,0xFFE0A144) })
        {
            paint.Color = new SKColor(0xFF967D53);
            c.DrawLine(x,y,x,y+4,paint);
            paint.Style = SKPaintStyle.Fill;
            paint.Color = new SKColor(color);
            c.DrawOval(x,y+6,2.6f,3.5f,paint);
            paint.Color = SKColors.White;
            c.DrawCircle(x-.8f,y+5,.8f,paint);
        }
        paint.Style = SKPaintStyle.Stroke;
        foreach (var (x,y,r) in new[] { (199,83,8), (182,136,5), (350,109,7), (59,139,4) })
        {
            c.Save();
            c.Translate(x,y);
            paint.Color = new SKColor(x == 350 ? 0xFFFFFFFF : 0xFFA5C7B6);
            for (int i=0; i<6; i++)
            {
                c.DrawLine(0,0,0,r,paint);
                c.DrawLine(0,r*.58f,r*.22f,r*.77f,paint);
                c.DrawLine(0,r*.58f,-r*.22f,r*.77f,paint);
                c.RotateDegrees(60);
            }
            c.Restore();
        }
    }

    static void BatteryBar(SKCanvas c, SKPaint p, int y, float width, int percent, bool low, bool christmas, int x = BarX)
    {
        p.Color = new SKColor(christmas ? 0xFFE3EDE9 : Track);
        c.DrawRoundRect(x, y - 2, width, 4, 2, 2, p);
        if (percent <= 0) return;

        float fill = width * Math.Min(100, percent) / 100f;
        uint start = low ? 0xFFF3B084 : christmas ? 0xFF83C7AD : 0xFFBCA6ED;
        uint color = low ? 0xFFD9694A : christmas ? 0xFF29836B : 0xFF8E7BD6;
        using var gradient = SKShader.CreateLinearGradient(new SKPoint(x, y), new SKPoint(x + fill, y),
            [new SKColor(start), new SKColor(color)], null, SKShaderTileMode.Clamp);
        p.Shader = gradient;
        c.DrawRoundRect(x, y - 2, fill, 4, 2, 2, p);
        p.Shader = null;
    }

    static SKBitmap LoadPortrait(Mood mood)
    {
        var assembly = typeof(WidgetArtwork).Assembly;
        string name = $"deno-{mood.ToString().ToLowerInvariant()}";
        using var cached = assembly.GetManifestResourceStream(name + ".bgra");
        if (cached is null)
        {
            using var original = assembly.GetManifestResourceStream(name + ".png");
            return SKBitmap.Decode(original!);
        }
        var bitmap = new SKBitmap(PortraitSize, PortraitSize, SKColorType.Bgra8888, SKAlphaType.Premul);
        var bytes = new byte[bitmap.ByteCount];
        cached.FillBuffer(bytes);
        System.Runtime.InteropServices.Marshal.Copy(bytes, 0, bitmap.GetPixels(), bytes.Length);
        return bitmap;
    }

    internal static void DrawPortrait(SKCanvas canvas, SKBitmap portrait, int x, int y)
    {
        using var paint = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High };
        canvas.DrawBitmap(portrait, SKRect.Create(x, y, PortraitSize, PortraitSize), paint);
    }

    static void DrawOrbit(SKCanvas c)
    {
        c.Save();
        c.Translate(280, 77);
        c.RotateDegrees(-20);
        using var dash = SKPathEffect.CreateDash([2.4f,2.8f], 0);
        using var p = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1,
            PathEffect = dash, Color = new SKColor(0x889D86CE) };
        c.DrawOval(0, 0, 82, 25, p);
        c.Restore();
        p.PathEffect = null;
        p.Style = SKPaintStyle.Fill;
        p.Color = new SKColor(0xFFD89D61);
        using var star = SKPath.ParseSvgPathData("M0 -1 Q.08 -.1 .78 0 Q.08 .1 0 1 Q-.08 .1 -.78 0 Q-.08 -.1 0 -1 Z");
        foreach (var (x,y,r) in new[] { (197,73,5), (188,86,3), (346,88,4) })
        {
            c.Save();
            c.Translate(x,y);
            c.Scale(r);
            c.DrawPath(star,p);
            c.Restore();
        }
    }

    static void LimitWidth(SKPaint paint, string text, float available)
    {
        float width = paint.MeasureText(text);
        if (width > available) paint.TextSize *= available / width;
    }

    static SKPaint Font(int size, int weight, bool latin = false)
    {
        string family = DesktopRuntime.IsWindows
            ? (latin ? "Segoe UI" : "Microsoft YaHei UI")
            : (latin ? "Helvetica Neue" : "PingFang SC");
        using var face = SKTypeface.FromFamilyName(family, weight, 5, SKFontStyleSlant.Upright);
        return new SKPaint { Typeface = face, TextSize = size, IsAntialias = true, SubpixelText = true };
    }

    static void Label(SKCanvas c, SKPaint p, string value, float x, int y, uint color, bool right = false)
    {
        p.Color = new SKColor(color);
        p.TextAlign = right ? SKTextAlign.Right : SKTextAlign.Left;
        var m = p.FontMetrics;
        c.DrawText(value, x, y - (m.Ascent + m.Descent) / 2, p);
    }

    static string Fit(SKPaint paint, string value, float width)
    {
        if (paint.MeasureText(value) <= width) return value;
        string result = "";
        var elements = StringInfo.GetTextElementEnumerator(value);
        while (elements.MoveNext())
        {
            var next = result + elements.GetTextElement();
            if (paint.MeasureText(next + "…") > width) break;
            result = next;
        }
        result = result.TrimEnd();
        int space = result.LastIndexOf(' ');
        if (space > 0 && result.Length - space <= 3 && value[result.Length] != ' ')
            result = result.Substring(0, space);
        return result + "…";
    }

    static void DrawAlert(SKCanvas c)
    {
        using var p = new SKPaint { IsAntialias = true, Color = new SKColor(0xFFFF596A) };
        c.Save();
        c.Translate(214, 37);
        c.RotateDegrees(-12);
        c.DrawRoundRect(15,-4,5,8,1.5f,1.5f,p);
        c.DrawRoundRect(-18,-11,36,22,5,5,p);
        p.Style = SKPaintStyle.Stroke;
        p.StrokeWidth = 1.6f;
        p.Color = new SKColor(0xFFFFF4E7);
        c.DrawRoundRect(-18,-11,36,22,5,5,p);
        p.Style = SKPaintStyle.Fill;
        p.Color = new SKColor(0xFF672A47);
        c.DrawRoundRect(-14,-7,28,14,2,2,p);
        p.Color = new SKColor(0xFFFF6576);
        c.DrawRoundRect(-12,-5,5,10,1,1,p);
        p.Color = new SKColor(0xFFFFF4E7);
        c.DrawRoundRect(2,-5,3,6,1,1,p);
        c.DrawCircle(3.5f,4,1.5f,p);
        c.Restore();
    }
}
