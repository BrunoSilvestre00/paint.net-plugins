using System;
using System.Collections.Generic;
using System.IO;

namespace AnimationPreview;

/// <summary>
/// Codificador de GIF animado (GIF89a) sem dependências. Paleta global de até 255 cores + 1 índice
/// transparente (alfa &lt; 128 vira transparente; o GIF não tem meio-termo). Poucas cores (pixel art)
/// saem exatas; acima disso a paleta é reduzida por median cut. Cada quadro apaga o anterior
/// (disposal 2), então áreas transparentes não deixam rastro.
/// </summary>
internal static class GifEncoder
{
    /// <param name="frames">Quadros BGRA (alfa direto, não pré-multiplicado), todos de width x height.</param>
    /// <param name="delayMs">Intervalo entre quadros; o GIF guarda em centésimos (arredondado, mínimo 20 ms).</param>
    public static byte[] Encode(IReadOnlyList<byte[]> frames, int width, int height, int delayMs)
    {
        if (frames.Count == 0) throw new ArgumentException("Sem quadros.", nameof(frames));
        if (width < 1 || height < 1 || width > 65535 || height > 65535) throw new ArgumentException("Tamanho inválido.");

        byte[][] palette = BuildPalette(frames);                 // índices 1.. (0 = transparente)
        int bits = 2;
        while ((1 << bits) < palette.Length + 1) bits++;

        var map = new Dictionary<int, byte>();
        bool anyTransparent = false;
        var indexed = new List<byte[]>(frames.Count);
        foreach (byte[] f in frames)
        {
            var idx = new byte[width * height];
            for (int i = 0; i < idx.Length; i++)
            {
                if (f[i * 4 + 3] < 128) { idx[i] = 0; anyTransparent = true; continue; }
                int key = (f[i * 4 + 2] << 16) | (f[i * 4 + 1] << 8) | f[i * 4];
                if (!map.TryGetValue(key, out byte v)) { v = Nearest(palette, f[i * 4 + 2], f[i * 4 + 1], f[i * 4]); map[key] = v; }
                idx[i] = v;
            }
            indexed.Add(idx);
        }

        int delayCs = Math.Clamp((int)Math.Round(delayMs / 10.0), 2, 65535);

        using var ms = new MemoryStream();
        void W(params byte[] b) => ms.Write(b, 0, b.Length);
        void W16(int v) { ms.WriteByte((byte)(v & 255)); ms.WriteByte((byte)(v >> 8)); }

        W((byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'9', (byte)'a');
        W16(width); W16(height);
        ms.WriteByte((byte)(0x80 | (7 << 4) | (bits - 1)));       // tabela global, 8 bits/cor
        ms.WriteByte(0); ms.WriteByte(0);                          // cor de fundo, proporção
        for (int i = 0; i < (1 << bits); i++)
        {
            if (i >= 1 && i <= palette.Length) W(palette[i - 1][0], palette[i - 1][1], palette[i - 1][2]);
            else W(0, 0, 0);
        }
        // Loop infinito (extensão do Netscape).
        W(0x21, 0xFF, 0x0B);
        foreach (char c in "NETSCAPE2.0") ms.WriteByte((byte)c);
        W(0x03, 0x01, 0x00, 0x00, 0x00);

        foreach (byte[] idx in indexed)
        {
            W(0x21, 0xF9, 0x04, (byte)((2 << 2) | (anyTransparent ? 1 : 0)));
            W16(delayCs);
            W(0x00, 0x00);                                         // índice transparente 0, fim do bloco
            ms.WriteByte(0x2C); W16(0); W16(0); W16(width); W16(height); ms.WriteByte(0);
            Lzw(ms, idx, bits);
        }
        ms.WriteByte(0x3B);
        return ms.ToArray();
    }

    // ---- paleta ----------------------------------------------------------------------------

    private static byte[][] BuildPalette(IReadOnlyList<byte[]> frames)
    {
        var counts = new Dictionary<int, int>();
        foreach (byte[] f in frames)
            for (int i = 0; i < f.Length; i += 4)
            {
                if (f[i + 3] < 128) continue;
                int key = (f[i + 2] << 16) | (f[i + 1] << 8) | f[i];
                counts[key] = counts.GetValueOrDefault(key) + 1;
            }

        var colors = new List<(int rgb, int n)>();
        foreach (var kv in counts) colors.Add((kv.Key, kv.Value));
        if (colors.Count <= 255)
        {
            var exact = new byte[colors.Count][];
            for (int i = 0; i < exact.Length; i++)
                exact[i] = new[] { (byte)(colors[i].rgb >> 16), (byte)(colors[i].rgb >> 8), (byte)colors[i].rgb };
            return exact;
        }

        // Median cut ponderado pela frequência.
        var boxes = new List<List<(int rgb, int n)>> { colors };
        while (boxes.Count < 255)
        {
            int best = -1, bestRange = 0, bestChannel = 0;
            for (int b = 0; b < boxes.Count; b++)
            {
                if (boxes[b].Count < 2) continue;
                for (int ch = 0; ch < 3; ch++)
                {
                    int shift = 16 - 8 * ch, lo = 255, hi = 0;
                    foreach (var (rgb, _) in boxes[b]) { int v = (rgb >> shift) & 255; lo = Math.Min(lo, v); hi = Math.Max(hi, v); }
                    if (hi - lo > bestRange) { bestRange = hi - lo; best = b; bestChannel = ch; }
                }
            }
            if (best < 0) break;

            int sh = 16 - 8 * bestChannel;
            List<(int rgb, int n)> box = boxes[best];
            box.Sort((a, c) => ((a.rgb >> sh) & 255).CompareTo((c.rgb >> sh) & 255));
            long total = 0; foreach (var (_, n) in box) total += n;
            long acc = 0; int cut = 1;
            for (int i = 0; i < box.Count - 1; i++) { acc += box[i].n; cut = i + 1; if (acc * 2 >= total) break; }
            boxes[best] = box.GetRange(0, cut);
            boxes.Add(box.GetRange(cut, box.Count - cut));
        }

        var result = new byte[boxes.Count][];
        for (int b = 0; b < boxes.Count; b++)
        {
            double r = 0, g = 0, bl = 0, t = 0;
            foreach (var (rgb, n) in boxes[b]) { r += ((rgb >> 16) & 255) * (double)n; g += ((rgb >> 8) & 255) * (double)n; bl += (rgb & 255) * (double)n; t += n; }
            result[b] = new[] { (byte)Math.Round(r / t), (byte)Math.Round(g / t), (byte)Math.Round(bl / t) };
        }
        return result;
    }

    private static byte Nearest(byte[][] palette, int r, int g, int b)
    {
        int best = 0, bestD = int.MaxValue;
        for (int i = 0; i < palette.Length; i++)
        {
            int dr = palette[i][0] - r, dg = palette[i][1] - g, db = palette[i][2] - b;
            int d = dr * dr + dg * dg + db * db;
            if (d < bestD) { bestD = d; best = i; if (d == 0) break; }
        }
        return (byte)(best + 1);
    }

    // ---- LZW -------------------------------------------------------------------------------

    private static void Lzw(MemoryStream output, byte[] indices, int minCodeSize)
    {
        output.WriteByte((byte)minCodeSize);
        var packer = new BitPacker(output);

        int clear = 1 << minCodeSize, end = clear + 1;
        int next = end + 1, size = minCodeSize + 1;
        var dict = new Dictionary<int, int>();

        packer.Write(clear, size);
        int prefix = indices[0];
        for (int i = 1; i < indices.Length; i++)
        {
            int c = indices[i], key = (prefix << 8) | c;
            if (dict.TryGetValue(key, out int code)) { prefix = code; continue; }

            packer.Write(prefix, size);
            if (next < 4096)
            {
                dict[key] = next++;
                if (next > (1 << size) && size < 12) size++;
            }
            else
            {
                packer.Write(clear, size);                         // tabela cheia: recomeça
                dict.Clear();
                next = end + 1; size = minCodeSize + 1;
            }
            prefix = c;
        }
        packer.Write(prefix, size);
        packer.Write(end, size);
        packer.Finish();
    }

    private sealed class BitPacker
    {
        private readonly MemoryStream output;
        private readonly byte[] block = new byte[255];
        private int blockLength, bitBuffer, bitCount;

        public BitPacker(MemoryStream output) { this.output = output; }

        public void Write(int code, int size)
        {
            bitBuffer |= code << bitCount;
            bitCount += size;
            while (bitCount >= 8) { Push((byte)(bitBuffer & 255)); bitBuffer >>= 8; bitCount -= 8; }
        }

        private void Push(byte b)
        {
            block[blockLength++] = b;
            if (blockLength == 255) Flush();
        }

        private void Flush()
        {
            if (blockLength == 0) return;
            output.WriteByte((byte)blockLength);
            output.Write(block, 0, blockLength);
            blockLength = 0;
        }

        public void Finish()
        {
            if (bitCount > 0) Push((byte)(bitBuffer & 255));
            Flush();
            output.WriteByte(0);                                   // fim dos dados da imagem
        }
    }
}
