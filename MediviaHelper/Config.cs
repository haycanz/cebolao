using System.Text.Json;

namespace MediviaHelper;

/// <summary>Uma região recortada da janela do jogo (coordenadas da área cliente, em pixels).</summary>
public class RegionDef
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Região";
    public int X { get; set; }
    public int Y { get; set; }
    public int W { get; set; } = 100;
    public int H { get; set; } = 100;
    public bool Enabled { get; set; } = true;
    /// <summary>Opacidade da janela deste recorte, em % (100 = opaca). Vale para todos os personagens.</summary>
    public int Opacity { get; set; } = 100;

    [System.Text.Json.Serialization.JsonIgnore]
    public Rectangle Rect
    {
        get => new(X, Y, W, H);
        set { X = value.X; Y = value.Y; W = value.Width; H = value.Height; }
    }

    public RegionDef Clone() => (RegionDef)MemberwiseClone();
    public override string ToString() => $"{(Enabled ? "" : "(off) ")}{Name}  [{W}x{H}]";
}

/// <summary>Posição/tamanho salvos de uma réplica (janela + região).</summary>
public class ReplicaLayout
{
    public string WindowTitle { get; set; } = "";
    public string RegionId { get; set; } = "";
    public int X { get; set; }
    public int Y { get; set; }
    public int W { get; set; }
    public int H { get; set; }
}

/// <summary>Quando uma regra de tecla dispara.</summary>
public enum TriggerKind
{
    /// <summary>Sempre: aperta a tecla a cada intervalo sorteado.</summary>
    Always,
    /// <summary>Aperta quando a cor do pixel SUMIR (o pixel não bate mais com a cor escolhida).</summary>
    ColorMissing,
    /// <summary>Aperta quando a cor do pixel APARECER (o pixel bate com a cor escolhida).</summary>
    ColorPresent,
}

/// <summary>Tipo da regra: cada tipo mostra só as opções dele na janela de teclas.</summary>
public enum RuleKind
{
    /// <summary>Todas as opções (regras de versões antigas ficam assim).</summary>
    Advanced,
    /// <summary>Aperta uma tecla de tempo em tempo.</summary>
    Timed,
    /// <summary>Quando a cor de um pixel aparece/some, aperta uma tecla ou clica no pixel.</summary>
    Pixel,
    /// <summary>Faz runas: confere o texto da hotkey no Ctrl+K e aperta a hotkey de tempo em tempo.</summary>
    Rune,
    /// <summary>Come: clica com o botão direito na comida até aparecer "You are full." ou a comida sumir.</summary>
    Food,
    /// <summary>Faz food: aperta a hotkey de fazer comida de tempo em tempo.</summary>
    MakeFood,
    /// <summary>Faz munição: igual às runas (confere a hotkey no Ctrl+K e faz enquanto tiver mana), com a lista de munições.</summary>
    Ammo,
}

/// <summary>O que a regra faz quando dispara.</summary>
public enum ActionKind
{
    Key,
    RightClick,
    LeftClick,
}

/// <summary>
/// Uma tecla automática: qual tecla, para qual personagem, em que condição e com qual intervalo
/// (sorteado entre mínimo e máximo a cada vez que a tecla é apertada).
/// </summary>
public class KeyRule
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Nova tecla";
    public bool Enabled { get; set; } = true;
    /// <summary>Tipo da regra. Configs antigas não têm: ficam como "Avançada" (todas as opções, como antes).</summary>
    public RuleKind Kind { get; set; } = RuleKind.Advanced;
    /// <summary>Tipo Runa: qual runa (Id de <see cref="Runes"/>). A hotkey é <see cref="Key"/>.</summary>
    public string RuneId { get; set; } = "uh";
    /// <summary>Tipo Runa: mana gasta por runa. 0 = usa o valor padrão da runa.</summary>
    public int RuneMana { get; set; }
    /// <summary>Tipo Munição: com a ethereal spear, faz só uma a cada 30 minutos.</summary>
    public bool SpearEvery30Min { get; set; }

    /// <summary>Regra de runa ou de munição (as duas funcionam do mesmo jeito).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsSpell => Kind is RuleKind.Rune or RuleKind.Ammo;

    /// <summary>Munição ethereal spear com "uma a cada 30 minutos" marcado.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool UsesSpearTimer => Kind == RuleKind.Ammo && SpearEvery30Min && RuneId == Runes.SpearId;

    /// <summary>Tempo entre uma ethereal spear e a próxima, com "uma a cada 30 minutos" marcado.</summary>
    public const int SpearTimerMs = 30 * 60_000;

    /// <summary>"runa" ou "munição", para as mensagens.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string SpellNoun => Kind == RuleKind.Ammo ? "munição" : "runa";

    /// <summary>Mana gasta por runa (a escolhida na regra ou a padrão da runa).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int RuneCost => RuneMana > 0 ? RuneMana : Runes.Find(RuneId)?.Mana ?? 0;
    /// <summary>Tipo Comida: imagens da comida (qualquer uma serve).</summary>
    public List<string> FoodImages { get; set; } = new();
    /// <summary>Tipo Comida: área onde procurar a comida (ex.: a mochila).</summary>
    public int FoodX { get; set; }
    public int FoodY { get; set; }
    public int FoodW { get; set; } = 200;
    public int FoodH { get; set; } = 150;
    /// <summary>Tipo Comida: depois de "You are full." (ou sem comida), volta a tentar num tempo sorteado entre estes.</summary>
    public int FoodPauseMinMs { get; set; } = 120_000;
    public int FoodPauseMaxMs { get; set; } = 240_000;

    /// <summary>Tipo Fazer food: para se algum montinho das imagens de comida, na área da comida, passar de 10.
    /// Só vale com imagens e área escolhidas.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasStackLimit => Kind == RuleKind.MakeFood && FoodImages.Count > 0 && (FoodX != 0 || FoodY != 0);

    /// <summary>Tipo Fazer food: depois de fazer, arrasta (com Ctrl) a food nova até o montinho igual na área.</summary>
    public bool StackFood { get; set; }

    /// <summary>Tem imagens de comida e área escolhida (para empilhar).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool CanStackFood => Kind == RuleKind.MakeFood && StackFood && FoodImages.Count > 0 && (FoodX != 0 || FoodY != 0);

    [System.Text.Json.Serialization.JsonIgnore]
    public Rectangle FoodRect => new(FoodX, FoodY, Math.Max(1, FoodW), Math.Max(1, FoodH));
    /// <summary>Título da janela (personagem). Vazio = todas as janelas encontradas.</summary>
    public string WindowTitle { get; set; } = "";
    /// <summary>Nome da tecla (enum <see cref="Keys"/>), ex.: "F1".</summary>
    public string Key { get; set; } = "F1";
    public ActionKind Action { get; set; } = ActionKind.Key;
    /// <summary>Cada vez que a regra dispara, repete a ação um número sorteado de vezes, de RepeatMin até RepeatMax.</summary>
    public int RepeatMax { get; set; } = 1;
    /// <summary>Mínimo de repetições (configs antigas não têm: vale 1, como antes).</summary>
    public int RepeatMin { get; set; } = 1;
    /// <summary>Área do clique (área cliente do jogo). O clique cai num ponto sorteado dentro dela.</summary>
    public int ClickX { get; set; }
    public int ClickY { get; set; }
    public int ClickW { get; set; } = 1;
    public int ClickH { get; set; } = 1;
    /// <summary>Procura a cor numa área (em vez de um pixel só).</summary>
    public bool SearchInArea { get; set; }
    public int SearchX { get; set; }
    public int SearchY { get; set; }
    public int SearchW { get; set; } = 50;
    public int SearchH { get; set; } = 50;
    /// <summary>Modo área: quantos pixels precisam bater para a cor contar como "apareceu".</summary>
    public int MinMatches { get; set; } = 1;

    [System.Text.Json.Serialization.JsonIgnore]
    public Rectangle SearchRect => new(SearchX, SearchY, Math.Max(1, SearchW), Math.Max(1, SearchH));

    /// <summary>Condição extra: só executa se alguma destas cores estiver na área RequireRect (com pelo menos RequireMinMatches pixels).</summary>
    public bool RequireEnabled { get; set; }
    public List<string> RequireColors { get; set; } = new();
    public int RequireX { get; set; }
    public int RequireY { get; set; }
    public int RequireW { get; set; } = 100;
    public int RequireH { get; set; } = 100;
    public int RequireMinMatches { get; set; } = 1;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasRequire => RequireEnabled && RequireColors.Count > 0;
    [System.Text.Json.Serialization.JsonIgnore]
    public Rectangle RequireRect => new(RequireX, RequireY, Math.Max(1, RequireW), Math.Max(1, RequireH));

    /// <summary>Imagens que BLOQUEIAM a regra: se QUALQUER uma estiver na tela, não executa (ex.: "You are full."). Vazia = sem bloqueio.</summary>
    public List<string> BlockImages { get; set; } = new();
    /// <summary>Formato antigo (uma imagem só): ao ler um config antigo, vira um item de BlockImages. Não é mais gravado.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? BlockImagePath
    {
        get => null;
        set { if (!string.IsNullOrWhiteSpace(value) && !BlockImages.Contains(value)) BlockImages.Add(value); }
    }
    /// <summary>Procurar a imagem de bloqueio só numa área (senão, na janela inteira).</summary>
    public bool BlockInArea { get; set; }
    public int BlockX { get; set; }
    public int BlockY { get; set; }
    public int BlockW { get; set; } = 400;
    public int BlockH { get; set; } = 200;
    /// <summary>Ao achar a imagem de bloqueio, a regra fica pausada por este tempo.</summary>
    public int BlockPauseMs { get; set; } = 30000;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasBlockImage => BlockImages.Count > 0;
    [System.Text.Json.Serialization.JsonIgnore]
    public Rectangle BlockRect => new(BlockX, BlockY, Math.Max(1, BlockW), Math.Max(1, BlockH));

    /// <summary>Clica no próprio pixel da cor (em vez da área). Só vale para regras com condição de cor.</summary>
    public bool ClickOnPixel { get; set; } = true;

    /// <summary>O clique vai no pixel da cor?</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool UsesPixelClick => Action != ActionKind.Key && ClickOnPixel && Trigger != TriggerKind.Always;
    public TriggerKind Trigger { get; set; } = TriggerKind.Always;
    /// <summary>Pixel na área cliente da janela do jogo (mesmas coordenadas das regiões).</summary>
    public int PixelX { get; set; }
    public int PixelY { get; set; }
    /// <summary>Cor de referência em hexadecimal, ex.: "#C81E1E" (a primeira da lista de cores).</summary>
    public string ColorHex { get; set; } = "#FF0000";
    /// <summary>Cores adicionais: o pixel "bate" se estiver em QUALQUER uma das cores (ColorHex + estas).</summary>
    public List<string> ExtraColors { get; set; } = new();
    /// <summary>Diferença máxima aceita em cada canal (R, G e B) para considerar que a cor "bate".</summary>
    public int Tolerance { get; set; } = 25;
    public int MinDelayMs { get; set; } = 1000;
    public int MaxDelayMs { get; set; } = 2000;

    public KeyRule Clone()
    {
        var c = (KeyRule)MemberwiseClone();
        c.ExtraColors = new List<string>(ExtraColors);
        c.RequireColors = new List<string>(RequireColors);
        c.BlockImages = new List<string>(BlockImages);
        c.FoodImages = new List<string>(FoodImages);
        return c;
    }

    /// <summary>Todas as cores da regra (a principal primeiro).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public List<string> AllColors
    {
        get => new List<string> { ColorHex }.Concat(ExtraColors).ToList();
        set
        {
            if (value.Count == 0) return; // sempre fica pelo menos uma cor
            ColorHex = value[0];
            ExtraColors = value.Skip(1).ToList();
        }
    }

    static Color ParseColor(string hex)
    {
        try { return ColorTranslator.FromHtml(hex); } catch { return System.Drawing.Color.Black; }
    }

    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    [System.Text.Json.Serialization.JsonIgnore]
    public Color RefColor
    {
        get => ParseColor(ColorHex);
        set => ColorHex = ToHex(value);
    }

    /// <summary>Índice (0 = primeira) da cor da lista que bate com <paramref name="c"/>, ou -1 se nenhuma bate.</summary>
    public int MatchIndex(Color c)
    {
        var all = AllColors;
        for (int i = 0; i < all.Count; i++)
        {
            var r = ParseColor(all[i]);
            if (Math.Abs(c.R - r.R) <= Tolerance && Math.Abs(c.G - r.G) <= Tolerance && Math.Abs(c.B - r.B) <= Tolerance)
                return i;
        }
        return -1;
    }

    /// <summary>O pixel bate se estiver em qualquer uma das cores.</summary>
    public bool Matches(Color c) => MatchIndex(c) >= 0;

    [System.Text.Json.Serialization.JsonIgnore]
    public string ActionText => Action switch
    {
        ActionKind.RightClick => UsesPixelClick ? (SearchInArea ? "clique dir. onde achar a cor" : "clique dir. no pixel da cor") : $"clique dir. em ({ClickX},{ClickY} {ClickW}x{ClickH})",
        ActionKind.LeftClick => UsesPixelClick ? (SearchInArea ? "clique esq. onde achar a cor" : "clique esq. no pixel da cor") : $"clique esq. em ({ClickX},{ClickY} {ClickW}x{ClickH})",
        _ => Key,
    };

    /// <summary>Milissegundos em segundos, sem zeros sobrando (1500 → "1,5").</summary>
    public static string Sec(int ms) => (ms / 1000.0).ToString("0.##");

    string WhereText => SearchInArea
        ? $"na área ({SearchX},{SearchY} {SearchW}x{SearchH}){(MinMatches > 1 ? $", mín. {MinMatches} px" : "")}"
        : $"em ({PixelX},{PixelY})";

    string ColorsText => ExtraColors.Count == 0 ? "cor" : $"{ExtraColors.Count + 1} cores";

    public override string ToString()
    {
        string off = Enabled ? "" : "(off) ";
        string every = $"a cada {Sec(MinDelayMs)}-{Sec(MaxDelayMs)} s";
        switch (Kind)
        {
            case RuleKind.Timed:
                return $"{off}{Name}: {Key} {every}";
            case RuleKind.MakeFood:
                return $"{off}{Name}: fazer food na hotkey {HotkeyWriter.Label(Key)}, {every}" +
                       (HasStackLimit ? $", para se food > 10 na área {FoodX},{FoodY} {FoodW}x{FoodH}" : "") +
                       (CanStackFood ? ", empilha a food nova" : "");
            case RuleKind.Rune:
                var rune = Runes.Find(RuneId);
                return $"{off}{Name}: runa {rune?.Name ?? "?"} na hotkey {Key} (\"{rune?.Words ?? "?"}\", {RuneCost} de mana), {every} enquanto tiver mana";
            case RuleKind.Ammo:
                var ammo = Runes.Find(RuneId);
                return $"{off}{Name}: munição {ammo?.Name ?? "?"} na hotkey {Key} (\"{ammo?.Words ?? "?"}\", {RuneCost} de mana), " +
                       (UsesSpearTimer ? "uma a cada 30 min" : $"{every} enquanto tiver mana");
            case RuleKind.Food:
                return $"{off}{Name}: comer ({(FoodImages.Count == 1 ? "1 imagem" : $"{FoodImages.Count} imagens")}) na área {FoodX},{FoodY} {FoodW}x{FoodH}, " +
                       $"clique {every}, volta em {Sec(FoodPauseMinMs)}-{Sec(FoodPauseMaxMs)} s";
            case RuleKind.Pixel:
                string what = Action == ActionKind.Key ? Key : Action == ActionKind.RightClick ? "clique dir. no pixel" : "clique esq. no pixel";
                return $"{off}{Name}: {what} quando a cor {(Trigger == TriggerKind.ColorMissing ? "SUMIR" : "APARECER")} em ({PixelX},{PixelY}), {every}";
        }
        string cond = Trigger switch
        {
            TriggerKind.ColorMissing => $"se {ColorsText} sumir {WhereText}",
            TriggerKind.ColorPresent => $"se {ColorsText} aparecer {WhereText}",
            _ => "sempre",
        };
        string req = HasRequire ? $" (só se {(RequireColors.Count == 1 ? "a cor" : $"{RequireColors.Count} cores")} na área {RequireX},{RequireY} {RequireW}x{RequireH})" : "";
        string block = HasBlockImage ? (BlockImages.Count == 1 ? $" (bloqueia se \"{Path.GetFileNameWithoutExtension(BlockImages[0])}\" na tela)" : $" (bloqueia se uma de {BlockImages.Count} imagens na tela)") : "";
        int rmin = Math.Max(1, Math.Min(RepeatMin, RepeatMax)), rmax = Math.Max(1, Math.Max(RepeatMin, RepeatMax));
        string rep = rmax <= 1 ? "" : rmin == rmax ? $" ({rmax}x)" : $" ({rmin}-{rmax}x)";
        return $"{(Enabled ? "" : "(off) ")}{Name}: {ActionText}{rep} {cond}, {Sec(MinDelayMs)}-{Sec(MaxDelayMs)} s{req}{block}";
    }
}

public class AppConfig
{
    public string WindowFilter { get; set; } = "Medivia";
    public List<RegionDef> Regions { get; set; } = new();
    public List<ReplicaLayout> Layouts { get; set; } = new();
    public List<string> OpenWindows { get; set; } = new();
    public bool ShowGoButton { get; set; } = true;
    public bool ClickToActivate { get; set; } = true;
    public bool Locked { get; set; } = false;
    public bool AutoOpenOnStart { get; set; } = true;
    public bool ShowFocusAlert { get; set; } = true;
    /// <summary>Faixa azul quando aparece "You need a magic item to cast this spell." (char sem blank rune).</summary>
    public bool ShowRuneAlert { get; set; } = true;
    /// <summary>No 2º aviso de "sem blank rune", manda Ctrl+Q (deslogar) para a janela do personagem.</summary>
    public bool LogoutOnNoRune { get; set; } = true;
    public bool AlignCharacters { get; set; } = true;
    /// <summary>"Twitch Drops": a extensão do Chrome mantém uma live de Medivia Online aberta.</summary>
    public bool TwitchDrops { get; set; }
    /// <summary>A extensão já falou com o Cebolão alguma vez (está instalada): aí dá para abrir o Chrome sozinho.</summary>
    public bool TwitchExtensionSeen { get; set; }
    /// <summary>Última versão cujas novidades já foram mostradas (ex.: "1.7.0").</summary>
    public string LastSeenVersion { get; set; } = "";
    /// <summary>Não havia config: primeira vez que o programa abre neste computador.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool IsNew { get; private set; }
    /// <summary>Atalho global que liga/desliga a automação em todos os personagens, ex.: "Pause" ou "Ctrl+F9".</summary>
    public string ToggleAllHotkey { get; set; } = "Pause";
    public List<KeyRule> Rules { get; set; } = new();
    public bool DarkMode { get; set; } = false;  // configs antigas: só claro/escuro
    /// <summary>"Light", "Dark" ou "Medivia". Vazio = usa DarkMode (config de versão antiga).</summary>
    public string ThemeName { get; set; } = "";

    [System.Text.Json.Serialization.JsonIgnore]
    public ThemeKind ThemeKind
    {
        get => Enum.TryParse<ThemeKind>(ThemeName, true, out var k) ? k : DarkMode ? ThemeKind.Dark : ThemeKind.Light;
        set { ThemeName = value.ToString(); DarkMode = value != ThemeKind.Light; }
    }

    static readonly JsonSerializerOptions Opts = new() { WriteIndented = true };

    public static string FilePath => Path.Combine(AppContext.BaseDirectory, "config.json");

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(FilePath), Opts) ?? new AppConfig();
        }
        catch { /* config corrompida: começa do zero */ }
        // primeira vez (sem config): já abre no tema Medivia. Configs antigas sem ThemeName continuam no que usavam.
        return new AppConfig { ThemeName = nameof(ThemeKind.Medivia), IsNew = true };
    }

    public void Save()
    {
        try { File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Opts)); }
        catch { }
    }

    public ReplicaLayout? FindLayout(string title, string regionId) =>
        Layouts.FirstOrDefault(l => l.WindowTitle == title && l.RegionId == regionId);

    public void SetLayout(string title, string regionId, Rectangle bounds)
    {
        var l = FindLayout(title, regionId);
        if (l == null) { l = new ReplicaLayout { WindowTitle = title, RegionId = regionId }; Layouts.Add(l); }
        l.X = bounds.X; l.Y = bounds.Y; l.W = bounds.Width; l.H = bounds.Height;
    }
}
