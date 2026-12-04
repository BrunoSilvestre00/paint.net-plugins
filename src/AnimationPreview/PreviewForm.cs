using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace AnimationPreview;

/// <summary>Janela com a animação tocando em loop e os controles na lateral.</summary>
internal sealed class PreviewForm : Form
{
    private readonly NumericUpDown cols = Num(1, 1, 1000), rows = Num(1, 1, 1000);
    private readonly NumericUpDown interval = Num(100, 20, 10000), zoom = Num(4, 1, 64);
    private readonly CheckBox fit = new() { Text = "Ajustar à janela", Checked = true, AutoSize = true };
    private readonly Button play = new() { Text = "Pausar", Dock = DockStyle.Top, Height = 30 };
    private readonly Button save = new() { Text = "Salvar GIF...", Dock = DockStyle.Top, Height = 30 };
    private readonly Label info = new() { AutoSize = true, MaximumSize = new Size(190, 0) };
    private readonly Label status = new() { AutoSize = true };
    private readonly Canvas canvas = new() { Dock = DockStyle.Fill };
    private readonly System.Windows.Forms.Timer timer = new();

    private byte[] pixels = Array.Empty<byte>();
    private int imageWidth, imageHeight;
    private List<byte[]> frameData = new();
    private readonly List<Bitmap> frames = new();
    private int frameWidth, frameHeight, current;

    public PreviewForm()
    {
        Text = "Animation Preview";
        ClientSize = new Size(760, 520);
        MinimumSize = new Size(520, 360);
        StartPosition = FormStartPosition.CenterScreen;
        Font = SystemFonts.MessageBoxFont ?? Font;

        var side = new Panel { Dock = DockStyle.Left, Width = 220, Padding = new Padding(12) };
        var layout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true,
        };
        layout.Controls.Add(Caption("Colunas (cols)")); layout.Controls.Add(cols);
        layout.Controls.Add(Caption("Linhas (rows)")); layout.Controls.Add(rows);
        layout.Controls.Add(Caption("Intervalo entre quadros (ms)")); layout.Controls.Add(interval);
        layout.Controls.Add(Caption("Zoom")); layout.Controls.Add(fit); layout.Controls.Add(zoom);
        layout.Controls.Add(Spacer(10));
        layout.Controls.Add(status);
        layout.Controls.Add(info);
        side.Controls.Add(layout);

        var buttons = new Panel { Dock = DockStyle.Bottom, Height = 76 };
        buttons.Controls.Add(save);
        buttons.Controls.Add(Spacer(6, DockStyle.Top));
        buttons.Controls.Add(play);
        side.Controls.Add(buttons);

        Controls.Add(canvas);
        Controls.Add(side);

        EventHandler regrid = (_, _) => Rebuild();
        cols.ValueChanged += regrid;
        rows.ValueChanged += regrid;
        interval.ValueChanged += (_, _) => timer.Interval = (int)interval.Value;
        zoom.ValueChanged += (_, _) => canvas.Invalidate();
        fit.CheckedChanged += (_, _) => { zoom.Enabled = !fit.Checked; canvas.Invalidate(); };
        zoom.Enabled = false;
        play.Click += (_, _) => { timer.Enabled = !timer.Enabled; play.Text = timer.Enabled ? "Pausar" : "Tocar"; };
        save.Click += (_, _) => SaveGif();

        timer.Interval = (int)interval.Value;
        timer.Tick += (_, _) => Advance();
        timer.Start();

        canvas.Paint += PaintFrame;
        FormClosed += (_, _) => { timer.Dispose(); Clear(); };
    }

    /// <summary>Troca a imagem de origem (BGRA, 4 bytes por pixel) e refaz os quadros com a grade atual.</summary>
    public void SetImage(byte[] bgra, int width, int height)
    {
        pixels = bgra; imageWidth = width; imageHeight = height;
        Rebuild();
    }

    private void Rebuild()
    {
        Clear();
        frameData = FrameSlicer.Slice(pixels, imageWidth, imageHeight, (int)cols.Value, (int)rows.Value, out frameWidth, out frameHeight);
        foreach (byte[] f in frameData) frames.Add(ToBitmap(f, frameWidth, frameHeight));
        current = 0;

        bool ok = frames.Count > 0;
        save.Enabled = ok;
        status.Text = ok ? $"{frames.Count} quadros de {frameWidth}x{frameHeight} px" : "A grade não cabe na imagem.";
        int lostX = ok ? imageWidth - frameWidth * (int)cols.Value : 0, lostY = ok ? imageHeight - frameHeight * (int)rows.Value : 0;
        info.Text = $"Imagem: {imageWidth}x{imageHeight} px" +
                    (lostX > 0 || lostY > 0 ? $"\nSobra ignorada: {lostX} px (largura), {lostY} px (altura). A grade não divide a imagem certinho." : "");
        canvas.Invalidate();
    }

    private void Advance()
    {
        if (frames.Count == 0) return;
        current = (current + 1) % frames.Count;
        status.Text = $"Quadro {current + 1}/{frames.Count} ({frameWidth}x{frameHeight} px)";
        canvas.Invalidate();
    }

    private void Clear()
    {
        foreach (Bitmap b in frames) b.Dispose();
        frames.Clear();
    }

    private static Bitmap ToBitmap(byte[] bgra, int w, int h)
    {
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        for (int y = 0; y < h; y++)
            System.Runtime.InteropServices.Marshal.Copy(bgra, y * w * 4, data.Scan0 + y * data.Stride, w * 4);
        bmp.UnlockBits(data);
        return bmp;
    }

    private void PaintFrame(object? sender, PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Rectangle area = canvas.ClientRectangle;
        using (var light = new SolidBrush(Color.FromArgb(235, 235, 235)))
        using (var dark = new SolidBrush(Color.FromArgb(205, 205, 205)))
        {
            g.FillRectangle(light, area);
            for (int y = 0; y < area.Height; y += 12)
                for (int x = ((y / 12) & 1) * 12; x < area.Width; x += 24)
                    g.FillRectangle(dark, x, y, 12, 12);
        }
        if (frames.Count == 0) return;

        int scale = fit.Checked
            ? Math.Max(1, Math.Min((area.Width - 16) / frameWidth, (area.Height - 16) / frameHeight))
            : (int)zoom.Value;
        int w = frameWidth * scale, h = frameHeight * scale;
        var dest = new Rectangle(area.Left + (area.Width - w) / 2, area.Top + (area.Height - h) / 2, w, h);

        g.InterpolationMode = InterpolationMode.NearestNeighbor;   // pixel art: sem suavizar
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(frames[current], dest, 0, 0, frameWidth, frameHeight, GraphicsUnit.Pixel);
        using var pen = new Pen(Color.FromArgb(120, 0, 0, 0));
        g.DrawRectangle(pen, dest.X - 1, dest.Y - 1, dest.Width + 1, dest.Height + 1);
    }

    private void SaveGif()
    {
        if (frameData.Count == 0) return;
        using var dialog = new SaveFileDialog
        {
            Filter = "GIF animado (*.gif)|*.gif", FileName = "animacao.gif", DefaultExt = "gif", OverwritePrompt = true,
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            File.WriteAllBytes(dialog.FileName, GifEncoder.Encode(frameData, frameWidth, frameHeight, (int)interval.Value));
            MessageBox.Show(this, $"GIF salvo com {frameData.Count} quadros:\n{dialog.FileName}", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Não foi possível salvar o GIF:\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static NumericUpDown Num(int value, int min, int max) =>
        new() { Minimum = min, Maximum = max, Value = value, Width = 190 };

    private static Label Caption(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(3, 10, 3, 2) };

    private static Control Spacer(int height, DockStyle dock = DockStyle.None) =>
        new Panel { Height = height, Width = 10, Dock = dock };

    /// <summary>Controle com buffer duplo para a animação não piscar.</summary>
    private sealed class Canvas : Control
    {
        public Canvas() { DoubleBuffered = true; ResizeRedraw = true; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true); }
    }
}
