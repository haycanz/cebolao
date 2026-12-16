using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace MediviaHelper;

/// <summary>
/// "Twitch Drops": quem abre e confere a live é a extensão do Chrome (só ela consegue ver as abas e abrir uma live
/// sem tirar o foco de nada). O Cebolão só responde para a extensão, aqui no próprio computador
/// (http://127.0.0.1:47615/twitch-drops), se a caixinha está marcada, e mostra no log o que ela conta.
/// </summary>
internal sealed class TwitchDrops : IDisposable
{
    public const int Port = 47615;
    readonly TcpListener _listener = new(IPAddress.Loopback, Port);
    readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    readonly CancellationTokenSource _stop = new();
    volatile bool _enabled;
    long _lastSeenTicks;

    /// <summary>Mensagem que a extensão mandou (chamado na thread da interface).</summary>
    public event Action<string>? Message;
    /// <summary>A extensão falou com o Cebolão (chamado na thread da interface).</summary>
    public event Action? Seen;

    public bool Listening { get; private set; }
    public bool Enabled { get => _enabled; set => _enabled = value; }
    /// <summary>Última vez que a extensão perguntou (DateTime.MinValue = nunca, desde que o Cebolão abriu).</summary>
    public DateTime LastSeen => new(Interlocked.Read(ref _lastSeenTicks));

    public TwitchDrops()
    {
        UpdateSavedExtension();
        try { _listener.Start(); Listening = true; _ = AcceptLoop(); }
        catch { Listening = false; } // porta ocupada (outro Cebolão aberto?)
    }

    async Task AcceptLoop()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient c;
            try { c = await _listener.AcceptTcpClientAsync(_stop.Token); }
            catch { return; }
            _ = Task.Run(() => Handle(c));
        }
    }

    async Task Handle(TcpClient c)
    {
        using (c)
        {
            try
            {
                c.ReceiveTimeout = c.SendTimeout = 3000;
                var s = c.GetStream();
                var buf = new byte[8192];
                int n = 0;
                using var timeout = new CancellationTokenSource(3000);
                // lê só o cabeçalho do pedido (até a linha em branco)
                while (n < buf.Length)
                {
                    int r = await s.ReadAsync(buf.AsMemory(n), timeout.Token);
                    if (r <= 0) break;
                    n += r;
                    if (Encoding.ASCII.GetString(buf, 0, n).Contains("\r\n\r\n")) break;
                }
                var head = Encoding.UTF8.GetString(buf, 0, n);
                var first = head.Split("\r\n")[0].Split(' ');
                string path = first.Length > 1 ? first[1] : "/";
                int status = 200;
                string body;
                if (path.StartsWith("/twitch-drops"))
                {
                    Interlocked.Exchange(ref _lastSeenTicks, DateTime.Now.Ticks);
                    Post(() => Seen?.Invoke());
                    int q = path.IndexOf("?log=", StringComparison.Ordinal);
                    if (q >= 0)
                    {
                        var msg = Uri.UnescapeDataString(path[(q + 5)..].Replace('+', ' '));
                        if (msg.Length > 300) msg = msg[..300];
                        Post(() => Message?.Invoke(msg));
                    }
                    body = $"{{\"enabled\":{(_enabled ? "true" : "false")},\"version\":\"{ExtensionVersion}\"}}";
                }
                else { status = 404; body = "{}"; }
                var bytes = Encoding.UTF8.GetBytes(body);
                var resp = $"HTTP/1.1 {status} {(status == 200 ? "OK" : "Not Found")}\r\n" +
                           "Content-Type: application/json\r\nAccess-Control-Allow-Origin: *\r\nCache-Control: no-store\r\n" +
                           $"Content-Length: {bytes.Length}\r\nConnection: close\r\n\r\n";
                await s.WriteAsync(Encoding.ASCII.GetBytes(resp));
                await s.WriteAsync(bytes);
            }
            catch { }
        }
    }

    void Post(Action a)
    {
        if (_ui != null) _ui.Post(_ => a(), null); else a();
    }

    public void Dispose()
    {
        _stop.Cancel();
        try { _listener.Stop(); } catch { }
    }

    // ---------------------------------------------------------------- Chrome
    public static bool ChromeRunning() => Process.GetProcessesByName("chrome").Length > 0;

    /// <summary>Abre o Chrome minimizado (a extensão abre a live sozinha quando ele carregar).</summary>
    public static bool StartChrome()
    {
        try
        {
            Process.Start(new ProcessStartInfo("chrome") { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Minimized });
            return true;
        }
        catch { return false; }
    }

    // ---------------------------------------------------------------- extensão embutida no exe
    public static string ExtensionFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Cebolao Twitch Drops");

    /// <summary>Copia os arquivos da extensão (que vêm dentro do exe) para a pasta <see cref="ExtensionFolder"/>.</summary>
    public static string SaveExtension()
    {
        var dir = ExtensionFolder;
        Directory.CreateDirectory(dir);
        var asm = typeof(TwitchDrops).Assembly;
        foreach (var name in asm.GetManifestResourceNames().Where(n => n.StartsWith("extensao/")))
        {
            using var src = asm.GetManifestResourceStream(name)!;
            using var f = File.Create(Path.Combine(dir, name["extensao/".Length..]));
            src.CopyTo(f);
        }
        return dir;
    }

    /// <summary>Versão da extensão que vem dentro do exe (do manifest.json).</summary>
    public static readonly string ExtensionVersion = ReadVersion();

    static string ReadVersion()
    {
        try
        {
            using var src = typeof(TwitchDrops).Assembly.GetManifestResourceStream("extensao/manifest.json")!;
            using var doc = System.Text.Json.JsonDocument.Parse(src);
            return doc.RootElement.GetProperty("version").GetString() ?? "";
        }
        catch { return ""; }
    }

    /// <summary>Se a extensão já foi instalada (a pasta existe) e é de outra versão, salva a nova por cima.
    /// A extensão vê a versão nova na resposta do Cebolão e se recarrega sozinha.</summary>
    public static void UpdateSavedExtension()
    {
        try
        {
            var manifest = Path.Combine(ExtensionFolder, "manifest.json");
            if (!File.Exists(manifest)) return;
            using (var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(manifest)))
                if (doc.RootElement.TryGetProperty("version", out var v) && v.GetString() == ExtensionVersion) return;
            SaveExtension();
        }
        catch { }
    }

    /// <summary>Abre a página de extensões do Chrome (chrome:// não abre pelo Windows, só passando para o chrome.exe).</summary>
    public static void OpenExtensionsPage()
    {
        try { Process.Start(new ProcessStartInfo("chrome", "chrome://extensions") { UseShellExecute = true }); } catch { }
    }
}
