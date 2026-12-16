using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using SkiaSharp;
using System.Text.Json;

namespace PetMaker;

public static class AnimationSlots
{
    public static readonly (string Key, string Label)[] All =
    {
        ("idle", "Idle animation"),
        ("walk", "Walk animation (left and right)"),
        ("walkup", "Walk up animation"),
        ("walkdown", "Walk down animation"),
        ("walkupright", "Walk up-right animation"),
        ("walkupleft", "Walk up-left animation"),
        ("walkdownright", "Walk down-right animation"),
        ("walkdownleft", "Walk down-left animation"),
        ("fall", "Fall animation"),
        ("drag", "Carried animation"),
        ("sit", "Sit animation (on taskbar)"),
        ("lay", "Lay animation (on taskbar)"),
        ("sitfree", "Sit animation (away from taskbar)"),
        ("layfree", "Lay animation (away from taskbar)"),
        ("climbup", "Climb up animation"),
        ("climbdown", "Climb down animation"),
    };

    public static readonly (string Key, string Label, string Arrow, double Angle)[] Directions =
    {
        ("walkup", "Up", "↑", -90),
        ("walkdown", "Down", "↓", 90),
        ("walkupright", "Up-right", "↗", -45),
        ("walkupleft", "Up-left", "↖", -135),
        ("walkdownright", "Down-right", "↘", 45),
        ("walkdownleft", "Down-left", "↙", 135),
    };

    public static bool IsRest(string key) => key is "sit" or "lay" or "sitfree" or "layfree";

    public static bool IsClimb(string key) => key is "climbup" or "climbdown";

    public static bool IsDirection(string key) => Directions.Any(d => d.Key == key);
}

public sealed record Clip(
    Bitmap[] Frames,
    double Fps,
    AnchorPoint?[] Anchors,
    string[] Paths,
    bool Mirror = false,
    bool Rotated = false);

public sealed class PetSprites : IDisposable
{
    readonly Dictionary<string, Clip> _clips = new();
    readonly List<Bitmap> _all = new();
    static readonly Dictionary<string, PetSprites> Shared = new();

    readonly Clip _main;
    string _cacheKey = "";
    int _refs;

    public int MaxWidth { get; private set; }
    public int MaxHeight { get; private set; }
    public int BaseMaxSide { get; private set; }
    public int MaxSide => Math.Max(MaxWidth, MaxHeight);

    PetSprites(Bitmap main, string mainPath)
    {
        _main = new Clip(new[] { main }, 1, new AnchorPoint?[] { null }, new[] { mainPath });
        Track(main);
    }

    void Track(Bitmap bitmap, bool derived = false)
    {
        _all.Add(bitmap);
        MaxWidth = Math.Max(MaxWidth, bitmap.PixelSize.Width);
        MaxHeight = Math.Max(MaxHeight, bitmap.PixelSize.Height);
        if (!derived)
            BaseMaxSide = Math.Max(BaseMaxSide, Math.Max(bitmap.PixelSize.Width, bitmap.PixelSize.Height));
    }

    public static PetSprites Acquire(PetStore store, PetDef pet, int targetSide)
    {
        var key = JsonSerializer.Serialize(pet) + "|" + targetSide;
        if (Shared.TryGetValue(key, out var found))
        {
            found._refs++;
            return found;
        }

        var created = Load(store, pet, targetSide);
        created._cacheKey = key;
        created._refs = 1;
        Shared[key] = created;
        return created;
    }

    public void Release()
    {
        if (--_refs > 0) return;
        if (_cacheKey.Length > 0) Shared.Remove(_cacheKey);
        Dispose();
    }

    static (int Width, int Height)? ProbeSize(string path)
    {
        try
        {
            using var codec = SKCodec.Create(path);
            return codec is null ? null : (codec.Info.Width, codec.Info.Height);
        }
        catch
        {
            return null;
        }
    }

    public static int ProbeBaseMaxSide(PetStore store, PetDef pet)
    {
        var side = 0;

        void Add(string path)
        {
            if (ProbeSize(path) is { } size) side = Math.Max(side, Math.Max(size.Width, size.Height));
        }

        Add(store.ImagePath(pet));
        foreach (var (slot, anim) in pet.Animations)
        {
            if (pet.Directions.TryGetValue(slot, out var copied) && copied.Source != "own") continue;
            foreach (var file in anim.Frames) Add(store.FramePath(file));
        }
        return Math.Max(1, side);
    }

    static Bitmap Open(string path, double factor)
    {
        if (factor >= 1) return new Bitmap(path);
        if (ProbeSize(path) is not { } size) return new Bitmap(path);

        using var stream = File.OpenRead(path);
        return Bitmap.DecodeToWidth(stream, Math.Max(1, (int)Math.Round(size.Width * factor)));
    }

    public static PetSprites Load(PetStore store, PetDef pet, int targetSide = 0)
    {
        var baseSide = targetSide > 0 ? ProbeBaseMaxSide(store, pet) : 0;
        var factor = targetSide > 0 && baseSide > targetSide ? (double)targetSide / baseSide : 1.0;
        var sprites = new PetSprites(Open(store.ImagePath(pet), factor), store.ImagePath(pet));
        foreach (var (slot, anim) in pet.Animations)
        {
            if (pet.Directions.TryGetValue(slot, out var copied) && copied.Source != "own") continue;

            var frames = new List<Bitmap>();
            var anchors = new List<AnchorPoint?>();
            var paths = new List<string>();
            for (var i = 0; i < anim.Frames.Count; i++)
            {
                try { frames.Add(Open(store.FramePath(anim.Frames[i]), factor)); }
                catch { continue; }
                paths.Add(store.FramePath(anim.Frames[i]));
                anchors.Add(i < anim.Anchors.Count ? anim.Anchors[i] : null);
            }
            if (frames.Count == 0) continue;
            foreach (var frame in frames) sprites.Track(frame);
            sprites._clips[slot] = new Clip(frames.ToArray(), Math.Max(0.1, anim.Fps), anchors.ToArray(), paths.ToArray(), anim.Mirror);
        }

        foreach (var (key, _, _, _) in AnimationSlots.Directions)
        {
            if (!pet.Directions.TryGetValue(key, out var def) || def.Source == "own") continue;

            Clip? source = null;
            if (sprites._clips.TryGetValue(def.Source, out var own) && !own.Rotated) source = own;
            else if (def.Source == "walk") source = sprites._main;
            if (source is null) continue;

            var derived = Transform(source.Frames, def.Rotation, def.FlipX, def.FlipY);
            foreach (var frame in derived) sprites.Track(frame, true);
            sprites._clips[key] = new Clip(
                derived,
                source.Fps,
                new AnchorPoint?[derived.Length],
                Enumerable.Repeat("", derived.Length).ToArray(),
                false,
                true);
        }
        return sprites;
    }

    static Bitmap[] Transform(IReadOnlyList<Bitmap> source, double rotation, bool flipX, bool flipY)
    {
        var radians = rotation * Math.PI / 180;
        var cos = Math.Abs(Math.Cos(radians));
        var sin = Math.Abs(Math.Sin(radians));
        var width = 1;
        var height = 1;
        foreach (var frame in source)
        {
            width = Math.Max(width, (int)Math.Ceiling(frame.PixelSize.Width * cos + frame.PixelSize.Height * sin));
            height = Math.Max(height, (int)Math.Ceiling(frame.PixelSize.Width * sin + frame.PixelSize.Height * cos));
        }

        var result = new Bitmap[source.Count];
        for (var i = 0; i < source.Count; i++)
        {
            var image = new Image
            {
                Source = source[i],
                Width = source[i].PixelSize.Width,
                Height = source[i].PixelSize.Height,
                Stretch = Stretch.Fill,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransform = new TransformGroup
                {
                    Children =
                    {
                        new ScaleTransform(flipX ? -1 : 1, flipY ? -1 : 1),
                        new RotateTransform(rotation),
                    },
                },
            };
            var canvas = new Grid { Width = width, Height = height, Children = { image } };
            canvas.Measure(new Size(width, height));
            canvas.Arrange(new Rect(0, 0, width, height));

            var target = new RenderTargetBitmap(new PixelSize(width, height));
            target.Render(canvas);
            result[i] = target;
        }
        return result;
    }

    public bool Has(string slot) => _clips.ContainsKey(slot);

    public Clip Get(string slot)
    {
        if (_clips.TryGetValue(slot, out var clip)) return clip;
        if (_clips.TryGetValue("idle", out var idle)) return idle;
        return _main;
    }

    public void Dispose()
    {
        foreach (var bitmap in _all) bitmap.Dispose();
    }
}
