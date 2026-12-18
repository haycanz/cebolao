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
    readonly System.Collections.Concurrent.ConcurrentDictionary<(string RuleId, IntPtr Hwnd), long> _next = new();
    readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    List<Target> _targets = new();
    long _targetsAt;
    string? _lastError;
    // ação em andamento por janela (as repetições levam algum tempo)
    readonly Dictionary<IntPtr, Task> _busy = new();
    CancellationToken _runToken;
    bool _refreshTargets = true; // força procurar as janelas no próximo ciclo
    // comida: já avisou que não achou comida (para não repetir a mensagem)
    readonly HashSet<(string RuleId, IntPtr Hwnd)> _noFoodWarned = new();
    // runas: personagem sem mana, esperando a mana encher (regra, janela)
    readonly System.Collections.Concurrent.ConcurrentDictionary<(string RuleId, IntPtr Hwnd), bool> _charging = new();
    // blank rune: parado porque já tem a quantidade mínima na tela (regra, janela)
    readonly System.Collections.Concurrent.ConcurrentDictionary<(string RuleId, IntPtr Hwnd), bool> _blankEnough = new();
    // blank + outra runa: true = fazendo blank runes, false = fazendo a outra runa (regra, janela)
    readonly System.Collections.Concurrent.ConcurrentDictionary<(string RuleId, IntPtr Hwnd), bool> _blankPhase = new();
    // contagem de blank runes e hora da última runa apertada (para esperar a mochila mudar antes da próxima)
    readonly System.Collections.Concurrent.ConcurrentDictionary<(string RuleId, IntPtr Hwnd), (int Count, long At)> _lastPress = new();
    // guardar blank runes: backpack (canto do 1º quadradinho) que está sendo enchida (regra, janela)
    readonly System.Collections.Concurrent.ConcurrentDictionary<(string RuleId, IntPtr Hwnd), Point> _blankTarget = new();
    // quantas vezes seguidas a backpack de destino não teve lugar livre sem estar cheia de blank runes (print ruim, janela coberta...)
    readonly System.Collections.Concurrent.ConcurrentDictionary<(string RuleId, IntPtr Hwnd), int> _blankTargetMiss = new();
    // fazer food: parado porque um montinho passou de 10 (regra, janela)
    readonly System.Collections.Concurrent.ConcurrentDictionary<(string RuleId, IntPtr Hwnd), bool> _bigStack = new();
    // fazer food: parado porque a capacity está abaixo do mínimo da regra (regra, janela)
    readonly System.Collections.Concurrent.ConcurrentDictionary<(string RuleId, IntPtr Hwnd), bool> _lowCap = new();
    // última capacity lida em cada janela e quando (para não ler a cada runa)
    readonly System.Collections.Concurrent.ConcurrentDictionary<IntPtr, (int Cap, long At)> _capRead = new();
    // empilhar food: desligado porque arrastou e não juntou (regra, janela)
    readonly System.Collections.Concurrent.ConcurrentDictionary<(string RuleId, IntPtr Hwnd), bool> _stackOff = new();
    /// <summary>Puxar spear para a mão: arrastou e a mão não encheu (não tenta mais neste personagem até religar).</summary>
    readonly System.Collections.Concurrent.ConcurrentDictionary<(string RuleId, IntPtr Hwnd), int> _pullFails = new();
    // janela "Move Stackable Item" esquecida aberta: desde quando está na tela, e quando olhar de novo (por janela)
    readonly Dictionary<IntPtr, long> _dialogSince = new(), _dialogCheckAt = new();
    const int DialogCheckMs = 1000, DialogStuckMs = 1500;

    /// <summary>Mensagem curta do que aconteceu (tecla enviada, janela minimizada...).</summary>
    public event Action<string>? Log;
    /// <summary>Uma regra foi desligada pela automação (ex.: sem backpack vazia para as blank runes): (regra, mensagem de destaque).</summary>
    public event Action<KeyRule, string>? RuleDisabled;
    /// <summary>A automação tirou a Blank Rune de uma regra de blank + outra runa (ficou só a outra runa): (regra, mensagem de destaque).</summary>
    public event Action<KeyRule, string>? BlankRemoved;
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
        _noFoodWarned.Clear();
        _charging.Clear();
        _blankEnough.Clear();
        _blankPhase.Clear();
        _lastPress.Clear();
        _blankTarget.Clear();
        _blankTargetMiss.Clear();
        _bigStack.Clear();
        _lowCap.Clear();
        _capRead.Clear();
        _stackOff.Clear();
        _pullFails.Clear();
        _dialogSince.Clear();
        _dialogCheckAt.Clear();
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
            // ordem da lista, com a ordem fixa: só blank rune primeiro, Fazer food antes do Comer food
            var mine = rules.Where(r => r.WindowTitle.Length == 0 || r.WindowTitle == t.Title).ToList();
            RuleOrder.Arrange(mine, (_, _) => true);
            if (mine.Count == 0) continue;
            // com comida/fazer food: a janela de quantidade não pode ficar esquecida aberta (nada mais vai enquanto ela estiver lá)
            if (mine.Any(r => r.Kind is RuleKind.Food or RuleKind.MakeFood) && StuckMoveDialog(t, now)) continue;

            // só tira print se alguma regra de cor está pronta para disparar
            bool needShot = mine.Any(r => (r.Kind == RuleKind.Food || (!r.IsSpell && (r.Trigger != TriggerKind.Always || r.HasBlockImage || r.HasRequire))) && Ready(r, t, now));
            Bitmap? shot = needShot ? Native.CaptureClient(t.Hwnd) : null;
            try
            {
                foreach (var r in mine)
                {
                    if (!Ready(r, t, now)) continue;
                    if (r.Kind == RuleKind.Food)
                    {
                        if (shot == null) continue; // minimizada: não dá para ver a comida
                        if (FoodStep(r, t, shot, now)) break;
                        continue;
                    }
                    if (r.Kind == RuleKind.MakeFood)
                    {
                        StartMakeFoodStep(r, t, now);
                        break;
                    }
                    if (r.IsSpell)
                    {
                        // blank rune numa regra e outra runa (ex.: GFB) noutra, no mesmo personagem: a outra runa só
                        // roda depois que a regra da blank chegou no mínimo (senão faz GFB nos intervalos entre uma
                        // blank e outra, e enquanto a blank espera a mana encher)
                        var feeder = BlankFeeder(r, mine);
                        if (feeder != null && !_blankEnough.GetValueOrDefault((feeder.Id, t.Hwnd))) continue;
                        // a regra da blank, com outra runa no mesmo personagem: só volta a fazer quando acabarem as blank runes
                        bool partner = r.UsesBlankMin && mine.Any(x => BlankFeeder(x, mine) == r);
                        // primeiro confere a hotkey no Ctrl+K; depois lê a mana e só então aperta
                        if (RuneReady(r, t, now)) StartRuneStep(r, t, now, feeder, partner);
                        break;
                    }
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

    /// <summary>
    /// Runas: só na primeira vez (desde que o programa abriu) em cada personagem, confere no Ctrl+K se a hotkey tem
    /// as palavras da runa, e arruma se não tiver. Se já foi conferida (pelo botão da janela de teclas ou numa vez
    /// anterior), não confere de novo. Enquanto confere, nada mais é enviado para a janela.
    /// </summary>
    bool RuneReady(KeyRule r, Target t, long now)
    {
        var rune = Runes.Find(r.RuneId);
        if (rune == null) { _next[(r.Id, t.Hwnd)] = now + 60_000; PostOnce($"[{r.Name}] nenhuma {r.SpellNoun} escolhida"); return false; }
        // com blank rune junto são duas hotkeys: confere uma de cada vez
        var (hk, words) = r.SpellHotkeys.FirstOrDefault(h => !HotkeyWriter.IsDone(t.Title, h.Key, h.Words));
        if (hk == null) return true;
        var key = (r.Id, t.Hwnd);
        string name = ShortTitle(t.Title);
        Post($"{name}  [{r.Name}]  conferindo a hotkey {HotkeyWriter.Label(hk)} no Ctrl+K (só desta vez)...");
        _next[key] = now + 1_000_000; // só volta quando a conferência terminar
        _busy[t.Hwnd] = Task.Run(async () =>
        {
            var res = await HotkeyWriter.EnsureAsync(t.Hwnd, hk, words, _runToken);
            if (_runToken.IsCancellationRequested) { _next[key] = 0; return; } // desligou no meio: confere na próxima vez
            HotkeyWriter.MarkDone(t.Title, hk, words); // não confere de novo, deu certo ou não
            _next[key] = _clock.ElapsedMilliseconds + 800; // dá um respiro antes da primeira runa
            Post(res.Ok ? $"{name}  [{r.Name}]  {res.Message}"
                        : $"{name}  [{r.Name}]  ATENÇÃO: {res.Message}. Não vai conferir de novo; confira a hotkey no jogo.");
        });
        return false;
    }

    /// <summary>
    /// Runas: lê a mana na janela "Health". Com mana para a runa, aperta a hotkey; quando a mana fica abaixo do
    /// custo da runa, para e espera a mana encher TODA antes de voltar a fazer runas.
    /// </summary>
    /// <summary>
    /// Regra de runa (não blank, sem blank junto) cujo personagem tem também uma regra só de Blank Rune com mínimo
    /// ligada: devolve essa regra da blank (a que "alimenta" esta com blank runes). Senão, null.
    /// </summary>
    static KeyRule? BlankFeeder(KeyRule r, List<KeyRule> mine) =>
        r.Kind == RuleKind.Rune && r.RuneId != KeyRule.BlankId && !r.UsesBlankCombo
            ? mine.FirstOrDefault(x => x.UsesBlankMin)
            : null;

    /// <param name="feeder">regra da blank rune do mesmo personagem (esta regra gasta as blank runes que ela faz).</param>
    /// <param name="partner">esta é a regra da blank e tem outra runa no mesmo personagem gastando as blank runes.</param>
    void StartRuneStep(KeyRule r, Target t, long now, KeyRule? feeder = null, bool partner = false)
    {
        var key = (r.Id, t.Hwnd);
        var rune = Runes.Find(r.RuneId);
        int cost = r.RuneCost;
        string hotkey = r.Key;
        string name = ShortTitle(t.Title);
        _next[key] = now + 1_000_000; // só volta quando este passo terminar
        _busy[t.Hwnd] = Task.Run(async () =>
        {
            long Now() => _clock.ElapsedMilliseconds;
            try
            {
                if (rune == null || cost <= 0)
                {
                    _next[key] = Now() + 60_000;
                    PostOnce($"[{r.Name}] NÃO fez {r.SpellNoun}: falta dizer quanto de mana a {r.SpellNoun} gasta (campo \"Mana por {r.SpellNoun}\").");
                    return;
                }
                using var shot = Native.CaptureClient(t.Hwnd);
                if (shot == null) { _next[key] = Now() + 3000; return; } // minimizada: não dá para ler a mana
                if (r.UsesPullSpear) await PullSpearAsync(r, t, name, shot);
                int? blanks = null; // blank runes contadas agora (quando a regra conta)
                if (r.UsesBlankCombo)
                {
                    // blank + outra runa: faz blank até ter o mínimo, depois a outra runa até acabarem as blank runes
                    if (CountBlankRunes(shot) is not { } have)
                    {
                        _next[key] = Now() + 60_000;
                        PostOnce($"[{r.Name}] NÃO fez runa: faltou a imagem {Path.GetFileName(BlankImagePath)} na pasta imagens");
                        return;
                    }
                    blanks = have;
                    int min = r.ComboBlankMin;
                    bool makingBlank = _blankPhase.GetValueOrDefault(key, true);
                    if (makingBlank && have >= min)
                    {
                        makingBlank = false;
                        Post($"{name}  [{r.Name}]  {have} blank runes na tela (mínimo {KeyRule.BlankAmountText(min)}): agora faz {rune.Name} até acabarem as blank runes");
                        if (r.UsesStoreBlanks)
                        {
                            // terminou de fazer blank runes: guarda todas de uma vez antes de fazer a outra runa
                            _blankPhase[key] = false;
                            await StoreAllBlanksAsync(r, t, name, keepRule: true);
                            _next[key] = Now() + 500;
                            return;
                        }
                    }
                    else if (!makingBlank && have == 0)
                    {
                        makingBlank = true;
                        Post($"{name}  [{r.Name}]  acabaram as blank runes: fazendo blank rune até ter {KeyRule.BlankAmountText(min)}");
                    }
                    _blankPhase[key] = makingBlank;
                    if (makingBlank && Runes.Find(KeyRule.BlankId) is { } blank)
                    {
                        rune = blank;
                        cost = blank.Mana;
                        hotkey = r.BlankKey;
                    }
                }
                else if (r.UsesBlankMin)
                {
                    // blank rune com quantidade mínima: conta as blank runes na tela; com o mínimo, não faz
                    if (CountBlankRunes(shot) is not { } have)
                    {
                        _next[key] = Now() + 60_000;
                        PostOnce($"[{r.Name}] NÃO fez runa: faltou a imagem {Path.GetFileName(BlankImagePath)} na pasta imagens");
                        return;
                    }
                    blanks = have;
                    bool enough = _blankEnough.GetValueOrDefault(key);
                    // com outra runa gastando as blank runes: deixa ela gastar até acabarem, só então volta a fazer
                    // (senão faz 1 blank, 1 GFB, 1 blank...)
                    if (enough && partner && have > 0)
                    {
                        _next[key] = Now() + 5000;
                        return;
                    }
                    if (have >= r.BlankMin)
                    {
                        if (!enough)
                        {
                            Post($"{name}  [{r.Name}]  {have} blank runes na tela (mínimo {KeyRule.BlankAmountText(r.BlankMin)}): parou de fazer");
                            // terminou de fazer: agora guarda todas de uma vez
                            if (r.UsesStoreBlanks) await StoreAllBlanksAsync(r, t, name, keepRule: partner);
                        }
                        _blankEnough[key] = true;
                        _next[key] = Now() + 5000;
                        return;
                    }
                    if (enough)
                    {
                        _blankEnough[key] = false;
                        Post(partner
                            ? $"{name}  [{r.Name}]  acabaram as blank runes: fazendo blank rune até ter {KeyRule.BlankAmountText(r.BlankMin)}"
                            : $"{name}  [{r.Name}]  só {have} blank runes na tela (mínimo {KeyRule.BlankAmountText(r.BlankMin)}): voltando a fazer");
                    }
                }
                else if (feeder != null)
                {
                    // runa que gasta as blank runes feitas pela regra da blank: acabaram, devolve a vez para ela
                    if (CountBlankRunes(shot) is not { } have)
                    {
                        _next[key] = Now() + 60_000;
                        PostOnce($"[{r.Name}] NÃO fez runa: faltou a imagem {Path.GetFileName(BlankImagePath)} na pasta imagens");
                        return;
                    }
                    blanks = have;
                    if (have == 0)
                    {
                        var fk = (feeder.Id, t.Hwnd);
                        if (_blankEnough.TryGetValue(fk, out bool was) && was)
                            Post($"{name}  [{r.Name}]  acabaram as blank runes: parou, agora [{feeder.Name}] faz blank rune até ter {KeyRule.BlankAmountText(feeder.BlankMin)}");
                        _blankEnough[fk] = false;
                        _next[fk] = 0; // a regra da blank volta já
                        _next[key] = Now() + 1000;
                        return;
                    }
                }
                if (r.RuneMinCap > 0 && (rune.Id == KeyRule.BlankId || r.Kind == RuleKind.Ammo))
                {
                    string what = r.Kind == RuleKind.Ammo ? "munição" : "blank rune";
                    // só blank rune (sozinha ou a vez dela junto com outra runa) e munição: com a capacity baixa não faz (o personagem
                    // ficaria pesado demais). Sem conseguir ler, também não faz.
                    var cap = await ReadCapCachedAsync(t.Hwnd, shot);
                    bool low = _lowCap.GetValueOrDefault(key);
                    if (cap == null)
                    {
                        _next[key] = Now() + 10_000;
                        PostOnce($"{name}  [{r.Name}]  NÃO fez {what}: não consegui ler a capacity. A janela \"Health\" precisa estar aberta no jogo.");
                        return;
                    }
                    if (cap < r.RuneMinCap)
                    {
                        if (!low) Post($"{name}  [{r.Name}]  capacity {cap} abaixo de {r.RuneMinCap}: parou de fazer {what} até a capacity subir");
                        _lowCap[key] = true;
                        _next[key] = Now() + 10_000;
                        // a outra runa não fica esperando um mínimo que não vai chegar: gasta as blank runes que já tem
                        if (blanks > 0 && (r.UsesBlankCombo || partner))
                        {
                            if (r.UsesStoreBlanks && !low) await StoreAllBlanksAsync(r, t, name, keepRule: true);
                            if (r.UsesBlankCombo) { _blankPhase[key] = false; _next[key] = Now() + 500; }
                            else _blankEnough[key] = true;
                        }
                        return;
                    }
                    if (low)
                    {
                        _lowCap[key] = false;
                        Post($"{name}  [{r.Name}]  capacity {cap} (mínimo {r.RuneMinCap}): voltando a fazer {what}");
                    }
                }
                var mana = await ManaReader.ReadAsync(shot);
                if (mana == null)
                {
                    _next[key] = Now() + 5000;
                    PostOnce($"{name}  [{r.Name}]  NÃO fez {r.SpellNoun}: não consegui ler a mana. A janela \"Health\" precisa estar aberta no jogo.");
                    return;
                }
                if (r.UsesSpearTimer)
                {
                    // ethereal spear de 30 em 30 minutos: sem mana, só tenta de novo daqui a pouco (não espera encher)
                    if (mana.Current < cost)
                    {
                        _next[key] = Now() + 5000;
                        PostOnce($"{name}  [{r.Name}]  mana {mana.Current} / {mana.Max} abaixo de {cost}: esperando para fazer a {rune.Name}");
                        return;
                    }
                    if (_runToken.IsCancellationRequested) return;
                    await PressAsync(t.Hwnd, r.Key);
                    _next[key] = Now() + KeyRule.SpearTimerMs;
                    Post($"{HotkeyWriter.Label(r.Key)} ({rune.Name}, mana {mana.Current} / {mana.Max}) → {name}  [{r.Name}]  próxima em 30 min");
                    if (r.UsesPullSpear) await PullNewSpearAsync(r, t, name);
                    return;
                }
                if (_charging.GetValueOrDefault(key))
                {
                    if (!mana.Full) { _next[key] = Now() + 2000; return; } // ainda enchendo
                    _charging[key] = false;
                    Post($"{name}  [{r.Name}]  mana cheia ({mana.Current} / {mana.Max}): voltando a fazer {(r.Kind == RuleKind.Ammo ? "munição" : "runas")}");
                }
                if (mana.Current < cost)
                {
                    // acabou a mana fazendo blank runes: guarda as que fez antes de esperar a mana encher
                    if (r.UsesStoreBlanks && rune.Id == KeyRule.BlankId) await StoreAllBlanksAsync(r, t, name, keepRule: r.UsesBlankCombo || partner);
                    _charging[key] = true;
                    _next[key] = Now() + 2000;
                    Post($"{name}  [{r.Name}]  mana {mana.Current} / {mana.Max} abaixo de {cost}: parou, esperando a mana encher");
                    return;
                }
                if (blanks is { } count)
                {
                    // a runa feita há pouco ainda não apareceu (ou sumiu) na mochila: espera a contagem mudar antes de
                    // apertar de novo, senão faz runa sem blank rune (o jogo avisa e o Cebolão pode deslogar o char)
                    if (_lastPress.TryGetValue(key, out var last) && last.Count == count && Now() - last.At < 1500)
                    {
                        _next[key] = Now() + 250;
                        return;
                    }
                }
                if (_runToken.IsCancellationRequested) return;
                await PressAsync(t.Hwnd, hotkey);
                if (blanks is { } c) _lastPress[key] = (c, Now());
                if (r.UsesPullSpear) await PullNewSpearAsync(r, t, name);
                int delay = RandomDelay(r);
                _next[key] = Now() + delay;
                Post($"{HotkeyWriter.Label(hotkey)} ({r.SpellNoun} {rune.Name}, mana {mana.Current} / {mana.Max}) → {name}  [{r.Name}]  próx. em {KeyRule.Sec(delay)} s");
            }
            catch (Exception ex)
            {
                _next[key] = Now() + 5000;
                PostOnce($"[{r.Name}] erro ao ler a mana: {ex.Message}");
            }
        });
    }

    /// <summary>
    /// Depois de terminar de fazer as blank runes (chegou no mínimo ou acabou a mana): arrasta TODAS as blank runes
    /// soltas (fora das backpacks só de blank runes) para a backpack que está sendo enchida, uma depois da outra.
    /// A cada uma: tira dois prints até a mochila parar de mudar, escolhe uma blank solta e o primeiro lugar livre, arrasta
    /// e confere que a backpack ganhou a runa. Só troca de backpack quando essa encher; sem nenhuma para guardar,
    /// desliga a regra.
    /// <paramref name="keepRule"/>: tem outra runa gastando as blank runes (na mesma regra ou numa regra separada do
    /// mesmo personagem). Aí, sem lugar para guardar, desliga só a Blank Rune (tira da regra, ou desliga a regra só
    /// de blank) e a outra runa continua.
    /// </summary>
    async Task StoreAllBlanksAsync(KeyRule r, Target t, string name, bool keepRule = false)
    {
        var key = (r.Id, t.Hwnd);
        var finder = ImageFinder.Load(BlankImagePath);
        if (finder == null) return;
        async Task<bool> Wait(int lo, int hi)
        {
            try { await Task.Delay(_rng.Next(lo, hi), _runToken); return true; } catch (OperationCanceledException) { return false; }
        }
        Bitmap? Shot() => Native.CaptureClient(t.Hwnd);
        const int Full = BackpackFinder.Cols * BackpackFinder.Rows;

        // backpack principal: nunca guarda nela. Reconhece pelo nome no título da janela; se não conseguir ler o
        // nome, também não usa (não arrisca)
        string? main = BackpackCatalog.Find(r.MainBackpack)?.Name;
        var known = new List<(Point Origin, bool Bad)>();
        async Task<bool> IsMain(Bitmap shot, Point o)
        {
            if (main == null) return false;
            foreach (var k in known) if (Math.Abs(k.Origin.X - o.X) < 6 && Math.Abs(k.Origin.Y - o.Y) < 6) return k.Bad;
            var names = await BackpackCatalog.IdentifyAsync(shot, o);
            bool bad = names.Count == 0 || names.Contains(main);
            if (names.Count == 0) PostOnce($"{name}  [{r.Name}]  não consegui ler o nome da backpack em ({o.X},{o.Y}): não guarda nela (pode ser a principal)");
            known.Add((o, bad));
            return bad;
        }

        int moved = 0, fails = 0, misses = 0;
        bool announced = false;
        for (int step = 0; step < 300 && fails < 3; step++)
        {
            if (!await Wait(300, 450)) return;
            List<Point> blanks;
            using (var first = Shot())
            {
                if (first == null) return; // minimizada
                blanks = finder.ItemCenters(first);
            }
            // espera a mochila parar de mudar: o próximo print tem que mostrar as blank runes nos mesmos lugares
            if (!await Wait(150, 250)) return;
            using var shot = Shot();
            if (shot == null) return;
            var again = finder.ItemCenters(shot);
            if (again.Count != blanks.Count || !again.All(p => blanks.Any(q => ImageFinder.SameSlotAs(p, q)))) continue;

            var stores = new List<(Point Origin, int Blanks, int Empty)>();
            foreach (var bp in BackpackFinder.BlankBackpacks(shot, again))
                if (!await IsMain(shot, bp.Origin)) stores.Add(bp); // a principal não conta como backpack de blank runes
            var loose = again.Where(p => !stores.Any(b => BackpackFinder.Area(b.Origin).Contains(p)))
                             .OrderBy(p => p.Y).ThenBy(p => p.X).ToList();
            if (loose.Count == 0) break; // todas guardadas
            if (!announced)
            {
                Post($"{name}  [{r.Name}]  terminou de fazer: guardando {loose.Count} blank rune{(loose.Count == 1 ? "" : "s")} na backpack");
                announced = true;
            }

            // backpack de destino: a que já está sendo enchida, enquanto tiver lugar
            Point? free = null;
            if (_blankTarget.TryGetValue(key, out var target) && await IsMain(shot, target))
                _blankTarget.TryRemove(key, out _); // virou a principal (trocou a escolha): não usa mais
            else if (_blankTarget.ContainsKey(key))
            {
                free = BackpackFinder.FreeSlot(shot, target);
                if (free == null)
                {
                    int inside = again.Count(p => BackpackFinder.Area(target).Contains(p));
                    if (inside < Full && ++misses < 3) continue; // print ruim: olha de novo
                    _blankTarget.TryRemove(key, out _);
                    Post($"{name}  [{r.Name}]  {(inside >= Full ? "a backpack das blank runes encheu" : "a backpack das blank runes sumiu")}: procurando outra vazia");
                }
            }
            if (free == null)
            {
                var pick = stores.Where(b => b.Empty > 0).OrderByDescending(b => b.Blanks).ThenBy(b => b.Origin.Y).ThenBy(b => b.Origin.X)
                                 .Select(b => (Point?)b.Origin).FirstOrDefault();
                if (pick == null && keepRule && r.UsesBlankCombo)
                {
                    // sem lugar para guardar, com outra runa na mesma regra: tira só a Blank Rune da regra (de vez) e
                    // ela continua fazendo a outra runa
                    string other = Runes.Find(r.RuneId)?.Name ?? "a outra runa";
                    r.BlankToo = false;
                    _blankPhase.TryRemove(key, out _);
                    _next[key] = _clock.ElapsedMilliseconds + 500;
                    string msg = $"{name}  [{r.Name}]  SEM BACKPACK VAZIA para as blank runes: desligou só a Blank Rune desta regra, agora faz só {other}.";
                    if (_ui != null) _ui.Post(_ => BlankRemoved?.Invoke(r, msg), null); else BlankRemoved?.Invoke(r, msg);
                    return;
                }
                if (pick == null && keepRule)
                {
                    // sem lugar para guardar, regra só de blank com outra runa noutra regra: desliga só esta (a da blank);
                    // a outra regra continua sozinha
                    r.Enabled = false;
                    _next[key] = _clock.ElapsedMilliseconds + 1_000_000;
                    string msg = $"{name}  [{r.Name}]  SEM BACKPACK VAZIA para as blank runes: regra da Blank Rune desligada; a outra runa continua.";
                    if (_ui != null) _ui.Post(_ => RuleDisabled?.Invoke(r, msg), null); else RuleDisabled?.Invoke(r, msg);
                    return;
                }
                if (pick is not { } empty)
                {
                    // sem lugar para guardar: desliga a regra (senão as blank runes ficam se acumulando na mochila)
                    r.Enabled = false;
                    _next[key] = _clock.ElapsedMilliseconds + 1_000_000;
                    string msg = $"{name}  [{r.Name}]  SEM BACKPACK VAZIA para arrastar as blank runes: regra desligada. Abra uma backpack vazia e ligue a regra de novo.";
                    if (_ui != null) _ui.Post(_ => RuleDisabled?.Invoke(r, msg), null); else RuleDisabled?.Invoke(r, msg);
                    return;
                }
                _blankTarget[key] = target = empty;
                free = BackpackFinder.FreeSlot(shot, empty);
                int already = again.Count(p => BackpackFinder.Area(empty).Contains(p));
                Post($"{name}  [{r.Name}]  {(already == 0 ? "achou backpack vazia" : $"continuando a backpack com {already} blank runes")} em ({empty.X},{empty.Y}): vai guardar as blank runes nela até encher");
                if (free == null) continue;
            }
            misses = 0;
            var area = BackpackFinder.Area(target);
            var from = loose.FirstOrDefault(p => !area.Contains(p));
            if (from == default) break;

            if (_runToken.IsCancellationRequested || !Native.IsMediviaWindow(t.Hwnd)) return; // trava: nunca mexe fora do Medivia
            int insideBefore = again.Count(p => area.Contains(p));
            Native.PostDrag(t.Hwnd, from, free.Value);

            // confere: a backpack de destino tem que ganhar uma blank rune
            bool ok = false;
            for (int c = 0; c < 5 && !ok; c++)
            {
                if (!await Wait(200, 260)) return;
                using var check = Shot();
                if (check == null) return;
                ok = finder.ItemCenters(check).Count(p => area.Contains(p)) > insideBefore;
            }
            if (ok) { moved++; fails = 0; }
            else
            {
                fails++;
                Post($"{name}  [{r.Name}]  ATENÇÃO: arrastou ({from.X},{from.Y}) mas a blank rune não apareceu na backpack");
            }
        }
        if (moved > 0) Post($"{name}  [{r.Name}]  guardou {moved} blank rune{(moved == 1 ? "" : "s")} na backpack");
    }

    /// <summary>
    /// Puxar spear para a mão: se o lugar da mão estiver vazio (imagens/mao_set.png) e tiver uma ethereal spear na
    /// tela, arrasta a spear até a mão e confere que a mão encheu. Devolve true se a mão ficou com a spear.
    /// </summary>
    async Task<bool> PullSpearAsync(KeyRule r, Target t, string name, Bitmap shot)
    {
        var key = (r.Id, t.Hwnd);
        if (_pullFails.GetValueOrDefault(key) >= 3) return false;
        if (!SpearHand.HasHandImage)
        {
            PostOnce($"[{r.Name}] NÃO puxou a spear para a mão: faltou a imagem {Path.GetFileName(SpearHand.HandImagePath)} na pasta imagens");
            return false;
        }
        if (SpearHand.EmptyHand(shot) is not { } hand) return false; // mão ocupada (ou o inventário não está na tela)
        var spears = SpearHand.Spears(shot);
        if (spears.Count == 0)
        {
            PostOnce($"{name}  [{r.Name}]  a mão está vazia, mas não achei nenhuma ethereal spear na tela (deixe a mochila aberta)");
            return false;
        }
        var from = spears.OrderBy(p => p.Y).ThenBy(p => p.X).First();
        if (_runToken.IsCancellationRequested || !Native.IsMediviaWindow(t.Hwnd)) return false; // trava: nunca mexe fora do Medivia
        Native.PostDrag(t.Hwnd, from, hand);
        // mais de uma spear junta: o jogo pergunta quantas (a janela já vem com tudo marcado)
        if (WaitMoveDialog(t.Hwnd, tries: 2) is { } dialog) ClickMoveDialog(t.Hwnd, dialog, ok: true);
        for (int c = 0; c < 5; c++)
        {
            try { await Task.Delay(250, _runToken); } catch (OperationCanceledException) { return false; }
            using var check = Native.CaptureClient(t.Hwnd);
            if (check == null) return false;
            if (SpearHand.EmptyHand(check) == null)
            {
                _pullFails[key] = 0;
                Post($"{name}  [{r.Name}]  puxou a ethereal spear para a mão");
                return true;
            }
        }
        int fails = _pullFails.AddOrUpdate(key, 1, (_, n) => n + 1);
        Post(fails >= 3
            ? $"{name}  [{r.Name}]  ATENÇÃO: arrastou a spear 3 vezes e a mão continuou vazia. Parou de puxar a spear neste personagem (volta quando religar a automação)."
            : $"{name}  [{r.Name}]  ATENÇÃO: arrastou a spear de ({from.X},{from.Y}) mas a mão continuou vazia");
        return false;
    }

    /// <summary>Depois de fazer a spear: espera ela aparecer na mochila e puxa para a mão (se a mão estiver vazia).</summary>
    async Task PullNewSpearAsync(KeyRule r, Target t, string name)
    {
        for (int i = 0; i < 4; i++)
        {
            try { await Task.Delay(_rng.Next(500, 700), _runToken); } catch (OperationCanceledException) { return; }
            using var shot = Native.CaptureClient(t.Hwnd);
            if (shot == null) return;
            if (SpearHand.EmptyHand(shot) == null) return; // mão já ocupada: nada a fazer
            if (SpearHand.Spears(shot).Count == 0) continue; // a spear ainda não apareceu
            await PullSpearAsync(r, t, name, shot);
            return;
        }
    }

    /// <summary>
    /// Capacity da janela (ver <see cref="ManaReader.ReadCapacityAsync"/>). Reaproveita a leitura de até 3 s atrás
    /// (cada leitura passa pelo leitor de texto, e as runas apertam a cada fração de segundo). null = não deu para ler.
    /// </summary>
    async Task<int?> ReadCapCachedAsync(IntPtr hwnd, Bitmap shot)
    {
        long now = _clock.ElapsedMilliseconds;
        if (_capRead.TryGetValue(hwnd, out var last) && now - last.At < 3000) return last.Cap;
        var cap = await ManaReader.ReadCapacityAsync(shot);
        if (cap is { } c) _capRead[hwnd] = (c, now);
        return cap;
    }

    /// <summary>Imagem de uma blank rune no inventário, que vem com o programa.</summary>
    public static string BlankImagePath => Path.Combine(AppContext.BaseDirectory, "imagens", "blank rune inventario.png");

    /// <summary>Quantas blank runes aparecem na janela do jogo (as mochilas precisam estar abertas). null = sem a imagem.</summary>
    public static int? CountBlankRunes(Bitmap shot) => ImageFinder.Load(BlankImagePath)?.CountItems(shot);

    /// <summary>
    /// Fazer food: aperta a hotkey de tempo em tempo (para se tiver food com mais de 10 na área).
    /// </summary>
    void StartMakeFoodStep(KeyRule r, Target t, long now)
    {
        var key = (r.Id, t.Hwnd);
        string name = ShortTitle(t.Title);
        _next[key] = now + 1_000_000; // só volta quando este passo terminar
        _busy[t.Hwnd] = Task.Run(async () =>
        {
            long Now() => _clock.ElapsedMilliseconds;
            try
            {
                using var shot = Native.CaptureClient(t.Hwnd);
                if (shot == null) { _next[key] = Now() + 3000; return; } // minimizada: não dá para ler
                // food repetida na área (ex.: feita antes): junta antes de tudo
                if (r.CanStackFood && TryStackFood(r, t, shot, name))
                {
                    _next[key] = Now() + _rng.Next(1000, 1601);
                    return;
                }
                if (r.HasStackLimit)
                {
                    var (max, _, bad) = ImageFinder.BiggestStack(r.FoodImages, shot, r.FoodRect);
                    foreach (var b in bad) PostOnce($"[{r.Name}] não consegui abrir a imagem da comida: {b}");
                    bool stopped = _bigStack.GetValueOrDefault(key);
                    // para com mais de 10; só volta com menos de 10 (com 10 continua como estava)
                    if (max == ImageFinder.Stack.Over10 || (stopped && max == ImageFinder.Stack.Ten))
                    {
                        if (!stopped) Post($"{name}  [{r.Name}]  tem food com mais de 10 na área: parou de fazer food até ter menos de 10");
                        _bigStack[key] = true;
                        _next[key] = Now() + 3000;
                        return;
                    }
                    if (stopped)
                    {
                        _bigStack[key] = false;
                        Post($"{name}  [{r.Name}]  food com menos de 10 na área: voltando a fazer food");
                    }
                }
                if (r.MinCap > 0)
                {
                    // capacity baixa: não faz food (o personagem ficaria pesado demais). Sem conseguir ler, também não faz.
                    var cap = await ReadCapCachedAsync(t.Hwnd, shot);
                    bool low = _lowCap.GetValueOrDefault(key);
                    if (cap == null)
                    {
                        _next[key] = Now() + 10_000;
                        PostOnce($"{name}  [{r.Name}]  NÃO fez food: não consegui ler a capacity. A janela \"Health\" precisa estar aberta no jogo.");
                        return;
                    }
                    if (cap < r.MinCap)
                    {
                        if (!low) Post($"{name}  [{r.Name}]  capacity {cap} abaixo de {r.MinCap}: parou de fazer food até a capacity subir");
                        _lowCap[key] = true;
                        _next[key] = Now() + 10_000;
                        return;
                    }
                    if (low)
                    {
                        _lowCap[key] = false;
                        Post($"{name}  [{r.Name}]  capacity {cap} (mínimo {r.MinCap}): voltando a fazer food");
                    }
                }
                if (_runToken.IsCancellationRequested) return;
                await PressAsync(t.Hwnd, r.Key);
                int delay = RandomDelay(r);
                _next[key] = Now() + delay;
                Post($"{HotkeyWriter.Label(r.Key)} (fazer food) → {name}  [{r.Name}]  próx. em {KeyRule.Sec(delay)} s");
                if (r.CanStackFood) await StackFoodAsync(r, t, name);
            }
            catch (Exception ex)
            {
                _next[key] = Now() + 5000;
                PostOnce($"[{r.Name}] erro ao fazer food: {ex.Message}");
            }
        });
    }

    /// <summary>
    /// Título da janela "Move Stackable Item" (a que pergunta a quantidade), que vem com o programa. Visual novo
    /// do jogo (bordas verdes); nome novo de propósito, porque a imagem antiga já está na pasta de quem usa e não é trocada.
    /// </summary>
    public static string MoveDialogPath => Path.Combine(AppContext.BaseDirectory, "imagens", "move stackable item v2.png");

    // Botões da janela, a partir do canto de cima/esquerda da imagem do título (medido num print 2560x1369).
    // No visual novo o Enter/Esc não fecham mais a janela: precisa clicar.
    static readonly Point MoveOk = new(49, 120), MoveCancel = new(165, 120);

    /// <summary>Clica no OK (ou no Cancel) da janela "Move Stackable Item" achada em <paramref name="at"/>.</summary>
    static void ClickMoveDialog(IntPtr hwnd, Point at, bool ok)
    {
        var b = ok ? MoveOk : MoveCancel;
        Click(hwnd, false, at.X + b.X, at.Y + b.Y);
    }

    /// <summary>
    /// Empilhar food: se tiver dois montinhos da mesma comida na área, arrasta o menor (a food que acabou de ser
    /// feita, ou qualquer outro montinho separado) até o maior. Sem Ctrl (o jogo só vê o Ctrl do teclado de
    /// verdade): arrastando mais de 1, o jogo abre a janela "Move Stackable Item" já com a quantidade toda marcada,
    /// e o programa aperta Enter (só se enxergar essa janela). Depois confere se juntou; se não juntou, desliga o
    /// empilhar nesta janela (para não ficar arrastando sem parar). Devolve true se arrastou.
    /// </summary>
    bool TryStackFood(KeyRule r, Target t, Bitmap shot, string name)
    {
        var key = (r.Id, t.Hwnd);
        if (_stackOff.ContainsKey(key)) return false;
        var images = StackImages(r);
        var (foods, bad) = ImageFinder.ItemsByFood(images, shot, r.FoodRect);
        foreach (var b in bad) PostOnce($"[{r.Name}] não consegui abrir a imagem da comida: {b}");
        foreach (var (food, g) in foods)
        {
            if (g.Count < 2) continue;
            // ordem da mochila (a food nova entra no começo)
            var items = g.Select(p => (At: p, Digits: ImageFinder.Digits(shot, p)))
                         .OrderBy(i => i.At.Y / 8).ThenBy(i => i.At.X).ToList();
            // destino: o maior montinho que não está cheio (100 = 3 algarismos); no empate, o primeiro
            var open = items.Where(i => i.Digits < 3).ToList();
            if (open.Count < 2) continue;
            var to = open.OrderByDescending(i => i.Digits).First();
            // origem: o menor dos outros; no empate, o primeiro
            var from = open.Where(i => i.At != to.At).OrderBy(i => i.Digits).First();
            void Stop(string why)
            {
                _stackOff[key] = true;
                Post($"{name}  [{r.Name}]  ATENÇÃO: {why}. Parou de empilhar neste personagem (volta quando religar a automação).");
            }
            if (!Native.IsMediviaWindow(t.Hwnd)) return false; // trava: nunca mexe fora do Medivia
            Native.PostDrag(t.Hwnd, from.At, to.At);
            Post($"{name}  [{r.Name}]  empilhar {food}: arrastou ({from.At.X},{from.At.Y}) até ({to.At.X},{to.At.Y})");
            // mais de 1: confirma a janela de quantidade (já vem com tudo marcado). Mesmo achando que era 1, olha
            // se ela abriu (o número pode não ter sido lido) para não deixar a janela esperando.
            var dialog = WaitMoveDialog(t.Hwnd, tries: from.Digits > 0 ? 4 : 2);
            if (from.Digits > 0 && dialog == null) { Stop($"arrastou {food} mas a janela \"Move Stackable Item\" não apareceu"); return true; }
            if (dialog is { } at)
            {
                ClickMoveDialog(t.Hwnd, at, ok: true);
                Thread.Sleep(400);
                if (WaitMoveDialog(t.Hwnd, tries: 1) is { } still)
                {
                    ClickMoveDialog(t.Hwnd, still, ok: false); // não deixa a janela aberta
                    Stop("a janela \"Move Stackable Item\" não fechou com o OK");
                    return true;
                }
            }
            // confere: a quantidade de montinhos dessa comida tem que ter diminuído
            Thread.Sleep(600);
            using var after = Native.CaptureClient(t.Hwnd);
            if (after != null)
            {
                var (now, _) = ImageFinder.ItemsByFood(images, after, r.FoodRect);
                int left = now.TryGetValue(food, out var n) ? n.Count : 0;
                if (left >= g.Count) Stop($"arrastou mas a {food} não juntou no montinho");
            }
            return true; // um por vez; o resto fica para a próxima
        }
        return false;
    }

    /// <summary>
    /// Vigia da janela "Move Stackable Item": se um clique direito chegou junto com o arrastar, ela pode ficar aberta
    /// esperando. A cada segundo olha se ela está na tela; se continuar lá por mais de 1,5 s, clica no OK.
    /// Devolve true enquanto ela estiver aberta (aí nada mais é enviado para esta janela, para não piorar).
    /// </summary>
    bool StuckMoveDialog(Target t, long now)
    {
        if (now < _dialogCheckAt.GetValueOrDefault(t.Hwnd)) return _dialogSince.ContainsKey(t.Hwnd);
        _dialogCheckAt[t.Hwnd] = now + DialogCheckMs;
        if (ImageFinder.Load(MoveDialogPath) is not { } f) return false;
        using var shot = Native.CaptureClient(t.Hwnd);
        if (shot == null || f.Find(shot) is not { } at) { _dialogSince.Remove(t.Hwnd); return false; }
        if (!_dialogSince.TryGetValue(t.Hwnd, out long since)) { _dialogSince[t.Hwnd] = now; return true; }
        if (now - since < DialogStuckMs) return true;
        ClickMoveDialog(t.Hwnd, at, ok: true);
        _dialogSince.Remove(t.Hwnd);
        _dialogCheckAt[t.Hwnd] = now + 500; // confere logo se fechou
        Post($"{ShortTitle(t.Title)}  a janela \"Move Stackable Item\" ficou aberta: clicou no OK");
        return true;
    }

    /// <summary>Espera a janela "Move Stackable Item" aparecer (tira foto algumas vezes). Devolve onde viu o título, ou null.</summary>
    static Point? WaitMoveDialog(IntPtr hwnd, int tries = 4)
    {
        var f = ImageFinder.Load(MoveDialogPath);
        if (f == null) return null;
        for (int i = 0; i < tries; i++)
        {
            Thread.Sleep(250);
            using var shot = Native.CaptureClient(hwnd);
            if (shot != null && f.Find(shot) is { } at) return at;
        }
        return null;
    }

    /// <summary>Toque rápido numa tecla (mesma trava das outras: só no Medivia).</summary>
    static void PressKey(IntPtr hwnd, Keys k)
    {
        if (!Native.IsMediviaWindow(hwnd)) return;
        Native.PostKeyDown(hwnd, k);
        Thread.Sleep(Random.Shared.Next(30, 71));
        Native.PostKeyUp(hwnd, k);
    }

    /// <summary>
    /// Imagens para empilhar: as da regra e, na mesma pasta, as outras quantidades da mesma comida (se a lista tem
    /// "meat_dez", usa também "meat", "meat_dois"...). Sem a imagem da food sozinha não dá para achar a que arrastar.
    /// </summary>
    static List<string> StackImages(KeyRule r)
    {
        var all = new List<string>(r.FoodImages);
        try
        {
            foreach (var g in r.FoodImages.GroupBy(p => (Dir: Path.GetDirectoryName(p) ?? "", Food: ImageFinder.FoodName(p))))
            {
                if (!Directory.Exists(g.Key.Dir)) continue;
                foreach (var f in Directory.EnumerateFiles(g.Key.Dir, "*.png"))
                    if (ImageFinder.FoodName(f).Equals(g.Key.Food, StringComparison.OrdinalIgnoreCase) &&
                        !all.Contains(f, StringComparer.OrdinalIgnoreCase))
                        all.Add(f);
            }
        }
        catch { } // pasta sem acesso: fica só com as da regra
        return all;
    }

    /// <summary>Depois de fazer food: espera a food nova aparecer e empilha.</summary>
    async Task StackFoodAsync(KeyRule r, Target t, string name)
    {
        try { await Task.Delay(_rng.Next(800, 1201), _runToken); } catch (OperationCanceledException) { return; }
        if (_runToken.IsCancellationRequested) return;
        using var shot = Native.CaptureClient(t.Hwnd);
        if (shot != null) TryStackFood(r, t, shot, name);
    }

    /// <summary>Caminho da imagem "You are full." que vem com o programa.</summary>
    public static string FullImagePath => Path.Combine(AppContext.BaseDirectory, "imagens", "you are full.png");

    /// <summary>
    /// Comida: se "You are full." estiver na tela, ou a comida não estiver na área, para e volta num tempo sorteado.
    /// Senão clica com o botão direito em cima da comida. Devolve true se clicou.
    /// </summary>
    bool FoodStep(KeyRule r, Target t, Bitmap shot, long now)
    {
        var key = (r.Id, t.Hwnd);
        string name = ShortTitle(t.Title);
        int Pause() => _rng.Next(Math.Max(0, Math.Min(r.FoodPauseMinMs, r.FoodPauseMaxMs)), Math.Max(r.FoodPauseMinMs, r.FoodPauseMaxMs) + 1);
        if (ImageFinder.Load(FullImagePath)?.Find(shot) is not null)
        {
            int p = Pause();
            _next[key] = now + p;
            Post($"\"You are full.\" na tela → {name}  [{r.Name}]  parou de comer, volta em {KeyRule.Sec(p)} s");
            return false;
        }
        var (hit, c, bad) = ImageFinder.FindAnyItem(r.FoodImages, shot, r.FoodRect);
        foreach (var b in bad) PostOnce($"[{r.Name}] não consegui abrir a imagem da comida: {b}");
        if (hit == null)
        {
            int p = Pause();
            _next[key] = now + p;
            if (_noFoodWarned.Add(key)) Post($"{name}  [{r.Name}]  nenhuma comida na área, volta a procurar em {KeyRule.Sec(p)} s");
            return false;
        }
        _noFoodWarned.Remove(key);
        Click(t.Hwnd, true, c);
        _busy[t.Hwnd] = Task.Delay(150);
        int delay = RandomDelay(r);
        _next[key] = now + delay;
        Post($"comer \"{Path.GetFileNameWithoutExtension(hit)}\" (clique dir. em {c.X},{c.Y}) → {name}  [{r.Name}]  próx. em {KeyRule.Sec(delay)} s");
        return true;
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
        // SendMessage (e não PostMessage): senão o jogo recebe também a letra solta ("k") como texto digitado
        await Task.Run(() => Native.SendKeyDown(hwnd, modifier));
        await Task.Delay(Random.Shared.Next(30, 61));
        await Task.Run(() => Native.SendKeyDown(hwnd, key));
        await Task.Delay(Random.Shared.Next(30, 91));
        await Task.Run(() => Native.SendKeyUp(hwnd, key));
        await Task.Delay(Random.Shared.Next(30, 61));
        await Task.Run(() => Native.SendKeyUp(hwnd, modifier));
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
