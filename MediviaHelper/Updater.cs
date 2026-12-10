using System.Diagnostics;
using System.Text.Json;

namespace MediviaHelper;

/// <summary>
/// Atualiza o programa pela página de Releases do GitHub: vê qual é a versão mais nova, baixa o cebolao.exe dela
/// e troca o exe que está rodando (o Windows deixa renomear um exe aberto; o antigo vira "cebolao.old.exe" e é
/// apagado na próxima vez que o programa abrir).
/// </summary>
internal static class Updater
{
    const string LatestApi = "https://api.github.com/repos/haycanz/cebolao/releases/latest";
    const string AssetName = "cebolao.exe";

    public record Release(Version Version, string Tag, string Notes, string DownloadUrl, long Size);

    /// <summary>Versão deste exe (a do projeto, ex.: 1.3.0).</summary>
    public static Version Current => Normalize(typeof(Updater).Assembly.GetName().Version ?? new Version(0, 0, 0));

    public static string Text(Version v) => $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";

    static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    static HttpClient NewClient(TimeSpan timeout)
    {
        var http = new HttpClient { Timeout = timeout };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("cebolao-updater");
        return http;
    }

    /// <summary>A versão mais nova publicada no GitHub (com o cebolao.exe para baixar), ou null se não houver.</summary>
    public static async Task<Release?> GetLatestAsync()
    {
        using var http = NewClient(TimeSpan.FromSeconds(20));
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        using var doc = JsonDocument.Parse(await http.GetStringAsync(LatestApi));
        var root = doc.RootElement;
        string tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var ver)) return null;
        string notes = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
        foreach (var a in root.GetProperty("assets").EnumerateArray())
        {
            if (!string.Equals(a.GetProperty("name").GetString(), AssetName, StringComparison.OrdinalIgnoreCase)) continue;
            return new Release(Normalize(ver), tag, notes, a.GetProperty("browser_download_url").GetString() ?? "", a.GetProperty("size").GetInt64());
        }
        return null;
    }

    /// <summary>Baixa o exe da versão nova para <paramref name="dest"/>, avisando o progresso (0–100).</summary>
    public static async Task DownloadAsync(Release r, string dest, IProgress<int> progress)
    {
        using var http = NewClient(TimeSpan.FromMinutes(10));
        using var resp = await http.GetAsync(r.DownloadUrl, HttpCompletionOption.ResponseHeadersRead);
        resp.EnsureSuccessStatusCode();
        long total = resp.Content.Headers.ContentLength ?? r.Size;
        await using (var src = await resp.Content.ReadAsStreamAsync())
        await using (var file = File.Create(dest))
        {
            var buf = new byte[81920];
            long done = 0;
            int n, last = -1;
            while ((n = await src.ReadAsync(buf)) > 0)
            {
                await file.WriteAsync(buf.AsMemory(0, n));
                done += n;
                int pct = total > 0 ? (int)(done * 100 / total) : 0;
                if (pct != last) progress.Report(last = pct);
            }
        }
        // confere: tamanho certo e é um programa do Windows (começa com "MZ")
        var info = new FileInfo(dest);
        if (r.Size > 0 && info.Length != r.Size) throw new IOException("o download veio incompleto");
        using var fs = File.OpenRead(dest);
        if (fs.ReadByte() != 'M' || fs.ReadByte() != 'Z') throw new IOException("o arquivo baixado não é um programa");
    }

    static string ExePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, AssetName);
    static string OldPath => Path.Combine(Path.GetDirectoryName(ExePath)!, Path.GetFileNameWithoutExtension(ExePath) + ".old.exe");
    public static string NewPath => Path.Combine(Path.GetDirectoryName(ExePath)!, Path.GetFileNameWithoutExtension(ExePath) + ".new.exe");

    /// <summary>Troca o exe que está rodando pelo baixado (o atual vira .old.exe).</summary>
    public static void Install(string newFile)
    {
        var exe = ExePath;
        if (File.Exists(OldPath)) File.Delete(OldPath);
        File.Move(exe, OldPath);
        try { File.Move(newFile, exe); }
        catch { File.Move(OldPath, exe); throw; } // deu errado: volta o exe de antes
    }

    /// <summary>Abre o exe (já atualizado) de novo, na mesma pasta.</summary>
    /// <remarks>O novo espera este processo terminar de fechar (a tecla global e o config ficam livres).</remarks>
    public static void Restart()
    {
        var psi = new ProcessStartInfo(ExePath) { WorkingDirectory = Path.GetDirectoryName(ExePath)!, UseShellExecute = false };
        psi.ArgumentList.Add("--wait-pid");
        psi.ArgumentList.Add(Environment.ProcessId.ToString());
        Process.Start(psi);
    }

    /// <summary>Aberto pela atualização: espera o programa antigo fechar antes de começar.</summary>
    public static void WaitForOldProcess(string[] args)
    {
        int i = Array.IndexOf(args, "--wait-pid");
        if (i < 0 || i + 1 >= args.Length || !int.TryParse(args[i + 1], out int pid)) return;
        try { using var p = Process.GetProcessById(pid); p.WaitForExit(20_000); } catch { } // já fechou
    }

    /// <summary>Apaga o exe antigo e downloads que sobraram de uma atualização anterior.</summary>
    public static void CleanupOld() => Task.Run(async () =>
    {
        // logo depois de atualizar, o exe antigo ainda pode estar fechando: tenta algumas vezes
        for (int i = 0; i < 10; i++)
        {
            bool left = false;
            foreach (var p in new[] { OldPath, NewPath })
                try { if (File.Exists(p)) File.Delete(p); } catch { left = true; }
            if (!left) return;
            await Task.Delay(1000);
        }
    });
}
