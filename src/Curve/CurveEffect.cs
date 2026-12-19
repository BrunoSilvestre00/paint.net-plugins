using System;
using System.Collections.Generic;
using PaintDotNet;
using PaintDotNet.Effects;
using PaintDotNet.IndirectUI;
using PaintDotNet.Imaging;
using PaintDotNet.PropertySystem;
using PaintDotNet.Rendering;
using PluginShared;

namespace Curve;

public sealed class CurveInfo : IPluginSupportInfo
{
    public string DisplayName => "Curvar";
    public string Author => "Bruno";
    public string Copyright => "Bruno";
    public Version Version => new Version(1, 0, 0, 0);
    public Uri? WebsiteUri => null;
}

/// <summary>
/// Curva o objeto em arco de círculo, como texto em arco: a largura do objeto passa a ocupar um arco de N
/// graus, mantendo o comprimento da linha de centro, e cada letra gira junto com o arco (nada de esticar).
/// Positivo faz "∩" (as pontas descem), negativo faz "∪".
///
/// Limitação do Paint.NET: um efeito só escreve dentro da seleção. Ao curvar, o objeto ocupa mais altura
/// (as pontas se afastam da linha de centro): selecione uma área maior que o objeto, com folga em cima e
/// embaixo, ou o excesso é cortado.
/// </summary>
[PluginSupportInfo(typeof(CurveInfo))]
[EffectCategory(EffectCategory.Effect)]
public sealed class CurveEffect : PropertyBasedBitmapEffect
{
    private const string SubMenu = "Distorção";

    private enum PropertyNames { Angle, Pivot }
    private enum PivotMode { Object, Selection }

    private RectInt32 content;            // área de origem: caixa da seleção
    private float selCx, selCy, selW;     // centro e largura da seleção
    private float objCx, objCy, objW;     // centro e largura do objeto (pixels com alfa > 0)

    public CurveEffect()
        : base("Curvar", ResourceIcon.Load(typeof(CurveEffect).Assembly), SubMenu,
               BitmapEffectOptions.Create() with { IsConfigurable = true })
    {
    }

    protected override PropertyCollection OnCreatePropertyCollection()
    {
        var props = new List<Property>
        {
            new DoubleProperty(PropertyNames.Angle, 90, -360, 360),
            StaticListChoiceProperty.CreateForEnum(PropertyNames.Pivot, PivotMode.Object),
        };
        return new PropertyCollection(props);
    }

    protected override ControlInfo OnCreateConfigUI(PropertyCollection props)
    {
        ControlInfo ui = CreateDefaultConfigUI(props);
        ui.SetPropertyControlValue(PropertyNames.Angle, ControlInfoPropertyNames.DisplayName, "Curvatura (° do arco; + = ∩, − = ∪)");
        ui.SetPropertyControlValue(PropertyNames.Pivot, ControlInfoPropertyNames.DisplayName, "Eixo do arco");
        PropertyControlInfo pivot = ui.FindControlForPropertyName(PropertyNames.Pivot);
        pivot.SetValueDisplayName(PivotMode.Object, "Centro do objeto");
        pivot.SetValueDisplayName(PivotMode.Selection, "Centro da seleção");
        return ui;
    }

    protected override unsafe void OnInitializeRenderInfo(IBitmapEffectRenderInfo renderInfo)
    {
        using IEffectInputBitmap<ColorBgra32> source = Environment.GetSourceBitmapBgra32();
        content = Geometry.ContentBounds(Environment.Selection.Geometry.GetBounds(null), source.Size);

        selCx = content.Left + content.Width / 2f;
        selCy = content.Top + content.Height / 2f;
        selW = content.Width;
        objCx = selCx; objCy = selCy; objW = selW;

        // Caixa dos pixels visíveis dentro da área de origem.
        using IBitmapLock<ColorBgra32> src = source.Lock(content);
        int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
        for (int y = 0; y < content.Height; y++)
        {
            ColorBgra32* row = (ColorBgra32*)((byte*)src.Buffer + (long)y * src.BufferStride);
            for (int x = 0; x < content.Width; x++)
            {
                if (row[x].A == 0) continue;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }
        if (maxX >= 0)
        {
            objCx = content.Left + (minX + maxX + 1) / 2f;
            objCy = content.Top + (minY + maxY + 1) / 2f;
            objW = maxX - minX + 1;
        }

        base.OnInitializeRenderInfo(renderInfo);
    }

    protected override unsafe void OnRender(IBitmapEffectOutput output)
    {
        double degrees = Token.GetProperty<DoubleProperty>(PropertyNames.Angle).Value;
        var pivot = (PivotMode)Token.GetProperty<StaticListChoiceProperty>(PropertyNames.Pivot).Value;
        var map = pivot == PivotMode.Object
            ? new ArcMap(objCx, objCy, objW, degrees * Math.PI / 180.0)
            : new ArcMap(selCx, selCy, selW, degrees * Math.PI / 180.0);

        RectInt32 rect = output.Bounds;
        using IBitmapLock<ColorBgra32> dst = output.LockBgra32();

        RectInt32 need = SourceNeeded(rect, map);
        if (!need.HasArea)
        {
            Sampling.Clear(dst, rect.Width, rect.Height);
            return;
        }

        using IEffectInputBitmap<ColorBgra32> source = Environment.GetSourceBitmapBgra32();
        using IBitmapLock<ColorBgra32> src = source.Lock(need);

        for (int y = 0; y < rect.Height; y++)
        {
            ColorBgra32* d = (ColorBgra32*)((byte*)dst.Buffer + (long)y * dst.BufferStride);
            double py = rect.Top + y + 0.5;
            for (int x = 0; x < rect.Width; x++)
            {
                (double sx, double sy) = map.ToSource(rect.Left + x + 0.5, py);
                d[x] = Sampling.SampleBilinear(src, need, (float)(sx - 0.5), (float)(sy - 0.5));
            }
        }
    }

    /// <summary>
    /// Região da origem que este bloco pode tocar. O mapa é contínuo, então os extremos aparecem no contorno
    /// do bloco (amostrado a cada poucos px); a margem cobre o filtro bilinear e o que fica entre amostras.
    /// </summary>
    private RectInt32 SourceNeeded(RectInt32 rect, ArcMap map)
    {
        double minX = double.MaxValue, maxX = double.MinValue, minY = double.MaxValue, maxY = double.MinValue;
        void Add(double px, double py)
        {
            (double sx, double sy) = map.ToSource(px, py);
            if (sx < minX) minX = sx; if (sx > maxX) maxX = sx;
            if (sy < minY) minY = sy; if (sy > maxY) maxY = sy;
        }

        const int Step = 8;
        for (int x = rect.Left; x <= rect.Right; x += Step) { Add(x, rect.Top); Add(x, rect.Bottom); }
        for (int y = rect.Top; y <= rect.Bottom; y += Step) { Add(rect.Left, y); Add(rect.Right, y); }
        Add(rect.Right, rect.Bottom);

        // Um bloco que contém o centro do círculo vê todas as direções: a origem inteira pode ser tocada.
        if (double.IsNaN(minX) || double.IsNaN(minY) || maxX - minX > 4 * content.Width || maxY - minY > 4 * content.Height)
            return content;

        const int Pad = 8;
        var r = RectInt32.FromEdges((int)Math.Floor(minX) - Pad, (int)Math.Floor(minY) - Pad,
                                    (int)Math.Ceiling(maxX) + Pad, (int)Math.Ceiling(maxY) + Pad);
        return RectInt32.Intersect(r, content);
    }
}
