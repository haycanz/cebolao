namespace MediviaHelper;

/// <summary>Uma runa (ou munição) que o Cebolão sabe fazer: nome, palavras mágicas e a imagem (vem dentro do exe).</summary>
/// <param name="Mana">mana gasta para fazer 1 runa (0 = não sei: a pessoa precisa preencher).</param>
/// <param name="Folder">pasta da imagem dentro do exe ("runas" ou "municoes").</param>
public record RuneInfo(string Id, string Name, string Words, int Mana, string ImageFile, string Folder = "runas")
{
    Image? _image;

    /// <summary>Imagem da runa (&lt;pasta&gt;/&lt;arquivo&gt; embutido no exe), ou null se não achar. GIF animada continua animada.</summary>
    public Image? Image => _image ??= Embedded.Image(Folder + "/" + ImageFile);
}

/// <summary>Imagens que vêm dentro do exe.</summary>
internal static class Embedded
{
    /// <summary>Carrega a imagem; o stream fica aberto junto com ela (a GIF animada precisa dele para trocar de quadro).</summary>
    public static Image? Image(string name)
    {
        using var s = typeof(Embedded).Assembly.GetManifestResourceStream(name);
        if (s == null) return null;
        var ms = new MemoryStream();
        s.CopyTo(ms);
        ms.Position = 0;
        return System.Drawing.Image.FromStream(ms);
    }
}

public static class Runes
{
    public static readonly IReadOnlyList<RuneInfo> All = new[]
    {
        new RuneInfo("uh", "UH", "encuro vita", 80, "uh.png"),
        new RuneInfo("sd", "SD", "encurso vita virtus", 180, "sd.png"),
        new RuneInfo("gfb", "GFB", "encurso magni ignis", 110, "gfb.png"),
        new RuneInfo("hmm", "HMM", "encurso magni", 50, "hmm.png"),
        new RuneInfo("explosive", "Explosive", "encurso min ignis", 1050, "explosive.png"),
        new RuneInfo("explosion", "Explosion", "encreo mas amplio", 145, "explosion.png"),
        new RuneInfo("mw", "Magic Wall", "encreo mer tera", 250, "mw.png"),
        new RuneInfo("destroyfield", "Destroy Field", "enthar mer", 60, "destroy field.png"),
        new RuneInfo("blank", "Blank Rune", "encreo min", 20, "blank_rune.gif"),
    };

    /// <summary>Id da ethereal spear: dá para fazer só uma a cada 30 minutos.</summary>
    public const string SpearId = "ethereal_spear";

    /// <summary>Munições (tipo "Fazer munição").</summary>
    public static readonly IReadOnlyList<RuneInfo> Ammo = new[]
    {
        new RuneInfo("bolt", "Bolt", "increo amu mortem", 70, "bolt.gif", "municoes"),
        new RuneInfo("hunting_bolt", "Hunting Bolt", "increo amu amplio mortem", 110, "hunting_bolt.gif", "municoes"),
        new RuneInfo("piercing_bolt", "Piercing Bolt", "increo amu penetro mortem", 160, "piercing_bolt.gif", "municoes"),
        new RuneInfo("power_bolt", "Power Bolt", "increo amu virtus", 800, "power_bolt.gif", "municoes"),
        new RuneInfo("venomshot_bolt", "Venomshot Bolt", "increo amu mas mortem", 600, "heavy_bolt.gif", "municoes"),
        new RuneInfo("arrow", "Arrow", "increo amu", 40, "arrow.gif", "municoes"),
        new RuneInfo("hunting_arrow", "Hunting Arrow", "increo amu amplio", 80, "hunting_arrow.gif", "municoes"),
        new RuneInfo("piercing_arrow", "Piercing Arrow", "increo amu penetro", 125, "piercing_arrow.gif", "municoes"),
        new RuneInfo("burst_arrow", "Burst Arrow", "increo amu ignis", 525, "burst_arrow.gif", "municoes"),
        new RuneInfo("poison_arrow", "Poison Arrow", "increo amu vex", 70, "poison_arrow.gif", "municoes"),
        new RuneInfo("heavy_arrow", "Heavy Arrow", "increo amu mas", 600, "heavy_arrow.gif", "municoes"),
        new RuneInfo(SpearId, "Ethereal Spear", "increo telum", 35, "ethereal_spear.gif", "municoes"),
    };

    /// <summary>A lista de um tipo de regra: munições para "Fazer munição", runas para o resto.</summary>
    public static IReadOnlyList<RuneInfo> ListFor(RuleKind kind) => kind == RuleKind.Ammo ? Ammo : All;

    /// <summary>Procura nas runas e nas munições (os ids não se repetem).</summary>
    public static RuneInfo? Find(string id) =>
        All.Concat(Ammo).FirstOrDefault(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
}
