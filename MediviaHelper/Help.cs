namespace MediviaHelper;

/// <summary>
/// Ícone de "?" que fica à direita de um campo: passando o mouse por cima, aparece o texto explicando o que ele faz.
/// Substitui os textos de explicação que ficavam soltos nos painéis.
/// </summary>
internal static class Help
{
    /// <summary>Círculo com "?" (fonte de símbolos do Windows).</summary>
    const string Glyph = "\uE9CE";

    static readonly ToolTip Tip = new() { AutoPopDelay = 32000, InitialDelay = 120, ReshowDelay = 80, ShowAlways = true };

    /// <summary>O ícone, já com o texto.</summary>
    public static IconButton Icon(string text)
    {
        var icon = new IconButton(Glyph, 20) { Cursor = Cursors.Help, Margin = new Padding(4, 3, 0, 0), ForeColor = Theme.Muted };
        Set(icon, text);
        return icon;
    }

    /// <summary>Troca o texto do ícone (ex.: muda conforme a opção escolhida).</summary>
    public static void Set(Control icon, string text) => Tip.SetToolTip(icon, Wrap(text));

    /// <summary>
    /// <paramref name="c"/> com o ícone logo à direita. Campo que ocupa a largura toda (Dock = Fill) continua
    /// ocupando, e o ícone fica no fim; os outros ficam do tamanho deles com o ícone colado.
    /// </summary>
    public static Control With(Control c, string text, out IconButton icon)
    {
        icon = Icon(text);
        if (c is FlowLayoutPanel row && !row.FlowDirection.Equals(FlowDirection.TopDown))
        {
            // já é uma linha de campos (ex.: "de 1 a 2 segundos"): o ícone entra no fim dela
            icon.Margin = new Padding(6, 5, 0, 0);
            row.Controls.Add(icon);
            return row;
        }
        if (c.Dock == DockStyle.Fill)
        {
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty, Padding = Padding.Empty };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            icon.Anchor = AnchorStyles.Left;
            t.Controls.Add(c, 0, 0);
            t.Controls.Add(icon, 1, 0);
            return t;
        }
        var f = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = c.Margin, Padding = Padding.Empty };
        c.Margin = Padding.Empty; // a margem do campo passa para o conjunto
        // ícone no meio da altura do campo
        icon.Margin = new Padding(4, Math.Max(0, (c.Height - icon.Height) / 2), 0, 0);
        f.Controls.Add(c);
        f.Controls.Add(icon);
        return f;
    }

    /// <summary>Quebra o texto em linhas de até ~70 letras (o balão do Windows não quebra sozinho).</summary>
    static string Wrap(string text, int width = 70)
    {
        var lines = new List<string>();
        foreach (var para in text.Split('\n'))
        {
            var line = "";
            foreach (var word in para.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.Length > 0 && line.Length + 1 + word.Length > width) { lines.Add(line); line = word; }
                else line = line.Length == 0 ? word : line + " " + word;
            }
            lines.Add(line);
        }
        return string.Join("\n", lines);
    }
}
