namespace MediviaHelper;

/// <summary>
/// O que mudou em cada versão. Aparece numa janela na primeira vez que o programa abre depois de atualizar.
/// A cada versão nova: suba o &lt;Version&gt; do .csproj e adicione a entrada no topo da lista.
/// </summary>
internal static class Changelog
{
    public record Item(string Title, string Text);
    public record Entry(Version Version, Item[] Items);

    public static readonly Entry[] Entries =
    {
        new(new Version(1, 7, 0), new Item[]
        {
            new("Tela principal mais limpa", "saíram as opções e botões que já existem nos botões e no clique direito das janelas dos recortes."),
            new("Alertas", "uma caixinha só liga/desliga o alerta de jogo minimizado e o de char sem blank rune. Pare o mouse em cima para ver a explicação."),
            new("Deslogar", "novo nome da opção que aperta Ctrl+Q quando acabam as blank runes. Pare o mouse em cima para ver a explicação. Agora funciona mesmo com os Alertas desligados."),
            new("Reabrir janelas ao abrir o programa", "mudou para o clique direito em cima de um recorte."),
            new("Editar recortes", "pelo botão ✎ ou pelo clique direito em cima de um recorte. Na primeira vez, o editor abre sozinho ao marcar um personagem."),
            new("Novidades", "esta janela: depois de cada atualização mostra o que mudou."),
        }),
        new(new Version(1, 6, 1), new Item[]
        {
            new("Comer food / Fazer food", "acha a comida mesmo quando a área escolhida corta um pouquinho a borda da mochila."),
            new("Comer food", "o clique direito agora cai bem no meio da comida."),
        }),
        new(new Version(1, 6, 0), new Item[]
        {
            new("Fazer munição", "nova regra que funciona igual a \"Fazer runas\": bolts, arrows e ethereal spear."),
            new("Ethereal spear", "dá para marcar \"fazer só uma a cada 30 minutos\"."),
            new("Runa HMM", "encurso magni (50 de mana) na lista de runas."),
            new("Fazer food", "pode parar sozinho quando alguma food na área passar de 10."),
            new("Fazer runas", "o tempo padrão de apertar a hotkey agora é de 0,1 a 0,5 segundos."),
            new("Nova regra", "ganhou um ícone em cada opção."),
        }),
        new(new Version(1, 5, 0), new Item[]
        {
            new("Comer food", "já vem com as imagens de ham, maçã e meat, sozinhos e em montinhos."),
            new("Comer food", "ignora o número da quantidade no canto da comida."),
        }),
    };

    /// <summary>
    /// Mostra o que mudou desde a última versão que este config viu (uma vez por atualização).
    /// Instalação nova não mostra nada; config de versão antiga (sem o campo) mostra só a versão atual.
    /// </summary>
    public static void ShowIfUpdated(IWin32Window owner, AppConfig cfg)
    {
        var current = Updater.Current;
        Version? seen = Version.TryParse(cfg.LastSeenVersion, out var v) ? v : null;
        bool firstRun = cfg.IsNew;
        cfg.LastSeenVersion = Updater.Text(current);
        cfg.Save();
        if (firstRun || (seen != null && seen >= current)) return;

        var news = Entries.Where(e => e.Version <= current && (seen == null ? e.Version == current : e.Version > seen)).ToList();
        if (news.Count == 0) return;
        using var f = new ChangelogForm(news);
        f.ShowDialog(owner);
    }
}

internal class ChangelogForm : Form
{
    public ChangelogForm(List<Changelog.Entry> entries)
    {
        Text = "Novidades do Cebolão";
        if (AppIcon.Value != null) Icon = AppIcon.Value;
        Font = new Font("Segoe UI", 9.5f);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = MaximizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(560, 420);
        MinimumSize = new Size(360, 260);

        var back = Theme.IsMedivia ? Theme.MInput : Theme.Dark ? Color.FromArgb(32, 32, 32) : SystemColors.Window;
        var box = new RichTextBox
        {
            Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, DetectUrls = false,
            BackColor = back, ForeColor = Theme.Text, ScrollBars = RichTextBoxScrollBars.Vertical, TabStop = false,
        };
        var title = new Font(Font.FontFamily, 12f, FontStyle.Bold);
        var bold = new Font(Font, FontStyle.Bold);
        var small = new Font(Font.FontFamily, 4f);
        var accent = Theme.IsMedivia ? Theme.MOrange : Theme.Dark ? Color.FromArgb(255, 190, 110) : Color.FromArgb(170, 85, 0);
        void Add(string text, Font font, Color color)
        {
            box.SelectionStart = box.TextLength;
            box.SelectionFont = font;
            box.SelectionColor = color;
            box.AppendText(text);
        }
        // escreve depois que a janela existe (antes disso a caixa de texto perde negrito, tamanho e recuo)
        void Fill()
        {
        box.Clear();
        foreach (var e in entries.OrderByDescending(e => e.Version))
        {
            if (box.TextLength > 0) Add("\n", Font, Theme.Text);
            Add($"Versão {Updater.Text(e.Version)}\n", title, accent);
            Add("\n", small, Theme.Text);
            foreach (var item in e.Items)
            {
                int start = box.TextLength;
                Add("•  " + item.Title + ": ", bold, Theme.Text);
                Add(item.Text + "\n", Font, Theme.Text);
                // linhas que quebram ficam alinhadas depois da bolinha
                box.Select(start, box.TextLength - start);
                box.SelectionIndent = 0;
                box.SelectionHangingIndent = 14;
                Add("\n", small, Theme.Text); // espacinho entre os itens
            }
        }
        box.Select(0, 0);
        }

        var textPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 12, 8, 8), BackColor = back };
        textPanel.Controls.Add(box);

        var ok = new Button { Text = "OK", AutoSize = true, MinimumSize = new Size(90, 0), DialogResult = DialogResult.OK };
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
        bottom.Controls.Add(ok);
        AcceptButton = CancelButton = ok;

        Controls.Add(textPanel);
        Controls.Add(bottom);
        Theme.StyleForm(this);
        // o tema pinta as caixas de texto; o fundo do texto continua o escolhido acima
        box.BackColor = textPanel.BackColor = back;
        Load += (_, _) => Fill();
        Shown += (_, _) => ok.Focus();
    }
}
