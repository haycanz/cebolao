namespace MediviaHelper;

/// <summary>
/// Confere (e, se preciso, troca) o texto de uma hotkey na janela "Hotkeys" do jogo (Ctrl+K):
/// abre a janela, acha a hotkey na lista, lê o texto dela e, só se estiver diferente, apaga o texto,
/// escreve as palavras da runa, marca "Send automatically" e clica em Ok.
/// Tudo por print da janela (PrintWindow) + leitor de texto do Windows, e teclas/cliques por mensagem de janela.
/// </summary>
internal static class HotkeyWriter
{
    /// <summary>Imagem do texto "Edit hotkey text:" da janela do Ctrl+K (visual novo): serve de referência para achar a janela.
    /// Nome novo de propósito: a imagem antiga já está na pasta de quem usa e não é sobrescrita.</summary>
    public static string AnchorPath => Path.Combine(AppContext.BaseDirectory, "imagens", "ctrlk edit hotkey text v2.png");

    // Posições na janela do Ctrl+K (visual novo, de bordas verdes), a partir do canto de cima/esquerda
    // da imagem do texto "Edit hotkey text:". Medidas num print do jogo (cliente 2560x1369).
    static readonly Rectangle ListArea = new(3, -310, 384, 261);   // lista das hotkeys (sem a barra de rolagem)
    const int RowClickX = 135;                                      // onde clicar numa linha da lista
    static readonly Rectangle FieldArea = new(2, 21, 396, 26);      // campo "Edit hotkey text"
    static readonly Point FieldClick = new(300, 34);
    static readonly Rectangle CheckArea = new(0, 59, 16, 14);       // caixinha "Send automatically"
    static readonly Point CheckClick = new(8, 66);
    static readonly Point OkButton = new(611, 143), CancelButton = new(726, 143);

    public record Result(bool Ok, bool Changed, string Message);

    // hotkeys já conferidas desde que o programa abriu ("personagem|tecla|palavras"): não confere de novo
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> Done = new();
    static string DoneKey(string title, string key, string words) => $"{title}|{key.ToUpperInvariant()}|{Normalize(words)}";

    /// <summary>Esta hotkey já foi conferida neste personagem (pelo botão ou pela automação)?</summary>
    public static bool IsDone(string title, string key, string words) => Done.ContainsKey(DoneKey(title, key, words));
    public static void MarkDone(string title, string key, string words) => Done[DoneKey(title, key, words)] = 0;

    /// <summary>O texto lido é o da runa? Perdoa 1 letra mal lida pelo leitor de texto.</summary>
    static bool Same(string read, string want) => Distance(Normalize(read), want) <= 1;

    /// <summary>Como a hotkey aparece na lista do Ctrl+K: "F5", "3", "R"...</summary>
    public static string Label(string key) =>
        key.Length == 2 && key[0] == 'D' && char.IsDigit(key[1]) ? key[1..] : key.ToUpperInvariant();

    /// <summary>Teclas que dá para usar como hotkey de runa.</summary>
    public static readonly string[] KeyChoices = BuildKeys();

    static string[] BuildKeys()
    {
        var l = new List<string>();
        for (int i = 1; i <= 12; i++) l.Add($"F{i}");
        for (int i = 0; i <= 9; i++) l.Add($"D{i}");
        for (char c = 'A'; c <= 'Z'; c++) l.Add(c.ToString());
        return l.ToArray();
    }

    /// <summary>Texto só com letras minúsculas e um espaço entre as palavras, sem o "#s" do envio automático.</summary>
    public static string Normalize(string text)
    {
        var t = text.Trim();
        if (t.StartsWith("#s", StringComparison.OrdinalIgnoreCase)) t = t[2..];
        var chars = t.ToLowerInvariant().Select(c => char.IsLetter(c) ? c : ' ').ToArray();
        return string.Join(' ', new string(chars).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Rótulo de uma linha lida da lista ("F2: #s encurso..." → "F2"), corrigindo confusões do leitor (Fl → F1).</summary>
    static string? RowLabel(string line)
    {
        int i = line.IndexOf(':');
        if (i <= 0) return null;
        var lab = line[..i].Trim().Replace(" ", "");
        if (lab.Length == 0) return null;
        static char Digit(char c) => c switch { 'l' or 'I' or 'i' or '|' or '!' => '1', 'O' or 'o' => '0', 'S' or 's' => '5', _ => c };
        if (lab.Length > 1 && (lab[0] == 'F' || lab[0] == 'f'))
            return "F" + new string(lab[1..].Select(Digit).ToArray());
        if (lab is "l" or "|") return "1"; // "I" e "O" são hotkeys de verdade: só o "l" minúsculo vira 1
        return lab.ToUpperInvariant();
    }

    static string RowText(string line)
    {
        int i = line.IndexOf(':');
        return i < 0 ? line : line[(i + 1)..];
    }

    static Point? FindDialog(Bitmap shot) => ImageFinder.Load(AnchorPath)?.Find(shot);

    static bool IsChecked(Bitmap shot, Point a)
    {
        var box = new Rectangle(a.X + CheckArea.X, a.Y + CheckArea.Y, CheckArea.Width, CheckArea.Height);
        box.Intersect(new Rectangle(0, 0, shot.Width, shot.Height));
        int green = 0;
        for (int y = box.Top; y < box.Bottom; y++)
            for (int x = box.Left; x < box.Right; x++)
            {
                var p = shot.GetPixel(x, y);
                if (p.G > 150 && p.B < 110 && p.G > p.B + 60) green++;
            }
        return green >= 5;
    }

    static void ClickAt(IntPtr hwnd, Point a, Point offset) => AutoEngine.Click(hwnd, false, a.X + offset.X, a.Y + offset.Y);

    static Rectangle At(Point a, Rectangle r) => new(a.X + r.X, a.Y + r.Y, r.Width, r.Height);

    /// <summary>
    /// Texto do campo "Edit hotkey text". A letra do campo é pequena e cinza e o leitor falha à toa (em 2x não lê
    /// nada; em 3x às vezes pula a última palavra): lê ampliado 3x e 4x e fica com a leitura mais parecida com
    /// <paramref name="want"/> (assim uma leitura ruim não faz achar que o texto está errado).
    /// </summary>
    static async Task<string> ReadField(Bitmap shot, Point a, string want)
    {
        var area = Rectangle.Intersect(At(a, FieldArea), new Rectangle(0, 0, shot.Width, shot.Height));
        if (area.Width <= 0 || area.Height <= 0) return "";
        using var field = WithoutCaret(shot, area);
        string best = "";
        int bestDist = int.MaxValue;
        foreach (int scale in new[] { 3, 4 })
        {
            var text = string.Join(" ", (await Ocr.ReadAsync(field, new Rectangle(0, 0, field.Width, field.Height), scale: scale)).Select(l => l.Text));
            int d = Distance(Normalize(text), want);
            if (d < bestDist) { best = text; bestDist = d; }
            if (d <= 1) break;
        }
        return best;
    }

    /// <summary>
    /// Copia o campo sem o cursor de texto. O cursor ("vex|") fica grudado na última palavra e faz o leitor pular
    /// essa palavra (lia "incuro" em vez de "incuro vex"). Ele é um risco em pé de ~16 px; as letras do campo
    /// têm no máximo ~13 px (com perninha). Então toda coluna com um risco claro de 15 px ou mais é apagada.
    /// </summary>
    static Bitmap WithoutCaret(Bitmap shot, Rectangle area)
    {
        var field = shot.Clone(area, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var paper = Color.FromArgb(18, 18, 18);
        var erase = new List<int>();
        for (int x = 0; x < field.Width; x++)
        {
            int run = 0, longest = 0;
            for (int y = 0; y < field.Height; y++)
            {
                var p = field.GetPixel(x, y);
                run = Math.Max(p.R, Math.Max(p.G, p.B)) > 100 ? run + 1 : 0;
                longest = Math.Max(longest, run);
            }
            if (longest >= 15) erase.Add(x);
        }
        foreach (int x in erase)
            for (int dx = -1; dx <= 1; dx++)
                if (x + dx >= 0 && x + dx < field.Width)
                    for (int y = 0; y < field.Height; y++) field.SetPixel(x + dx, y, paper);
        return field;
    }

    record FieldState(Point A, string Text, bool Checked, bool RowSelected);

    /// <summary>
    /// Tira print e lê o campo (e a caixinha). O cursor de texto piscando logo depois da última palavra ("vex|")
    /// faz o leitor pular essa palavra; então, se a leitura não bater com <paramref name="want"/>, espera o cursor
    /// piscar e lê de novo (até 3 vezes). Null se a janela do Ctrl+K sumiu.
    /// </summary>
    static async Task<FieldState?> ReadFieldLive(IntPtr hwnd, string want, int rowY, CancellationToken ct)
    {
        FieldState? best = null;
        int bestDist = int.MaxValue;
        for (int i = 0; i < 3; i++)
        {
            if (i > 0) await Task.Delay(350, ct);
            using var shot = CaptureShot(hwnd);
            var a = shot == null ? null : FindDialog(shot);
            if (a == null) return null;
            var text = await ReadField(shot!, a.Value, want);
            int d = Distance(Normalize(text), want);
            if (d < bestDist) { bestDist = d; best = new(a.Value, text, IsChecked(shot!, a.Value), IsRowSelected(shot!, a.Value, rowY)); }
            if (d <= 1) break;
        }
        return best;
    }

    /// <summary>
    /// Confere se a hotkey <paramref name="key"/> tem o texto <paramref name="words"/> com "Send automatically" marcado;
    /// se não tiver, arruma. Deixa a janela do Ctrl+K fechada no fim.
    /// </summary>
    public static async Task<Result> EnsureAsync(IntPtr hwnd, string key, string words, CancellationToken ct = default)
    {
        if (!Native.IsMediviaWindow(hwnd)) return new(false, false, "a janela não é do Medivia");
        if (!Ocr.Available) return new(false, false, "o leitor de texto do Windows (OCR) não está disponível neste computador");
        if (ImageFinder.Load(AnchorPath) == null) return new(false, false, $"faltou a imagem {Path.GetFileName(AnchorPath)} na pasta imagens");
        string label = Label(key);
        string want = Normalize(words);
        Point? a = null;
        try
        {
            // 1) abre o Ctrl+K (se já não estiver aberto) e espera a janela aparecer
            a = Capture(hwnd, out _);
            if (a == null)
            {
                await AutoEngine.PressComboAsync(hwnd, Keys.ControlKey, Keys.K);
                for (int i = 0; i < 15 && a == null; i++)
                {
                    await Task.Delay(200, ct);
                    a = Capture(hwnd, out _);
                }
                if (a == null) return new(false, false, "a janela do Ctrl+K não abriu (o jogo está minimizado?)");
            }

            // 2) acha a linha da hotkey na lista (rolando se precisar)
            var row = await FindRow(hwnd, label, ct);
            a = Capture(hwnd, out _);
            if (a == null) return new(false, false, "a janela do Ctrl+K fechou no meio");
            if (row == null)
            {
                await Close(hwnd, a.Value, ok: false, ct);
                return new(false, false, $"a hotkey {label} não está na lista do Ctrl+K. Crie ela uma vez no jogo (botão Add) e tente de novo");
            }
            int rowY = row.Value.Y;

            // 3) a lista já mostra o texto ("F5: #s encuro vita"): se for o da runa, com envio automático, só fecha
            string rowText = RowText(row.Value.Text).Trim();
            if (rowText.StartsWith("#s", StringComparison.OrdinalIgnoreCase) && Same(rowText, want))
            {
                await Close(hwnd, a.Value, ok: false, ct);
                return new(true, false, $"hotkey {label} já estava com \"{words}\": não mexeu em nada");
            }

            // 4) seleciona a hotkey e lê o texto dela no campo de edição
            ClickAt(hwnd, a.Value, new Point(RowClickX, rowY - a.Value.Y));
            await Task.Delay(400, ct);
            {
                var f = await ReadFieldLive(hwnd, want, rowY, ct);
                if (f == null) { a = null; return new(false, false, "a janela do Ctrl+K fechou no meio"); }
                a = f.A;
                bool auto = f.Checked || f.Text.TrimStart().StartsWith("#s", StringComparison.OrdinalIgnoreCase);
                if (Same(f.Text, want) && auto)
                {
                    await Close(hwnd, a.Value, ok: false, ct);
                    return new(true, false, $"hotkey {label} já estava com \"{words}\": não mexeu em nada");
                }
                // trava: só apaga o texto se a linha certa ficou selecionada (fundo mais claro)
                if (!f.RowSelected)
                {
                    await Close(hwnd, a.Value, ok: false, ct);
                    return new(false, false, $"não consegui selecionar a hotkey {label} na lista. Nada foi mudado");
                }
            }

            // 5) apaga o texto e escreve as palavras. Às vezes o jogo engole o que foi digitado (fica tudo apagado,
            //    ou falta um pedaço), então confere lendo o campo e, se não bateu, apaga e escreve de novo (até 3 vezes).
            FieldState? typed = null;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                ClickAt(hwnd, a.Value, FieldClick);
                await Task.Delay(150, ct);
                await Tap(hwnd, Keys.End, ct);
                for (int i = 0; i < 60; i++) await Tap(hwnd, Keys.Back, ct);
                await Task.Delay(150, ct);
                foreach (char c in words.ToLowerInvariant())
                {
                    Native.PostChar(hwnd, c);
                    await Task.Delay(Random.Shared.Next(15, 40), ct);
                }
                await Task.Delay(400, ct);
                typed = await ReadFieldLive(hwnd, want, rowY, ct);
                if (typed == null) { a = null; return new(false, false, "a janela do Ctrl+K fechou no meio"); }
                a = typed.A;
                // trava: se a linha da hotkey não está mais selecionada, não mexe em mais nada
                if (!typed.RowSelected)
                {
                    await Close(hwnd, a.Value, ok: false, ct);
                    return new(false, false, $"a hotkey {label} deixou de estar selecionada no meio. Nada foi salvo");
                }
                if (Distance(Normalize(typed.Text), want) <= 1) break;
            }
            if (typed == null || Distance(Normalize(typed.Text), want) > 1)
            {
                await Close(hwnd, a.Value, ok: false, ct);
                return new(false, false, $"não consegui escrever o texto na hotkey {label} (li \"{typed?.Text}\"). Nada foi salvo");
            }

            //    marca "Send automatically"
            if (!typed.Checked)
            {
                ClickAt(hwnd, a.Value, CheckClick);
                await Task.Delay(400, ct);
            }

            // 6) confere o que ficou escrito e dá Ok
            {
                var f = await ReadFieldLive(hwnd, want, rowY, ct);
                if (f == null) { a = null; return new(false, false, "a janela do Ctrl+K fechou no meio"); }
                a = f.A;
                if (Distance(Normalize(f.Text), want) > 1 || !f.Checked)
                {
                    await Close(hwnd, a.Value, ok: false, ct);
                    return new(false, false, $"não consegui escrever o texto na hotkey {label} (li \"{f.Text}\"{(f.Checked ? "" : ", Send automatically desmarcado")}). Nada foi salvo");
                }
                await Close(hwnd, a.Value, ok: true, ct);
            }
            return new(true, true, $"hotkey {label} trocada para \"{words}\" (Send automatically marcado)");
        }
        catch (OperationCanceledException)
        {
            if (a != null) { try { await Close(hwnd, a.Value, ok: false, default); } catch { } }
            return new(false, false, "cancelado");
        }
    }

    static Bitmap? CaptureShot(IntPtr hwnd) => Native.CaptureClient(hwnd);

    static Point? Capture(IntPtr hwnd, out bool minimized)
    {
        using var shot = Native.CaptureClient(hwnd);
        minimized = shot == null;
        return shot == null ? null : FindDialog(shot);
    }

    /// <summary>A linha da lista em <paramref name="rowY"/> está selecionada? (fundo cinza mais claro: ~50 em vez de ~17)</summary>
    static bool IsRowSelected(Bitmap shot, Point a, int rowY)
    {
        int hits = 0, total = 0;
        for (int x = a.X + ListArea.X + 300; x < a.X + ListArea.X + 370; x += 2)
        {
            if (x < 0 || x >= shot.Width || rowY < 0 || rowY >= shot.Height) continue;
            var p = shot.GetPixel(x, rowY);
            total++;
            int l = (p.R + p.G + p.B) / 3;
            if (l >= 35 && l <= 90 && Math.Max(p.R, Math.Max(p.G, p.B)) - Math.Min(p.R, Math.Min(p.G, p.B)) < 20) hits++;
        }
        return total > 0 && hits * 2 >= total;
    }

    /// <summary>Altura de uma linha da lista do Ctrl+K, em pixels.</summary>
    const int RowHeight = 22;

    /// <summary>Lugar da hotkey na ordem da lista: números, depois letras, depois F1…F12 (as com Ctrl/Shift/Alt vêm depois e ficam de fora).</summary>
    static (int Group, int N)? Rank(string label)
    {
        if (label.Length == 1 && char.IsDigit(label[0])) return (0, label[0] - '0');
        if (label.Length == 1 && char.IsLetter(label[0])) return (1, char.ToUpperInvariant(label[0]));
        if (label.Length > 1 && label[0] == 'F' && int.TryParse(label[1..], out int n)) return (2, n);
        return null;
    }

    /// <summary>
    /// Hotkey vazia ("F7:" em cinza apagado) o leitor de texto não lê. Mas a lista é em ordem: se ele leu F6 e,
    /// três linhas abaixo, F9, então F7 e F8 existem e estão nas duas linhas do meio. Devolve o Y do meio da linha
    /// de <paramref name="label"/> se dá para ter certeza assim (mesmo grupo dos dois lados e nenhuma linha sobrando).
    /// </summary>
    static int? EmptyRowBetween(List<(string Label, int Y)> rows, string label)
    {
        if (Rank(label) is not { } t) return null;
        var same = rows.Select(r => (Rank: Rank(r.Label), r.Y))
                       .Where(r => r.Rank is { } k && k.Group == t.Group)
                       .Select(r => (N: r.Rank!.Value.N, r.Y)).ToList();
        if (!same.Any(r => r.N < t.N) || !same.Any(r => r.N > t.N)) return null;
        var before = same.Where(r => r.N < t.N).MaxBy(r => r.N);
        var after = same.Where(r => r.N > t.N).MinBy(r => r.N);
        int missing = after.N - before.N - 1;             // hotkeys possíveis entre as duas (ex.: F7 e F8 = 2)
        int gap = after.Y - before.Y;
        if (Math.Abs(gap - (missing + 1) * RowHeight) > 6) return null; // sobram ou faltam linhas: não dá para saber
        return before.Y + (t.N - before.N) * RowHeight;
    }

    /// <summary>Procura a linha da hotkey na lista; rola para baixo e depois para cima se não estiver à vista. Devolve o Y do meio da linha e o texto dela.</summary>
    static async Task<(int Y, string Text)?> FindRow(IntPtr hwnd, string label, CancellationToken ct)
    {
        string? prev = null;
        bool down = true;
        for (int step = 0; step < 40; step++)
        {
            ct.ThrowIfCancellationRequested();
            using var shot = CaptureShot(hwnd);
            var a = shot == null ? null : FindDialog(shot);
            if (a == null) return null;
            var list = At(a.Value, ListArea);
            var lines = await Ocr.ReadAsync(shot!, list, scale: 3); // 3x: em 2x o leitor às vezes pula uma linha inteira
            var rows = new List<(string Label, int Y)>();
            foreach (var l in lines)
            {
                int cy = l.Bounds.Y + l.Bounds.Height / 2;
                var lab = RowLabel(l.Text);
                if (lab == null) continue;
                if (lab == label && cy > list.Top + 6 && cy < list.Bottom - 6) return (cy, l.Text);
                rows.Add((lab, cy));
            }
            if (EmptyRowBetween(rows, label) is int ey && ey > list.Top + 6 && ey < list.Bottom - 6) return (ey, $"{label}:");
            var sig = string.Join("|", lines.Select(l => l.Text));
            if (sig == prev)
            {
                if (down) down = false; // chegou no fim: agora procura para cima
                else return null;       // chegou no começo também: não existe
            }
            prev = sig;
            // a lista nova não tem setinhas: rola com a rodinha do mouse em cima dela
            if (!Native.IsMediviaWindow(hwnd)) return null;
            for (int i = 0; i < 3; i++)
            {
                Native.PostMouseWheel(hwnd, list.X + list.Width / 2, list.Y + list.Height / 2, down ? -1 : 1);
                await Task.Delay(60, ct);
            }
            await Task.Delay(300, ct);
        }
        return null;
    }

    static async Task Close(IntPtr hwnd, Point a, bool ok, CancellationToken ct)
    {
        ClickAt(hwnd, a, ok ? OkButton : CancelButton);
        // às vezes o jogo demora para fechar: espera até 1,5 s antes do Esc (um Esc atrasado fecharia a próxima conferência)
        for (int i = 0; i < 10; i++)
        {
            await Task.Delay(150, ct);
            if (Capture(hwnd, out _) == null) return;
        }
        await Tap(hwnd, Keys.Escape, ct); // não fechou pelo botão: tenta o Esc
        await Task.Delay(400, ct);
    }

    static async Task Tap(IntPtr hwnd, Keys k, CancellationToken ct)
    {
        if (!Native.IsMediviaWindow(hwnd)) return;
        Native.PostKeyDown(hwnd, k);
        await Task.Delay(Random.Shared.Next(10, 25), ct);
        Native.PostKeyUp(hwnd, k);
        await Task.Delay(Random.Shared.Next(10, 25), ct);
    }

    /// <summary>Quantas letras é preciso trocar para um texto virar o outro (para perdoar 1 letra mal lida).</summary>
    static int Distance(string s, string t)
    {
        var d = new int[s.Length + 1, t.Length + 1];
        for (int i = 0; i <= s.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= t.Length; j++) d[0, j] = j;
        for (int i = 1; i <= s.Length; i++)
            for (int j = 1; j <= t.Length; j++)
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (s[i - 1] == t[j - 1] ? 0 : 1));
        return d[s.Length, t.Length];
    }
}
