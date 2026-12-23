using System.IO.Compression;
using SkiaSharp;

namespace DenoBattery;

enum ActionClip { Idle, Pat, Yawn, Low, Recovered, Curious }
enum WidgetSkin { Original, Christmas }

// Motion/Art/widget-clips.mjs renders the Rive rig at two source ticks per
// frame. Each 30th frame is independent, so a suspended UI can seek directly.
sealed class Companion : IDisposable
{
    public const int X = 202, Y = 0, Side = 164;
    private const int PixelBytes = Side * Side * 4;
    private readonly Stream source;
    private readonly Dictionary<ActionClip, long[]> offsets = [];
    private readonly byte[] decoded = new byte[PixelBytes];
    private readonly byte[] delta = new byte[PixelBytes];
    private readonly IdleRig idle;
    private readonly SKBitmap portrait = new(Side, Side, SKColorType.Bgra8888, SKAlphaType.Premul);
    private ActionClip decodedClip, clip;
    private int decodedFrame = -1;
    private Mood? mood;
    private long start, lastTouch;

    public WidgetSkin Skin { get; }

    public Companion(WidgetSkin skin = WidgetSkin.Original)
    {
        Skin = skin;
        idle = new IdleRig(skin);
        source = typeof(Companion).Assembly.GetManifestResourceStream(
            skin == WidgetSkin.Christmas ? "Christmas.Companion.bin" : "Companion.bin")!;
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        foreach (ActionClip action in Enum.GetValues(typeof(ActionClip)))
        {
            if (action == ActionClip.Idle) continue;
            var frames = offsets[action] = new long[reader.ReadInt32()];
            for (int i = 0; i < frames.Length; i++)
            {
                int length = reader.ReadInt32();
                frames[i] = source.Position;
                source.Seek(length, SeekOrigin.Current);
            }
        }
        if (source.Position != source.Length) throw new InvalidDataException("Companion.bin");
    }

    // Preserve the action clock (including the low-battery loop) across wardrobe changes.
    public Companion WithSkin(WidgetSkin skin) => new(skin)
    {
        mood = this.mood, start = this.start, lastTouch = this.lastTouch, clip = this.clip
    };

    public static bool OnHead(int x, int y) =>
        Math.Pow((x - X - 79) / 46f, 2) + Math.Pow((y - Y - 53) / 41f, 2) <= 1;

    private void Play(ActionClip next, long now)
    {
        clip = next;
        start = now;
    }

    public void SetMood(Mood next, long now)
    {
        if (next == mood) return;
        mood = next;
        lastTouch = now;
        Play(next switch {
            Mood.Low => ActionClip.Low,
            Mood.Recovered => ActionClip.Recovered,
            Mood.Unknown => ActionClip.Curious,
            _ => ActionClip.Idle
        }, now);
    }

    public void Pat(long now)
    {
        lastTouch = now;
        if (clip is ActionClip.Idle or ActionClip.Curious or ActionClip.Yawn) Play(ActionClip.Pat, now);
    }

    internal (ActionClip Clip, int Frame) Advance(long now, bool hover)
    {
        if (hover)
        {
            lastTouch = now;
            if (clip == ActionClip.Curious && now - start >= 350) Play(ActionClip.Idle, now);
        }
        if (clip == ActionClip.Idle && now - lastTouch >= 90_000)
        {
            Play(ActionClip.Yawn, now);
            lastTouch = now;
        }
        long elapsed = Math.Max(0, now - start) * 30 / 1000;
        if (clip == ActionClip.Idle) return (clip, (int)(elapsed % 234));
        int count = offsets[clip].Length;
        if (elapsed < count) return (clip, (int)elapsed);
        // After the alert entrance keep only the 258-tick breathing cycle.
        if (clip == ActionClip.Low) return (clip, count - 129 + (int)((elapsed - count) % 129));
        Play(ActionClip.Idle, now);
        return (clip, 0);
    }

    private readonly SKPaint scaled = new() { FilterQuality = SKFilterQuality.Medium };

    public void Draw(SKCanvas canvas, long now, WidgetLayout layout, int x, int y)
    {
        if (!layout.Compact)
        {
            Draw(canvas,now,x,y);
            return;
        }
        var target = IdleRig.Target(x,y,layout.Height,layout.Width,
            layout.Left + 76*layout.Scale,layout.Top + 59*layout.Scale);
        canvas.Save();
        canvas.Translate(layout.Left,layout.Top);
        canvas.Scale(layout.Scale);
        canvas.Translate(-X,-Y);
        DrawFrame(canvas,now,target,layout.OnHead(x,y),scaled);
        canvas.Restore();
    }

    public void Draw(SKCanvas canvas, long now, int x = -1000, int y = -1000)
    {
        var target = IdleRig.Target(x, y, canvas.DeviceClipBounds.Height);
        DrawFrame(canvas,now,target,OnHead(x,y),null);
    }

    private void DrawFrame(SKCanvas canvas, long now, SKPoint target, bool onHead, SKPaint? filter)
    {
        var (action, frame) = Advance(now, target != default || onHead);
        idle.Follow(now, action == ActionClip.Idle ? target : default);
        if (action == ActionClip.Idle)
        {
            idle.Draw(canvas, Math.Max(0, now - start));
            return;
        }
        Decode(action, frame);
        System.Runtime.InteropServices.Marshal.Copy(decoded, 0, portrait.GetPixels(), PixelBytes);
        portrait.NotifyPixelsChanged();
        canvas.DrawBitmap(portrait, X, Y, filter);
    }

    private void Decode(ActionClip action, int frame)
    {
        int key = frame / 30 * 30;
        if (decodedClip != action || decodedFrame < key || decodedFrame > frame)
        {
            Array.Clear(decoded, 0, decoded.Length);
            decodedFrame = key - 1;
            decodedClip = action;
        }
        const int size = PixelBytes;
        while (decodedFrame < frame)
        {
            source.Position = offsets[action][++decodedFrame];
            // The clip builder writes zlib-wrapped deflate with no dictionary.
            // DeflateStream reads the raw payload on both targets.
            source.Seek(2, SeekOrigin.Current);
            using var stream = new DeflateStream(source, CompressionMode.Decompress, leaveOpen: true);
            stream.FillBuffer(delta);
            for (int i = 0; i < size; i++) decoded[i] = unchecked((byte)(decoded[i] + delta[i]));
        }
    }

    public void Dispose()
    {
        idle.Dispose();
        scaled.Dispose();
        source.Dispose();
        portrait.Dispose();
    }
}
