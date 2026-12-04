using System;
using System.Collections.Generic;
using InlineObject;
using PaintDotNet;
using PaintDotNet.Effects;
using PaintDotNet.IndirectUI;
using PaintDotNet.Imaging;
using PaintDotNet.PropertySystem;
using PaintDotNet.Rendering;
using PluginShared;

namespace OutlineObject;

public sealed class OutlineObjectInfo : IPluginSupportInfo
{
    public string DisplayName => "Contorno Externo";
    public string Author => "Bruno";
    public string Copyright => "Bruno";
    public Version Version => new Version(1, 0, 0, 0);
    public Uri? WebsiteUri => null;
}

/// <summary>
/// Borda EXTERNA do objeto da camada (pixels com transparência ao redor, tipicamente um PNG sem seleção),
/// com as mesmas propriedades do Outline Object do BoltBait: Length (1-100, padrão 10), Color, AntiAlias
/// (ligado) e BlurRadius (0-100, padrão 0). Diferença: a cor já abre com a cor PRIMÁRIA do Paint.NET.
/// Código próprio, escrito do zero: não usa nada do plugin dele.
///
/// A borda é desenhada ATRÁS do objeto. Como um efeito só escreve dentro da seleção, a imagem precisa ter
/// espaço transparente em volta do objeto (ou a seleção cobrir essa folga).
///
/// Prévia ao vivo: a distância até o contorno do objeto é calculada uma vez por imagem e seleção (cache
/// estático); mexer nos controles só recalcula a cobertura de cada bloco a partir dessa distância.
/// </summary>
[PluginSupportInfo(typeof(OutlineObjectInfo))]
[EffectCategory(EffectCategory.Effect)]
public sealed class OutlineObjectEffect : PropertyBasedBitmapEffect
{
    private const string SubMenu = "Objeto";
    private const int MaxLength = 100, MaxBlur = 100;

    private enum PropertyNames { Length, Color, AntiAlias, BlurRadius }

    private sealed record Entry(ulong SourceHash, RectInt32 Region, float[] Distance);
    private static Entry? cached;
    private static readonly object cacheGate = new();

    private RectInt32 region;      // área onde a distância é calculada (seleção + folga para espessura e desfoque)
    private ulong sourceHash;

    public OutlineObjectEffect()
        : base("Contorno Externo", ResourceIcon.Load(typeof(OutlineObjectEffect).Assembly), SubMenu,
               BitmapEffectOptions.Create() with { IsConfigurable = true })
    {
    }

    protected override PropertyCollection OnCreatePropertyCollection()
    {
        var props = new List<Property>
        {
            new Int32Property(PropertyNames.Length, 10, 1, MaxLength),
            new Int32Property(PropertyNames.Color, PrimaryColorArgb(), int.MinValue, int.MaxValue),
            new BooleanProperty(PropertyNames.AntiAlias, true),
            new Int32Property(PropertyNames.BlurRadius, 0, 0, MaxBlur),
        };
        return new PropertyCollection(props);
    }

    protected override ControlInfo OnCreateConfigUI(PropertyCollection props)
    {
        ControlInfo ui = CreateDefaultConfigUI(props);
        ui.SetPropertyControlType(PropertyNames.Color, PropertyControlType.ColorWheel);
        ui.SetPropertyControlValue(PropertyNames.Length, ControlInfoPropertyNames.DisplayName, "Espessura (px)");
        ui.SetPropertyControlValue(PropertyNames.Color, ControlInfoPropertyNames.DisplayName, "Cor");
        ui.SetPropertyControlValue(PropertyNames.AntiAlias, ControlInfoPropertyNames.DisplayName, "Suavizar bordas");
        ui.SetPropertyControlValue(PropertyNames.BlurRadius, ControlInfoPropertyNames.DisplayName, "Desfoque (px)");
        return ui;
    }

    /// <summary>Cor primária do Paint.NET como ARGB (0xAARRGGBB); preto opaco se não der para ler.</summary>
    private int PrimaryColorArgb()
    {
        try
        {
            ColorRgba128Float linear = Environment.PrimaryColor.Get(Environment.Document.ColorContext);
            ColorBgra32 c = ColorBgra32.Round(linear, MidpointRounding.AwayFromZero);
            return unchecked((int)(((uint)c.A << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B));
        }
        catch
        {
            return unchecked((int)0xFF000000);
        }
    }

    protected override unsafe void OnInitializeRenderInfo(IBitmapEffectRenderInfo renderInfo)
    {
        using IEffectInputBitmap<ColorBgra32> source = Environment.GetSourceBitmapBgra32();
        SizeInt32 size = source.Size;
        RectInt32 sel = Geometry.ContentBounds(Environment.Selection.Geometry.GetBounds(null), size);

        // Folga em volta da seleção: o objeto pode estar fora dela e a borda/desfoque alcançam até aqui.
        int pad = MaxLength + BandMath.Margin(MaxBlur) + 2;
        region = RectInt32.Intersect(
            RectInt32.FromEdges(sel.Left - pad, sel.Top - pad, sel.Right + pad, sel.Bottom + pad),
            new RectInt32(0, 0, size.Width, size.Height));

        // Resumo do alfa da região: se a imagem muda, a distância é recalculada.
        ulong h = 14695981039346656037UL;
        using (IBitmapLock<ColorBgra32> src = source.Lock(region))
        {
            for (int y = 0; y < region.Height; y++)
            {
                ColorBgra32* row = (ColorBgra32*)((byte*)src.Buffer + (long)y * src.BufferStride);
                for (int x = 0; x < region.Width; x++) { h ^= row[x].A; h *= 1099511628211UL; }
            }
        }
        sourceHash = h ^ ((ulong)region.Left << 40) ^ ((ulong)region.Top << 20) ^ (ulong)region.Width * 31UL ^ (ulong)region.Height;
        base.OnInitializeRenderInfo(renderInfo);
    }

    protected override unsafe void OnRender(IBitmapEffectOutput output)
    {
        int length = Token.GetProperty<Int32Property>(PropertyNames.Length).Value;
        uint argb = unchecked((uint)Token.GetProperty<Int32Property>(PropertyNames.Color).Value);
        bool antiAlias = Token.GetProperty<BooleanProperty>(PropertyNames.AntiAlias).Value;
        int blur = Token.GetProperty<Int32Property>(PropertyNames.BlurRadius).Value;

        using IEffectInputBitmap<ColorBgra32> source = Environment.GetSourceBitmapBgra32();
        Entry entry = EnsureDistance(source);
        RectInt32 reg = entry.Region;

        float colorA = ((argb >> 24) & 0xFF) / 255f;
        int cr = (int)((argb >> 16) & 0xFF), cg = (int)((argb >> 8) & 0xFF), cb = (int)(argb & 0xFF);

        RectInt32 rect = output.Bounds;
        int m = BandMath.Margin(blur);
        int ww = rect.Width + 2 * m;
        float[] cov = BandMath.CoverageWindow(entry.Distance, reg.Width, reg.Height,
                                              rect.Left - reg.Left - m, rect.Top - reg.Top - m,
                                              ww, rect.Height + 2 * m, length, antiAlias, blur);

        using IBitmapLock<ColorBgra32> src = source.Lock(rect);
        using IBitmapLock<ColorBgra32> dst = output.LockBgra32();

        for (int y = 0; y < rect.Height; y++)
        {
            ColorBgra32* s = (ColorBgra32*)((byte*)src.Buffer + (long)y * src.BufferStride);
            ColorBgra32* d = (ColorBgra32*)((byte*)dst.Buffer + (long)y * dst.BufferStride);
            for (int x = 0; x < rect.Width; x++)
            {
                ColorBgra32 p = s[x];
                float a = colorA * cov[(y + m) * ww + x + m];
                if (a <= 0f || p.A == 255) { d[x] = p; continue; }

                // Objeto (p) por cima da cor da borda, em alfa direto.
                float pa = p.A / 255f;
                float outA = pa + a * (1f - pa);
                if (outA <= 0f) { d[x] = ColorBgra32.FromBgra(0, 0, 0, 0); continue; }
                float w1 = pa / outA, w2 = a * (1f - pa) / outA;
                d[x] = ColorBgra32.FromBgra(
                    ToByte(p.B * w1 + cb * w2), ToByte(p.G * w1 + cg * w2), ToByte(p.R * w1 + cr * w2), ToByte(outA * 255f));
            }
        }
    }

    /// <summary>Distância (px) de cada pixel FORA do objeto até o contorno dele; -1 dentro do objeto.</summary>
    private unsafe Entry EnsureDistance(IEffectInputBitmap<ColorBgra32> source)
    {
        lock (cacheGate)
        {
            if (cached != null && cached.SourceHash == sourceHash && cached.Region == region) return cached;

            // O objeto é o alfa da camada; invertido, o "dentro" do cálculo passa a ser o fora do objeto.
            // O cálculo trata o que está além da matriz como "objeto" (contorno ali); para a borda da imagem
            // não virar contorno, a matriz ganha uma moldura de "fora" mais larga que a espessura máxima.
            int w = region.Width, h = region.Height, pad = MaxLength + 2, pw = w + 2 * pad, ph = h + 2 * pad;
            var inverse = new float[pw * ph];
            Array.Fill(inverse, 1f);
            using (IBitmapLock<ColorBgra32> src = source.Lock(region))
            {
                for (int y = 0; y < h; y++)
                {
                    ColorBgra32* row = (ColorBgra32*)((byte*)src.Buffer + (long)y * src.BufferStride);
                    for (int x = 0; x < w; x++) inverse[(y + pad) * pw + x + pad] = 1f - row[x].A / 255f;
                }
            }
            float[] padded = EdgeDistance.InsideDepth(inverse, pw, ph);
            var distance = new float[w * h];
            for (int y = 0; y < h; y++) Array.Copy(padded, (y + pad) * pw + pad, distance, y * w, w);
            cached = new Entry(sourceHash, region, distance);
            return cached;
        }
    }

    private static byte ToByte(float v) => (byte)(v < 0f ? 0 : (v > 255f ? 255 : v + 0.5f));
}
