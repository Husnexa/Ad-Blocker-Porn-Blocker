using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using System.Text.Json;

namespace AdBlocker.Pages.Eye;

/// <summary>
/// Reckons what is in a picture of 224 x 224, on this PC and without other libraries. The numbers in weights.bin are those of
/// NSFWJS (MIT, see LICENSE-NSFWJS beside it), a MobileNet V2. One instance is for one thread; the weights are shared.
/// </summary>
public sealed class Net
{
    public const int Side = 224;
    public readonly record struct Seen(float Drawing, float Hentai, float Neutral, float Porn, float Sexy);

    /// <param name="Kernel">For a full layer: panels of 16 outputs. For a depthwise one: 9 rows of all channels.</param>
    internal sealed record Layer(float[] Kernel, float[] Bias, int In, int Out);
    private sealed record Block(Layer? Expand, Layer Depth, Layer Project, int Stride);
    private sealed record Weights(Layer First, Block[] Blocks, Layer Last, Layer[] Dense);

    // Shared as long as somebody uses them, and then given back.
    private static readonly WeakReference<Weights?> Shared = new(null);
    private readonly Weights _w = Get();
    private float[] _a = new float[112 * 112 * 96], _b = new float[112 * 112 * 96];
    private readonly float[] _patches = new float[112 * 112 * 27], _kept = new float[56 * 56 * 24];

    /// <param name="picture">Red, green and blue from 0 to 1, row by row.</param>
    public Seen Look(ReadOnlySpan<float> picture)
    {
        // The first layer looks at 3 x 3 dots at a time. Laid out side by side, it is a full layer with 27 inputs.
        const int half = Side / 2;
        Array.Clear(_patches);
        for (var y = 0; y < half; y++)
            for (var x = 0; x < half; x++)
                for (var row = 0; row < 3 && y * 2 + row < Side; row++)
                {
                    var count = Math.Min(3, Side - x * 2) * 3;
                    picture.Slice(((y * 2 + row) * Side + x * 2) * 3, count).CopyTo(_patches.AsSpan((y * half + x) * 27 + row * 9));
                }
        Full(_patches, half * half, _w.First, _a, true);

        var side = half;
        foreach (var block in _w.Blocks)
        {
            var stays = block.Stride == 1 && block.Expand is not null && block.Expand.In == block.Project.Out;
            var size = side * side * block.Project.Out;
            if (stays) Array.Copy(_a, _kept, size);
            if (block.Expand is not null) { Full(_a, side * side, block.Expand, _b, true); (_a, _b) = (_b, _a); }
            var next = side / block.Stride;
            Depthwise(_a, side, next, block.Stride, block.Depth, _b);
            side = next;
            Full(_b, side * side, block.Project, _a, false);
            if (stays) for (var i = 0; i < size; i++) _a[i] += _kept[i];
        }
        Full(_a, side * side, _w.Last, _b, true);

        var now = new float[_w.Last.Out];
        for (var at = 0; at < side * side; at++)
            for (var c = 0; c < now.Length; c++) now[c] += _b[at * now.Length + c] / (side * side);
        for (var i = 0; i < _w.Dense.Length; i++)
        {
            var layer = _w.Dense[i];
            var then = new float[layer.Out];
            for (var o = 0; o < layer.Out; o++)
            {
                var sum = layer.Bias[o];
                for (var c = 0; c < layer.In; c++) sum += now[c] * layer.Kernel[c * layer.Out + o];
                then[o] = i < _w.Dense.Length - 1 ? Math.Max(sum, 0) : sum;
            }
            now = then;
        }
        var top = now.Max();
        var parts = now.Select(v => MathF.Exp(v - top)).ToArray();
        var all = parts.Sum();
        return new(parts[0] / all, parts[1] / all, parts[2] / all, parts[3] / all, parts[4] / all);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<float> Add(Vector256<float> sum, Vector256<float> a, Vector256<float> b) =>
        Fma.IsSupported ? Fma.MultiplyAdd(a, b, sum) : sum + a * b;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<float> Bend(Vector256<float> v, bool bend) =>
        bend ? Vector256.Min(Vector256.Max(v, Vector256<float>.Zero), Vector256.Create(6f)) : v;

    /// <summary>Every output from all inputs, for each place by itself: four places and 16 outputs at a time.</summary>
    internal static void Full(float[] from, int places, Layer layer, float[] to, bool bend)
    {
        var (ins, outs) = (layer.In, layer.Out);
        if (from.Length < places * ins || to.Length < places * outs || outs % 8 != 0) throw new ArgumentException("too small");
        ref var x = ref MemoryMarshal.GetArrayDataReference(from);
        ref var y = ref MemoryMarshal.GetArrayDataReference(to);
        for (int o = 0, panel = 0; o < outs; o += 16, panel += ins * 16)
        {
            ref var k = ref layer.Kernel[panel];
            var b0 = Vector256.LoadUnsafe(ref layer.Bias[o]);
            var b1 = Vector256.LoadUnsafe(ref layer.Bias[o + 8]);
            var both = outs - o > 8;
            for (var p = 0; p < places; p += 4)
            {
                var rows = Math.Min(4, places - p);
                // Rows that are not there repeat the first one and are not stored.
                ref var x0 = ref Unsafe.Add(ref x, p * ins);
                ref var x1 = ref Unsafe.Add(ref x, (rows > 1 ? p + 1 : p) * ins);
                ref var x2 = ref Unsafe.Add(ref x, (rows > 2 ? p + 2 : p) * ins);
                ref var x3 = ref Unsafe.Add(ref x, (rows > 3 ? p + 3 : p) * ins);
                Vector256<float> s00 = b0, s01 = b1, s10 = b0, s11 = b1, s20 = b0, s21 = b1, s30 = b0, s31 = b1;
                for (var c = 0; c < ins; c++)
                {
                    var k0 = Vector256.LoadUnsafe(ref k, (nuint)(c * 16));
                    var k1 = Vector256.LoadUnsafe(ref k, (nuint)(c * 16 + 8));
                    var v = Vector256.Create(Unsafe.Add(ref x0, c)); s00 = Add(s00, v, k0); s01 = Add(s01, v, k1);
                    v = Vector256.Create(Unsafe.Add(ref x1, c)); s10 = Add(s10, v, k0); s11 = Add(s11, v, k1);
                    v = Vector256.Create(Unsafe.Add(ref x2, c)); s20 = Add(s20, v, k0); s21 = Add(s21, v, k1);
                    v = Vector256.Create(Unsafe.Add(ref x3, c)); s30 = Add(s30, v, k0); s31 = Add(s31, v, k1);
                }
                Store(ref y, p, s00, s01);
                if (rows > 1) Store(ref y, p + 1, s10, s11);
                if (rows > 2) Store(ref y, p + 2, s20, s21);
                if (rows > 3) Store(ref y, p + 3, s30, s31);

                void Store(ref float y, int place, Vector256<float> first, Vector256<float> second)
                {
                    Bend(first, bend).StoreUnsafe(ref y, (nuint)(place * outs + o));
                    if (both) Bend(second, bend).StoreUnsafe(ref y, (nuint)(place * outs + o + 8));
                }
            }
        }
    }

    /// <summary>Each channel by itself from 3 x 3 places. With a step of two, the border is only below and to the right.</summary>
    private static void Depthwise(float[] from, int side, int next, int stride, Layer layer, float[] to)
    {
        var channels = layer.Out;
        if (from.Length < side * side * channels || to.Length < next * next * channels) throw new ArgumentException("too small");
        ref var x = ref MemoryMarshal.GetArrayDataReference(from);
        ref var y = ref MemoryMarshal.GetArrayDataReference(to);
        ref var k = ref MemoryMarshal.GetArrayDataReference(layer.Kernel);
        ref var bias = ref MemoryMarshal.GetArrayDataReference(layer.Bias);
        var before = stride == 1 ? 1 : 0;
        Span<int> places = stackalloc int[9], kernels = stackalloc int[9];
        for (var row = 0; row < next; row++)
            for (var column = 0; column < next; column++)
            {
                var count = 0;
                for (var t = 0; t < 9; t++)
                {
                    int r = row * stride - before + t / 3, c = column * stride - before + t % 3;
                    if (r < 0 || c < 0 || r >= side || c >= side) continue;
                    places[count] = (r * side + c) * channels;
                    kernels[count++] = t * channels;
                }
                var at = (row * next + column) * channels;
                for (var c = 0; c < channels; c += 8)
                {
                    var sum = Vector256.LoadUnsafe(ref bias, (nuint)c);
                    for (var t = 0; t < count; t++)
                        sum = Add(sum, Vector256.LoadUnsafe(ref x, (nuint)(places[t] + c)), Vector256.LoadUnsafe(ref k, (nuint)(kernels[t] + c)));
                    Bend(sum, true).StoreUnsafe(ref y, (nuint)(at + c));
                }
            }
    }

    private static Stream Part(string name) => typeof(Net).Assembly.GetManifestResourceStream(name)!;

    private static Weights Get()
    {
        lock (Shared)
        {
            if (Shared.TryGetTarget(out var known)) return known;
            var read = Read();
            Shared.SetTarget(read);
            return read;
        }
    }

    private static Weights Read()
    {
        using var file = Part("eye.bin");
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        using var plan = JsonDocument.Parse(Part("eye.json"));
        var numbers = new Dictionary<string, float[]>();
        var at = 0;
        foreach (var w in plan.RootElement.GetProperty("weightsManifest")[0].GetProperty("weights").EnumerateArray())
        {
            var made = new float[w.GetProperty("shape").EnumerateArray().Aggregate(1, (n, d) => n * d.GetInt32())];
            var packed = w.GetProperty("quantization"); // one byte for each number
            var (least, step) = (packed.GetProperty("min").GetSingle(), packed.GetProperty("scale").GetSingle());
            for (var i = 0; i < made.Length; i++) made[i] = bytes[at++] * step + least;
            numbers[w.GetProperty("name").GetString()!] = made;
        }
        if (at != bytes.Length) throw new InvalidDataException("weights.bin does not fit.");

        // The layer that evens out the numbers is worked into the one before it.
        (float[] Scale, float[] Bias) Even(string name)
        {
            float[] gamma = numbers[name + "/gamma"], beta = numbers[name + "/beta"], mean = numbers[name + "/moving_mean"], spread = numbers[name + "/moving_variance"];
            var scale = gamma.Select((g, i) => g / MathF.Sqrt(spread[i] + 0.001f)).ToArray();
            return (scale, beta.Select((b, i) => b - mean[i] * scale[i]).ToArray());
        }
        Layer Full(string name, string even)
        {
            var kernel = numbers[name + "/kernel"];
            var (scale, bias) = Even(even);
            int outs = scale.Length, ins = kernel.Length / outs, wide = (outs + 15) / 16 * 16;
            var panels = new float[ins * wide];
            for (var c = 0; c < ins; c++)
                for (var o = 0; o < outs; o++) panels[o / 16 * 16 * ins + c * 16 + o % 16] = kernel[c * outs + o] * scale[o];
            Array.Resize(ref bias, wide);
            return new(panels, bias, ins, outs);
        }
        Layer Depth(string name)
        {
            var (scale, bias) = Even(name + "_BN");
            return new(numbers[name + "/depthwise_kernel"].Select((v, i) => v * scale[i % scale.Length]).ToArray(), bias, scale.Length, scale.Length);
        }
        var blocks = Enumerable.Range(0, 17).Select(i =>
        {
            var name = i == 0 ? "expanded_conv" : $"block_{i}";
            return new Block(i == 0 ? null : Full(name + "_expand", name + "_expand_BN"), Depth(name + "_depthwise"), Full(name + "_project", name + "_project_BN"), i is 1 or 3 or 6 or 13 ? 2 : 1);
        }).ToArray();
        var dense = new[] { "dense_1", "dense_2", "dense_3" }.Select(n => new Layer(numbers[n + "/kernel"], numbers[n + "/bias"], numbers[n + "/kernel"].Length / numbers[n + "/bias"].Length, numbers[n + "/bias"].Length)).ToArray();
        return new(Full("Conv1", "bn_Conv1"), blocks, Full("Conv_1", "Conv_1_bn"), dense);
    }
}
