using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Forms;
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

    // Aviso de medidas que não dividem certinho, só na aplicação final (clique no OK). Um efeito não recebe
    // um sinal de "aplicado", mas a prévia só renderiza com a janela de opções aberta; a aplicação final
    // renderiza depois que ela fechou. Então: renderizou SEM a janela aberta = foi aplicado.
    private static readonly object warnGate = new();
    private static (int W, int H, int Cols, int Rows) lastWarned;
    private static long dialogCheckedAt;
    private static bool dialogWasOpen;
    private const string EffectTitle = "Grade de Sprites";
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

        WarnIfUneven(content.Width, content.Height, cols, rows);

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

    private static void WarnIfUneven(int width, int height, int cols, int rows)
    {
        // Prévia (janela aberta): nada a avisar, e a próxima aplicação final volta a poder avisar.
        if (IsOptionsDialogOpen())
        {
            lock (warnGate) lastWarned = default;
            return;
        }
        if (width % cols == 0 && height % rows == 0) return;

        var key = (width, height, cols, rows);
        lock (warnGate)
        {
            if (key == lastWarned) return;   // os blocos da mesma aplicação chamam isto várias vezes
            lastWarned = key;
        }
        ShowWarning(key);
    }

    /// <summary>Há uma janela visível do Paint.NET com o título deste efeito? (a janela de opções)</summary>
    private static bool IsOptionsDialogOpen()
    {
        long now = NowMs();
        lock (warnGate)
        {
            if (now - dialogCheckedAt < 150) return dialogWasOpen;   // evita enumerar janelas a cada bloco
        }

        bool found = false;
        uint myPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        var title = new System.Text.StringBuilder(256);
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd)) return true;
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid != myPid) return true;
            title.Clear();
            GetWindowText(hwnd, title, title.Capacity);
            if (title.ToString().Contains(EffectTitle, StringComparison.OrdinalIgnoreCase)) { found = true; return false; }
            return true;
        }, IntPtr.Zero);

        lock (warnGate) { dialogCheckedAt = now; dialogWasOpen = found; }
        return found;
    }

    private static long NowMs() => System.Diagnostics.Stopwatch.GetTimestamp() * 1000 / System.Diagnostics.Stopwatch.Frequency;

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hwnd, System.Text.StringBuilder text, int maxCount);

    private static void ShowWarning((int W, int H, int Cols, int Rows) key)
    {        string text =
            $"A área ({key.W} x {key.H} px) não divide certinho em {key.Cols} colunas x {key.Rows} linhas.\n\n" +
            (key.W % key.Cols != 0 ? $"• Largura: {key.W} px / {key.Cols} colunas = sobram {key.W % key.Cols} px.\n" : "") +
            (key.H % key.Rows != 0 ? $"• Altura: {key.H} px / {key.Rows} linhas = sobram {key.H % key.Rows} px.\n" : "") +
            "\nO efeito foi aplicado normalmente; as células só ficam com até 1 px de diferença entre si.";

        var thread = new Thread(() =>
        {
            try
            {
                using var owner = new Form { TopMost = true, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterScreen, Opacity = 0, Size = new System.Drawing.Size(1, 1) };
                owner.Show();
                MessageBox.Show(owner, text, "Grade de Sprites", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch { /* o aviso nunca pode derrubar o Paint.NET */ }
        }) { IsBackground = true, Name = "SpriteGridWarning" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }}
