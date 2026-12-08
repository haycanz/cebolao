namespace MediviaHelper;

/// <summary>
/// Teclas automáticas. A cada ~100 ms, para cada janela do jogo:
/// - lê a imagem da janela (só se houver regra de cor pronta para disparar);
/// - percorre as regras na ordem da lista (a de cima tem prioridade);
/// - a primeira regra cuja condição vale e cujo intervalo já passou aperta a tecla
///   (no máximo uma tecla por janela a cada ciclo) e sorteia o próximo intervalo entre mínimo e máximo.
/// Nada é injetado no jogo: a imagem vem do PrintWindow e a tecla vai por mensagem de janela.
/// Roda numa thread própria (cada print leva ~40 ms) para não travar a interface.
/// </summary>
public sealed class AutoEngine : IDisposable
{
    public record Target(IntPtr Hwnd, string Title);

    readonly AppConfig _cfg;
    readonly Func<List<Target>> _findWindows;
    readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    CancellationTokenSource? _cts;
    Task? _loop;
    readonly Random _rng = new();
    // próximo instante (ms do relógio) em que cada regra pode disparar em cada janela
    readonly Dictionary<(string RuleId, IntPtr Hwnd), long> _next = new();
    readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    List<Target> _targets = new();
    long _targetsAt;
    string? _lastError;
    // ação em andamento por janela (as repetições levam algum tempo)
    readonly Dictionary<IntPtr, Task> _busy = new();
    CancellationToken _runToken;
    bool _refreshTargets = true; // força procurar as janelas no próximo ciclo

    /// <summary>Mensagem curta do que aconteceu (tecla enviada, janela minimizada...).</summary>
    public event Action<string>? Log;
    public event Action<bool>? RunningChanged;

    public AutoEngine(AppConfig cfg, Func<List<Target>> findWindows)
    {
        _cfg = cfg;
        _findWindows = findWindows;
    }

    public bool Running => _cts != null;

    // personagens (títulos das janelas) com a automação ligada; trocado inteiro, lido pela thread da automação
    volatile HashSet<string> _active = new();

    /// <summary>Títulos das janelas em que a automação roda. As outras janelas são ignoradas.</summary>
    public IReadOnlySet<string> ActiveTitles
    {
        get => _active;
        set => _active = new HashSet<string>(value);
    }

    /// <summary>Liga/desliga. Chamar sempre pela thread da interface.</summary>
    public void SetRunning(bool on)
    {
        if (on == Running) return;
        if (on)
        {
            var cts = _cts = new CancellationTokenSource();
            _loop = Task.Run(() => Loop(cts.Token));
        }
        else
        {
            _cts!.Cancel();
            try { _loop?.Wait(1000); } catch { }
            _cts.Dispose();
            _cts = null;
        }
        RunningChanged?.Invoke(on);
    }

    /// <summary>Como Post, mas não repete a mesma mensagem seguida.</summary>
    void PostOnce(string msg)
    {
        if (msg == _lastOnce) return;
        _lastOnce = msg;
        Post(msg);
    }
    string? _lastOnce;

    void Post(string msg)
    {
        if (_ui != null) _ui.Post(_ => Log?.Invoke(msg), null);
        else Log?.Invoke(msg);
    }

    async Task Loop(CancellationToken ct)
    {
        _next.Clear(); // ao ligar, cada regra começa do zero
        _busy.Clear();
        _runToken = ct;
        _refreshTargets = true;
        while (!ct.IsCancellationRequested)
        {
            long start = _clock.ElapsedMilliseconds;
            try { Tick(); }
            catch (Exception ex)
            {
                // não repete o mesmo erro a cada 0,1 s
                if (ex.Message != _lastError) { _lastError = ex.Message; Post("Erro na automação: " + ex.Message); }
            }
            long wait = 100 - (_clock.ElapsedMilliseconds - start);
            try { await Task.Delay((int)Math.Max(10, wait), ct); } catch (OperationCanceledException) { }
        }
    }

    int RandomDelay(KeyRule r)
    {
        int min = Math.Max(0, Math.Min(r.MinDelayMs, r.MaxDelayMs));
        int max = Math.Max(r.MinDelayMs, r.MaxDelayMs);
        return _rng.Next(min, max + 1);
    }

    void Tick()
    {
        long now = _clock.ElapsedMilliseconds;
        if (_refreshTargets || now - _targetsAt > 2000)
        {
            _targets = _findWindows();
            _targetsAt = now;
            _refreshTargets = false;
        }

        var rules = _cfg.Rules.Where(r => r.Enabled && (r.Action != ActionKind.Key || TryKey(r.Key, out _))).ToList();
        if (rules.Count == 0) return;

        var active = _active;
        foreach (var t in _targets)
        {
            if (!active.Contains(t.Title)) continue; // automação desligada para este personagem
            if (!Native.IsWindow(t.Hwnd)) { _refreshTargets = true; continue; }
            if (_busy.TryGetValue(t.Hwnd, out var running) && !running.IsCompleted) continue; // ainda repetindo
            var mine = rules.Where(r => r.WindowTitle.Length == 0 || r.WindowTitle == t.Title).ToList();
            if (mine.Count == 0) continue;

            // só tira print se alguma regra de cor está pronta para disparar
            bool needShot = mine.Any(r => (r.Trigger != TriggerKind.Always || r.HasBlockImage || r.HasRequire) && Ready(r, t, now));
            Bitmap? shot = needShot ? Native.CaptureClient(t.Hwnd) : null;
            try
            {
                foreach (var r in mine)
                {
                    if (!Ready(r, t, now)) continue;
                    Point? found = null;
                    if (r.Trigger != TriggerKind.Always)
                    {
                        if (shot == null) continue; // minimizada: não dá para ver a cor
                        var res = ColorCheck.Evaluate(r, shot);
                        if (!res.Ok) continue;
                        bool fire = r.Trigger == TriggerKind.ColorMissing ? !res.Match : res.Match;
                        if (!fire) continue;
                        found = res.At;
                    }
                    // condição extra: a cor exigida precisa estar na área escolhida
                    if (r.HasRequire)
                    {
                        if (shot == null) continue; // minimizada: não dá para conferir
                        if (!ColorCheck.CheckRequire(r, shot).Ok) continue;
                    }
                    // imagem de bloqueio na tela (ex.: "You are full."): não executa e pausa a regra
                    if (r.HasBlockImage)
                    {
                        if (shot == null) continue; // minimizada: não dá para conferir, então não arrisca
                        var (hit, seen, bad) = ImageFinder.FindAny(r.BlockImages, shot, r.BlockInArea ? r.BlockRect : null);
                        foreach (var b in bad) PostOnce($"[{r.Name}] não consegui abrir a imagem de bloqueio: {b}");
                        if (hit != null)
                        {
                            _next[(r.Id, t.Hwnd)] = now + Math.Max(0, r.BlockPauseMs);
                            Post($"\"{Path.GetFileNameWithoutExtension(hit)}\" na tela em ({seen.X},{seen.Y}) → {ShortTitle(t.Title)}  [{r.Name}]  NÃO executou, pausada por {KeyRule.Sec(r.BlockPauseMs)} s");
                            continue;
                        }
                    }
                    var (done, what) = Execute(t.Hwnd, r, found, _runToken);
                    _busy[t.Hwnd] = done; // enquanto as repetições rodam, nada mais é enviado para esta janela
                    int delay = RandomDelay(r);
                    _next[(r.Id, t.Hwnd)] = now + delay;
                    Post($"{what} → {ShortTitle(t.Title)}  [{r.Name}]  próx. em {KeyRule.Sec(delay)} s");
                    break; // uma tecla por janela por ciclo; as outras ficam para o próximo
                }
            }
            finally { shot?.Dispose(); }
        }
    }

    bool Ready(KeyRule r, Target t, long now) =>
        !_next.TryGetValue((r.Id, t.Hwnd), out var at) || now >= at;

    /// <summary>Nome do char a partir do título da janela; janela só com "Medivia" (sem char) = "deslogado".</summary>
    public static string ShortTitle(string title) =>
        IsLoggedOut(title) ? "deslogado"
        : title.StartsWith("Medivia - ", StringComparison.OrdinalIgnoreCase) ? title[10..] : title;

    /// <summary>Título sem nome de personagem (tela de login): só "Medivia".</summary>
    public static bool IsLoggedOut(string title) => title.Trim().Equals("Medivia", StringComparison.OrdinalIgnoreCase);

    /// <summary>Título para mostrar na tela: igual ao da janela, mas "deslogado" quando não há char.</summary>
    public static string DisplayTitle(string title) => IsLoggedOut(title) ? "deslogado" : title;

    public static bool TryKey(string name, out Keys key) =>
        Enum.TryParse(name, true, out key) && key != Keys.None;

    /// <summary>
    /// Executa a ação da regra (tecla ou clique) um número sorteado de vezes (RepeatMin até RepeatMax), com uma pausa
    /// curta e sorteada entre as repetições. Devolve a tarefa (termina quando a última repetição acabar) e uma
    /// descrição curta do que foi feito.
    /// </summary>
    /// <param name="found">onde a cor foi achada (modo área), para clicar em cima dela.</param>
    /// <param name="ct">cancela as repetições que faltam (ex.: ao desligar a automação).</param>
    public static (Task Done, string What) Execute(IntPtr hwnd, KeyRule r, Point? found = null, CancellationToken ct = default)
    {
        int lo = Math.Max(1, Math.Min(r.RepeatMin, r.RepeatMax)), hi = Math.Max(1, Math.Max(r.RepeatMin, r.RepeatMax));
        int times = Random.Shared.Next(lo, hi + 1);
        string what;
        if (r.Action == ActionKind.Key) what = r.Key;
        else
        {
            var p = ClickPoint(r, found);
            what = $"{(r.Action == ActionKind.RightClick ? "clique dir." : "clique esq.")} ({p.X},{p.Y})";
        }
        if (times > 1) what += $" x{times}";
        return (RunAsync(hwnd, r, found, times, ct), what);
    }

    static async Task RunAsync(IntPtr hwnd, KeyRule r, Point? found, int times, CancellationToken ct)
    {
        for (int i = 0; i < times; i++)
        {
            if (i > 0)
            {
                // pausa entre repetições; desligar a automação interrompe aqui
                try { await Task.Delay(Random.Shared.Next(120, 301), ct); } catch (OperationCanceledException) { return; }
            }
            if (ct.IsCancellationRequested) return;
            if (r.Action == ActionKind.Key) await PressAsync(hwnd, r.Key);
            else Click(hwnd, r.Action == ActionKind.RightClick, ClickPoint(r, found));
        }
    }

    /// <summary>Onde clicar: onde a cor foi achada / o pixel da cor / um ponto sorteado na área do clique.</summary>
    static Point ClickPoint(KeyRule r, Point? found)
    {
        if (r.UsesPixelClick)
            // onde a cor foi achada; sem achado (ex.: "sumir"), o pixel ou o centro da área de busca
            return found ?? (r.SearchInArea
                ? new Point(r.SearchX + r.SearchW / 2, r.SearchY + r.SearchH / 2)
                : new Point(r.PixelX, r.PixelY));
        // ponto sorteado dentro da área escolhida
        return new Point(r.ClickX + Random.Shared.Next(Math.Max(1, r.ClickW)),
                         r.ClickY + Random.Shared.Next(Math.Max(1, r.ClickH)));
    }

    static void Click(IntPtr hwnd, bool right, Point p) => Click(hwnd, right, p.X, p.Y);

    /// <summary>
    /// Clique no ponto (x, y) da área cliente. As 4 mensagens vão juntas, sem pausa: o Medivia usa SDL, que ao
    /// receber o "mover" percebe que o cursor real está fora da janela e volta o mouse do jogo para a posição
    /// real do cursor. Mandando tudo de uma vez, o jogo processa o clique inteiro no ponto certo antes disso.
    /// </summary>
    public static void Click(IntPtr hwnd, bool right, int x, int y)
    {
        if (!Native.IsMediviaWindow(hwnd)) return; // trava: nunca clica fora do Medivia
        Native.PostMouseMove(hwnd, x, y, 0);
        Native.PostMouseDown(hwnd, right, x, y);
        Native.PostMouseMove(hwnd, x, y, right ? Native.MK_RBUTTON : Native.MK_LBUTTON);
        Native.PostMouseUp(hwnd, right, x, y);
    }

    /// <summary>
    /// Combinação com modificador (ex.: Ctrl+Q): segura o modificador, toca a tecla e solta o modificador.
    /// Mesma trava das outras ações: só vai para janela do Medivia.
    /// </summary>
    public static async Task PressComboAsync(IntPtr hwnd, Keys modifier, Keys key)
    {
        if (!Native.IsMediviaWindow(hwnd)) return;
        Native.PostKeyDown(hwnd, modifier);
        await Task.Delay(Random.Shared.Next(30, 61));
        Native.PostKeyDown(hwnd, key);
        await Task.Delay(Random.Shared.Next(30, 91));
        Native.PostKeyUp(hwnd, key);
        await Task.Delay(Random.Shared.Next(30, 61));
        Native.PostKeyUp(hwnd, modifier);
    }

    /// <summary>Aperta e solta a tecla na janela (solta depois de 30–90 ms, como um toque).</summary>
    public static async Task PressAsync(IntPtr hwnd, string keyName)
    {
        if (!TryKey(keyName, out var key)) return;
        if (!Native.IsMediviaWindow(hwnd)) return; // trava: nunca aperta tecla fora do Medivia
        Native.PostKeyDown(hwnd, key);
        await Task.Delay(Random.Shared.Next(30, 91));
        Native.PostKeyUp(hwnd, key);
    }

    public void Dispose() { if (Running) SetRunning(false); }
}
