using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace MediviaHelper;

/// <summary>
/// Texto com degradê laranja que anda da esquerda para a direita (destaques do log e nomes dos chars).
/// Quem usa precisa repintar de tempos em tempos: <see cref="Tick"/> avisa a cada ~40 ms.
/// </summary>
internal static class OrangeGradient
{
    static readonly Color[] Oranges =
    {
        // tons próximos: o brilho que anda é sutil
        Color.FromArgb(230, 115, 25), Color.FromArgb(250, 145, 40), Color.FromArgb(255, 190, 105),
        Color.FromArgb(250, 145, 40), Color.FromArgb(230, 115, 25),
    };
    /// <summary>Tons de vermelho (avisos importantes).</summary>
    public static readonly Color[] Reds =
    {
        Color.FromArgb(205, 45, 40), Color.FromArgb(235, 70, 60), Color.FromArgb(255, 125, 110),
        Color.FromArgb(235, 70, 60), Color.FromArgb(205, 45, 40),
    };
    const int Width = 240;     // largura de um "ciclo" do degradê, em pixels
    const int CycleMs = 4200;  // tempo para o degradê andar um ciclo

    public static readonly StringFormat Format = new(StringFormat.GenericTypographic) { Trimming = StringTrimming.Word };

    // um único relógio para todo mundo que anima
    static readonly System.Windows.Forms.Timer Timer = new() { Interval = 40 };
    static int _subscribers;
    static event Action? TickEvent;

    /// <summary>Chamado a cada ~40 ms enquanto alguém estiver inscrito (na thread da interface).</summary>
    public static event Action Tick
    {
        add { TickEvent += value; if (++_subscribers == 1) { Timer.Tick += OnTimer; Timer.Start(); } }
        remove { TickEvent -= value; if (--_subscribers == 0) { Timer.Stop(); Timer.Tick -= OnTimer; } }
    }
    static void OnTimer(object? s, EventArgs e) => TickEvent?.Invoke();

    /// <summary>Pincel do degradê na posição atual da animação, começando em <paramref name="originX"/>.</summary>
    /// <param name="colors">tons do degradê (laranja se não disser).</param>
    public static LinearGradientBrush Brush(float originX, Color[]? colors = null)
    {
        var cs = colors ?? Oranges;
        float shift = (Environment.TickCount64 % CycleMs) / (float)CycleMs * Width;
        var brush = new LinearGradientBrush(new Rectangle(0, 0, Width, 1), cs[0], cs[^1], 0f)
        {
            InterpolationColors = new ColorBlend
            {
                Colors = cs,
                Positions = Enumerable.Range(0, cs.Length).Select(i => i / (float)(cs.Length - 1)).ToArray(),
            },
            WrapMode = WrapMode.Tile,
        };
        brush.TranslateTransform(originX + shift, 0);
        return brush;
    }

    /// <summary>Escreve o texto com o degradê (quebra linha se não couber no retângulo).</summary>
    public static void DrawString(Graphics g, string text, Font font, RectangleF rect, Color[]? colors = null)
    {
        using var brush = Brush(rect.X, colors);
        var old = g.TextRenderingHint;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.DrawString(text, font, brush, rect, Format);
        g.TextRenderingHint = old;
    }
}

/// <summary>
/// Caixinha de marcar com o texto em degradê laranja animado (nomes dos chars em "Auto cast").
/// Desenhada à mão em todos os temas.
/// </summary>
internal class GradientCheckBox : CheckBox
{
    bool _hover;

    public GradientCheckBox()
    {
        FlatStyle = FlatStyle.Flat;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Padding = new Padding(0, 0, 10, 0); // folga: o texto desenhado aqui é um pouco mais largo
        OrangeGradient.Tick += Invalidate;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) OrangeGradient.Tick -= Invalidate;
        base.Dispose(disposing);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var back = BackColor == Color.Transparent ? Parent?.BackColor ?? SystemColors.Control : BackColor;
        using (var b = new SolidBrush(back)) g.FillRectangle(b, ClientRectangle);
        double k = DeviceDpi / 96.0;
        int sz = (int)Math.Round(13 * k);
        var box = new Rectangle(0, (Height - sz) / 2, sz, sz);
        if (Theme.IsMedivia) Theme.DrawCheckGlyph(g, box, Checked, Enabled, _hover);
        else
            System.Windows.Forms.CheckBoxRenderer.DrawCheckBox(g, box.Location,
                Checked ? System.Windows.Forms.VisualStyles.CheckBoxState.CheckedNormal : System.Windows.Forms.VisualStyles.CheckBoxState.UncheckedNormal);
        float tx = box.Right + (float)(4 * k);
        var size = g.MeasureString(Text, Font, PointF.Empty, OrangeGradient.Format);
        var rect = new RectangleF(tx, (Height - size.Height) / 2f, Math.Max(1, Width - tx), size.Height + 1);
        OrangeGradient.DrawString(g, Text, Font, rect);
    }
}

/// <summary>Texto (que quebra linha) com degradê animado; vermelho por padrão, para avisos.</summary>
internal sealed class GradientLabel : Control
{
    readonly Color[] Colors = OrangeGradient.Reds;
    readonly int _maxWidth;

    public GradientLabel(string text, int maxWidth = 440)
    {
        _maxWidth = maxWidth;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        Text = text;
        OrangeGradient.Tick += Invalidate;
        FitSize();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) OrangeGradient.Tick -= Invalidate;
        base.Dispose(disposing);
    }

    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); FitSize(); }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); FitSize(); }

    /// <summary>Largura até o máximo; altura para caber o texto todo.</summary>
    void FitSize()
    {
        using var g = CreateGraphics();
        var size = g.MeasureString(Text, Font, _maxWidth, OrangeGradient.Format);
        Size = new Size((int)Math.Ceiling(size.Width) + 4, (int)Math.Ceiling(size.Height) + 2);
    }

    protected override void OnPaint(PaintEventArgs e) =>
        OrangeGradient.DrawString(e.Graphics, Text, Font, new RectangleF(0, 0, Width, Height), Colors);
}

/// <summary>
/// Brilho sutil que passa na diagonal por cima do que está selecionado, em looping. Tem relógio próprio, mais
/// rápido que o do degradê (~60 quadros por segundo enquanto passa), e o movimento acelera e freia suave.
/// </summary>
internal static class LightSweep
{
    const int CycleMs = 3000, SweepMs = 1400, Band = 90;

    static readonly System.Windows.Forms.Timer Timer = new() { Interval = 15 };
    static int _subscribers;
    static event Action? TickEvent;
    static bool _wasSweeping;

    /// <summary>Chamado ~60x por segundo enquanto o brilho passa (e uma vez quando ele termina, para apagar).</summary>
    public static event Action Tick
    {
        add { TickEvent += value; if (++_subscribers == 1) { Timer.Tick += OnTimer; Timer.Start(); } }
        remove { TickEvent -= value; if (--_subscribers == 0) { Timer.Stop(); Timer.Tick -= OnTimer; } }
    }

    static void OnTimer(object? s, EventArgs e)
    {
        bool sweeping = Environment.TickCount64 % CycleMs <= SweepMs;
        // na pausa entre uma passada e outra não precisa repintar nada
        if (sweeping || _wasSweeping) TickEvent?.Invoke();
        _wasSweeping = sweeping;
    }

    /// <summary>Desenha o brilho na posição atual da animação, só dentro de <paramref name="area"/>.</summary>
    public static void Draw(Graphics g, Rectangle area, int alpha = 34)
    {
        long t = Environment.TickCount64 % CycleMs;
        if (t > SweepMs || area.Width <= 0 || area.Height <= 0) return; // pausa entre uma passada e outra
        float p = t / (float)SweepMs;
        p = p * p * (3 - 2 * p);                 // acelera no começo e freia no fim (suave)
        float fade = (float)Math.Sin(Math.PI * (t / (float)SweepMs)); // aparece e some aos poucos
        int a = (int)Math.Round(alpha * fade);
        if (a <= 0) return;
        // a faixa é desenhada "em pé" num sistema girado 22°: as bordas dela têm brilho zero, então não fica corte
        float margin = Band / 2f + area.Height * 0.45f + 4; // só o bastante para a faixa entrar e sair inteira
        float cx = area.Left - margin + p * (area.Width + 2 * margin), cy = area.Top + area.Height / 2f;
        float len = area.Width + area.Height * 2f;
        var state = g.Save();
        g.SetClip(area);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.CompositingQuality = CompositingQuality.HighQuality;
        g.TranslateTransform(cx, cy);
        g.RotateTransform(22);
        var rect = new RectangleF(-Band / 2f, -len / 2f, Band, len);
        using var brush = new LinearGradientBrush(rect, Color.Transparent, Color.Transparent, LinearGradientMode.Horizontal)
        {
            InterpolationColors = new ColorBlend
            {
                Colors = new[]
                {
                    Color.FromArgb(0, 255, 248, 235), Color.FromArgb(a / 5, 255, 248, 235), Color.FromArgb(a * 3 / 5, 255, 248, 235),
                    Color.FromArgb(a, 255, 248, 235), Color.FromArgb(a * 3 / 5, 255, 248, 235), Color.FromArgb(a / 5, 255, 248, 235),
                    Color.FromArgb(0, 255, 248, 235),
                },
                Positions = new[] { 0f, 0.2f, 0.38f, 0.5f, 0.62f, 0.8f, 1f },
            },
        };
        g.FillRectangle(brush, rect);
        g.Restore(state);
    }
}
