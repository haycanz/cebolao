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
        Color.FromArgb(200, 70, 0), Color.FromArgb(255, 140, 0), Color.FromArgb(255, 215, 110),
        Color.FromArgb(255, 140, 0), Color.FromArgb(200, 70, 0),
    };
    const int Width = 160;     // largura de um "ciclo" do degradê, em pixels
    const int CycleMs = 1400;  // tempo para o degradê andar um ciclo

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
    public static LinearGradientBrush Brush(float originX)
    {
        float shift = (Environment.TickCount64 % CycleMs) / (float)CycleMs * Width;
        var brush = new LinearGradientBrush(new Rectangle(0, 0, Width, 1), Oranges[0], Oranges[^1], 0f)
        {
            InterpolationColors = new ColorBlend
            {
                Colors = Oranges,
                Positions = Enumerable.Range(0, Oranges.Length).Select(i => i / (float)(Oranges.Length - 1)).ToArray(),
            },
            WrapMode = WrapMode.Tile,
        };
        brush.TranslateTransform(originX + shift, 0);
        return brush;
    }

    /// <summary>Escreve o texto com o degradê (quebra linha se não couber no retângulo).</summary>
    public static void DrawString(Graphics g, string text, Font font, RectangleF rect)
    {
        using var brush = Brush(rect.X);
        var old = g.TextRenderingHint;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.DrawString(text, font, brush, rect, Format);
        g.TextRenderingHint = old;
    }
}

/// <summary>
/// Caixinha de marcar com o texto em degradê laranja animado (nomes dos chars em "Teclas automáticas").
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
