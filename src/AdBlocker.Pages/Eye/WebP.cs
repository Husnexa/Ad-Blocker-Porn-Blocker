using System.Buffers.Binary;
using System.Numerics;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AdBlocker.Pages.Eye;

/// <summary>
/// Opens WebP pictures on a Windows that lacks the part for them, as RFC 6386 (lossy) and RFC 9649 (lossless) describe them.
/// Only to be looked at by the net: of an animation the first picture, without transparency and without smoothing the edges of blocks.
/// </summary>
public static class WebP
{
    private const long MostDots = 40_000_000;

    public static bool Is(ReadOnlySpan<byte> file) => file.Length > 20 && file[..4].SequenceEqual("RIFF"u8) && file[8..12].SequenceEqual("WEBP"u8);

    /// <summary>The same picture in a form that every Windows can open. Throws if it is damaged.</summary>
    public static byte[] ToBmp(byte[] file)
    {
        var (dots, wide, high) = Open(file);
        // Nobody looks at more dots than this, and a large photo would take much memory.
        var less = Math.Max(1, Math.Min(wide, high) / 900);
        if (less > 1)
        {
            int w = wide / less, h = high / less;
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                {
                    uint r = 0, g = 0, b = 0;
                    for (var j = 0; j < less; j++)
                        for (var i = 0; i < less; i++) { var d = dots[(y * less + j) * wide + x * less + i]; r += d >> 16 & 255; g += d >> 8 & 255; b += d & 255; }
                    var n = (uint)(less * less);
                    dots[y * w + x] = r / n << 16 | g / n << 8 | b / n; // never ahead of what is still to be read
                }
            (wide, high) = (w, h);
        }
        var bmp = new BmpBitmapEncoder();
        bmp.Frames.Add(BitmapFrame.Create(BitmapSource.Create(wide, high, 96, 96, PixelFormats.Bgr32, null, dots, wide * 4)));
        var all = new MemoryStream();
        bmp.Save(all);
        return all.ToArray();
    }

    /// <summary>Blue, green, red and nothing for each dot.</summary>
    public static (uint[] Dots, int Wide, int High) Open(byte[] file)
    {
        try
        {
            if (!Is(file)) throw new InvalidDataException("No WebP.");
            return Parts(file.AsMemory(12), false);
        }
        catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException) { throw new InvalidDataException("The picture is damaged.", e); }
    }

    private static (uint[], int, int) Parts(ReadOnlyMemory<byte> rest, bool ofAnimation)
    {
        while (rest.Length > 8)
        {
            var name = rest.Span[..4];
            var length = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(rest.Span[4..]), rest.Length - 8);
            var inside = rest.Slice(8, length);
            if (name.SequenceEqual("VP8 "u8)) return new Lossy(inside.ToArray()).Read();
            if (name.SequenceEqual("VP8L"u8)) return new Lossless(inside.ToArray()).Read();
            if (name.SequenceEqual("ANMF"u8) && !ofAnimation) return Parts(inside[16..], true);
            rest = rest[Math.Min(rest.Length, 8 + length + (length & 1))..];
        }
        throw new InvalidDataException("There is no picture in it.");
    }

    private static void Allow(int wide, int high)
    {
        if (wide == 0 || high == 0 || (long)wide * high > MostDots) throw new InvalidDataException("Too large.");
    }

    /// <summary>Reads single bits, each with a chance of being 0 (of 256).</summary>
    private sealed class Bits(byte[] all, int at, int end)
    {
        private ulong _value;
        private int _range = 254, _left = -8, _at = at;

        public int Next(int chance)
        {
            while (_left < 0) { _value = (_value << 8) | (_at < end ? all[_at++] : (byte)0); _left += 8; }
            var split = (_range * chance) >> 8;
            int bit, range;
            if ((int)(_value >> _left) > split) { bit = 1; range = _range - split; _value -= (ulong)(split + 1) << _left; }
            else { bit = 0; range = split + 1; }
            var shift = 7 ^ BitOperations.Log2((uint)range);
            _left -= shift;
            _range = (range << shift) - 1;
            return bit;
        }

        public bool Yes(int chance = 128) => Next(chance) == 1;
        public int Number(int bits) { var n = 0; while (bits-- > 0) n = n << 1 | Next(128); return n; }
        public int Signed(int bits) { var n = Number(bits); return Yes() ? -n : n; }
        public int Maybe(int bits) => Yes() ? Signed(bits) : 0;
    }

    private sealed class Lossy(byte[] all)
    {
        private readonly byte[] _chances = (byte[])Usual.Clone();
        private readonly short[] _c = new short[25 * 16];

        public (uint[], int, int) Read()
        {
            var tag = all[0] | all[1] << 8 | all[2] << 16;
            if ((tag & 1) != 0 || all[3] != 0x9d || all[4] != 1 || all[5] != 0x2a) throw new InvalidDataException("No first picture.");
            int wide = (all[6] | all[7] << 8) & 0x3fff, high = (all[8] | all[9] << 8) & 0x3fff;
            Allow(wide, high);
            var size = tag >> 5;
            var b = new Bits(all, 10, Math.Min(all.Length, 10 + size));
            b.Number(2);
            var segments = b.Yes(); var map = false; var absolute = false;
            var change = new int[4]; int[] tree = [255, 255, 255];
            if (segments)
            {
                map = b.Yes();
                if (b.Yes())
                {
                    absolute = b.Yes();
                    for (var i = 0; i < 4; i++) change[i] = b.Maybe(7);
                    for (var i = 0; i < 4; i++) b.Maybe(6);
                }
                if (map) for (var i = 0; i < 3; i++) if (b.Yes()) tree[i] = b.Number(8);
            }
            b.Number(10);
            if (b.Yes() && b.Yes()) for (var i = 0; i < 8; i++) b.Maybe(6);
            var count = 1 << b.Number(2);
            var quant = b.Number(7);
            int d1 = b.Maybe(4), d2 = b.Maybe(4), a2 = b.Maybe(4), d3 = b.Maybe(4), a3 = b.Maybe(4);
            var steps = new int[4][];
            for (var i = 0; i < 4; i++)
            {
                var q = Math.Clamp(!segments ? quant : absolute ? change[i] : quant + change[i], 0, 127);
                int D(int more) => Dc[Math.Clamp(q + more, 0, 127)];
                int A(int more) => Ac[Math.Clamp(q + more, 0, 127)];
                steps[i] = [D(d1), A(0), D(d2) * 2, Math.Max(A(a2) * 155 / 100, 8), Math.Min(D(d3), 132), A(a3)];
            }
            b.Yes();
            for (var i = 0; i < _chances.Length; i++) if (b.Yes(Renewed[i])) _chances[i] = (byte)b.Number(8);
            var mayBeEmpty = b.Yes();
            var empty = mayBeEmpty ? b.Number(8) : 0;

            var parts = new Bits[count];
            var at = 10 + size + 3 * (count - 1);
            for (var i = 0; i < count; i++)
            {
                var o = 10 + size + 3 * i;
                var end = i == count - 1 ? all.Length : Math.Min(all.Length, at + (all[o] | all[o + 1] << 8 | all[o + 2] << 16));
                parts[i] = new Bits(all, at, end);
                at = end;
            }

            int w = (wide + 15) / 16, h = (high + 15) / 16;
            Plane y = new(w * 16, h * 16), u = new(w * 8, h * 8), v = new(w * 8, h * 8);
            var topModes = new int[w * 4]; var top = new byte[w, 9]; // which blocks above had something: 4 of light, 2 and 2 of colour, 1 of the sums
            Span<int> modes = stackalloc int[16]; Span<byte> corner = stackalloc byte[4];
            for (var my = 0; my < h; my++)
            {
                var leftModes = new int[4]; var left = new byte[9]; var p = parts[my & (count - 1)];
                for (var mx = 0; mx < w; mx++)
                {
                    var segment = !map ? 0 : b.Yes(tree[0]) ? 2 + b.Next(tree[2]) : b.Next(tree[1]);
                    var nothing = mayBeEmpty && b.Yes(empty);
                    var small = !b.Yes(145);
                    var mode = 0;
                    if (small)
                        for (var i = 0; i < 16; i++)
                            modes[i] = topModes[mx * 4 + i % 4] = leftModes[i / 4] = SmallMode(b, (topModes[mx * 4 + i % 4] * 10 + leftModes[i / 4]) * 9);
                    else
                    {
                        mode = b.Yes(156) ? b.Yes() ? 1 : 3 : b.Yes(163) ? 2 : 0;
                        for (var i = 0; i < 4; i++) topModes[mx * 4 + i] = leftModes[i] = mode;
                    }
                    var colour = !b.Yes(142) ? 0 : !b.Yes(114) ? 2 : b.Yes(183) ? 1 : 3;

                    var step = steps[segment];
                    Array.Clear(_c);
                    if (nothing)
                        for (var i = 0; i < (small ? 8 : 9); i++) top[mx, i] = left[i] = 0;
                    else
                    {
                        var first = 0;
                        if (!small)
                        {
                            top[mx, 8] = left[8] = Block(p, 1, top[mx, 8] + left[8], 0, 24 * 16, step[2], step[3]);
                            Sums();
                            first = 1;
                        }
                        for (var i = 0; i < 16; i++) top[mx, i % 4] = left[i / 4] = Block(p, small ? 3 : 0, top[mx, i % 4] + left[i / 4], first, i * 16, step[0], step[1]);
                        for (var i = 0; i < 8; i++)
                        {
                            int side = 4 + i / 4 * 2, column = side + i % 2, row = side + i / 2 % 2;
                            top[mx, column] = left[row] = Block(p, 2, top[mx, column] + left[row], 0, (16 + i) * 16, step[4], step[5]);
                        }
                    }

                    if (small)
                    {
                        // What lies to the upper right of the large block serves all four rows of its last column.
                        for (var i = 0; i < 4; i++) corner[i] = my == 0 ? (byte)127 : y[Math.Min(mx * 16 + 16 + i, mx == w - 1 ? mx * 16 + 15 : int.MaxValue), my * 16 - 1];
                        for (var i = 0; i < 16; i++) { y.Small(mx * 16 + i % 4 * 4, my * 16 + i / 4 * 4, modes[i], i % 4 == 3, corner); y.Add(mx * 16 + i % 4 * 4, my * 16 + i / 4 * 4, _c, i * 16); }
                    }
                    else
                    {
                        y.Large(mx, my, 16, mode);
                        for (var i = 0; i < 16; i++) y.Add(mx * 16 + i % 4 * 4, my * 16 + i / 4 * 4, _c, i * 16);
                    }
                    u.Large(mx, my, 8, colour);
                    v.Large(mx, my, 8, colour);
                    for (var i = 0; i < 4; i++)
                    {
                        u.Add(mx * 8 + i % 2 * 4, my * 8 + i / 2 * 4, _c, (16 + i) * 16);
                        v.Add(mx * 8 + i % 2 * 4, my * 8 + i / 2 * 4, _c, (20 + i) * 16);
                    }
                }
            }

            var dots = new uint[wide * high];
            for (var j = 0; j < high; j++)
                for (var i = 0; i < wide; i++)
                {
                    int light = (y[i, j] - 16) * 76309, cb = u[i / 2, j / 2] - 128, cr = v[i / 2, j / 2] - 128;
                    dots[j * wide + i] = (uint)(Byte((light + cr * 104597) >> 16) << 16 | Byte((light - cb * 25675 - cr * 53279) >> 16) << 8 | Byte((light + cb * 132201) >> 16));
                }
            return (dots, wide, high);
        }

        private static int SmallMode(Bits b, int at)
        {
            ReadOnlySpan<byte> c = SmallModes.AsSpan(at, 9);
            if (!b.Yes(c[0])) return 0;
            if (!b.Yes(c[1])) return 1;
            if (!b.Yes(c[2])) return 2;
            if (!b.Yes(c[3])) return !b.Yes(c[4]) ? 3 : !b.Yes(c[5]) ? 4 : 5;
            return !b.Yes(c[6]) ? 6 : !b.Yes(c[7]) ? 7 : !b.Yes(c[8]) ? 8 : 9;
        }

        private static ReadOnlySpan<byte> Order => [0, 1, 4, 8, 5, 2, 3, 6, 9, 12, 13, 10, 7, 11, 14, 15];
        private static ReadOnlySpan<byte> Bands => [0, 1, 2, 3, 6, 4, 5, 6, 6, 6, 6, 6, 6, 6, 6, 7];
        private static readonly byte[][] LargeNumbers = [[173, 148, 140], [176, 155, 140, 135], [180, 157, 141, 134, 130], [254, 254, 243, 230, 196, 177, 153, 140, 133, 130, 129]];

        private byte Block(Bits b, int kind, int context, int first, int to, int dc, int ac)
        {
            var n = first;
            int At(int band, int c) => ((kind * 8 + band) * 3 + c) * 11;
            var p = At(Bands[n], context);
            while (n < 16 && b.Yes(_chances[p]))
            {
                while (!b.Yes(_chances[p + 1])) { if (++n == 16) return 1; p = At(Bands[n], 0); }
                int value, next = 2;
                if (!b.Yes(_chances[p + 2])) value = next = 1;
                else if (!b.Yes(_chances[p + 3])) value = !b.Yes(_chances[p + 4]) ? 2 : 3 + b.Next(_chances[p + 5]);
                else if (!b.Yes(_chances[p + 6])) value = !b.Yes(_chances[p + 7]) ? 5 + b.Next(159) : 7 + 2 * b.Next(165) + b.Next(145);
                else
                {
                    var high = b.Next(_chances[p + 8]);
                    var size = 2 * high + b.Next(_chances[p + 9 + high]);
                    value = 0;
                    foreach (var c in LargeNumbers[size]) value = value * 2 + b.Next(c);
                    value += 3 + (8 << size);
                }
                _c[to + Order[n]] = (short)((b.Yes() ? -value : value) * (n > 0 ? ac : dc));
                if (++n < 16) p = At(Bands[n], next);
            }
            return n > first ? (byte)1 : (byte)0;
        }

        /// <summary>The mean values of the 16 blocks are packed once more.</summary>
        private void Sums()
        {
            Span<int> t = stackalloc int[16];
            var c = _c.AsSpan(24 * 16, 16);
            for (var i = 0; i < 4; i++)
            {
                int a0 = c[i] + c[12 + i], a1 = c[4 + i] + c[8 + i], a2 = c[4 + i] - c[8 + i], a3 = c[i] - c[12 + i];
                (t[i], t[8 + i], t[4 + i], t[12 + i]) = (a0 + a1, a0 - a1, a3 + a2, a3 - a2);
            }
            for (var i = 0; i < 4; i++)
            {
                int d = t[i * 4] + 3, a0 = d + t[i * 4 + 3], a1 = t[i * 4 + 1] + t[i * 4 + 2], a2 = t[i * 4 + 1] - t[i * 4 + 2], a3 = d - t[i * 4 + 3];
                (_c[i * 64], _c[i * 64 + 16], _c[i * 64 + 32], _c[i * 64 + 48]) = ((short)((a0 + a1) >> 3), (short)((a3 + a2) >> 3), (short)((a0 - a1) >> 3), (short)((a3 - a2) >> 3));
            }
        }
    }

    private static int Byte(int n) => n < 0 ? 0 : n > 255 ? 255 : n;

    /// <summary>One colour of the picture, with the row above and the column to the left that the first blocks lean on.</summary>
    private sealed class Plane
    {
        private readonly byte[] _d;
        private readonly int _row;
        public Plane(int wide, int high)
        {
            _row = wide + 1;
            _d = new byte[_row * (high + 1)];
            for (var j = 1; j <= high; j++) _d[j * _row] = 129;
            _d.AsSpan(0, _row).Fill(127);
        }
        public byte this[int x, int y] => _d[(y + 1) * _row + x + 1];

        /// <summary>0 mean, 1 slope, 2 from above, 3 from the left.</summary>
        public void Large(int mx, int my, int side, int mode)
        {
            var at = (my * side + 1) * _row + mx * side + 1;
            var above = _d.AsSpan(at - _row, side);
            if (mode == 0)
            {
                int sum = 0, count = 0;
                if (my > 0) { foreach (var b in above) sum += b; count += side; }
                if (mx > 0) { for (var j = 0; j < side; j++) sum += _d[at + j * _row - 1]; count += side; }
                var mean = (byte)(count == 0 ? 128 : (sum + count / 2) / count);
                for (var j = 0; j < side; j++) _d.AsSpan(at + j * _row, side).Fill(mean);
                return;
            }
            var corner = _d[at - _row - 1];
            for (var j = 0; j < side; j++)
            {
                var row = _d.AsSpan(at + j * _row, side);
                var left = _d[at + j * _row - 1];
                if (mode == 2) above.CopyTo(row);
                else if (mode == 3) row.Fill(left);
                else for (var i = 0; i < side; i++) row[i] = (byte)Byte(left + above[i] - corner);
            }
        }

        public void Small(int x, int y, int mode, bool last, ReadOnlySpan<byte> right)
        {
            var at = (y + 1) * _row + x + 1;
            int o = at - _row, X = _d[o - 1], A = _d[o], B = _d[o + 1], C = _d[o + 2], D = _d[o + 3];
            int E, F, G, H, I = _d[at - 1], J = _d[at + _row - 1], K = _d[at + 2 * _row - 1], L = _d[at + 3 * _row - 1];
            if (last) (E, F, G, H) = (right[0], right[1], right[2], right[3]); else (E, F, G, H) = (_d[o + 4], _d[o + 5], _d[o + 6], _d[o + 7]);
            static byte Two(int a, int b) => (byte)((a + b + 1) >> 1);
            static byte Three(int a, int b, int c) => (byte)((a + 2 * b + c + 2) >> 2);
            void Put(byte v, params int[] places) { foreach (var p in places) _d[at + p % 10 * _row + p / 10] = v; } // 21 is the third column, second row
            switch (mode)
            {
                case 0:
                    var mean = (byte)((A + B + C + D + I + J + K + L + 4) >> 3);
                    for (var j = 0; j < 4; j++) _d.AsSpan(at + j * _row, 4).Fill(mean);
                    break;
                case 1:
                    for (var j = 0; j < 4; j++) for (var i = 0; i < 4; i++) _d[at + j * _row + i] = (byte)Byte(_d[at + j * _row - 1] + _d[o + i] - X);
                    break;
                case 2:
                    Put(Three(X, A, B), 0, 1, 2, 3); Put(Three(A, B, C), 10, 11, 12, 13); Put(Three(B, C, D), 20, 21, 22, 23); Put(Three(C, D, E), 30, 31, 32, 33);
                    break;
                case 3:
                    Put(Three(X, I, J), 0, 10, 20, 30); Put(Three(I, J, K), 1, 11, 21, 31); Put(Three(J, K, L), 2, 12, 22, 32); Put(Three(K, L, L), 3, 13, 23, 33);
                    break;
                case 4:
                    Put(Three(J, K, L), 3); Put(Three(I, J, K), 13, 2); Put(Three(X, I, J), 23, 12, 1); Put(Three(A, X, I), 33, 22, 11, 0);
                    Put(Three(B, A, X), 32, 21, 10); Put(Three(C, B, A), 31, 20); Put(Three(D, C, B), 30);
                    break;
                case 5:
                    Put(Two(X, A), 0, 12); Put(Two(A, B), 10, 22); Put(Two(B, C), 20, 32); Put(Two(C, D), 30); Put(Three(K, J, I), 3); Put(Three(J, I, X), 2);
                    Put(Three(I, X, A), 1, 13); Put(Three(X, A, B), 11, 23); Put(Three(A, B, C), 21, 33); Put(Three(B, C, D), 31);
                    break;
                case 6:
                    Put(Three(A, B, C), 0); Put(Three(B, C, D), 10, 1); Put(Three(C, D, E), 20, 11, 2); Put(Three(D, E, F), 30, 21, 12, 3);
                    Put(Three(E, F, G), 31, 22, 13); Put(Three(F, G, H), 32, 23); Put(Three(G, H, H), 33);
                    break;
                case 7:
                    Put(Two(A, B), 0); Put(Two(B, C), 10, 2); Put(Two(C, D), 20, 12); Put(Two(D, E), 30, 22); Put(Three(A, B, C), 1); Put(Three(B, C, D), 11, 3);
                    Put(Three(C, D, E), 21, 13); Put(Three(D, E, F), 31, 23); Put(Three(E, F, G), 32); Put(Three(F, G, H), 33);
                    break;
                case 8:
                    Put(Two(I, X), 0, 21); Put(Two(J, I), 1, 22); Put(Two(K, J), 2, 23); Put(Two(L, K), 3); Put(Three(A, B, C), 30); Put(Three(X, A, B), 20);
                    Put(Three(I, X, A), 10, 31); Put(Three(J, I, X), 11, 32); Put(Three(K, J, I), 12, 33); Put(Three(L, K, J), 13);
                    break;
                default:
                    Put(Two(I, J), 0); Put(Two(J, K), 20, 1); Put(Two(K, L), 21, 2); Put(Three(I, J, K), 10); Put(Three(J, K, L), 30, 11); Put(Three(K, L, L), 31, 12);
                    Put((byte)L, 32, 22, 3, 13, 23, 33);
                    break;
            }
        }

        /// <summary>Adds what the guess was wrong by.</summary>
        public void Add(int x, int y, short[] c, int from)
        {
            var s = c.AsSpan(from, 16);
            if (s.IndexOfAnyExcept((short)0) < 0) return;
            static int M1(int a) => ((a * 20091) >> 16) + a;
            static int M2(int a) => (a * 35468) >> 16;
            Span<int> t = stackalloc int[16];
            for (var i = 0; i < 4; i++)
            {
                int a = s[i] + s[8 + i], b = s[i] - s[8 + i], e = M2(s[4 + i]) - M1(s[12 + i]), d = M1(s[4 + i]) + M2(s[12 + i]);
                (t[i * 4], t[i * 4 + 1], t[i * 4 + 2], t[i * 4 + 3]) = (a + d, b + e, b - e, a - d);
            }
            for (var i = 0; i < 4; i++)
            {
                int dc = t[i] + 4, a = dc + t[8 + i], b = dc - t[8 + i], e = M2(t[4 + i]) - M1(t[12 + i]), d = M1(t[4 + i]) + M2(t[12 + i]);
                var to = _d.AsSpan((y + i + 1) * _row + x + 1, 4);
                (to[0], to[1], to[2], to[3]) = ((byte)Byte(to[0] + ((a + d) >> 3)), (byte)Byte(to[1] + ((b + e) >> 3)), (byte)Byte(to[2] + ((b - e) >> 3)), (byte)Byte(to[3] + ((a - d) >> 3)));
            }
        }
    }

    private sealed class Lossless(byte[] all)
    {
        private ulong _bits;
        private int _have, _at;

        private int Number(int count)
        {
            while (_have < count) { _bits |= (ulong)(_at < all.Length ? all[_at] : 0) << _have; _at++; _have += 8; }
            if (_at > all.Length + 8) throw new InvalidDataException("It ends too early.");
            var n = (int)(_bits & ((1UL << count) - 1));
            _bits >>= count; _have -= count;
            return n;
        }

        /// <summary>The short words that stand for the numbers of a picture.</summary>
        private sealed class Book
        {
            private readonly int[] _count = new int[16];
            private readonly int[] _sorted;
            private readonly int _only = -1;
            public Book(int[] lengths)
            {
                foreach (var l in lengths) if (l > 0) _count[l]++;
                var starts = new int[17];
                for (var i = 1; i < 16; i++) starts[i + 1] = starts[i] + _count[i];
                _sorted = new int[starts[16]];
                for (var i = 0; i < lengths.Length; i++) if (lengths[i] > 0) _sorted[starts[lengths[i]]++] = i;
                if (_sorted.Length == 1) _only = _sorted[0];
                if (_sorted.Length == 0) _only = 0;
            }
            public int Next(Lossless from)
            {
                if (_only >= 0) return _only;
                int code = 0, first = 0, index = 0;
                for (var l = 1; l < 16; l++)
                {
                    code |= from.Number(1);
                    var n = _count[l];
                    if (code - n < first) return _sorted[index + code - first];
                    index += n; first = (first + n) << 1; code <<= 1;
                }
                throw new InvalidDataException("No such word.");
            }
        }

        private static ReadOnlySpan<byte> LengthOrder => [17, 18, 0, 1, 2, 3, 4, 5, 16, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15];

        private Book ReadBook(int size)
        {
            var lengths = new int[size];
            if (Number(1) == 1)
            {
                var two = Number(1) == 1;
                lengths[Number(Number(1) == 1 ? 8 : 1)] = 1;
                if (two) lengths[Number(8)] = 1;
                return new Book(lengths);
            }
            var forLengths = new int[19];
            var count = 4 + Number(4);
            for (var i = 0; i < count; i++) forLengths[LengthOrder[i]] = Number(3);
            var book = new Book(forLengths);
            var most = size;
            if (Number(1) == 1) most = 2 + Number(2 + 2 * Number(3));
            var before = 8;
            for (var i = 0; i < size && most-- > 0;)
            {
                var l = book.Next(this);
                if (l < 16) { lengths[i++] = l; if (l > 0) before = l; continue; }
                var again = l == 16 ? 3 + Number(2) : l == 17 ? 3 + Number(3) : 11 + Number(7);
                if (i + again > size) throw new InvalidDataException("Too many lengths.");
                lengths.AsSpan(i, again).Fill(l == 16 ? before : 0);
                i += again;
            }
            return new Book(lengths);
        }

        private int Far(int s)
        {
            if (s < 4) return s + 1;
            var more = (s - 2) >> 1;
            return ((2 + (s & 1)) << more) + Number(more) + 1;
        }

        private static ReadOnlySpan<byte> Near =>
        [
            0x18, 0x07, 0x17, 0x19, 0x28, 0x06, 0x27, 0x29, 0x16, 0x1a, 0x26, 0x2a, 0x38, 0x05, 0x37, 0x39, 0x15, 0x1b, 0x36, 0x3a, 0x25, 0x2b, 0x48, 0x04, 0x47, 0x49, 0x14, 0x1c, 0x35, 0x3b,
            0x46, 0x4a, 0x24, 0x2c, 0x58, 0x45, 0x4b, 0x34, 0x3c, 0x03, 0x57, 0x59, 0x13, 0x1d, 0x56, 0x5a, 0x23, 0x2d, 0x44, 0x4c, 0x55, 0x5b, 0x33, 0x3d, 0x68, 0x02, 0x67, 0x69, 0x12, 0x1e,
            0x66, 0x6a, 0x22, 0x2e, 0x54, 0x5c, 0x43, 0x4d, 0x65, 0x6b, 0x32, 0x3e, 0x78, 0x01, 0x77, 0x79, 0x53, 0x5d, 0x11, 0x1f, 0x64, 0x6c, 0x42, 0x4e, 0x76, 0x7a, 0x21, 0x2f, 0x75, 0x7b,
            0x31, 0x3f, 0x63, 0x6d, 0x52, 0x5e, 0x00, 0x74, 0x7c, 0x41, 0x4f, 0x10, 0x20, 0x62, 0x6e, 0x30, 0x73, 0x7d, 0x51, 0x5f, 0x40, 0x72, 0x7e, 0x61, 0x6f, 0x50, 0x71, 0x7f, 0x60, 0x70,
        ];

        private static int Share(int size, int bits) => (size + (1 << bits) - 1) >> bits;

        private uint[] Image(int wide, int high, bool main)
        {
            var cacheBits = Number(1) == 1 ? Number(4) : 0;
            if (cacheBits > 11) throw new InvalidDataException("Too large.");
            var cache = cacheBits > 0 ? new uint[1 << cacheBits] : [];
            uint[]? groups = null; int groupBits = 0, count = 1, across = 0;
            if (main && Number(1) == 1)
            {
                groupBits = Number(3) + 2; across = Share(wide, groupBits);
                groups = Image(across, Share(high, groupBits), false);
                foreach (var g in groups) count = Math.Max(count, (int)(g >> 8 & 0xffff) + 1);
            }
            var books = new Book[count][];
            for (var i = 0; i < count; i++) books[i] = [ReadBook(256 + 24 + cache.Length), ReadBook(256), ReadBook(256), ReadBook(256), ReadBook(40)];

            var dots = new uint[wide * high];
            for (var at = 0; at < dots.Length;)
            {
                var set = books[groups is null ? 0 : (int)(groups[(at / wide >> groupBits) * across + (at % wide >> groupBits)] >> 8 & 0xffff)];
                var green = set[0].Next(this);
                if (green is >= 256 and < 280)
                {
                    var length = Far(green - 256);
                    var place = Far(set[4].Next(this));
                    if (place > 120) place -= 120;
                    else { var n = Near[place - 1]; place = Math.Max(1, (n >> 4) * wide + 8 - (n & 15)); }
                    if (place > at || length > dots.Length - at) throw new InvalidDataException("Outside of the picture.");
                    for (; length > 0; length--, at++) Keep(dots[at] = dots[at - place]);
                    continue;
                }
                if (green < 256)
                {
                    int red = set[1].Next(this), blue = set[2].Next(this), alpha = set[3].Next(this);
                    dots[at] = (uint)(alpha << 24 | red << 16 | green << 8 | blue);
                }
                else dots[at] = cache[green - 280];
                Keep(dots[at++]);
            }
            return dots;
            void Keep(uint dot) { if (cacheBits > 0) cache[0x1e35a7bdu * dot >> (32 - cacheBits)] = dot; }
        }

        public (uint[], int, int) Read()
        {
            if (Number(8) != 0x2f) throw new InvalidDataException("No lossless picture.");
            int wide = Number(14) + 1, high = Number(14) + 1;
            Allow(wide, high);
            Number(4);
            var changes = new List<(int Kind, int Bits, uint[] Data, int Wide)>();
            var w = wide;
            while (Number(1) == 1)
            {
                var kind = Number(2);
                if (changes.Any(c => c.Kind == kind)) throw new InvalidDataException("Twice the same change.");
                if (kind < 2)
                {
                    var bits = Number(3) + 2;
                    changes.Add((kind, bits, Image(Share(w, bits), Share(high, bits), false), w));
                }
                else if (kind == 2) changes.Add((kind, 0, [], w));
                else
                {
                    var size = Number(8) + 1;
                    var colours = Image(size, 1, false);
                    for (var i = 1; i < size; i++) colours[i] = Sum(colours[i], colours[i - 1]);
                    var bits = size <= 2 ? 3 : size <= 4 ? 2 : size <= 16 ? 1 : 0;
                    changes.Add((kind, bits, colours, w));
                    w = Share(w, bits);
                }
            }
            var dots = Image(w, high, true);
            for (var i = changes.Count - 1; i >= 0; i--)
            {
                var (kind, bits, data, was) = changes[i];
                if (kind == 0) Guess(dots, was, high, bits, data);
                else if (kind == 1) Colours(dots, was, high, bits, data);
                else if (kind == 2) for (var d = 0; d < dots.Length; d++) { var g = dots[d] >> 8 & 0xff; dots[d] = dots[d] & 0xff00ff00 | ((dots[d] & 0xff00ff) + (g << 16 | g)) & 0xff00ff; }
                else dots = Unfold(dots, was, high, bits, data);
            }
            return (dots, wide, high);
        }

        private static uint Sum(uint a, uint b) => (a & 0xff00ff00) + (b & 0xff00ff00) & 0xff00ff00 | (a & 0xff00ff) + (b & 0xff00ff) & 0xff00ff;
        private static uint Mean(uint a, uint b) => ((a ^ b) & 0xfefefefe) / 2 + (a & b);

        private static uint Each(uint a, uint b, uint c, Func<int, int, int, int> what)
        {
            uint all = 0;
            for (var s = 0; s < 32; s += 8) all |= (uint)Byte(what((int)(a >> s & 255), (int)(b >> s & 255), (int)(c >> s & 255))) << s;
            return all;
        }

        private static uint Closer(uint top, uint left, uint corner)
        {
            var d = 0;
            for (var s = 0; s < 32; s += 8) { int t = (int)(top >> s & 255), l = (int)(left >> s & 255), c = (int)(corner >> s & 255); d += Math.Abs(l - c) - Math.Abs(t - c); }
            return d <= 0 ? top : left;
        }

        private static void Guess(uint[] d, int wide, int high, int bits, uint[] data)
        {
            var across = Share(wide, bits);
            for (int y = 0, at = 0; y < high; y++)
                for (var x = 0; x < wide; x++, at++)
                {
                    uint guess;
                    if (y == 0) guess = x == 0 ? 0xff000000 : d[at - 1];
                    else if (x == 0) guess = d[at - wide];
                    else
                    {
                        uint l = d[at - 1], t = d[at - wide], tr = d[at - wide + 1], tl = d[at - wide - 1];
                        guess = (data[(y >> bits) * across + (x >> bits)] >> 8 & 15) switch
                        {
                            1 => l, 2 => t, 3 => tr, 4 => tl, 5 => Mean(Mean(l, tr), t), 6 => Mean(l, tl), 7 => Mean(l, t), 8 => Mean(tl, t), 9 => Mean(t, tr),
                            10 => Mean(Mean(l, tl), Mean(t, tr)), 11 => Closer(t, l, tl), 12 => Each(l, t, tl, (a, b, c) => a + b - c),
                            13 => Each(Mean(l, t), 0, tl, (a, _, c) => a + (a - c) / 2), _ => 0xff000000,
                        };
                    }
                    d[at] = Sum(d[at], guess);
                }
        }

        private static void Colours(uint[] d, int wide, int high, int bits, uint[] data)
        {
            var across = Share(wide, bits);
            for (int y = 0, at = 0; y < high; y++)
                for (var x = 0; x < wide; x++, at++)
                {
                    var c = data[(y >> bits) * across + (x >> bits)];
                    int green = (sbyte)(d[at] >> 8), red = (int)(d[at] >> 16 & 255), blue = (int)(d[at] & 255);
                    red = (red + ((sbyte)c * green >> 5)) & 255;
                    blue += (sbyte)(c >> 8) * green >> 5;
                    blue = (blue + ((sbyte)(c >> 16) * (sbyte)red >> 5)) & 255;
                    d[at] = d[at] & 0xff00ff00 | (uint)(red << 16 | blue);
                }
        }

        /// <summary>Pictures of few colours hold the numbers of the colours, several of them in one dot.</summary>
        private static uint[] Unfold(uint[] d, int wide, int high, int bits, uint[] colours)
        {
            var all = new uint[wide * high];
            int across = Share(wide, bits), size = 8 >> bits;
            for (var y = 0; y < high; y++)
                for (var x = 0; x < wide; x++)
                {
                    var number = (int)(d[y * across + (x >> bits)] >> 8 & 255) >> ((x & ((1 << bits) - 1)) * size) & ((1 << size) - 1);
                    all[y * wide + x] = number < colours.Length ? colours[number] : 0;
                }
            return all;
        }
    }

    private static readonly byte[] Usual =
    [
        128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 253, 136, 254, 255, 228, 219, 128, 128, 128, 128, 128,
        189, 129, 242, 255, 227, 213, 255, 219, 128, 128, 128, 106, 126, 227, 252, 214, 209, 255, 255, 128, 128, 128, 1, 98, 248, 255, 236, 226, 255, 255, 128, 128, 128, 181, 133, 238, 254, 221, 234, 255, 154, 128, 128, 128,
        78, 134, 202, 247, 198, 180, 255, 219, 128, 128, 128, 1, 185, 249, 255, 243, 255, 128, 128, 128, 128, 128, 184, 150, 247, 255, 236, 224, 128, 128, 128, 128, 128, 77, 110, 216, 255, 236, 230, 128, 128, 128, 128, 128,
        1, 101, 251, 255, 241, 255, 128, 128, 128, 128, 128, 170, 139, 241, 252, 236, 209, 255, 255, 128, 128, 128, 37, 116, 196, 243, 228, 255, 255, 255, 128, 128, 128, 1, 204, 254, 255, 245, 255, 128, 128, 128, 128, 128,
        207, 160, 250, 255, 238, 128, 128, 128, 128, 128, 128, 102, 103, 231, 255, 211, 171, 128, 128, 128, 128, 128, 1, 152, 252, 255, 240, 255, 128, 128, 128, 128, 128, 177, 135, 243, 255, 234, 225, 128, 128, 128, 128, 128,
        80, 129, 211, 255, 194, 224, 128, 128, 128, 128, 128, 1, 1, 255, 128, 128, 128, 128, 128, 128, 128, 128, 246, 1, 255, 128, 128, 128, 128, 128, 128, 128, 128, 255, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128,
        198, 35, 237, 223, 193, 187, 162, 160, 145, 155, 62, 131, 45, 198, 221, 172, 176, 220, 157, 252, 221, 1, 68, 47, 146, 208, 149, 167, 221, 162, 255, 223, 128, 1, 149, 241, 255, 221, 224, 255, 255, 128, 128, 128,
        184, 141, 234, 253, 222, 220, 255, 199, 128, 128, 128, 81, 99, 181, 242, 176, 190, 249, 202, 255, 255, 128, 1, 129, 232, 253, 214, 197, 242, 196, 255, 255, 128, 99, 121, 210, 250, 201, 198, 255, 202, 128, 128, 128,
        23, 91, 163, 242, 170, 187, 247, 210, 255, 255, 128, 1, 200, 246, 255, 234, 255, 128, 128, 128, 128, 128, 109, 178, 241, 255, 231, 245, 255, 255, 128, 128, 128, 44, 130, 201, 253, 205, 192, 255, 255, 128, 128, 128,
        1, 132, 239, 251, 219, 209, 255, 165, 128, 128, 128, 94, 136, 225, 251, 218, 190, 255, 255, 128, 128, 128, 22, 100, 174, 245, 186, 161, 255, 199, 128, 128, 128, 1, 182, 249, 255, 232, 235, 128, 128, 128, 128, 128,
        124, 143, 241, 255, 227, 234, 128, 128, 128, 128, 128, 35, 77, 181, 251, 193, 211, 255, 205, 128, 128, 128, 1, 157, 247, 255, 236, 231, 255, 255, 128, 128, 128, 121, 141, 235, 255, 225, 227, 255, 255, 128, 128, 128,
        45, 99, 188, 251, 195, 217, 255, 224, 128, 128, 128, 1, 1, 251, 255, 213, 255, 128, 128, 128, 128, 128, 203, 1, 248, 255, 255, 128, 128, 128, 128, 128, 128, 137, 1, 177, 255, 224, 255, 128, 128, 128, 128, 128,
        253, 9, 248, 251, 207, 208, 255, 192, 128, 128, 128, 175, 13, 224, 243, 193, 185, 249, 198, 255, 255, 128, 73, 17, 171, 221, 161, 179, 236, 167, 255, 234, 128, 1, 95, 247, 253, 212, 183, 255, 255, 128, 128, 128,
        239, 90, 244, 250, 211, 209, 255, 255, 128, 128, 128, 155, 77, 195, 248, 188, 195, 255, 255, 128, 128, 128, 1, 24, 239, 251, 218, 219, 255, 205, 128, 128, 128, 201, 51, 219, 255, 196, 186, 128, 128, 128, 128, 128,
        69, 46, 190, 239, 201, 218, 255, 228, 128, 128, 128, 1, 191, 251, 255, 255, 128, 128, 128, 128, 128, 128, 223, 165, 249, 255, 213, 255, 128, 128, 128, 128, 128, 141, 124, 248, 255, 255, 128, 128, 128, 128, 128, 128,
        1, 16, 248, 255, 255, 128, 128, 128, 128, 128, 128, 190, 36, 230, 255, 236, 255, 128, 128, 128, 128, 128, 149, 1, 255, 128, 128, 128, 128, 128, 128, 128, 128, 1, 226, 255, 128, 128, 128, 128, 128, 128, 128, 128,
        247, 192, 255, 128, 128, 128, 128, 128, 128, 128, 128, 240, 128, 255, 128, 128, 128, 128, 128, 128, 128, 128, 1, 134, 252, 255, 255, 128, 128, 128, 128, 128, 128, 213, 62, 250, 255, 255, 128, 128, 128, 128, 128, 128,
        55, 93, 255, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128,
        202, 24, 213, 235, 186, 191, 220, 160, 240, 175, 255, 126, 38, 182, 232, 169, 184, 228, 174, 255, 187, 128, 61, 46, 138, 219, 151, 178, 240, 170, 255, 216, 128, 1, 112, 230, 250, 199, 191, 247, 159, 255, 255, 128,
        166, 109, 228, 252, 211, 215, 255, 174, 128, 128, 128, 39, 77, 162, 232, 172, 180, 245, 178, 255, 255, 128, 1, 52, 220, 246, 198, 199, 249, 220, 255, 255, 128, 124, 74, 191, 243, 183, 193, 250, 221, 255, 255, 128,
        24, 71, 130, 219, 154, 170, 243, 182, 255, 255, 128, 1, 182, 225, 249, 219, 240, 255, 224, 128, 128, 128, 149, 150, 226, 252, 216, 205, 255, 171, 128, 128, 128, 28, 108, 170, 242, 183, 194, 254, 223, 255, 255, 128,
        1, 81, 230, 252, 204, 203, 255, 192, 128, 128, 128, 123, 102, 209, 247, 188, 196, 255, 233, 128, 128, 128, 20, 95, 153, 243, 164, 173, 255, 203, 128, 128, 128, 1, 222, 248, 255, 216, 213, 128, 128, 128, 128, 128,
        168, 175, 246, 252, 235, 205, 255, 255, 128, 128, 128, 47, 116, 215, 255, 211, 212, 255, 255, 128, 128, 128, 1, 121, 236, 253, 212, 214, 255, 255, 128, 128, 128, 141, 84, 213, 252, 201, 202, 255, 219, 128, 128, 128,
        42, 80, 160, 240, 162, 185, 255, 205, 128, 128, 128, 1, 1, 255, 128, 128, 128, 128, 128, 128, 128, 128, 244, 1, 255, 128, 128, 128, 128, 128, 128, 128, 128, 238, 1, 255, 128, 128, 128, 128, 128, 128, 128, 128,
    ];
    private static readonly byte[] Renewed =
    [
        255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 176, 246, 255, 255, 255, 255, 255, 255, 255, 255, 255,
        223, 241, 252, 255, 255, 255, 255, 255, 255, 255, 255, 249, 253, 253, 255, 255, 255, 255, 255, 255, 255, 255, 255, 244, 252, 255, 255, 255, 255, 255, 255, 255, 255, 234, 254, 254, 255, 255, 255, 255, 255, 255, 255, 255,
        253, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 246, 254, 255, 255, 255, 255, 255, 255, 255, 255, 239, 253, 254, 255, 255, 255, 255, 255, 255, 255, 255, 254, 255, 254, 255, 255, 255, 255, 255, 255, 255, 255,
        255, 248, 254, 255, 255, 255, 255, 255, 255, 255, 255, 251, 255, 254, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 253, 254, 255, 255, 255, 255, 255, 255, 255, 255,
        251, 254, 254, 255, 255, 255, 255, 255, 255, 255, 255, 254, 255, 254, 255, 255, 255, 255, 255, 255, 255, 255, 255, 254, 253, 255, 254, 255, 255, 255, 255, 255, 255, 250, 255, 254, 255, 254, 255, 255, 255, 255, 255, 255,
        254, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255,
        217, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 225, 252, 241, 253, 255, 255, 254, 255, 255, 255, 255, 234, 250, 241, 250, 253, 255, 253, 254, 255, 255, 255, 255, 254, 255, 255, 255, 255, 255, 255, 255, 255, 255,
        223, 254, 254, 255, 255, 255, 255, 255, 255, 255, 255, 238, 253, 254, 254, 255, 255, 255, 255, 255, 255, 255, 255, 248, 254, 255, 255, 255, 255, 255, 255, 255, 255, 249, 254, 255, 255, 255, 255, 255, 255, 255, 255, 255,
        255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 253, 255, 255, 255, 255, 255, 255, 255, 255, 255, 247, 254, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255,
        255, 253, 254, 255, 255, 255, 255, 255, 255, 255, 255, 252, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 254, 254, 255, 255, 255, 255, 255, 255, 255, 255,
        253, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 254, 253, 255, 255, 255, 255, 255, 255, 255, 255, 250, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255,
        254, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255,
        186, 251, 250, 255, 255, 255, 255, 255, 255, 255, 255, 234, 251, 244, 254, 255, 255, 255, 255, 255, 255, 255, 251, 251, 243, 253, 254, 255, 254, 255, 255, 255, 255, 255, 253, 254, 255, 255, 255, 255, 255, 255, 255, 255,
        236, 253, 254, 255, 255, 255, 255, 255, 255, 255, 255, 251, 253, 253, 254, 254, 255, 255, 255, 255, 255, 255, 255, 254, 254, 255, 255, 255, 255, 255, 255, 255, 255, 254, 254, 254, 255, 255, 255, 255, 255, 255, 255, 255,
        255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 254, 255, 255, 255, 255, 255, 255, 255, 255, 255, 254, 254, 255, 255, 255, 255, 255, 255, 255, 255, 255, 254, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255,
        255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 254, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255,
        255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255,
        255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255,
        248, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 250, 254, 252, 254, 255, 255, 255, 255, 255, 255, 255, 248, 254, 249, 253, 255, 255, 255, 255, 255, 255, 255, 255, 253, 253, 255, 255, 255, 255, 255, 255, 255, 255,
        246, 253, 253, 255, 255, 255, 255, 255, 255, 255, 255, 252, 254, 251, 254, 254, 255, 255, 255, 255, 255, 255, 255, 254, 252, 255, 255, 255, 255, 255, 255, 255, 255, 248, 254, 253, 255, 255, 255, 255, 255, 255, 255, 255,
        253, 255, 254, 254, 255, 255, 255, 255, 255, 255, 255, 255, 251, 254, 255, 255, 255, 255, 255, 255, 255, 255, 245, 251, 254, 255, 255, 255, 255, 255, 255, 255, 255, 253, 253, 254, 255, 255, 255, 255, 255, 255, 255, 255,
        255, 251, 253, 255, 255, 255, 255, 255, 255, 255, 255, 252, 253, 254, 255, 255, 255, 255, 255, 255, 255, 255, 255, 254, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 252, 255, 255, 255, 255, 255, 255, 255, 255, 255,
        249, 255, 254, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 254, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 253, 255, 255, 255, 255, 255, 255, 255, 255, 250, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255,
        255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 254, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255,
    ];
    private static readonly byte[] SmallModes =
    [
        231, 120, 48, 89, 115, 113, 120, 152, 112, 152, 179, 64, 126, 170, 118, 46, 70, 95, 175, 69, 143, 80, 85, 82, 72, 155, 103, 56, 58, 10, 171, 218, 189, 17, 13, 152, 114, 26, 17, 163, 44, 195, 21, 10, 173,
        121, 24, 80, 195, 26, 62, 44, 64, 85, 144, 71, 10, 38, 171, 213, 144, 34, 26, 170, 46, 55, 19, 136, 160, 33, 206, 71, 63, 20, 8, 114, 114, 208, 12, 9, 226, 81, 40, 11, 96, 182, 84, 29, 16, 36,
        134, 183, 89, 137, 98, 101, 106, 165, 148, 72, 187, 100, 130, 157, 111, 32, 75, 80, 66, 102, 167, 99, 74, 62, 40, 234, 128, 41, 53, 9, 178, 241, 141, 26, 8, 107, 74, 43, 26, 146, 73, 166, 49, 23, 157,
        65, 38, 105, 160, 51, 52, 31, 115, 128, 104, 79, 12, 27, 217, 255, 87, 17, 7, 87, 68, 71, 44, 114, 51, 15, 186, 23, 47, 41, 14, 110, 182, 183, 21, 17, 194, 66, 45, 25, 102, 197, 189, 23, 18, 22,
        88, 88, 147, 150, 42, 46, 45, 196, 205, 43, 97, 183, 117, 85, 38, 35, 179, 61, 39, 53, 200, 87, 26, 21, 43, 232, 171, 56, 34, 51, 104, 114, 102, 29, 93, 77, 39, 28, 85, 171, 58, 165, 90, 98, 64,
        34, 22, 116, 206, 23, 34, 43, 166, 73, 107, 54, 32, 26, 51, 1, 81, 43, 31, 68, 25, 106, 22, 64, 171, 36, 225, 114, 34, 19, 21, 102, 132, 188, 16, 76, 124, 62, 18, 78, 95, 85, 57, 50, 48, 51,
        193, 101, 35, 159, 215, 111, 89, 46, 111, 60, 148, 31, 172, 219, 228, 21, 18, 111, 112, 113, 77, 85, 179, 255, 38, 120, 114, 40, 42, 1, 196, 245, 209, 10, 25, 109, 88, 43, 29, 140, 166, 213, 37, 43, 154,
        61, 63, 30, 155, 67, 45, 68, 1, 209, 100, 80, 8, 43, 154, 1, 51, 26, 71, 142, 78, 78, 16, 255, 128, 34, 197, 171, 41, 40, 5, 102, 211, 183, 4, 1, 221, 51, 50, 17, 168, 209, 192, 23, 25, 82,
        138, 31, 36, 171, 27, 166, 38, 44, 229, 67, 87, 58, 169, 82, 115, 26, 59, 179, 63, 59, 90, 180, 59, 166, 93, 73, 154, 40, 40, 21, 116, 143, 209, 34, 39, 175, 47, 15, 16, 183, 34, 223, 49, 45, 183,
        46, 17, 33, 183, 6, 98, 15, 32, 183, 57, 46, 22, 24, 128, 1, 54, 17, 37, 65, 32, 73, 115, 28, 128, 23, 128, 205, 40, 3, 9, 115, 51, 192, 18, 6, 223, 87, 37, 9, 115, 59, 77, 64, 21, 47,
        104, 55, 44, 218, 9, 54, 53, 130, 226, 64, 90, 70, 205, 40, 41, 23, 26, 57, 54, 57, 112, 184, 5, 41, 38, 166, 213, 30, 34, 26, 133, 152, 116, 10, 32, 134, 39, 19, 53, 221, 26, 114, 32, 73, 255,
        31, 9, 65, 234, 2, 15, 1, 118, 73, 75, 32, 12, 51, 192, 255, 160, 43, 51, 88, 31, 35, 67, 102, 85, 55, 186, 85, 56, 21, 23, 111, 59, 205, 45, 37, 192, 55, 38, 70, 124, 73, 102, 1, 34, 98,
        125, 98, 42, 88, 104, 85, 117, 175, 82, 95, 84, 53, 89, 128, 100, 113, 101, 45, 75, 79, 123, 47, 51, 128, 81, 171, 1, 57, 17, 5, 71, 102, 57, 53, 41, 49, 38, 33, 13, 121, 57, 73, 26, 1, 85,
        41, 10, 67, 138, 77, 110, 90, 47, 114, 115, 21, 2, 10, 102, 255, 166, 23, 6, 101, 29, 16, 10, 85, 128, 101, 196, 26, 57, 18, 10, 102, 102, 213, 34, 20, 43, 117, 20, 15, 36, 163, 128, 68, 1, 26,
        102, 61, 71, 37, 34, 53, 31, 243, 192, 69, 60, 71, 38, 73, 119, 28, 222, 37, 68, 45, 128, 34, 1, 47, 11, 245, 171, 62, 17, 19, 70, 146, 85, 55, 62, 70, 37, 43, 37, 154, 100, 163, 85, 160, 1,
        63, 9, 92, 136, 28, 64, 32, 201, 85, 75, 15, 9, 9, 64, 255, 184, 119, 16, 86, 6, 28, 5, 64, 255, 25, 248, 1, 56, 8, 17, 132, 137, 255, 55, 116, 128, 58, 15, 20, 82, 135, 57, 26, 121, 40,
        164, 50, 31, 137, 154, 133, 25, 35, 218, 51, 103, 44, 131, 131, 123, 31, 6, 158, 86, 40, 64, 135, 148, 224, 45, 183, 128, 22, 26, 17, 131, 240, 154, 14, 1, 209, 45, 16, 21, 91, 64, 222, 7, 1, 197,
        56, 21, 39, 155, 60, 138, 23, 102, 213, 83, 12, 13, 54, 192, 255, 68, 47, 28, 85, 26, 85, 85, 128, 128, 32, 146, 171, 18, 11, 7, 63, 144, 171, 4, 4, 246, 35, 27, 10, 146, 174, 171, 12, 26, 128,
        190, 80, 35, 99, 180, 80, 126, 54, 45, 85, 126, 47, 87, 176, 51, 41, 20, 32, 101, 75, 128, 139, 118, 146, 116, 128, 85, 56, 41, 15, 176, 236, 85, 37, 9, 62, 71, 30, 17, 119, 118, 255, 17, 18, 138,
        101, 38, 60, 138, 55, 70, 43, 26, 142, 146, 36, 19, 30, 171, 255, 97, 27, 20, 138, 45, 61, 62, 219, 1, 81, 188, 64, 32, 41, 20, 117, 151, 142, 20, 21, 163, 112, 19, 12, 61, 195, 128, 48, 4, 24,
    ];
    private static readonly short[] Dc =
    [
        4, 5, 6, 7, 8, 9, 10, 10, 11, 12, 13, 14, 15, 16, 17, 17, 18, 19, 20, 20, 21, 21, 22, 22, 23, 23, 24, 25, 25, 26, 27, 28,
        29, 30, 31, 32, 33, 34, 35, 36, 37, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 46, 47, 48, 49, 50, 51, 52, 53, 54, 55, 56, 57, 58,
        59, 60, 61, 62, 63, 64, 65, 66, 67, 68, 69, 70, 71, 72, 73, 74, 75, 76, 76, 77, 78, 79, 80, 81, 82, 83, 84, 85, 86, 87, 88, 89,
        91, 93, 95, 96, 98, 100, 101, 102, 104, 106, 108, 110, 112, 114, 116, 118, 122, 124, 126, 128, 130, 132, 134, 136, 138, 140, 143, 145, 148, 151, 154, 157,
    ];
    private static readonly short[] Ac =
    [
        4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32, 33, 34, 35,
        36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47, 48, 49, 50, 51, 52, 53, 54, 55, 56, 57, 58, 60, 62, 64, 66, 68, 70, 72, 74, 76,
        78, 80, 82, 84, 86, 88, 90, 92, 94, 96, 98, 100, 102, 104, 106, 108, 110, 112, 114, 116, 119, 122, 125, 128, 131, 134, 137, 140, 143, 146, 149, 152,
        155, 158, 161, 164, 167, 170, 173, 177, 181, 185, 189, 193, 197, 201, 205, 209, 213, 217, 221, 225, 229, 234, 239, 245, 249, 254, 259, 264, 269, 274, 279, 284,
    ];
}
