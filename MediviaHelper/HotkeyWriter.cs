namespace MediviaHelper;

/// <summary>
/// Confere (e, se preciso, troca) o texto de uma hotkey na janela "Hotkeys" do jogo (Ctrl+K):
/// abre a janela, acha a hotkey na lista, lê o texto dela e, só se estiver diferente, apaga o texto,
/// escreve as palavras da runa, marca "Send automatically" e clica em Ok.
/// Tudo por print da janela (PrintWindow) + leitor de texto do Windows, e teclas/cliques por mensagem de janela.
/// </summary>
internal static class HotkeyWriter
{
    /// <summary>Imagem do texto "Edit hotkey text:" da janela do Ctrl+K: serve de referência para achar a janela.</summary>
    public static string AnchorPath => Path.Combine(AppContext.BaseDirectory, "imagens", "ctrlk edit hotkey text.png");

    // Posições na janela do Ctrl+K, a partir do canto de cima/esquerda do texto "Edit hotkey text:"
    static readonly Rectangle ListArea = new(0, -306, 328, 264);   // lista das hotkeys
    static readonly Point UpArrow = new(335, -300), DownArrow = new(335, -48);  // setas da barra de rolagem da lista
    const int RowClickX = 135;                                      // onde clicar numa linha da lista
    static readonly Rectangle FieldArea = new(0, 18, 340, 22);      // campo "Edit hotkey text"
    static readonly Point FieldClick = new(300, 29);
    static readonly Rectangle CheckArea = new(-1, 47, 14, 14);      // caixinha "Send automatically"
    static readonly Point CheckClick = new(6, 54);
    static readonly Point OkButton = new(593, 131), CancelButton = new(665, 131);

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

    static async Task<string> ReadField(Bitmap shot, Point a) =>
        string.Join(" ", (await Ocr.ReadAsync(shot, At(a, FieldArea))).Select(l => l.Text));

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
            using (var shot = CaptureShot(hwnd))
            {
                a = shot == null ? null : FindDialog(shot);
                if (a == null) return new(false, false, "a janela do Ctrl+K fechou no meio");
                var text = await ReadField(shot!, a.Value);
                bool auto = IsChecked(shot!, a.Value) || text.TrimStart().StartsWith("#s", StringComparison.OrdinalIgnoreCase);
                if (Same(text, want) && auto)
                {
                    await Close(hwnd, a.Value, ok: false, ct);
                    return new(true, false, $"hotkey {label} já estava com \"{words}\": não mexeu em nada");
                }
                // trava: só apaga o texto se a linha certa ficou selecionada (fundo mais claro)
                if (!IsRowSelected(shot!, a.Value, rowY))
                {
                    await Close(hwnd, a.Value, ok: false, ct);
                    return new(false, false, $"não consegui selecionar a hotkey {label} na lista. Nada foi mudado");
                }
            }

            // 5) apaga o texto, escreve as palavras e marca "Send automatically"
            ClickAt(hwnd, a.Value, FieldClick);
            await Task.Delay(150, ct);
            await Tap(hwnd, Keys.End, ct);
            for (int i = 0; i < 60; i++) await Tap(hwnd, Keys.Back, ct);
            foreach (char c in words.ToLowerInvariant())
            {
                Native.PostChar(hwnd, c);
                await Task.Delay(Random.Shared.Next(15, 40), ct);
            }
            await Task.Delay(350, ct);
            using (var shot = CaptureShot(hwnd))
            {
                a = shot == null ? null : FindDialog(shot);
                if (a == null) return new(false, false, "a janela do Ctrl+K fechou no meio");
                if (!IsChecked(shot!, a.Value))
                {
                    ClickAt(hwnd, a.Value, CheckClick);
                    await Task.Delay(300, ct);
                }
            }

            // 6) confere o que ficou escrito e dá Ok
            using (var shot = CaptureShot(hwnd))
            {
                a = shot == null ? null : FindDialog(shot);
                if (a == null) return new(false, false, "a janela do Ctrl+K fechou no meio");
                var text = await ReadField(shot!, a.Value);
                bool check = IsChecked(shot!, a.Value);
                if (Distance(Normalize(text), want) > 1 || !check)
                {
                    await Close(hwnd, a.Value, ok: false, ct);
                    return new(false, false, $"não consegui escrever o texto na hotkey {label} (li \"{text}\"{(check ? "" : ", Send automatically desmarcado")}). Nada foi salvo");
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

    /// <summary>A linha da lista em <paramref name="rowY"/> está selecionada? (fundo cinza mais claro: ~81 em vez de ~54)</summary>
    static bool IsRowSelected(Bitmap shot, Point a, int rowY)
    {
        int hits = 0, total = 0;
        for (int x = a.X + ListArea.X + 290; x < a.X + ListArea.X + 322; x += 2)
        {
            if (x < 0 || x >= shot.Width || rowY < 0 || rowY >= shot.Height) continue;
            var p = shot.GetPixel(x, rowY);
            total++;
            int l = (p.R + p.G + p.B) / 3;
            if (l >= 68 && l <= 110 && Math.Max(p.R, Math.Max(p.G, p.B)) - Math.Min(p.R, Math.Min(p.G, p.B)) < 20) hits++;
        }
        return total > 0 && hits * 2 >= total;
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
            var lines = await Ocr.ReadAsync(shot!, list);
            foreach (var l in lines)
            {
                int cy = l.Bounds.Y + l.Bounds.Height / 2;
                if (RowLabel(l.Text) == label && cy > list.Top + 6 && cy < list.Bottom - 6) return (cy, l.Text);
            }
            var sig = string.Join("|", lines.Select(l => l.Text));
            if (sig == prev)
            {
                if (down) down = false; // chegou no fim: agora procura para cima
                else return null;       // chegou no começo também: não existe
            }
            prev = sig;
            for (int i = 0; i < 4; i++)
            {
                ClickAt(hwnd, a.Value, down ? DownArrow : UpArrow);
                await Task.Delay(60, ct);
            }
            await Task.Delay(200, ct);
        }
        return null;
    }

    static async Task Close(IntPtr hwnd, Point a, bool ok, CancellationToken ct)
    {
        ClickAt(hwnd, a, ok ? OkButton : CancelButton);
        await Task.Delay(400, ct);
        if (Capture(hwnd, out _) != null) await Tap(hwnd, Keys.Escape, ct); // não fechou pelo botão: tenta o Esc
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
