using SkiaSharp;

namespace DenoBattery;

// All coordinates use the original 1254 px painting. The Rive skin keeps the
// resting arm fixed while the face, two locks of hair and crown move separately.
sealed class IdleRig : IDisposable
{
    private readonly record struct Joint(int A, int B, float Weight);
    private readonly Joint[] joints;
    private readonly SKPoint[] uv, texels, positions;
    private readonly ushort[] triangles;
    private readonly SKPaint body = new() { FilterQuality = SKFilterQuality.Low };
    private readonly SKPaint ink = new() { IsAntialias = true, FilterQuality = SKFilterQuality.Medium };
    private readonly SKBitmap[] lids;
    private readonly SKPath left = SKPath.ParseSvgPathData("M476 485 Q491 451 543 455 Q548 463 532 480 Q511 503 486 503 Q477 501 476 485Z");
    private readonly SKPath right = SKPath.ParseSvgPathData("M625 402 Q653 363 714 368 Q723 368 710 389 Q686 415 642 428 Q622 426 625 402Z");
    private readonly SKShader iris = SKShader.CreateLinearGradient(new(0,-30),new(0,29),
        [new(0xff403442),new(0xff536276),new(0xff91b6b7),new(0xfff4e2bb)],
        [0,.35f,.70f,1],SKShaderTileMode.Clamp);
    private const int Size = Companion.Side * 2;
    private readonly SKBitmap buffer = new(Size, Size, SKColorType.Bgra8888, SKAlphaType.Premul);
    private readonly SKCanvas scene;
    private long? last;
    internal SKPoint Eyes { get; private set; }
    internal SKPoint Head { get; private set; }
    private SKPoint hair;

    public IdleRig(WidgetSkin skin = WidgetSkin.Original)
    {
        scene = new SKCanvas(buffer);
        using var stream = typeof(IdleRig).Assembly.GetManifestResourceStream(
            skin == WidgetSkin.Christmas ? "Christmas.Idle.skin" : "Idle.skin")!;
        using var reader = new BinaryReader(stream);
        int n = reader.ReadInt32();
        uv = new SKPoint[n];
        texels = new SKPoint[n];
        positions = new SKPoint[n];
        joints = new Joint[n];
        for (int i = 0; i < n; i++)
        {
            uv[i] = new(reader.ReadSingle() * 1254, reader.ReadSingle() * 1254);
            // Skia takes per-vertex texture coordinates in actual texels.
            // Keep the bitmap shader matrix at identity for all triangles.
            texels[i] = new(uv[i].X/3,uv[i].Y/3);
            int bones = reader.ReadUInt16(), weights = reader.ReadUInt16();
            joints[i] = new(bones & 255, bones >> 8, (weights >> 8) / 255f);
        }
        triangles = reader.ReadBytes((int)(stream.Length - stream.Position)).Select(x => (ushort)x).ToArray();
        using var texture = skin == WidgetSkin.Christmas ? Load("Christmas.Idle.png") : OriginalTexture();
        texture.SetImmutable();
        using var shader = SKShader.CreateBitmap(texture);
        body.Shader = shader;
        lids = (from step in new[] { "mid", "narrow", "shut" }
                from side in new[] { "Left", "Right" } select Load($"{side}_{step}.png")).ToArray();
    }

    private static SKBitmap OriginalTexture()
    {
        using var raw = typeof(IdleRig).Assembly.GetManifestResourceStream("Idle.bgra")!;
        var texture = new SKBitmap(418,418,SKColorType.Bgra8888,SKAlphaType.Premul);
        byte[] pixels = new byte[texture.ByteCount];
        raw.FillBuffer(pixels);
        System.Runtime.InteropServices.Marshal.Copy(pixels, 0, texture.GetPixels(), pixels.Length);
        return texture;
    }

    private static SKBitmap Load(string name)
    {
        using var stream = typeof(IdleRig).Assembly.GetManifestResourceStream(name);
        return SKBitmap.Decode(stream!);
    }

    public static SKPoint Target(int x, int y, int height = WidgetArtwork.TwoRowHeight,
        int width = WidgetArtwork.Width, float eyeX = 278, float eyeY = 59)
    {
        // A soft edge prevents a snap as the cursor crosses the widget border.
        float dx = x - eyeX, dy = y - eyeY;
        float outsideX = Math.Max(0, Math.Max(-x, x-width));
        float outsideY = Math.Max(0, Math.Max(-y, y-height));
        float fade = Math.Max(0, 1 - (float)Math.Sqrt(outsideX*outsideX + outsideY*outsideY) / 166);
        if (fade == 0) return default;
        float gain = fade * fade * (3 - 2 * fade) / (float)Math.Sqrt(30*30 + dx*dx + dy*dy);
        return new(dx*gain,dy*gain);
    }

    internal void Follow(long now, SKPoint target)
    {
        if (last == null || now < last || now - last > 500)
            Eyes = Head = hair = default;
        float dt = last == null ? 33 : Math.Min(100, Math.Max(now - last.Value, 0));
        last = now;
        // A saccade leads the head. Hair settles after the head stops turning.
        bool away = target == default;
        Eyes = Approach(Eyes, target, dt, away ? 120 : 53);
        Head = Approach(Head, Eyes, dt, away ? 245 : 155);
        hair = Approach(hair, Head, dt, 105);
    }

    private static SKPoint Approach(SKPoint from, SKPoint to, float dt, float tau) =>
        Lerp(from, to, 1 - (float)Math.Exp(-dt/tau));
    private static SKPoint Lerp(SKPoint a, SKPoint b, float t) => new(a.X+(b.X-a.X)*t,a.Y+(b.Y-a.Y)*t);

    private static SKPoint Rotate(SKPoint p, float x, float y, float angle)
    {
        float s = (float)Math.Sin(angle), c = (float)Math.Cos(angle);
        return new(x+(p.X-x)*c-(p.Y-y)*s, y+(p.X-x)*s+(p.Y-y)*c);
    }

    public void Draw(SKCanvas destination, long millis)
    {
        float time = millis * .001f;
        float breath = .5f - .5f*(float)Math.Cos(time * (2*(float)Math.PI/4.3f));
        float tilt = .064f*Head.X + .014f*Head.Y - .012f*(float)Math.Sin(time*1.55f);
        float moveX = 14*Head.X, moveY = 20*Head.Y - 5.5f*breath;
        float lag = hair.X - Head.X;
        SKPoint Skin(SKPoint p, int bone)
        {
            switch (bone)
            {
                case 1: return p;
                case 2: return new(p.X+5*breath, p.Y-12*breath);
                case 4: p = Rotate(p,379,394,.037f*breath-.09f*lag); break;
                case 5: p = Rotate(p,838,296,-.036f*breath-.09f*lag); break;
                case 6: p = Rotate(p,551,137,.084f*breath+.12f*lag); break;
            }
            var face = Rotate(p,475,550,tilt);
            return new(face.X+moveX,face.Y+moveY);
        }
        for (int i=0; i<uv.Length; i++)
        {
            var j = joints[i];
            var a = Skin(uv[i],j.A);
            positions[i] = j.B == 0 ? a : Lerp(a,Skin(uv[i],j.B),j.Weight);
        }

        scene.Clear(SKColors.Transparent);
        scene.Save();
        scene.Scale(Size/1294f);
        scene.Translate(20,32);
        scene.DrawVertices(SKVertexMode.Triangles, positions, texels, null, triangles, body);
        scene.Translate(moveX,moveY);
        scene.RotateRadians(tilt,475,550);
        int tick = (int)(millis*60/1000 % 467);
        int blink = tick switch
        {
            >= 87 and < 92 or >=315 and <318 => 3,
            >= 86 and < 94 or >=314 and <320 => 2,
            >= 84 and < 98 or >=312 and <322 => 1,
            _ => 0
        };
        if (blink != 0)
        {
            scene.DrawBitmap(lids[2*blink-2],410,330,ink);
            scene.DrawBitmap(lids[2*blink-1],575,286,ink);
        }
        else
        {
            Eye(left,502,478,23,26);
            Eye(right,660,404,26,29);
        }
        scene.Restore();
        scene.Flush();
        destination.DrawBitmap(buffer, SKRect.Create(Companion.X,Companion.Y,Companion.Side,Companion.Side), ink);
    }

    private void Eye(SKPath aperture, float cx, float cy, float rx, float ry)
    {
        scene.Save();
        scene.ClipPath(aperture,SKClipOperation.Intersect,true);
        ink.Color = new SKColor(0xfffcede9);
        scene.DrawPaint(ink);
        // Independent iris and catchlights travel under the painted lashes.
        scene.Translate(cx + 17*Eyes.X, cy + 11*Eyes.Y);
        ink.Color = new SKColor(0xff433843);
        scene.DrawOval(0,0,rx+2,ry+2,ink);
        ink.Shader = iris;
        scene.DrawOval(0,0,rx,ry,ink);
        ink.Shader = null;
        ink.Color = new SKColor(0xe340454e);
        scene.DrawOval(0,-1,8,12,ink);
        ink.Color = new SKColor(0xfffefaff);
        scene.DrawCircle(-9,-10,5.5f,ink);
        ink.Color = new SKColor(0xc9fffbe5);
        scene.DrawCircle(10,9,3,ink);
        scene.Restore();
        ink.Color = SKColors.White;
    }

    public void Dispose()
    {
        foreach(var lid in lids) lid.Dispose();
        body.Dispose(); ink.Dispose(); left.Dispose(); right.Dispose(); iris.Dispose();
        scene.Dispose(); buffer.Dispose();
    }
}
