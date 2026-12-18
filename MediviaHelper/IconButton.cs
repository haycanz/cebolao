namespace MediviaHelper;

/// <summary>
/// Ícone clicável sem cara de botão (sem fundo nem borda): só o desenho, que acende ao passar o mouse.
/// O ícone vem da fonte de símbolos do Windows (Segoe Fluent Icons / MDL2 Assets), desenhado como forma com bordas suaves.
/// </summary>
internal sealed class IconButton : Control
{
    public const string Gear = "\uE713", Trash = "\uE74D", Book = "\uE736", Keyboard = "\uE765";

    readonly string _glyph;
    bool _hover, _down;

    public IconButton(string glyph, int size = 26)
    {
        _glyph = glyph;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false); // clicar não tira o foco de onde estava
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        int px = (int)Math.Round(size * DeviceDpi / 96.0);
        Size = new Size(px, px);
        Margin = new Padding(2);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = _down = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _down = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _down = false; Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

    static Color Accent => Theme.IsMedivia ? Theme.MOrange : Theme.Dark ? Color.FromArgb(100, 170, 255) : Color.FromArgb(0, 95, 184);

    /// <summary>Fonte de ícones: a do Windows 11 (traço mais limpo) se tiver; senão a do Windows 10 (mesmos códigos).</summary>
    static readonly FontFamily IconFamily =
        FontFamily.Families.FirstOrDefault(f => f.Name == "Segoe Fluent Icons") ??
        FontFamily.Families.FirstOrDefault(f => f.Name == "Segoe MDL2 Assets") ?? FontFamily.GenericSansSerif;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var color = !Enabled ? Color.FromArgb(110, 110, 110) : _hover ? Accent : ForeColor;
        // tamanho do ícone em pixels (~75% do controle); apertando, fica um tiquinho menor
        float px = Math.Min(Width, Height) * (_down ? 0.68f : 0.75f);
        // o ícone vira uma forma (contorno) e é pintado com suavização de verdade, sem o "encaixe nos pixels"
        // que o desenho de texto faz (é isso que deixava as bordas serrilhadas)
        using var path = new System.Drawing.Drawing2D.GraphicsPath();
        path.AddString(_glyph, IconFamily, (int)FontStyle.Regular, px, PointF.Empty, StringFormat.GenericTypographic);
        var b = path.GetBounds();
        if (b.Width <= 0 || b.Height <= 0) return;
        using var m = new System.Drawing.Drawing2D.Matrix();
        m.Translate((Width - b.Width) / 2f - b.X, (Height - b.Height) / 2f - b.Y);
        path.Transform(m);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
        g.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;
        using var brush = new SolidBrush(color);
        g.FillPath(brush, path);
    }
}
