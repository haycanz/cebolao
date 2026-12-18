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
        new(new Version(1, 8, 13), new Item[]
        {
            new("Puxar spear para a mão", "na regra de fazer munição, com a Ethereal Spear marcada, marque \"Puxar spear para a mão\". Quando o lugar da mão estiver vazio no jogo, o Cebolão arrasta uma ethereal spear da mochila para a mão (logo depois de fazer a spear, e também a cada vez que a regra roda). Deixe aberta a mochila onde as spears aparecem."),
        }),
        new(new Version(1, 8, 12), new Item[]
        {
            new("Sem backpack vazia: desliga só a Blank Rune", "com Blank Rune e outra runa (ex.: GFB) no mesmo personagem, quando não tem backpack vazia para guardar as blank runes, o Cebolão desliga só a Blank Rune (tira ela da regra, ou desliga a regra só de Blank Rune) e continua fazendo a GFB. Não tenta mais fazer blank rune depois; para voltar, abra uma backpack vazia e marque a Blank Rune de novo."),
        }),
        new(new Version(1, 8, 11), new Item[]
        {
            new("Sem backpack vazia com Blank Rune + outra runa", "quando a regra faz Blank Rune junto com outra runa (ex.: GFB), ou quando a Blank Rune e a GFB estão em regras separadas no mesmo personagem, e não tem backpack vazia para guardar as blank runes, o Cebolão não desliga mais a regra: para só as blank runes e faz a GFB com as blank runes que já tem. Quando elas acabam, tenta fazer blank rune de novo (as backpacks esvaziadas pela GFB servem para guardar). Com só a Blank Rune, continua desligando a regra como antes."),
        }),
        new(new Version(1, 8, 10), new Item[]
        {
            new("Blank Rune: parar com cap baixa", "na regra de fazer runas, com a Blank Rune marcada, escolha a capacity mínima (vem 2). O Cebolão lê a capacity na janela \"Health\" do jogo e não faz blank rune com a cap abaixo desse número; volta quando a cap subir. As outras runas (ex.: GFB) não conferem a cap. Coloque 0 para não conferir."),
            new("Munição: parar com cap baixa", "na regra de fazer munição, escolha a capacity mínima (vem 2). O Cebolão não faz munição com a cap abaixo desse número e volta quando a cap subir. Coloque 0 para não conferir."),
        }),
        new(new Version(1, 8, 9), new Item[]
        {
            new("Blank Rune e GFB em regras separadas", "com uma regra de Blank Rune (com mínimo) e outra de runa (ex.: GFB) no mesmo personagem, a GFB só começa depois que as blank runes chegam no mínimo escolhido (e foram guardadas na backpack). Antes ela fazia GFB nos intervalos entre uma blank e outra, e enquanto a blank esperava a mana encher. Depois a GFB gasta as blank runes até acabarem, e aí volta a fazer blank runes até o mínimo."),
            new("Fazer food: parar com cap baixa", "na regra de Fazer food, escolha a capacity mínima (vem 10). O Cebolão lê a capacity na janela \"Health\" do jogo e não faz food com a cap abaixo desse número; volta quando a cap subir. Coloque 0 para não conferir."),
        }),
        new(new Version(1, 8, 8), new Item[]
        {
            new("Botão Atualizar", "só aparece quando tem versão nova do Cebolão para baixar."),
        }),
        new(new Version(1, 8, 7), new Item[]
        {
            new("Backpack principal", "na regra de fazer runas, com a Blank Rune marcada, escolha a sua backpack principal pela imagem. O Cebolão lê o nome no título das janelas de backpack no jogo e nunca arrasta blank runes para dentro dela; as blank runes soltas nela vão para as outras backpacks. Se não conseguir ler o nome de uma backpack, ele também não guarda nela."),
        }),
        new(new Version(1, 8, 6), new Item[]
        {
            new("Mínimo de blank runes", "na regra de fazer runas, com a Blank Rune marcada, agora dá para escolher a quantidade mínima: 1 runa, 1 BP (20 runas), 2 BP, 3 BP... O Cebolão conta as blank runes que aparecem na janela do jogo e só faz quando tiver menos que o mínimo, até chegar nele. Deixe abertas as mochilas das blank runes."),
            new("Blank Rune junto com outra runa", "dá para marcar a Blank Rune e mais uma runa na mesma regra (cada uma na sua hotkey). O Cebolão faz blank runes até ter o mínimo, depois faz a outra runa até acabarem as blank runes, confere de novo e repete o ciclo."),
            new("Guardar blank runes na backpack", "depois de fazer todas as blank runes (chegou no mínimo ou acabou a mana), o Cebolão arrasta todas de uma vez para uma backpack aberta que esteja vazia (de qualquer cor) e continua nela até encher; aí passa para outra vazia. Se já tiver uma backpack começada só com blank runes, ele continua nela. Sem nenhuma backpack vazia aberta, ele desliga a regra e avisa no log. Dá para desligar essa opção na regra."),
            new("Ordem das regras", "em cada personagem, a regra que faz só Blank Rune é sempre a primeira (antes da outra runa e do resto), e o Fazer food vem sempre antes do Comer food. A lista se arruma sozinha."),
            new("Erro ao ler a mana", "não aparece mais o erro \"another RecognizeAsync operation is already running\" quando dois personagens leem a mana ao mesmo tempo."),
            new("Histórico de novidades", "o ícone de livro, embaixo da engrenagem, mostra as novidades de todas as versões."),
            new("Log por personagem", "em cima do log, em \"Ver no log\", clique num personagem para ver só as linhas dele (ou em Todos para ver tudo)."),
        }),
        new(new Version(1, 8, 5), new Item[]
        {
            new("Blank Rune", "nova runa na lista para fazer runas: Blank Rune (\"encreo min\", 20 de mana)."),
        }),
        new(new Version(1, 8, 4), new Item[]
        {
            new("Twitch Drops com o chat na tela", "a live que a extensão abre agora mostra o chat de novo. Com o chat escondido a Twitch não estava contando a sua view. A qualidade continua em 160p."),
        }),
        new(new Version(1, 8, 3), new Item[]
        {
            new("Twitch Drops em 160p de verdade", "a live que a extensão abre agora fica mesmo na menor qualidade (160p) e sem o chat. Se a Twitch voltar a qualidade sozinha, a extensão baixa de novo em poucos segundos."),
            new("Qualidade das suas lives", "as lives que você abre continuam na qualidade que você escolheu. Se a versão anterior deixou as suas lives em 160p, elas voltam para o automático da Twitch."),
        }),
        new(new Version(1, 8, 2), new Item[]
        {
            new("Twitch Drops mais leve", "a live que a extensão abre agora fica em 160p e sem o chat, que eram o que deixava o Chrome travando. O drop conta igual em qualquer qualidade. As lives que você mesmo abre continuam na qualidade de sempre."),
            new("Twitch Drops depois de reabrir o Chrome", "a extensão não confunde mais uma aba sua com a dela quando o Chrome é fechado e aberto de novo."),
        }),
        new(new Version(1, 8, 1), new Item[]
        {
            new("Twitch Drops", "quando você fecha a aba (ou a janelinha) da live, a extensão percebe na hora e abre outra em poucos segundos, em vez de esperar até 1 minuto. Ela abre minimizada, então olhe o log do Cebolão: aparece \"a aba da live foi fechada, abrindo outra\" e o nome do canal."),
            new("Extensão se atualiza sozinha", "quando o Cebolão traz uma versão nova da extensão do Twitch Drops, ele salva por cima na pasta e a extensão se recarrega sozinha. Não precisa mais reinstalar pelo botão."),
        }),
        new(new Version(1, 8, 0), new Item[]
        {
            new("Twitch Drops", "nova caixinha nas Opções: mantém uma live de Medivia Online aberta no Chrome para ganhar os drops. Se nenhuma aba tiver uma live da categoria no ar, abre uma sozinha numa janelinha minimizada do Chrome (sem tirar o foco do jogo), e quando a live sai do ar (ou muda de jogo) fecha essa aba sozinho e abre outra. Se o Chrome estiver fechado, abre ele minimizado."),
            new("Baixar extensão", "botão ao lado do Twitch Drops: salva a extensão do Chrome que faz isso e mostra como instalar (é só uma vez). Fique logado na sua conta da Twitch no Chrome."),
            new("Fazer runas e munição", "ao abrir o Ctrl+K para conferir a hotkey, o jogo não recebe mais uma letra \"k\" sobrando. Antes esse \"k\" ia parar no texto da hotkey (ou no chat) e a conferência dava errado."),
            new("Move Stackable Item", "a janela de quantidade também mudou de visual e não fecha mais com Enter. Agora o programa enxerga a janela nova e clica no OK: ao empilhar food e quando ela fica esquecida aberta na tela por mais de 1,5 segundo."),
            new("Ctrl+K com o visual novo do jogo", "a janela de hotkeys do Medivia mudou de visual e o programa não achava mais ela (abria o Ctrl+K e ficava parado). Agora acha a janela nova, rola a lista com a rodinha do mouse, acha até hotkey vazia (ex.: \"F7:\" sem nada), confere o texto escrito sem se confundir com o cursor piscando e, se o jogo engolir o que foi digitado, apaga e escreve de novo."),
        }),
        new(new Version(1, 7, 7), new Item[]
        {
            new("Fazer food", "a trava de parar com mais de 10 food agora enxerga a comida da última coluna da mochila. Antes, um montinho grande ali passava um pouquinho da borda da área marcada, o programa não via e continuava fazendo food."),
            new("Comer food e Stack food", "também acham a comida que fica encostada na borda da área."),
        }),
        new(new Version(1, 7, 6), new Item[]
        {
            new("Stack food", "não confunde mais um montinho (ex.: 4 maçãs) com duas comidas separadas. Antes ele arrastava o montinho errado, achava que não tinha juntado e parava de empilhar."),
            new("Fazer food", "a trava de parar com mais de 10 food na área lê o número do montinho certo, então volta a funcionar junto com o empilhar."),
        }),
        new(new Version(1, 7, 5), new Item[]
        {
            new("Stack food", "se a janela \"Move Stackable Item\" ficar esquecida aberta (por exemplo, quando comer e juntar os montinhos acontecem juntos), o programa aperta Enter sozinho. Enquanto ela está aberta, não manda mais nada para o personagem."),
            new("Tela principal", "saíram o \"Título do jogo contém\", o campo de digitar e o botão de procurar os personagens: a lista já se atualiza sozinha com todas as janelas do Medivia."),
        }),
        new(new Version(1, 7, 4), new Item[]
        {
            new("Auto cast", "novo nome do painel \"Teclas automáticas\"."),
            new("Ícones", "engrenagem para configurar, setinha ao lado do \"Título do jogo contém\" para procurar os personagens de novo e lixeira (embaixo do log) para limpar o log. Pare o mouse em cima para ver o que cada um faz."),
            new("Engrenagem", "fica no canto direito do Auto cast, na altura dos nomes dos personagens."),
            new("Botão Atualizar", "fica embaixo do log, à esquerda."),
            new("Log", "letras mais suaves."),
            new("Tecla liga/desliga todos", "o botão para trocar a tecla agora fica dentro da janela da engrenagem."),
            new("Tema", "saiu o botão de escolher o tema."),
            new("Vida, mana e capacity", "aparecem ao vivo embaixo do nome de cada personagem no Auto cast (tirados da janela Health do jogo). Se não aparecerem, abra a janela Health no jogo."),
        }),
        new(new Version(1, 7, 3), new Item[]
        {
            new("Fazer food", "o \"Agora\" não repete mais a explicação, só mostra a situação da food na área."),
            new("Fazer food", "não lê mais a capacity (e não precisa mais da janela \"Health\" aberta): quem segura é a trava de parar com mais de 10 food na área."),
        }),
        new(new Version(1, 7, 2), new Item[]
        {
            new("Stack food", "agora reconhece a mesma comida em quantidades diferentes (ex.: 1 meat e o montinho de 10) e junta também quando não está fazendo food, como com a capacity baixa."),
            new("Stack food", "junta todos os montinhos separados da mesma comida, não só a food que acabou de fazer (confirma sozinho a janela de quantidade)."),
            new("Stack food", "para sozinho e avisa no registro se arrastar e não juntar."),
        }),
        new(new Version(1, 7, 1), new Item[]
        {
            new("Fazer food: Stack food", "nova caixinha: depois de fazer food, arrasta a food nova (com Ctrl) até o montinho igual na mesma área, para juntar tudo num montinho só."),
            new("Novidades", "a janela agora fica do tamanho do texto, sem espaço vazio embaixo."),
            new("Botão Atualizar", "não pula mais para a linha de baixo enquanto procura ou baixa a versão nova."),
        }),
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

    /// <summary>Histórico: as novidades de todas as versões (botão do livro na janela principal).</summary>
    public static void ShowAll(IWin32Window owner)
    {
        using var f = new ChangelogForm(Entries.Where(e => e.Version <= Updater.Current).ToList(), "Histórico de versões do Cebolão");
        f.ShowDialog(owner);
    }
}

internal class ChangelogForm : Form
{
    /// <param name="caption">título da janela (novidades depois de atualizar, ou o histórico de todas as versões).</param>
    public ChangelogForm(List<Changelog.Entry> entries, string caption = "Novidades do Cebolão")
    {
        Text = caption;
        if (AppIcon.Value != null) Icon = AppIcon.Value;
        Font = new Font("Segoe UI", 9.5f);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = MaximizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(560, 420);
        MinimumSize = new Size(300, 120);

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

        // largura do texto mais comprido sem quebrar a linha (a janela não precisa ser mais larga que isso)
        int TextWidth()
        {
            var flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            int w = 0;
            foreach (var e in entries)
            {
                w = Math.Max(w, TextRenderer.MeasureText($"Versão {Updater.Text(e.Version)}", title, Size.Empty, flags).Width);
                foreach (var item in e.Items)
                    w = Math.Max(w, TextRenderer.MeasureText("•  " + item.Title + ": ", bold, Size.Empty, flags).Width +
                                    TextRenderer.MeasureText(item.Text, Font, Size.Empty, flags).Width);
            }
            return w + 24; // folga: a caixa de texto mede um pouco diferente
        }

        // tamanho conforme o texto: pouco texto = janela estreita e baixa (sem sobrar espaço); muito texto = até 560
        // de largura e até 75% da tela de altura, com barra de rolagem
        void FitHeight()
        {
            var screen = Screen.FromControl(Owner ?? this).WorkingArea;
            int max = screen.Height * 3 / 4, min = MinimumSize.Height - (Height - ClientSize.Height);
            int maxW = (int)Math.Round(560 * DeviceDpi / 96.0), minW = MinimumSize.Width - (Width - ClientSize.Width);
            int chrome = ClientSize.Width - box.Width; // margens em volta do texto
            ClientSize = new Size(Math.Clamp(TextWidth() + chrome, minW, maxW), ClientSize.Height);
            int Needed()
            {
                PerformLayout();
                int last = Math.Max(0, box.TextLength - 1);
                return box.GetPositionFromCharIndex(last).Y + ClientSize.Height - box.Height; // + margens e barra do OK
            }
            // sem barra de rolagem: mede o texto todo
            box.ScrollBars = RichTextBoxScrollBars.None;
            int need = Needed();
            if (need > max)
            {
                // não cabe: barra de rolagem, e a janela um pouco mais larga para a barra não roubar espaço do texto
                box.ScrollBars = RichTextBoxScrollBars.Vertical;
                ClientSize = new Size(ClientSize.Width + SystemInformation.VerticalScrollBarWidth, ClientSize.Height);
                need = max;
            }
            ClientSize = new Size(ClientSize.Width, Math.Clamp(need, min, max));
            // centraliza de novo em cima do programa (a altura mudou)
            var parent = Owner?.Bounds ?? screen;
            Location = new Point(
                Math.Clamp(parent.X + (parent.Width - Width) / 2, screen.Left, Math.Max(screen.Left, screen.Right - Width)),
                Math.Clamp(parent.Y + (parent.Height - Height) / 2, screen.Top, Math.Max(screen.Top, screen.Bottom - Height)));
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
        // o tema pinta as caixas de texto; o fundo da janela toda (texto e rodapé do OK) é um só, o escolhido acima
        BackColor = bottom.BackColor = box.BackColor = textPanel.BackColor = back;
        Load += (_, _) => { Fill(); FitHeight(); };
        Shown += (_, _) => ok.Focus();
    }
}
