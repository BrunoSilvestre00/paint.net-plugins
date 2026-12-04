using System;
using System.Threading;
using System.Windows.Forms;
using PaintDotNet;
using PaintDotNet.Effects;
using PaintDotNet.Imaging;
using PaintDotNet.PropertySystem;
using PaintDotNet.Rendering;
using PluginShared;

namespace AnimationPreview;

public sealed class AnimationPreviewInfo : IPluginSupportInfo
{
    public string DisplayName => "Animation Preview";
    public string Author => "Bruno";
    public string Copyright => "Bruno";
    public Version Version => new Version(1, 0, 0, 0);
    public Uri? WebsiteUri => null;
}

/// <summary>
/// Não altera a imagem. Ao aplicar, lê a seleção (ou a camada toda) e abre uma janela própria que
/// corta a imagem em colunas x linhas e toca os quadros em loop, com o intervalo em ms e o botão
/// "Salvar GIF". A janela roda numa thread à parte para não travar o Paint.NET; aplicar o efeito de
/// novo com a janela aberta só troca a imagem dela.
///
/// Um efeito só tem a janela de opções do próprio Paint.NET (sem animação), por isso a prévia é uma janela nossa.
/// </summary>
[PluginSupportInfo(typeof(AnimationPreviewInfo))]
[EffectCategory(EffectCategory.Effect)]
public sealed class AnimationPreviewEffect : PropertyBasedBitmapEffect
{
    private static readonly object Gate = new();
    private static PreviewForm? window;

    private RectInt32 content;

    public AnimationPreviewEffect()
        : base("Animation Preview", ResourceIcon.Load(typeof(AnimationPreviewEffect).Assembly), "Visualizar",
               BitmapEffectOptions.Create() with { IsConfigurable = false })
    {
    }

    protected override PropertyCollection OnCreatePropertyCollection() => PropertyCollection.CreateEmpty();

    protected override unsafe void OnInitializeRenderInfo(IBitmapEffectRenderInfo renderInfo)
    {
        using IEffectInputBitmap<ColorBgra32> source = Environment.GetSourceBitmapBgra32();
        content = Geometry.ContentBounds(Environment.Selection.Geometry.GetBounds(null), source.Size);

        var pixels = new byte[content.Width * content.Height * 4];
        using (IBitmapLock<ColorBgra32> src = source.Lock(content))
        {
            for (int y = 0; y < content.Height; y++)
                System.Runtime.InteropServices.Marshal.Copy(
                    (IntPtr)((byte*)src.Buffer + (long)y * src.BufferStride), pixels, y * content.Width * 4, content.Width * 4);
        }
        ShowWindow(pixels, content.Width, content.Height);

        base.OnInitializeRenderInfo(renderInfo);
    }

    /// <summary>A imagem não muda: copia a origem para a saída.</summary>
    protected override unsafe void OnRender(IBitmapEffectOutput output)
    {
        RectInt32 rect = output.Bounds;
        using IEffectInputBitmap<ColorBgra32> source = Environment.GetSourceBitmapBgra32();
        using IBitmapLock<ColorBgra32> src = source.Lock(rect);
        using IBitmapLock<ColorBgra32> dst = output.LockBgra32();
        for (int y = 0; y < rect.Height; y++)
            Buffer.MemoryCopy((byte*)src.Buffer + (long)y * src.BufferStride,
                              (byte*)dst.Buffer + (long)y * dst.BufferStride,
                              rect.Width * 4L, rect.Width * 4L);
    }

    private static void ShowWindow(byte[] pixels, int width, int height)
    {
        lock (Gate)
        {
            PreviewForm? open = window;
            if (open != null && !open.IsDisposed && open.IsHandleCreated)
            {
                try
                {
                    open.BeginInvoke(() => { open.SetImage(pixels, width, height); open.Activate(); });
                    return;
                }
                catch (InvalidOperationException) { /* fechou agora: abre outra */ }
            }

            var thread = new Thread(() =>
            {
                try
                {
                    var form = new PreviewForm();
                    form.SetImage(pixels, width, height);
                    form.FormClosed += (_, _) => { lock (Gate) { if (ReferenceEquals(window, form)) window = null; } };
                    lock (Gate) window = form;
                    Application.Run(form);
                }
                catch (Exception ex)
                {
                    // Nunca derrubar o Paint.NET por causa da janela de prévia.
                    System.Diagnostics.Debug.WriteLine("Animation Preview: " + ex);
                    lock (Gate) window = null;
                }
            }) { IsBackground = true, Name = "AnimationPreview" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }
    }
}
