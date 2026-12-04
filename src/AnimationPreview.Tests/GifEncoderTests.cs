using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using Xunit;

namespace AnimationPreview.Tests;

public class GifEncoderTests
{
    private static byte[] Solid(int w, int h, byte r, byte g, byte b, byte a = 255)
    {
        var px = new byte[w * h * 4];
        for (int i = 0; i < w * h; i++) { px[i * 4] = b; px[i * 4 + 1] = g; px[i * 4 + 2] = r; px[i * 4 + 3] = a; }
        return px;
    }

    private static List<Bitmap> Decode(byte[] gif, out int[] delaysCs)
    {
        var img = Image.FromStream(new MemoryStream(gif));
        int n = img.GetFrameCount(FrameDimension.Time);
        byte[] d = img.GetPropertyItem(0x5100)!.Value!;
        delaysCs = new int[n];
        for (int i = 0; i < n; i++) delaysCs[i] = BitConverter.ToInt32(d, i * 4);
        var list = new List<Bitmap>();
        for (int i = 0; i < n; i++)
        {
            img.SelectActiveFrame(FrameDimension.Time, i);
            list.Add(new Bitmap(img));
        }
        return list;
    }

    [Fact]
    public void Few_colors_round_trip_exactly_with_frame_count_and_delay()
    {
        var frames = new List<byte[]> { Solid(8, 6, 255, 0, 0), Solid(8, 6, 0, 255, 0), Solid(8, 6, 0, 0, 255) };
        var bmps = Decode(GifEncoder.Encode(frames, 8, 6, 120), out int[] delays);

        Assert.Equal(3, bmps.Count);
        Assert.All(delays, d => Assert.Equal(12, d));
        Assert.Equal(Color.FromArgb(255, 255, 0, 0), bmps[0].GetPixel(3, 3));
        Assert.Equal(Color.FromArgb(255, 0, 255, 0), bmps[1].GetPixel(0, 0));
        Assert.Equal(Color.FromArgb(255, 0, 0, 255), bmps[2].GetPixel(7, 5));
    }

    [Fact]
    public void Transparent_pixels_stay_transparent_in_every_frame()
    {
        var a = Solid(4, 4, 10, 20, 30);
        var b = Solid(4, 4, 10, 20, 30);
        a[3] = 0;                       // pixel (0,0) transparente só no quadro 0
        b[(3 * 4 + 3) * 4 + 3] = 0;     // pixel (3,3) transparente só no quadro 1
        var bmps = Decode(GifEncoder.Encode(new[] { a, b }, 4, 4, 100), out _);

        Assert.Equal(0, bmps[0].GetPixel(0, 0).A);
        Assert.Equal(255, bmps[0].GetPixel(3, 3).A);
        Assert.Equal(255, bmps[1].GetPixel(0, 0).A);
        Assert.Equal(0, bmps[1].GetPixel(3, 3).A);
    }

    [Fact]
    public void Noisy_image_with_200_colors_exercises_lzw_table_reset_and_is_exact()
    {
        var rng = new Random(42);
        var colors = new Color[200];
        for (int i = 0; i < colors.Length; i++) colors[i] = Color.FromArgb(255, rng.Next(256), rng.Next(256), rng.Next(256));
        // Garante cores distintas (colisão aleatória é improvável, mas barato conferir).
        Assert.Equal(200, new HashSet<int>(Array.ConvertAll(colors, c => c.ToArgb())).Count);

        int w = 150, h = 130;
        var px = new byte[w * h * 4];
        for (int i = 0; i < w * h; i++)
        {
            Color c = colors[rng.Next(colors.Length)];
            px[i * 4] = c.B; px[i * 4 + 1] = c.G; px[i * 4 + 2] = c.R; px[i * 4 + 3] = 255;
        }
        var bmps = Decode(GifEncoder.Encode(new[] { px, px }, w, h, 100), out _);

        for (int f = 0; f < 2; f++)
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4;
                    Assert.Equal(Color.FromArgb(255, px[i + 2], px[i + 1], px[i]), bmps[f].GetPixel(x, y));
                }
    }

    [Fact]
    public void Gradient_with_thousands_of_colors_is_reduced_with_small_error()
    {
        int w = 128, h = 128;
        var px = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                px[i] = (byte)(x * 2); px[i + 1] = (byte)(y * 2); px[i + 2] = (byte)((x + y)); px[i + 3] = 255;
            }
        var bmps = Decode(GifEncoder.Encode(new[] { px }, w, h, 100), out _);

        double total = 0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                Color c = bmps[0].GetPixel(x, y);
                total += Math.Abs(c.R - px[i + 2]) + Math.Abs(c.G - px[i + 1]) + Math.Abs(c.B - px[i]);
            }
        double mean = total / (w * h * 3);
        Assert.True(mean < 6, $"erro médio por canal = {mean:F2}");
    }

    [Fact]
    public void Delay_is_rounded_to_centiseconds_with_a_minimum()
    {
        var frames = new List<byte[]> { Solid(2, 2, 1, 2, 3) };
        Decode(GifEncoder.Encode(frames, 2, 2, 55), out int[] a);
        Decode(GifEncoder.Encode(frames, 2, 2, 1), out int[] b);
        Assert.Equal(6, a[0]);   // 55 ms -> 0,06 s (arredonda)
        Assert.Equal(2, b[0]);   // mínimo de 20 ms
    }

    [Fact]
    public void Slicer_cuts_in_reading_order_and_ignores_the_remainder()
    {
        // Imagem 7x5 (cols=3, rows=2 -> quadro 2x2, sobram 1 coluna e 1 linha). O valor do pixel é x + 10*y.
        int w = 7, h = 5;
        var px = new byte[w * h * 4];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) px[(y * w + x) * 4] = (byte)(x + 10 * y);

        var frames = FrameSlicer.Slice(px, w, h, 3, 2, out int fw, out int fh);
        Assert.Equal((2, 2), (fw, fh));
        Assert.Equal(6, frames.Count);
        Assert.Equal(0, frames[0][0]);                 // quadro 0: começa em (0,0)
        Assert.Equal(4, frames[2][0]);                 // quadro 2: começa em (4,0)
        Assert.Equal(20, frames[3][0]);                // quadro 3: começa em (0,2)
        Assert.Equal(35, frames[5][3 * 4]);        // quadro 5 começa em (4,2); o pixel (1,1) dele é x=5, y=3 -> 5 + 30
    }

    [Fact]
    public void Slicer_returns_nothing_when_the_grid_does_not_fit()
    {
        var frames = FrameSlicer.Slice(new byte[4 * 4 * 4], 4, 4, 5, 1, out int fw, out int fh);
        Assert.Empty(frames);
        Assert.Equal(0, fw + fh);
    }
}
