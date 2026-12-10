namespace MediviaHelper;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        Updater.WaitForOldProcess(args);
        ApplicationConfiguration.Initialize();
        BuiltInImages.Extract();
        Updater.CleanupOld();
        Theme.Apply(AppConfig.Load().ThemeKind);
        Application.Run(new MainForm());
    }
}

/// <summary>Ícone do programa (app.ico embutido), usado nas janelas.</summary>
internal static class AppIcon
{
    public static Icon? Value { get; } = Load();

    static Icon? Load()
    {
        using var s = typeof(AppIcon).Assembly.GetManifestResourceStream("app.ico");
        return s == null ? null : new Icon(s);
    }
}

/// <summary>Imagens de bloqueio que vêm dentro do exe ("You are full.", comidas...).</summary>
internal static class BuiltInImages
{
    /// <summary>Copia as imagens embutidas para a pasta "imagens" ao lado do exe (só as que ainda não existem).</summary>
    public static void Extract()
    {
        try
        {
            var asm = typeof(BuiltInImages).Assembly;
            var dir = Path.Combine(AppContext.BaseDirectory, "imagens");
            foreach (var name in asm.GetManifestResourceNames().Where(n => n.StartsWith("imagens/")))
            {
                var dest = Path.Combine(dir, name["imagens/".Length..]);
                if (File.Exists(dest)) continue; // não sobrescreve (o usuário pode ter trocado)
                Directory.CreateDirectory(dir);
                using var src = asm.GetManifestResourceStream(name)!;
                using var f = File.Create(dest);
                src.CopyTo(f);
            }
        }
        catch { } // pasta sem permissão de escrita: segue sem as imagens
    }
}
