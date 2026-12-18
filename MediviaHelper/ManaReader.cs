using System.Text.RegularExpressions;

namespace MediviaHelper;

/// <summary>
/// Lê a mana do personagem na janela "Health" do jogo: acha o título "Health" em qualquer lugar da janela do
/// jogo, mede quanto da barrinha azul está cheia e lê o texto dela (ex.: "21 / 335") com o leitor de texto do Windows.
/// O leitor às vezes erra um número; a leitura só é aceita se bater com o tamanho da barra azul.
/// </summary>
internal static class ManaReader
{
    /// <summary>Imagem do título "Health" da janela de vida/mana do jogo.</summary>
    public static string AnchorPath => Path.Combine(AppContext.BaseDirectory, "imagens", "health title.png");

    // posições a partir do canto de cima/esquerda do título "Health"
    static readonly Rectangle ManaStrip = new(-22, 37, 420, 22); // faixa do texto da mana
    const int FrameDy = 39;     // linha da borda de cima da barra de mana
    const int FillDy = 40;      // primeiras linhas de dentro da barra (azul onde tem mana)
    const int BarLeftDx = -19;  // primeiro pixel de dentro da barra

    // "21 / 335" (a barra às vezes é lida como l, I ou |)
    static readonly Regex Numbers = new(@"(\d[\d.,]*)\s*[/|lI\\]\s*(\d[\d.,]*)", RegexOptions.Compiled);

    /// <param name="Estimated">o texto não deu para ler direito: a mana atual foi calculada pelo tamanho da barra azul.</param>
    public record Result(int Current, int Max, bool Full, bool Estimated);

    /// <summary>Mana atual e máxima, ou null se a janela "Health" não estiver à vista ou não der para ler a mana máxima.</summary>
    public static async Task<Result?> ReadAsync(Bitmap shot)
    {
        if (ImageFinder.Load(AnchorPath) is not { } finder) return null;
        if (finder.Find(shot) is not { } a) return null;
        var (fill, width) = MeasureBar(shot, a);
        double ratio = width > 0 ? Math.Clamp(fill / (double)width, 0, 1) : -1;
        bool full = width > 0 && fill >= width - 1;

        var strip = new Rectangle(a.X + ManaStrip.X, a.Y + ManaStrip.Y, ManaStrip.Width, ManaStrip.Height);
        var maxVotes = new Dictionary<int, int>();
        // várias leituras (só letras brancas / imagem normal, ampliada 2x / 3x) até uma bater com a barra
        foreach (var (white, scale) in new[] { (true, 2), (true, 3), (false, 2), (false, 3) })
        {
            foreach (var (cur, max) in Parse(await Ocr.ReadAsync(shot, strip, white, scale)))
            {
                maxVotes[max] = maxVotes.GetValueOrDefault(max) + 1;
                if (ratio < 0) return new Result(cur, max, cur >= max, false); // sem barra para conferir: confia no texto
                // a barra tem ~1 pixel de precisão; aceita uma folga de 6% da mana máxima
                double expected = ratio * max, slack = Math.Max(0.06 * max, 2.0 * max / width + 3);
                if (Math.Abs(cur - expected) <= slack) return new Result(cur, max, full || cur >= max, false);
            }
        }
        // nenhuma leitura bateu com a barra: usa a mana máxima mais lida e calcula a atual pela barra (arredondando para baixo)
        if (maxVotes.Count == 0 || ratio < 0) return null;
        int bestMax = maxVotes.MaxBy(kv => kv.Value).Key;
        return new Result(full ? bestMax : (int)Math.Floor(ratio * bestMax), bestMax, full, true);
    }

    // "Capacity: 138" embaixo das barras (a partir do canto de cima/esquerda do título "Health")
    static readonly Rectangle CapStrip = new(-22, 74, 200, 24);
    static readonly Regex CapText = new(@"ca[pb]\w*\s*[:;.]?\s*(\d[\d.,]*)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>Capacity do personagem (texto "Capacity: 138" da janela "Health"), ou null se não deu para ler.</summary>
    public static async Task<int?> ReadCapacityAsync(Bitmap shot)
    {
        if (ImageFinder.Load(AnchorPath) is not { } finder) return null;
        if (finder.Find(shot) is not { } a) return null;
        var strip = new Rectangle(a.X + CapStrip.X, a.Y + CapStrip.Y, CapStrip.Width, CapStrip.Height);
        // duas leituras iguais seguidas, ou a única que deu (o leitor às vezes troca um número)
        int? first = null;
        foreach (var (white, scale) in new[] { (true, 2), (true, 3), (false, 2), (false, 3) })
        {
            foreach (var line in await Ocr.ReadAsync(shot, strip, white, scale))
            {
                var m = CapText.Match(line.Text);
                if (!m.Success) continue;
                string n = m.Groups[1].Value.TrimEnd('.', ',');
                // "1.234" / "1,234" = milhar; "138.50" = decimal (fica com a parte inteira)
                var parts = n.Split('.', ',');
                string whole = parts.Length > 1 && parts[^1].Length == 3 ? string.Concat(parts) : parts[0];
                if (!int.TryParse(whole, out int cap)) continue;
                if (first == cap) return cap;
                first ??= cap;
            }
        }
        return first;
    }

    static IEnumerable<(int Cur, int Max)> Parse(List<Ocr.Line> lines)
    {
        foreach (var line in lines)
        {
            var m = Numbers.Match(line.Text);
            if (!m.Success) continue;
            if (!int.TryParse(Digits(m.Groups[1].Value), out int cur) || !int.TryParse(Digits(m.Groups[2].Value), out int max)) continue;
            if (max <= 0 || cur > max) continue; // leitura errada
            yield return (cur, max);
        }
    }

    /// <summary>Quantos pixels da barra de mana estão azuis, e a largura de dentro da barra (-1 se não achar a barra).</summary>
    static (int Fill, int Width) MeasureBar(Bitmap shot, Point a)
    {
        int y0 = a.Y + FrameDy, x0 = a.X + BarLeftDx;
        if (y0 < 0 || y0 + 2 >= shot.Height || x0 < 1 || x0 >= shot.Width) return (0, -1);
        // borda de cima: cinza (42,42,42) do começo ao fim da barra
        var frame = shot.GetPixel(x0, y0);
        int right = x0;
        while (right + 1 < shot.Width && Near(shot.GetPixel(right + 1, y0), frame, 6)) right++;
        int width = right - x0; // a última coluna da borda é o canto da direita
        if (width < 20 || Math.Abs(frame.R - frame.B) > 10) return (0, -1);
        int last = -1;
        for (int y = a.Y + FillDy; y <= a.Y + FillDy + 1; y++)
            for (int x = x0; x < x0 + width; x++)
            {
                var p = shot.GetPixel(x, y);
                if (p.B >= 140 && p.B > p.R + 60 && p.B > p.G + 100 && x - x0 > last) last = x - x0;
            }
        return (last + 1, width);
    }

    static bool Near(Color p, Color q, int tol) =>
        Math.Abs(p.R - q.R) <= tol && Math.Abs(p.G - q.G) <= tol && Math.Abs(p.B - q.B) <= tol;

    static string Digits(string s) => new(s.Where(char.IsDigit).ToArray());
}
