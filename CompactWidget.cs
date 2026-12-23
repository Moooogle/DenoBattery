using SkiaSharp;

namespace DenoBattery;

// Use one geometry for the animation, gaze and mouse hit testing.
readonly record struct WidgetLayout(bool Compact, int Rows)
{
    internal const int SmallRow = 28;
    internal int Width => Compact ? 224 : WidgetArtwork.Width;
    internal int Height => Compact ? 96 + SmallRow*(Rows-2) : WidgetArtwork.HeightForRows(Rows);
    internal int Left => Compact ? 130 : Companion.X;
    internal int Top => Compact ? Height - 95 : Companion.Y;
    internal float Scale => Compact ? 92f / Companion.Side : 1f;
    internal bool OnHead(int x, int y) => Companion.OnHead(
        Companion.X + (int)Math.Round((x-Left)/Scale),
        Companion.Y + (int)Math.Round((y-Top)/Scale));

    internal static int Anchor(int origin, int oldSize, int newSize, int min, int max) =>
        origin + oldSize/2 > min + (max-min)/2 ? origin + oldSize-newSize : origin;
}

static partial class WidgetArtwork
{
    internal static SKBitmap CompactPanel(WidgetState state, bool demo, bool reading,
        UiText ui, List<NameTip> tips, WidgetSkin skin)
    {
        bool holiday = skin == WidgetSkin.Christmas;
        var layout = new WidgetLayout(true, state.Rows.Length);
        int height = layout.Height;
        var image = new SKBitmap(layout.Width,height,SKColorType.Bgra8888,SKAlphaType.Premul);
        using var c = new SKCanvas(image);
        c.Clear(SKColors.Transparent);
        using var p = new SKPaint { IsAntialias = true };
        var body = new SKRect(4,24,220,height-5);
        using (var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 1.6f))
        {
            p.MaskFilter = blur;
            p.Color = new SKColor(0x423E3553);
            c.DrawRoundRect(4,26,216,body.Height,15,15,p);
            p.MaskFilter = null;
        }
        using (var tint = SKShader.CreateLinearGradient(new SKPoint(10,30),new SKPoint(188,88),
            [new SKColor(holiday ? 0xFFFFF9ED : 0xFFF6F2FF),new SKColor(holiday ? 0xFFB9DFD0 : 0xFFDCCBF6)],
            null,SKShaderTileMode.Clamp))
        {
            p.Color = SKColors.White;
            p.Shader = tint;
            c.DrawRoundRect(body,15,15,p);
            p.Shader = null;
        }
        p.Style = SKPaintStyle.Stroke;
        p.Color = new SKColor(0xDFFFFFFF);
        p.StrokeWidth = 1;
        c.DrawRoundRect(body,15,15,p);
        p.Style = SKPaintStyle.Fill;
        p.Color = SKColors.White;
        c.DrawRoundRect(9,29,127,height-39,11,11,p);
        using var sparkle = SKPath.ParseSvgPathData("M0 -4 Q0 0 3 0 Q0 0 0 4 Q0 0 -3 0 Q0 0 0 -4Z");
        p.Color = new SKColor(holiday ? 0xFFBA4149 : 0xFFDB9946);
        c.Save();
        c.Translate(144,height-43);
        c.DrawPath(sparkle,p);
        c.Restore();
        if (layout.Rows >= 4)
        {
            c.Save();
            if (holiday)
            {
                c.Translate(135,3);
                c.Scale(.38f);
                WinterLights(c);
            }
            else
            {
                c.Translate(52,18);
                c.Scale(.44f);
                DrawOrbit(c);
            }
            c.Restore();
        }
        if (demo)
        {
            using var badge = Font(11,600,ui.English);
            p.Color = new SKColor(holiday ? 0xFF265947 : 0xFF675697);
            c.DrawRoundRect(10,3,48,18,8,8,p);
            Label(c,badge,ui.Demo,34-badge.MeasureText(ui.Demo)/2,12,0xFFFFFFFF);
        }
        tips.Clear();
        using var numbers = Font(15,600,true);
        using var note = Font(12,500,ui.English);
        using var index = Font(10,600,true);
        bool multiplePads = state.Rows.Count(d=>d.Kind==DeviceKind.Gamepad)>1;
        int padIndex = 0;
        for(int i=0; i<state.Rows.Length; i++)
        {
            var d = state.Rows[i];
            int y = 45 + i*WidgetLayout.SmallRow;
            if (i>0)
            {
                p.Color = new SKColor(holiday ? 0xFFE4EEEA : 0xFFECE9F2);
                c.DrawRect(37,y-14,91,1,p);
            }
            c.Save();
            c.Translate(23,y);
            c.Scale(.81f);
            DeviceStickers.Draw(c,d.Kind,0,0,d.Low,holiday);
            c.Restore();
            int start = 38;
            if (multiplePads && d.Kind == DeviceKind.Gamepad)
            {
                padIndex++;
                string slot = d.Id.StartsWith("xinput:",StringComparison.Ordinal)
                    ? d.Id.Substring(7) : padIndex.ToString();
                Label(c,index,slot,36,y,Muted);
                start = 46;
            }
            const int right = 128;
            if (d.Percent is int percent)
            {
                string value = d.Level(percent);
                if (!d.Live)
                {
                    p.Color = new SKColor(Muted);
                    p.Style = SKPaintStyle.Stroke;
                    p.StrokeWidth = 1.4f;
                    c.DrawCircle(start+7,y,5.5f,p);
                    c.DrawLine(start+7,y-3,start+7,y,p);
                    c.DrawLine(start+7,y,start+10,y+1,p);
                    p.Style = SKPaintStyle.Fill;
                }
                else
                {
                    float room = right-start-Math.Max(40,numbers.MeasureText(value))-6;
                    BatteryBar(c,p,y,room,percent,d.Low,holiday,start);
                }
                Label(c,numbers,value,right,y,!d.Live ? Muted : d.Low ? Low : Ink,true);
            }
            else
            {
                string label = CompactStatus(d,ui,reading);
                Label(c,note,label,right,y,d.Low ? Low : d.Band.HasValue ? Ink : Muted,true);
            }
            string detail = reading ? ui.DeviceName(d)+" · "+ui.Reading(true) : ui.Description(d);
            tips.Add(new NameTip(SKRect.Create(9,y-14,127,28),detail,false));
        }
        c.Flush();
        return image;
    }

    internal static string CompactStatus(BatteryDevice d, UiText ui, bool reading)
    {
        if (reading) return "…";
        if (d.Band.HasValue) return ui.ConnectionLabel(d) ?? "—";
        return d.Connection switch
        {
            Connection.Wired or Connection.BuiltIn => ui.ConnectionLabel(d)!,
            Connection.Usb => "USB",
            Connection.Bluetooth => ui.English ? "Bluetooth" : "蓝牙",
            Connection.Dongle => ui.English ? "Unsupported" : "不支持",
            Connection.Receiver when d.ShowReceiver => ui.English ? "Receiver" : "接收器",
            Connection.Receiver => ui.English ? "Waiting" : "等待连接",
            Connection.Device when d.Kind == DeviceKind.Gamepad => ui.Connected,
            _ => "—"
        };
    }

    internal static void CompactTip(SKCanvas c, NameTip tip, int height)
    {
        using var font = Font(12,500);
        var lines = WrapName(font,tip.Text,200);
        float width = Math.Min(216,lines.Max(line=>font.MeasureText(line))+16);
        int h = lines.Count*16+8;
        float top = Math.Max(2,tip.Bounds.Top-h-2);
        if (top+h > tip.Bounds.Top && tip.Bounds.Bottom+h+4 <= height) top = tip.Bounds.Bottom+2;
        float scale = Math.Min(1,(height-4)/(float)h);
        c.Save();
        c.Translate(4,top);
        c.Scale(scale);
        using var p = new SKPaint { IsAntialias = true, Color = new SKColor(0xFF373148) };
        c.DrawRoundRect(0,0,width,h,8,8,p);
        for (int i=0;i<lines.Count;i++) Label(c,font,lines[i],8,12+i*16,0xFFFFFFFF);
        c.Restore();
    }
}
