using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AdBlocker.Pages.Eye;

/// <summary>Says whether a picture shows a naked person or sex. All of it happens in memory on this PC, and no picture is kept.</summary>
public sealed class Watcher
{
    private const int Most = 20_000, SmallestSide = 100;
    private sealed class Look(byte[] file, string? address, bool strict)
    {
        public byte[]? File = file; // taken away when nobody waits for it any more
        public readonly string? Address = address;
        public readonly bool Strict = strict;
        public readonly TaskCompletionSource<bool> Said = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
    private readonly BlockingCollection<Look> _waiting = new(400);
    private readonly ConcurrentDictionary<string, bool> _known = new(StringComparer.Ordinal);
    private int _started;

    /// <summary>For tests: every picture that was looked at.</summary>
    public static Action<string>? Trace { get; set; }

    /// <summary>For tests of the way through the program: plain green stands for an adult picture, so no real one is needed.</summary>
    public static bool GreenIsAdult { get; set; }

    /// <summary>What was said about this address before, or null.</summary>
    public bool? Before(string address) => _known.TryGetValue(address, out var said) ? said : null;

    /// <summary>A picture that cannot be read, or that waits too long, is let through.</summary>
    public async Task<bool> IsAdult(byte[] file, string? address, bool strict, CancellationToken stop)
    {
        // Its own threads with a low priority: the PC goes first. They start with the first picture.
        if (Interlocked.Exchange(ref _started, 1) == 0)
            for (var i = 0; i < Math.Clamp(Environment.ProcessorCount / 4, 1, 2); i++)
                new Thread(Work) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "eye" }.Start();
        var look = new Look(file, address, strict);
        if (!_waiting.TryAdd(look)) return false;
        bool adult;
        try { adult = await look.Said.Task.WaitAsync(TimeSpan.FromSeconds(8), stop); }
        catch (TimeoutException) { return false; }
        finally { look.File = null; }
        if (address is not null)
        {
            if (_known.Count >= Most) _known.Clear();
            _known[address] = adult;
        }
        return adult;
    }

    private const long LargestRoom = 96 * 1024 * 1024;
    private long _taken;

    /// <summary>Waits until there is room in memory for one more picture. Give it back by disposing it.</summary>
    public async Task<IDisposable> Room(long? size, CancellationToken stop)
    {
        var wanted = size ?? 1024 * 1024;
        while (Interlocked.Add(ref _taken, wanted) > LargestRoom && _taken != wanted)
        {
            Interlocked.Add(ref _taken, -wanted);
            await Task.Delay(30, stop);
        }
        return new Place(() => Interlocked.Add(ref _taken, -wanted));
    }

    private sealed class Place(Action leave) : IDisposable { public void Dispose() => leave(); }

    /// <summary>
    /// False on a Windows without the part for WebP pictures. Sites are then asked for the older kinds, which are quicker, and
    /// what comes as WebP all the same is opened by <see cref="WebP"/>.
    /// </summary>
    public static bool ReadsWebp { get; set; } = CanRead("UklGRhoAAABXRUJQVlA4TA0AAAAvAAAAEAcQERGIiP4HAA==");

    /// <summary>False on most Windows without an extra from the store. Pages are then kept from offering such pictures.</summary>
    public static bool ReadsAvif { get; set; } = CanRead("AAAAIGZ0eXBhdmlmAAAAAGF2aWZtaWYxbWlhZk1BMUIAAAD5bWV0YQAAAAAAAAAvaGRscgAAAAAAAAAAcGljdAAAAAAAAAAAAAAAAFBpY3R1cmVIYW5kbGVyAAAAAA5waXRtAAAAAAABAAAAHmlsb2MAAAAARAAAAQABAAAAAQAAASEAAAATAAAAKGlpbmYAAAAAAAEAAAAaaW5mZQIAAAAAAQAAYXYwMUNvbG9yAAAAAGppcHJwAAAAS2lwY28AAAAUaXNwZQAAAAAAAAAQAAAAEAAAABBwaXhpAAAAAAMICAgAAAAMYXYxQ4EADAAAAAATY29scm5jbHgAAgACAAIAAAAAF2lwbWEAAAAAAAAAAQABBAECgwQAAAAbbWRhdAoGGAz/2wCAMgkfAAAAWAAAQAU=");

    public static bool IsAvif(ReadOnlySpan<byte> file) => file.Length > 12 && (file[4..12].SequenceEqual("ftypavif"u8) || file[4..12].SequenceEqual("ftypavis"u8));

    /// <summary>Its size stands behind the word "ispe". There can be several, such as one for each tile.</summary>
    public static bool IsSmallAvif(ReadOnlySpan<byte> file)
    {
        var found = false;
        for (int at; (at = file.IndexOf("ispe"u8)) >= 0 && file.Length >= at + 16; file = file[(at + 16)..])
        {
            found = true;
            if (BinaryPrimitives.ReadUInt32BigEndian(file[(at + 8)..]) >= SmallestSide && BinaryPrimitives.ReadUInt32BigEndian(file[(at + 12)..]) >= SmallestSide) return false;
        }
        return found;
    }

    /// <summary>The kinds of pictures a browser asks for, without those that cannot be opened here.</summary>
    public static string Readable(string accept)
    {
        accept = accept.Replace("image/avif,", "").Replace("image/jxl,", "");
        return ReadsWebp ? accept : accept.Replace("image/webp,", "");
    }

    private static bool CanRead(string picture)
    {
        try { return BitmapFrame.Create(new MemoryStream(Convert.FromBase64String(picture)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).PixelWidth > 0; }
        catch (Exception e) when (e is NotSupportedException or IOException or System.Runtime.InteropServices.COMException or InvalidOperationException or ArgumentException) { return false; }
    }

    private Vit? _judge; // one for all threads, and only one picture at a time

    private void Work()
    {
        Net? net = null;
        byte[]? dots = null;
        float[]? picture = null;
        while (true)
        {
            // With nothing to look at for a while, the memory is given back.
            if (!_waiting.TryTake(out var next, net is null ? Timeout.Infinite : 15_000))
            {
                (net, dots, picture, next) = (null, null, null, null);
                lock (_waiting) _judge = null;
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true);
                continue;
            }
            var (file, address, strict, said) = (next.File, next.Address, next.Strict, next.Said);
            if (file is null) continue; // the browser has gone on without an answer
            net ??= new Net();
            dots ??= new byte[Vit.Side * Vit.Side * 4];
            picture ??= new float[Vit.Side * Vit.Side * 3];
            try
            {
                // Asked for by nobody, but some sites send it. What cannot be checked is not shown, except signs and buttons.
                if (!ReadsAvif && IsAvif(file)) { said.TrySetResult(!IsSmallAvif(file)); continue; }
                if (!ReadsWebp && WebP.Is(file)) file = WebP.ToBmp(file);
                said.TrySetResult(Open(file, dots, picture, Net.Side) && (GreenIsAdult ? picture[1] > 0.4f && picture[0] < 0.3f : Judge(net, file, dots, picture, strict, address)));
            }
            catch (Exception e) when (e is NotSupportedException or IOException or InvalidDataException or ArgumentException or InvalidOperationException or OverflowException or FormatException or System.Runtime.InteropServices.COMException or OutOfMemoryException)
            {
                said.TrySetResult(false);
            }
        }
    }

    /// <summary>
    /// The small net looks at every picture and takes about 10 ms. It is right often, but takes faces and folds of cloth for bodies, so it
    /// only says what is worth a second look: something of a body in it, and the colours of skin unless it is quite sure (dim light has few). The judge looks at those, in more detail.
    /// Where people post what they like (strict) it has to be less sure than in shops and news.
    /// </summary>
    /// <summary>For tests: every site is taken for one where people post what they like.</summary>
    public static bool AlwaysStrict { get; set; }

    private bool Judge(Net net, byte[] file, byte[] dots, float[] picture, bool strict, string? address)
    {
        var first = net.Look(picture.AsSpan(0, Net.Side * Net.Side * 3));
        var (body, skin, sure) = (first.Porn + first.Hentai + first.Sexy, 0f, 0f);
        if (body >= 0.1f && (skin = Skin(picture.AsSpan(0, Net.Side * Net.Side * 3))) >= (body >= 0.5f ? 0f : 0.2f) && Open(file, dots, picture, Vit.Side))
            lock (_waiting) sure = (_judge ??= new Vit()).Look(picture);
        strict |= AlwaysStrict;
        var adult = sure >= (strict ? 0.5f : 0.7f);
        var part = 0f;
        // People who are far away are only a few dots in the whole picture, so parts of it are looked at larger.
        if (strict && !adult && sure >= 0.09f)
            foreach (var place in Places)
            {
                if (!Open(file, dots, picture, Vit.Side, place)) break;
                lock (_waiting) part = Math.Max(part, (_judge ??= new Vit()).Look(picture));
                if (adult = part >= 0.5f) break;
            }
        Trace?.Invoke(FormattableString.Invariant($"{(adult ? "ADULT" : "fine")} body {body:0.00} skin {skin:0.00} judge {sure:0.000} part {part:0.000} {(strict ? "strict" : "mild")} | {address}"));
        return adult;
    }

    /// <summary>The part of the picture that has a colour that skin can have, from light to dark. All of it, if it has no colours.</summary>
    private static float Skin(ReadOnlySpan<float> picture)
    {
        int skin = 0, grey = 0, all = picture.Length / 3;
        for (var i = 0; i < picture.Length; i += 3)
        {
            var (r, g, b) = (picture[i], picture[i + 1], picture[i + 2]);
            var (most, least) = (Math.Max(r, Math.Max(g, b)), Math.Min(r, Math.Min(g, b)));
            if (most - least < 0.04f) grey++;
            else if (most > 0.2f && r >= g && g >= b * 0.85f && (most - least) / most is > 0.1f and < 0.75f && (g - b) < (r - b) * 0.85f) skin++;
        }
        return grey > all * 0.95 ? 1 : (float)skin / all;
    }

    /// <summary>False for pictures that are too small to show anything, such as signs and buttons.</summary>
    public static bool Open(byte[] file, byte[] dots, float[] picture, int side, (double X, double Y)? part = null)
    {
        var size = BitmapFrame.Create(new MemoryStream(file), BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
        int wide = size.PixelWidth, high = size.PixelHeight;
        if (part is { } p)
        {
            const double share = 0.6;
            var large = (int)Math.Ceiling(side / share);
            var piece = new BitmapImage();
            piece.BeginInit();
            piece.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            piece.CacheOption = BitmapCacheOption.OnLoad;
            (piece.DecodePixelWidth, piece.DecodePixelHeight) = (large, large);
            piece.StreamSource = new MemoryStream(file);
            piece.EndInit();
            new FormatConvertedBitmap(piece, PixelFormats.Bgr32, null, 0).CopyPixels(new Int32Rect((int)(p.X * large), (int)(p.Y * large), side, side), dots, side * 4, 0);
            Spread(dots, picture, side);
            return true;
        }
        if (wide < SmallestSide || high < SmallestSide || (long)wide * high > 80_000_000) return false;
        // The judge learned from the middle of pictures in their own shape, the small net from pictures pressed into a square.
        if (side == Vit.Side) (wide, high) = wide > high ? (Math.Max(side, (int)((long)wide * side / high)), side) : (side, Math.Max(side, (int)((long)high * side / wide)));
        else (wide, high) = (side, side);
        if (Math.Max(wide, high) > side * 6) (wide, high) = (side, side); // a strip
        var small = new BitmapImage();
        small.BeginInit();
        small.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        small.CacheOption = BitmapCacheOption.OnLoad;
        (small.DecodePixelWidth, small.DecodePixelHeight) = (wide, high);
        small.StreamSource = new MemoryStream(file);
        small.EndInit();
        var plain = new FormatConvertedBitmap(small, PixelFormats.Bgr32, null, 0);
        plain.CopyPixels(new Int32Rect((wide - side) / 2, (high - side) / 2, side, side), dots, side * 4, 0);
        Spread(dots, picture, side);
        return true;
    }

    // The middle first, as most things worth a picture are there, and then the corners. Each is six tenths wide and high.
    private static readonly (double X, double Y)[] Places = [(0.2, 0.2), (0, 0.4), (0.4, 0.4), (0, 0), (0.4, 0)];

    private static void Spread(byte[] dots, float[] picture, int side)
    {
        for (int i = 0, o = 0; i < side * side * 4; i += 4, o += 3)
            (picture[o], picture[o + 1], picture[o + 2]) = (dots[i + 2] / 255f, dots[i + 1] / 255f, dots[i] / 255f);
    }
}
