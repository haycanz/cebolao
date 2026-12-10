namespace MediviaHelper;

/// <summary>Uma runa que o Cebolão sabe fazer: nome, palavras mágicas e a imagem (vem dentro do exe).</summary>
/// <param name="Mana">mana gasta para fazer 1 runa (0 = não sei: a pessoa precisa preencher).</param>
public record RuneInfo(string Id, string Name, string Words, int Mana, string ImageFile)
{
    Image? _image;

    /// <summary>Imagem da runa (runas/&lt;arquivo&gt; embutido no exe), ou null se não achar.</summary>
    public Image? Image
    {
        get
        {
            if (_image != null) return _image;
            using var s = typeof(RuneInfo).Assembly.GetManifestResourceStream("runas/" + ImageFile);
            if (s == null) return null;
            using var tmp = System.Drawing.Image.FromStream(s);
            return _image = new Bitmap(tmp); // cópia: a imagem não pode depender do stream fechado
        }
    }
}

public static class Runes
{
    public static readonly IReadOnlyList<RuneInfo> All = new[]
    {
        new RuneInfo("uh", "UH", "encuro vita", 80, "uh.png"),
        new RuneInfo("sd", "SD", "encurso vita virtus", 180, "sd.png"),
        new RuneInfo("gfb", "GFB", "encurso magni ignis", 110, "gfb.png"),
        new RuneInfo("explosive", "Explosive", "encurso min ignis", 1050, "explosive.png"),
        new RuneInfo("explosion", "Explosion", "encreo mas amplio", 145, "explosion.png"),
        new RuneInfo("mw", "Magic Wall", "encreo mer tera", 250, "mw.png"),
        new RuneInfo("destroyfield", "Destroy Field", "enthar mer", 60, "destroy field.png"),
    };

    public static RuneInfo? Find(string id) => All.FirstOrDefault(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
}
