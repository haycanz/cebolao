using System.Drawing.Drawing2D;

namespace MediviaHelper;

/// <summary>
/// Faixa em cima do log: "Ver no log:" e um botãozinho (pílula) para "Todos" e para cada personagem.
/// O escolhido fica aceso; o log mostra só as linhas dele.
/// </summary>
internal sealed class LogFilterBar : FlowLayoutPanel
{
    public const string AllText = "Todos";

    readonly Label _caption;
    string? _selected; // null = todos

    /// <summary>Personagem escolhido (nome curto), ou null para todos.</summary>
    public string? Selected => _selected;

    /// <summary>Chamado quando a pessoa troca o personagem do filtro.</summary>
    public event Action? Changed;

    public LogFilterBar()
    {
        AutoSize = true;
        WrapContents = true;
        Margin = new Padding(0, 4, 0, 2);
        Padding = Padding.Empty;
        _caption = new Label { Text = "Ver no log:", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(3, 5, 4, 3) };
        Controls.Add(_caption);
        SetNames(Array.Empty<string>());
    }

    /// <summary>Personagens abertos. O escolhido continua na lista mesmo que o jogo dele tenha fechado.</summary>
    public void SetNames(IEnumerable<string> names)
    {
        var list = names.Distinct().ToList();
        if (_selected != null && !list.Contains(_selected)) list.Add(_selected);
        var now = Controls.OfType<Chip>().Skip(1).Select(c => c.Name).ToList();
        if (now.SequenceEqual(list) && Controls.Count > 1) return;
        SuspendLayout();
        foreach (var c in Controls.OfType<Chip>().ToList()) { Controls.Remove(c); c.Dispose(); }
        Controls.Add(NewChip(AllText, null));
        foreach (var n in list) Controls.Add(NewChip(n, n));
        ResumeLayout();
    }

    Chip NewChip(string text, string? value)
    {
        var chip = new Chip(text) { Name = value ?? "", On = value == _selected };
        chip.Click += (_, _) =>
        {
            if (_selected == value) return;
            _selected = value;
            foreach (var c in Controls.OfType<Chip>()) c.On = c == chip;
            Changed?.Invoke();
        };
        return chip;
    }

    /// <summary>Botãozinho redondo, desenhado com suavização (sem serrilhado).</summary>
    sealed class Chip : Control
    {
        bool _on, _hover;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool On { get => _on; set { _on = value; Invalidate(); } }

        public Chip(string text)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            Text = text;
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            var size = TextRenderer.MeasureText(text, Font, Size.Empty, TextFormatFlags.NoPadding);
            Size = new Size(size.Width + 20, size.Height + 8);
            Margin = new Padding(2, 2, 2, 2);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

        static Color Accent => Theme.IsMedivia ? Theme.MOrange : Theme.Dark ? Color.FromArgb(100, 170, 255) : Color.FromArgb(0, 95, 184);

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float d = r.Height;
            using var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 90, 180);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 180);
            path.CloseFigure();
            var accent = Accent;
            if (_on)
            {
                using var fill = new SolidBrush(accent);
                g.FillPath(fill, path);
            }
            else
            {
                using var pen = new Pen(_hover ? accent : Theme.Muted, 1f);
                g.DrawPath(pen, path);
            }
            var fore = _on ? (Theme.IsMedivia || Theme.Dark ? Color.Black : Color.White) : _hover ? accent : Theme.Text;
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }
}
