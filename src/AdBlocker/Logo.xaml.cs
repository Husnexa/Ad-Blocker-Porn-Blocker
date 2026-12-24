using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AdBlocker;

/// <summary>The logo. Small sizes show only the ghost, larger in its tile, because the advert would be a smudge there.</summary>
public partial class Logo : UserControl
{
    private Logo(bool small)
    {
        InitializeComponent();
        if (!small) return;
        Advert.Visibility = Glow.Visibility = Visibility.Collapsed;
        // A thin edge vanishes at 16 pixels, and every pixel counts there.
        Canvas.SetLeft(Tile, 0);
        Canvas.SetTop(Tile, 0);
        Tile.Width = Tile.Height = 256;
        Tile.StrokeThickness = 11;
        Size.ScaleX = Size.ScaleY = 1.05;
        Place.X = 128 - 116 * 1.05;
        Place.Y = 128 - 130 * 1.05;
    }

    /// <summary>Writes logo.png and icon.ico with all sizes Windows asks for.</summary>
    public static void Save(string folder)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "logo.png"), Draw(512));

        int[] sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];
        var pictures = sizes.Select(s => s == 256 ? Draw(s) : Old(Render(s))).ToArray();
        using var file = new BinaryWriter(File.Create(Path.Combine(folder, "icon.ico")));
        file.Write((ushort)0);
        file.Write((ushort)1);
        file.Write((ushort)sizes.Length);
        var at = 6 + 16 * sizes.Length;
        for (var i = 0; i < sizes.Length; i++)
        {
            file.Write((byte)(sizes[i] % 256)); // 0 stands for 256
            file.Write((byte)(sizes[i] % 256));
            file.Write((ushort)0);
            file.Write((ushort)1);
            file.Write((ushort)32);
            file.Write(pictures[i].Length);
            file.Write(at);
            at += pictures[i].Length;
        }
        foreach (var picture in pictures) file.Write(picture);
    }

    private static byte[] Draw(int size)
    {
        using var png = new MemoryStream();
        new PngBitmapEncoder { Frames = { BitmapFrame.Create(Render(size)) } }.Save(png);
        return png.ToArray();
    }

    /// <summary>The old icon format: rows from the bottom up, then an empty mask. Every program can read it.</summary>
    private static byte[] Old(BitmapSource image)
    {
        var straight = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        int size = image.PixelWidth, row = size * 4;
        var pixels = new byte[row * size];
        straight.CopyPixels(pixels, row, 0);
        using var memory = new MemoryStream();
        var file = new BinaryWriter(memory);
        foreach (var number in new[] { 40, size, size * 2, 1 | 32 << 16, 0, row * size, 0, 0, 0, 0 }) file.Write(number);
        for (var y = size - 1; y >= 0; y--) file.Write(pixels, y * row, row);
        file.Write(new byte[(size + 31) / 32 * 4 * size]);
        return memory.ToArray();
    }

    private static RenderTargetBitmap Render(int size)
    {
        var logo = new Logo(size < 48) { Width = size, Height = size };
        logo.Measure(new Size(size, size));
        logo.Arrange(new Rect(0, 0, size, size));
        logo.UpdateLayout();
        var image = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        image.Render(logo);
        return image;
    }
}
