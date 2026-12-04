using System;
using System.Collections.Generic;

namespace AnimationPreview;

/// <summary>Corta uma imagem (BGRA, 4 bytes por pixel) em colunas x linhas de quadros iguais.</summary>
internal static class FrameSlicer
{
    /// <summary>
    /// Quadros na ordem de leitura (esquerda para direita, de cima para baixo). Cada quadro mede
    /// floor(largura/colunas) x floor(altura/linhas); a sobra de pixels no fim é ignorada.
    /// Devolve lista vazia se a grade não couber (quadro de menos de 1 px).
    /// </summary>
    public static List<byte[]> Slice(byte[] bgra, int width, int height, int cols, int rows, out int frameWidth, out int frameHeight)
    {
        var frames = new List<byte[]>();
        frameWidth = cols > 0 ? width / cols : 0;
        frameHeight = rows > 0 ? height / rows : 0;
        if (frameWidth < 1 || frameHeight < 1) { frameWidth = frameHeight = 0; return frames; }

        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                var frame = new byte[frameWidth * frameHeight * 4];
                for (int y = 0; y < frameHeight; y++)
                    Buffer.BlockCopy(bgra, (((r * frameHeight) + y) * width + c * frameWidth) * 4,
                                     frame, y * frameWidth * 4, frameWidth * 4);
                frames.Add(frame);
            }
        return frames;
    }
}
