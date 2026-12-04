using System;
using System.Collections.Generic;
using PaintDotNet;
using PaintDotNet.Effects;
using PaintDotNet.IndirectUI;
using PaintDotNet.Imaging;
using PaintDotNet.PropertySystem;
using PaintDotNet.Rendering;
using PluginShared;

namespace SpriteGrid;

public sealed class SpriteGridInfo : IPluginSupportInfo
{
    public string DisplayName => "Grade de Sprites";
    public string Author => "Bruno";
    public string Copyright => "Bruno";
    public Version Version => new Version(1, 0, 0, 0);
    public Uri? WebsiteUri => null;
}

/// <summary>
/// Divide a seleção (ou a imagem toda, sem seleção) em linhas x colunas e pinta as células
/// alternadas (xadrez) com a cor primária e a secundária, com a transparência escolhida.
/// Serve para enxergar o espaço de cada sprite numa sprite sheet. Substitui os pixels da seleção.
/// </summary>
[PluginSupportInfo(typeof(SpriteGridInfo))]
[EffectCategory(EffectCategory.Effect)]
public sealed class SpriteGridEffect : PropertyBasedBitmapEffect
{
    private enum PropertyNames { Rows, Columns, Transparency }

    private RectInt32 content;
    private ColorBgra32 primary = ColorBgra32.FromBgra(0, 0, 0, 255), secondary = ColorBgra32.FromBgra(255, 255, 255, 255);

    public SpriteGridEffect()
        : base("Grade de Sprites", ResourceIcon.Load(typeof(SpriteGridEffect).Assembly), "Visualizar",
               BitmapEffectOptions.Create() with { IsConfigurable = true })
    {
    }

    protected override PropertyCollection OnCreatePropertyCollection()
    {
        var props = new List<Property>
        {
            new Int32Property(PropertyNames.Rows, 1, 1, 1000),
            new Int32Property(PropertyNames.Columns, 1, 1, 1000),
            new Int32Property(PropertyNames.Transparency, 50, 0, 100),
        };
        return new PropertyCollection(props);
    }

    protected override ControlInfo OnCreateConfigUI(PropertyCollection props)
    {
        ControlInfo ui = CreateDefaultConfigUI(props);
        ui.SetPropertyControlValue(PropertyNames.Rows, ControlInfoPropertyNames.DisplayName, "Linhas (rows)");
        ui.SetPropertyControlValue(PropertyNames.Columns, ControlInfoPropertyNames.DisplayName, "Colunas (columns)");
        ui.SetPropertyControlValue(PropertyNames.Transparency, ControlInfoPropertyNames.DisplayName, "Transparência (%)");
        return ui;
    }

    protected override void OnInitializeRenderInfo(IBitmapEffectRenderInfo renderInfo)
    {
        using IEffectInputBitmap<ColorBgra32> source = Environment.GetSourceBitmapBgra32();
        content = Geometry.ContentBounds(Environment.Selection.Geometry.GetBounds(null), source.Size);
        primary = ReadColor(Environment.PrimaryColor, ColorBgra32.FromBgra(0, 0, 0, 255));
        secondary = ReadColor(Environment.SecondaryColor, ColorBgra32.FromBgra(255, 255, 255, 255));
        base.OnInitializeRenderInfo(renderInfo);
    }

    private ColorBgra32 ReadColor(ManagedColor color, ColorBgra32 fallback)
    {
        try
        {
            return ColorBgra32.Round(color.Get(Environment.Document.ColorContext), MidpointRounding.AwayFromZero);
        }
        catch
        {
            return fallback;
        }
    }

    protected override unsafe void OnRender(IBitmapEffectOutput output)
    {
        int rows = Token.GetProperty<Int32Property>(PropertyNames.Rows).Value;
        int cols = Token.GetProperty<Int32Property>(PropertyNames.Columns).Value;
        int transparency = Token.GetProperty<Int32Property>(PropertyNames.Transparency).Value;

        byte alpha = (byte)Math.Round(255.0 * (100 - transparency) / 100.0);
        ColorBgra32 a = ColorBgra32.FromBgra(primary.B, primary.G, primary.R, alpha);
        ColorBgra32 b = ColorBgra32.FromBgra(secondary.B, secondary.G, secondary.R, alpha);

        RectInt32 rect = output.Bounds;
        using IBitmapLock<ColorBgra32> dst = output.LockBgra32();

        int w = Math.Max(1, content.Width), h = Math.Max(1, content.Height);
        for (int y = 0; y < rect.Height; y++)
        {
            ColorBgra32* d = (ColorBgra32*)((byte*)dst.Buffer + (long)y * dst.BufferStride);
            int row = (int)Math.Clamp((long)(rect.Top + y - content.Top) * rows / h, 0, rows - 1);
            for (int x = 0; x < rect.Width; x++)
            {
                int col = (int)Math.Clamp((long)(rect.Left + x - content.Left) * cols / w, 0, cols - 1);
                d[x] = ((row + col) & 1) == 0 ? a : b;
            }
        }
    }
}
