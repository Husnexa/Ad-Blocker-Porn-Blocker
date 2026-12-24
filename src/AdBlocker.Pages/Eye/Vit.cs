using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace AdBlocker.Pages.Eye;

/// <summary>
/// The judge for pictures that Net is not sure about: slower, and right far more often. judge.bin is nsfw-image-detection-384 by Marqo
/// (Apache 2.0, see LICENSE-Marqo beside it), a small vision transformer, made smaller by scripts/make_judge.py. For one thread.
/// </summary>
public sealed class Vit
{
    public const int Side = 384;
    private const int Grid = Side / 16, Tokens = Grid * Grid + 1, Width = 192, Heads = 3, Head = Width / Heads;
    private sealed record Norm(float[] Scale, float[] Bias);
    private sealed record Block(Norm First, Net.Layer Ask, Net.Layer Answer, Norm Second, Net.Layer Up, Net.Layer Down);

    private readonly float[] _start, _places;
    private readonly Net.Layer _patch, _head;
    private readonly Block[] _blocks = new Block[12];
    private readonly Norm _norm;
    private readonly float[] _x = new float[Tokens * Width], _y = new float[Tokens * Width], _patches = new float[Tokens * 768], _ask = new float[Tokens * Width * 3], _wide = new float[Tokens * 768];
    private readonly float[] _q = new float[Tokens * Head], _score = new float[Tokens * Row], _part = new float[Tokens * Head];
    // Net.Full writes 8 numbers at a time, so a row of 577 has room for 592; what is over stays 0.
    private const int Row = (Tokens + 15) / 16 * 16;
    private readonly Net.Layer _keys = new(new float[Head * Row], new float[Row], Head, Row), _values = new(new float[Row * Head], new float[Head], Row, Head);

    private static int Round(int n) => (n + 15) / 16 * 16;

    public Vit()
    {
        using var file = typeof(Vit).Assembly.GetManifestResourceStream("judge.bin")!;
        using var from = new BinaryReader(file);
        float[] Floats(int n) { var a = new float[n]; from.BaseStream.ReadExactly(MemoryMarshal.AsBytes(a.AsSpan())); return a; }
        Net.Layer Layer(int ins, int outs)
        {
            var scale = Floats(outs);
            var rows = from.ReadBytes(ins * outs);
            var panels = new float[ins * Round(outs)];
            for (var o = 0; o < outs; o++)
                for (var c = 0; c < ins; c++) panels[o / 16 * 16 * ins + c * 16 + o % 16] = (sbyte)rows[o * ins + c] * scale[o];
            var bias = Floats(outs);
            Array.Resize(ref bias, Round(outs));
            return new(panels, bias, ins, outs);
        }
        Norm Even() => new(Floats(Width), Floats(Width));
        (_start, _places, _patch) = (Floats(Width), Floats(Tokens * Width), Layer(768, Width));
        for (var i = 0; i < _blocks.Length; i++) _blocks[i] = new(Even(), Layer(Width, Width * 3), Layer(Width, Width), Even(), Layer(Width, 768), Layer(768, Width));
        (_norm, _head) = (Even(), Layer(Width, 2));
        if (file.Position != file.Length) throw new InvalidDataException("judge.bin does not fit.");
    }

    /// <summary>How sure it is that this is adult, from 0 to 1.</summary>
    /// <param name="picture">Red, green and blue from 0 to 1, row by row.</param>
    public float Look(ReadOnlySpan<float> picture)
    {
        for (var p = 0; p < Grid * Grid; p++)
            for (var y = 0; y < 16; y++)
            {
                var at = ((p / Grid * 16 + y) * Side + p % Grid * 16) * 3;
                for (var x = 0; x < 16; x++)
                    for (var c = 0; c < 3; c++) _patches[p * 768 + c * 256 + y * 16 + x] = picture[at + x * 3 + c] * 2 - 1;
            }
        Net.Full(_patches, Grid * Grid, _patch, _y, false);
        _start.CopyTo(_x, 0);
        Array.Copy(_y, 0, _x, Width, Grid * Grid * Width);
        Add(_x, _places);
        foreach (var block in _blocks)
        {
            Even(_x, block.First, _y);
            Net.Full(_y, Tokens, block.Ask, _ask, false);
            for (var h = 0; h < Heads; h++) Attend(h);
            Net.Full(_y, Tokens, block.Answer, _ask, false);
            Add(_x, _ask);
            Even(_x, block.Second, _y);
            Net.Full(_y, Tokens, block.Up, _wide, false);
            Gelu(_wide);
            Net.Full(_wide, Tokens, block.Down, _y, false);
            Add(_x, _y);
        }
        Even(_x, _norm, _y);
        Span<float> said = stackalloc float[2];
        for (var o = 0; o < 2; o++)
        {
            said[o] = _head.Bias[o];
            for (var c = 0; c < Width; c++) said[o] += _y[c] * _head.Kernel[c * 16 + o];
        }
        return 1 / (1 + MathF.Exp(said[1] - said[0]));
    }

    /// <summary>One head: from _ask into its columns of _y.</summary>
    private void Attend(int head)
    {
        const float scale = 0.125f; // one over the root of 64
        for (var t = 0; t < Tokens; t++)
        {
            var row = _ask.AsSpan(t * Width * 3);
            for (var c = 0; c < Head; c++)
            {
                _q[t * Head + c] = row[head * Head + c] * scale;
                _keys.Kernel[t / 16 * 16 * Head + c * 16 + t % 16] = row[Width + head * Head + c];
                _values.Kernel[c / 16 * 16 * Row + t * 16 + c % 16] = row[Width * 2 + head * Head + c];
            }
        }
        Net.Full(_q, Tokens, _keys, _score, false);
        for (var t = 0; t < Tokens; t++) Soft(_score.AsSpan(t * Row, Tokens));
        Net.Full(_score, Tokens, _values, _part, false);
        for (var t = 0; t < Tokens; t++) _part.AsSpan(t * Head, Head).CopyTo(_y.AsSpan(t * Width + head * Head));
    }

    private static void Soft(Span<float> row)
    {
        var most = float.NegativeInfinity;
        foreach (var v in row) most = Math.Max(most, v);
        var top = Vector256.Create(most);
        var sum = Vector256<float>.Zero;
        var i = 0;
        ref var at = ref MemoryMarshal.GetReference(row);
        for (; i + 8 <= row.Length; i += 8)
        {
            var e = Exp(Vector256.LoadUnsafe(ref at, (nuint)i) - top);
            e.StoreUnsafe(ref at, (nuint)i);
            sum += e;
        }
        var all = Vector256.Sum(sum);
        for (; i < row.Length; i++) all += row[i] = MathF.Exp(row[i] - most);
        var part = Vector256.Create(1 / all);
        for (i = 0; i + 8 <= row.Length; i += 8) (Vector256.LoadUnsafe(ref at, (nuint)i) * part).StoreUnsafe(ref at, (nuint)i);
        for (; i < row.Length; i++) row[i] /= all;
    }

    private static Vector256<float> Exp(Vector256<float> x)
    {
        x = Vector256.Max(x, Vector256.Create(-87f)) * 1.44269504f;
        var whole = Vector256.Floor(x);
        var f = (x - whole) * 0.693147181f;
        var p = Vector256.Create(1f / 5040);
        p = p * f + Vector256.Create(1f / 720);
        p = p * f + Vector256.Create(1f / 120);
        p = p * f + Vector256.Create(1f / 24);
        p = p * f + Vector256.Create(1f / 6);
        p = p * f + Vector256.Create(0.5f);
        p = p * f + Vector256<float>.One;
        p = p * f + Vector256<float>.One;
        return p * Vector256.ShiftLeft(Vector256.ConvertToInt32(whole) + Vector256.Create(127), 23).AsSingle();
    }

    private static void Gelu(float[] all)
    {
        ref var at = ref MemoryMarshal.GetArrayDataReference(all);
        for (var i = 0; i < all.Length; i += 8) // 768 for each token
        {
            var x = Vector256.LoadUnsafe(ref at, (nuint)i);
            var z = Vector256.Abs(x) * 0.707106781f;
            var t = Vector256<float>.One / (Vector256<float>.One + z * 0.3275911f);
            var p = Vector256.Create(1.061405429f);
            p = p * t + Vector256.Create(-1.453152027f);
            p = p * t + Vector256.Create(1.421413741f);
            p = p * t + Vector256.Create(-0.284496736f);
            p = p * t + Vector256.Create(0.254829592f);
            // What is missing to a whole, for the size of x
            var rest = p * t * Exp(-z * z) * 0.5f;
            var below = Vector256.LessThan(x, Vector256<float>.Zero);
            (x * Vector256.ConditionalSelect(below, rest, Vector256<float>.One - rest)).StoreUnsafe(ref at, (nuint)i);
        }
    }

    private static void Even(float[] from, Norm norm, float[] to)
    {
        for (var t = 0; t < from.Length; t += Width)
        {
            var row = from.AsSpan(t, Width);
            float mean = 0, spread = 0;
            foreach (var v in row) mean += v / Width;
            foreach (var v in row) spread += (v - mean) * (v - mean) / Width;
            var part = 1 / MathF.Sqrt(spread + 1e-6f);
            for (var c = 0; c < Width; c++) to[t + c] = (row[c] - mean) * part * norm.Scale[c] + norm.Bias[c];
        }
    }

    private static void Add(float[] to, float[] more)
    {
        ref var a = ref MemoryMarshal.GetArrayDataReference(to);
        ref var b = ref MemoryMarshal.GetArrayDataReference(more);
        for (nuint i = 0; i < Tokens * Width; i += 8) (Vector256.LoadUnsafe(ref a, i) + Vector256.LoadUnsafe(ref b, i)).StoreUnsafe(ref a, i);
    }
}
