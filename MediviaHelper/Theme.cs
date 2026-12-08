namespace MediviaHelper;

public enum ThemeKind { Light, Dark, Medivia }

/// <summary>
/// Cores que dependem do tema (claro / escuro / Medivia). O tema é escolhido ao iniciar o programa.
/// O tema Medivia é o escuro do Windows mais um estilo próprio inspirado nos painéis do jogo:
/// fundo quase preto, bordas cinza finas, barra de título em cada painel, títulos em laranja, texto branco em negrito.
/// </summary>
internal static class Theme
{
    public static ThemeKind Kind { get; private set; } = ThemeKind.Light;
    public static bool IsMedivia => Kind == ThemeKind.Medivia;

#pragma warning disable WFO5001 // modo escuro do WinForms ainda é marcado como experimental
    public static bool Dark => Application.IsDarkModeEnabled;

    /// <summary>Liga o tema. Precisa ser chamado antes de criar qualquer janela.</summary>
    public static void Apply(ThemeKind kind)
    {
        Kind = kind;
        if (kind != ThemeKind.Light) Application.SetColorMode(SystemColorMode.Dark);
    }
#pragma warning restore WFO5001

    public static string Label(ThemeKind k) => k switch
    {
        ThemeKind.Dark => "Escuro",
        ThemeKind.Medivia => "Medivia",
        _ => "Claro",
    };

    // ---------------------------------------------------------------- paleta Medivia
    public static readonly Color MBack = Color.FromArgb(20, 20, 20);       // fundo das janelas
    public static readonly Color MPanel = Color.FromArgb(27, 27, 27);      // fundo dos painéis
    public static readonly Color MInput = Color.FromArgb(12, 12, 12);      // listas e caixas de texto
    public static readonly Color MHeader = Color.FromArgb(44, 44, 44);     // barra de título dos painéis
    public static readonly Color MHeader2 = Color.FromArgb(30, 30, 30);
    public static readonly Color MBorder = Color.FromArgb(78, 78, 78);     // bordas finas
    public static readonly Color MBorderLight = Color.FromArgb(110, 110, 110);
    public static readonly Color MButton = Color.FromArgb(42, 42, 42);
    public static readonly Color MButtonHover = Color.FromArgb(60, 60, 60);
    public static readonly Color MButtonDown = Color.FromArgb(70, 48, 18);
    public static readonly Color MText = Color.FromArgb(232, 232, 232);
    public static readonly Color MOrange = Color.FromArgb(240, 144, 42);   // títulos de seção
    public static readonly Color MSelect = Color.FromArgb(70, 52, 24);

    /// <summary>Texto secundário (dicas, status).</summary>
    public static Color Muted => IsMedivia ? Color.FromArgb(150, 150, 150) : Dark ? Color.FromArgb(165, 165, 165) : Color.DimGray;
    /// <summary>Texto "ok / ligado".</summary>
    public static Color Good => IsMedivia ? Color.FromArgb(96, 220, 96) : Dark ? Color.FromArgb(110, 215, 120) : Color.DarkGreen;
    /// <summary>Texto "vai disparar / atenção".</summary>
    public static Color Bad => IsMedivia ? Color.FromArgb(255, 90, 75) : Dark ? Color.FromArgb(255, 135, 125) : Color.DarkRed;
    /// <summary>Faixa de aviso (fundo e texto).</summary>
    public static Color BannerBack => IsMedivia ? Color.FromArgb(52, 36, 12) : Dark ? Color.FromArgb(78, 62, 18) : Color.FromArgb(255, 236, 160);
    public static Color BannerFore => IsMedivia ? MOrange : Dark ? Color.FromArgb(255, 224, 150) : Color.FromArgb(90, 60, 0);
    /// <summary>Texto normal (o "ControlText" do tema).</summary>
    public static Color Text => IsMedivia ? MText : SystemColors.ControlText;

    // ---------------------------------------------------------------- estilo das janelas
    const string MFont = "Tahoma";

    /// <summary>Fonte do tema para um tamanho do Segoe UI (Tahoma em negrito, como no jogo).</summary>
    static Font MapFont(Font f)
    {
        if (f.Name != "Segoe UI") return f;
        float size = Math.Max(7.5f, f.SizeInPoints * 0.92f);
        return new Font(MFont, size, f.Style | FontStyle.Bold);
    }

    /// <summary>
    /// Aplica o tema Medivia numa janela e em tudo dentro dela (inclusive o que for adicionado depois).
    /// Nos outros temas não faz nada. Chamar no fim do construtor da janela.
    /// </summary>
    public static void StyleForm(Form f)
    {
        if (!IsMedivia) return;
        f.BackColor = MBack;
        f.ForeColor = MText;
        f.Font = MapFont(f.Font);
        if (f.ContextMenuStrip != null) StyleMenu(f.ContextMenuStrip);
        foreach (Control c in f.Controls) StyleTree(c);
        f.ControlAdded += (_, e) => { if (e.Control != null) StyleTree(e.Control); };
    }

    static void StyleTree(Control c)
    {
        Style(c);
        foreach (Control child in c.Controls) StyleTree(child);
        c.ControlAdded += (_, e) => { if (e.Control != null) StyleTree(e.Control); };
    }

    static void Style(Control c)
    {
        // rótulo com negrito próprio = título de seção (ex.: "Exigir (opcional)...") -> laranja, como no jogo
        bool section = c is Label && c.Font.Name == "Segoe UI" && c.Font.Bold
                       && c.ForeColor == MText && c.BackColor == (c.Parent?.BackColor ?? c.BackColor);
        // fonte: troca só a que foi escolhida explicitamente (a herdada já vem da janela)
        if (c.Font.Name == "Segoe UI") c.Font = MapFont(c.Font);
        if (section) c.ForeColor = MOrange;
        if (c.ContextMenuStrip != null) StyleMenu(c.ContextMenuStrip);

        switch (c)
        {
            case GamePanel:
                break;
            case Button b:
                b.FlatStyle = FlatStyle.Flat;
                b.BackColor = MButton;
                b.ForeColor = MText;
                b.FlatAppearance.BorderColor = MBorderLight;
                b.FlatAppearance.MouseOverBackColor = MButtonHover;
                b.FlatAppearance.MouseDownBackColor = MButtonDown;
                b.UseVisualStyleBackColor = false;
                break;
            case TextBox or NumericUpDown or ListBox or ListView or RichTextBox:
                c.BackColor = MInput;
                if (c.ForeColor == SystemColors.WindowText || c.ForeColor == SystemColors.ControlText) c.ForeColor = MText;
                if (c is TextBox tb) tb.BorderStyle = BorderStyle.FixedSingle;
                if (c is ListBox lb) { lb.BorderStyle = BorderStyle.FixedSingle; OwnerDrawList(lb); }
                if (c is ListView lv) { lv.BorderStyle = BorderStyle.FixedSingle; OwnerDrawList(lv); }
                if (c is NumericUpDown nud) nud.BorderStyle = BorderStyle.FixedSingle;
                break;
            case ComboBox cb:
                cb.FlatStyle = FlatStyle.Flat;
                cb.BackColor = MInput;
                cb.ForeColor = MText;
                OwnerDrawList(cb);
                break;
            case GradientCheckBox:
                break; // já se desenha sozinha
            case CheckBox chk:
                OwnerDrawCheck(chk);
                break;
            case GroupBox g:
                g.ForeColor = MOrange;
                // o texto dos filhos continua branco
                foreach (Control child in g.Controls) if (child.ForeColor == MOrange) child.ForeColor = MText;
                break;
        }
    }

    // ---------------------------------------------------------------- item selecionado em laranja
    public static readonly Color MSelBack = Color.FromArgb(150, 82, 16);   // laranja escuro
    public static readonly Color MSelText = Color.FromArgb(255, 255, 255);

    static bool IsSel(DrawItemEventArgs e) =>
        (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;

    /// <summary>Fundo de um item desenhado à mão: laranja se selecionado (tema Medivia).</summary>
    public static void DrawItemBack(DrawItemEventArgs e, Control owner)
    {
        if (!IsMedivia) { e.DrawBackground(); return; }
        using var b = new SolidBrush(IsSel(e) ? MSelBack : owner.BackColor);
        e.Graphics.FillRectangle(b, e.Bounds);
    }

    /// <summary>Cor do texto de um item desenhado à mão.</summary>
    public static Color ItemText(DrawItemEventArgs e) =>
        IsMedivia ? (IsSel(e) ? MSelText : MText)
                  : (e.State & DrawItemState.Selected) != 0 ? SystemColors.HighlightText : e.ForeColor;

    /// <summary>Lista e combo comuns passam a ser desenhados aqui (os que já se desenham sozinhos ficam como estão).</summary>
    static void OwnerDrawList(ListBox lb)
    {
        if (lb.DrawMode != DrawMode.Normal) return;
        lb.DrawMode = DrawMode.OwnerDrawFixed;
        lb.ItemHeight = lb.Font.Height + 2;
        lb.DrawItem += (_, e) =>
        {
            if (e.Index < 0 || e.Index >= lb.Items.Count) { DrawItemBack(e, lb); return; }
            DrawItemBack(e, lb);
            var text = lb.GetItemText(lb.Items[e.Index]);
            TextRenderer.DrawText(e.Graphics, text, lb.Font, new Point(e.Bounds.X + 2, e.Bounds.Y + 1), ItemText(e), TextFormatFlags.NoPrefix);
            // desenhando à mão, a barra horizontal precisa saber a largura do texto mais comprido
            if (lb.HorizontalScrollbar)
            {
                int w = TextRenderer.MeasureText(text, lb.Font).Width + 6;
                if (w > lb.HorizontalExtent) lb.HorizontalExtent = w;
            }
        };
    }

    static void OwnerDrawList(ComboBox cb)
    {
        if (cb.DrawMode != DrawMode.Normal) return;
        cb.DrawMode = DrawMode.OwnerDrawFixed;
        cb.ItemHeight = cb.Font.Height + 2;
        cb.DrawItem += (_, e) =>
        {
            DrawItemBack(e, cb);
            if (e.Index < 0 || e.Index >= cb.Items.Count) return;
            var color = !cb.Enabled ? Color.FromArgb(130, 130, 130) : ItemText(e);
            TextRenderer.DrawText(e.Graphics, cb.GetItemText(cb.Items[e.Index]), cb.Font, e.Bounds, color,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
    }

    /// <summary>ListView em detalhes, com caixinhas desenhadas no estilo do tema.</summary>
    static void OwnerDrawList(ListView lv)
    {
        if (lv.OwnerDraw || lv.View != View.Details) return;
        lv.OwnerDraw = true;
        lv.DrawColumnHeader += (_, e) =>
        {
            using (var b = new SolidBrush(MHeader)) e.Graphics.FillRectangle(b, e.Bounds);
            using (var p = new Pen(MBorder)) e.Graphics.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            TextRenderer.DrawText(e.Graphics, e.Header?.Text, lv.Font, Rectangle.Inflate(e.Bounds, -4, 0), MText,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
        lv.DrawItem += (_, e) => { }; // tudo é desenhado em DrawSubItem
        lv.DrawSubItem += (_, e) =>
        {
            if (e.Item == null) return;
            bool sel = e.Item.Selected;
            var g = e.Graphics;
            using (var b = new SolidBrush(sel ? MSelBack : lv.BackColor)) g.FillRectangle(b, e.Bounds);
            int textX = e.Bounds.X + 4;
            if (e.ColumnIndex == 0)
            {
                textX = e.Item.GetBounds(ItemBoundsPortion.Label).X + 2;
                if (lv.CheckBoxes)
                {
                    // caixinha no espaço à esquerda do texto (onde o Windows recebe o clique)
                    int sz = Math.Max(11, lv.Font.Height - 2);
                    int left = e.Bounds.X + Math.Max(2, (textX - e.Bounds.X - sz) / 2);
                    DrawCheckGlyph(g, new Rectangle(left, e.Bounds.Y + (e.Bounds.Height - sz) / 2, sz, sz), e.Item.Checked, true, false);
                }
            }
            var rect = new Rectangle(textX, e.Bounds.Y, e.Bounds.Right - textX, e.Bounds.Height);
            TextRenderer.DrawText(g, e.SubItem?.Text, lv.Font, rect, sel ? MSelText : MText,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
        // marcar/desmarcar nem sempre repinta a linha inteira
        lv.ItemChecked += (_, e) => lv.Invalidate(e.Item.Bounds);
    }

    // ---------------------------------------------------------------- caixinhas laranja
    /// <summary>Caixinha de marcar no estilo do tema: laranja com ✓ escuro quando marcada.</summary>
    public static void DrawCheckGlyph(Graphics g, Rectangle box, bool isChecked, bool enabled, bool hover)
    {
        var fill = isChecked ? (enabled ? MOrange : Color.FromArgb(110, 80, 45)) : MInput;
        var border = isChecked ? fill : hover && enabled ? MOrange : enabled ? MBorderLight : MBorder;
        using (var b = new SolidBrush(fill)) g.FillRectangle(b, box);
        using (var p = new Pen(border)) g.DrawRectangle(p, box.X, box.Y, box.Width - 1, box.Height - 1);
        if (!isChecked) return;
        var old = g.SmoothingMode;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        float s = box.Width;
        using (var p = new Pen(Color.FromArgb(20, 20, 20), Math.Max(1.6f, s / 7f)))
            g.DrawLines(p, new[] { new PointF(box.X + s * 0.22f, box.Y + s * 0.52f), new PointF(box.X + s * 0.42f, box.Y + s * 0.72f), new PointF(box.X + s * 0.78f, box.Y + s * 0.28f) });
        g.SmoothingMode = old;
    }

    /// <summary>CheckBox desenhado por cima do padrão (o azul do Windows vira laranja).</summary>
    static void OwnerDrawCheck(CheckBox cb)
    {
        if (cb.Appearance != Appearance.Normal) return;
        cb.FlatStyle = FlatStyle.Flat; // posição da caixa e do texto previsível
        // um pouco de folga à direita: o texto desenhado aqui começa um pouco mais à direita que o padrão
        cb.Padding = new Padding(cb.Padding.Left, cb.Padding.Top, cb.Padding.Right + 8, cb.Padding.Bottom);
        bool hover = false;
        cb.MouseEnter += (_, _) => { hover = true; cb.Invalidate(); };
        cb.MouseLeave += (_, _) => { hover = false; cb.Invalidate(); };
        cb.Paint += (_, e) =>
        {
            var g = e.Graphics;
            var back = cb.BackColor == Color.Transparent ? cb.Parent?.BackColor ?? MBack : cb.BackColor;
            using (var b = new SolidBrush(back)) g.FillRectangle(b, cb.ClientRectangle);
            double k = cb.DeviceDpi / 96.0;
            int sz = (int)Math.Round(13 * k);
            var box = new Rectangle(0, (cb.Height - sz) / 2, sz, sz);
            DrawCheckGlyph(g, box, cb.CheckState != CheckState.Unchecked, cb.Enabled, hover);
            int tx = box.Right + (int)Math.Round(4 * k);
            var color = cb.Enabled ? cb.ForeColor : Color.FromArgb(120, 120, 120);
            TextRenderer.DrawText(g, cb.Text, cb.Font, new Rectangle(tx, 0, cb.Width - tx, cb.Height), color,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        };
    }

    // ---------------------------------------------------------------- menus
    public static void StyleMenu(ToolStrip m)
    {
        if (!IsMedivia) return;
        m.Renderer = new ToolStripProfessionalRenderer(new MediviaColors()) { RoundedEdges = false };
        m.BackColor = MPanel;
        m.ForeColor = MText;
        m.Font = new Font(MFont, 8.25f, FontStyle.Bold);
        foreach (ToolStripItem it in m.Items) StyleMenuItem(it);
    }

    static void StyleMenuItem(ToolStripItem it)
    {
        it.ForeColor = MText;
        if (it is ToolStripMenuItem mi)
        {
            mi.DropDown.BackColor = MPanel;
            foreach (ToolStripItem sub in mi.DropDownItems) StyleMenuItem(sub);
        }
    }

    sealed class MediviaColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => MPanel;
        public override Color ImageMarginGradientBegin => MPanel;
        public override Color ImageMarginGradientMiddle => MPanel;
        public override Color ImageMarginGradientEnd => MPanel;
        public override Color MenuBorder => MBorderLight;
        public override Color MenuItemBorder => MOrange;
        public override Color MenuItemSelected => MSelect;
        public override Color MenuItemSelectedGradientBegin => MSelect;
        public override Color MenuItemSelectedGradientEnd => MSelect;
        public override Color MenuItemPressedGradientBegin => MButtonDown;
        public override Color MenuItemPressedGradientEnd => MButtonDown;
        public override Color SeparatorDark => MBorder;
        public override Color SeparatorLight => MPanel;
        public override Color CheckBackground => MButtonDown;
        public override Color CheckSelectedBackground => MButtonDown;
        public override Color CheckPressedBackground => MButtonDown;
        public override Color ButtonSelectedBorder => MOrange;
    }
}

/// <summary>
/// Painel no estilo das janelinhas do jogo: borda cinza fina e uma barra de título com o nome em negrito.
/// O conteúdo vai em <see cref="Body"/>.
/// </summary>
internal class GamePanel : Panel
{
    public Panel Body { get; } = new() { Dock = DockStyle.Fill };
    public string Title { get; }
    int HeaderH => (int)Math.Round(19 * DeviceDpi / 96.0);

    public GamePanel(string title, Control? content = null)
    {
        Title = title;
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Theme.MPanel;
        ForeColor = Theme.MText;
        Margin = new Padding(0, 3, 0, 3);
        Padding = new Padding(1, HeaderH + 1, 1, 1);
        Body.Padding = new Padding(5, 4, 5, 5);
        Controls.Add(Body);
        if (content != null) { content.Dock = DockStyle.Fill; Body.Controls.Add(content); }
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        Padding = new Padding(1, HeaderH + 1, 1, 1);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        int w = Width, h = HeaderH;
        var header = new Rectangle(1, 1, w - 2, h);
        using (var br = new System.Drawing.Drawing2D.LinearGradientBrush(header, Theme.MHeader, Theme.MHeader2, 90f))
            g.FillRectangle(br, header);
        using (var p = new Pen(Theme.MBorder)) g.DrawLine(p, 1, h + 1, w - 2, h + 1);
        // bordas: clara em cima/esquerda, escura embaixo/direita (relevo leve, como no jogo)
        using (var light = new Pen(Theme.MBorderLight)) { g.DrawLine(light, 0, 0, w - 1, 0); g.DrawLine(light, 0, 0, 0, Height - 1); }
        using (var dark = new Pen(Color.FromArgb(10, 10, 10))) { g.DrawLine(dark, w - 1, 0, w - 1, Height - 1); g.DrawLine(dark, 0, Height - 1, w - 1, Height - 1); }
        // marcador laranja + título
        int s = Math.Max(5, h / 3);
        var mark = new Rectangle(7, 1 + (h - s) / 2, s, s);
        using (var b = new SolidBrush(Theme.MOrange)) g.FillRectangle(b, mark);
        using var font = new Font("Tahoma", 8.25f, FontStyle.Bold);
        TextRenderer.DrawText(g, Title, font, new Rectangle(mark.Right + 6, 1, w - mark.Right - 12, h), Theme.MText,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
    }
}
