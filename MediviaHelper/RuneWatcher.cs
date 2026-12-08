using System.Collections.Concurrent;

namespace MediviaHelper;

/// <summary>
/// Procura, em segundo plano, o texto "You need a magic item to cast this spell." (imagem
/// imagens/youneedamagicitem.png) na janela de cada personagem. O jogo mostra esse texto quando o char
/// tenta fazer runa sem blank rune. Só lê a imagem da janela (PrintWindow); nada é enviado ao jogo.
/// </summary>
internal sealed class RuneWatcher : IDisposable
{
    /// <summary>Por quanto tempo o aviso continua depois da última vez que o texto apareceu (ele some do jogo em segundos).</summary>
    public const int HoldMs = 15_000;
    const int IntervalMs = 1000;

    public static string ImagePath => Path.Combine(AppContext.BaseDirectory, "imagens", "youneedamagicitem.png");

    readonly CancellationTokenSource _cts = new();
    readonly ConcurrentDictionary<IntPtr, long> _lastSeen = new();
    volatile IntPtr[] _targets = Array.Empty<IntPtr>();
    volatile bool _enabled = true;
    readonly SynchronizationContext? _ui = SynchronizationContext.Current;

    // contagem de avisos por janela: cada verificação (1 por segundo) que vê o texto conta 1 aviso (o texto fica na tela enquanto o
    // char tenta fazer runa); zera depois de ResetAfterMs sem aviso; depois de disparar, espera CooldownMs
    public const int LimitWarnings = 2, CountEveryMs = 900, ResetAfterMs = 5 * 60_000, CooldownMs = 60_000;
    readonly Dictionary<IntPtr, (int Count, long LastCounted, long CooldownUntil)> _count = new();

    /// <summary>Chamado (na thread da interface) quando um personagem começa a mostrar o texto.</summary>
    public event Action<IntPtr>? Started;
    /// <summary>Chamado (na thread da interface) a cada aviso contado: (janela, número do aviso).</summary>
    public event Action<IntPtr, int>? Counted;
    /// <summary>Chamado (na thread da interface) quando a janela passou de <see cref="LimitWarnings"/>-1 avisos.</summary>
    public event Action<IntPtr>? LimitReached;

    public RuneWatcher() => Task.Run(() => Loop(_cts.Token));

    /// <summary>Janelas do jogo a vigiar (as que têm janelas recortadas abertas).</summary>
    public void SetTargets(IEnumerable<IntPtr> hwnds) => _targets = hwnds.ToArray();

    public bool Enabled { get => _enabled; set { _enabled = value; if (!value) _lastSeen.Clear(); } }

    /// <summary>O texto apareceu nesta janela há pouco tempo?</summary>
    public bool Active(IntPtr hwnd) =>
        _enabled && _lastSeen.TryGetValue(hwnd, out var at) && Environment.TickCount64 - at < HoldMs;

    async Task Loop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (_enabled && ImageFinder.Load(ImagePath) is { } finder)
                {
                    foreach (var h in _targets)
                    {
                        if (ct.IsCancellationRequested) break;
                        if (!Native.IsMediviaWindow(h)) continue;
                        using var shot = Native.CaptureClient(h); // minimizada: null (não dá para ver)
                        if (shot == null) continue;
                        if (finder.Find(shot) == null) continue;
                        bool wasActive = Active(h);
                        long now = Environment.TickCount64;
                        _lastSeen[h] = now;
                        if (!wasActive) Post(() => Started?.Invoke(h));
                        CountWarning(h, now);
                    }
                }
            }
            catch { /* janela fechou no meio do print etc.: tenta de novo no próximo ciclo */ }
            try { await Task.Delay(IntervalMs, ct); } catch (OperationCanceledException) { }
        }
    }

    void CountWarning(IntPtr h, long now)
    {
        var c = _count.GetValueOrDefault(h);
        if (now < c.CooldownUntil) return; // acabou de disparar: dá tempo do comando fazer efeito
        if (c.Count > 0 && now - c.LastCounted >= ResetAfterMs) c.Count = 0; // faz tempo: começa de novo
        if (c.Count > 0 && now - c.LastCounted < CountEveryMs) return;   // ainda é o mesmo aviso
        c.Count++;
        c.LastCounted = now;
        int n = c.Count;
        if (n >= LimitWarnings)
        {
            c = (0, now, now + CooldownMs);
            Post(() => { Counted?.Invoke(h, n); LimitReached?.Invoke(h); });
        }
        else Post(() => Counted?.Invoke(h, n));
        _count[h] = c;
    }

    void Post(Action a)
    {
        if (_ui != null) _ui.Post(_ => a(), null);
        else a();
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }
}
