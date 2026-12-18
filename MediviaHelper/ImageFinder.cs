using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MediviaHelper;

/// <summary>
/// Procura uma imagem pequena (ex.: o texto "You are full.") dentro de um print da janela.
/// Compara os pixels CLAROS da imagem (as letras) e o contorno ESCURO colado nelas: o fundo atrás de
/// um texto do jogo muda, as letras e o contorno não. Uma pequena parte pode diferir (serrilhado).
/// O contorno evita achar a imagem numa área toda clara (ex.: uma barra de título branca).
/// </summary>
public sealed class ImageFinder
{
    readonly (int Dx, int Dy, int R, int G, int B)[] _keys;
    readonly (int Dx, int Dy)[] _dark;   // contorno: precisa ser escuro no jogo
    public int Width { get; }
    public int Height { get; }
    public int KeyCount => _keys.Length;
    public int DarkCount => _dark.Length;

    /// <summary>Brilho mínimo (0–255) para um pixel da imagem contar como parte do desenho/texto.</summary>
    const int KeyBrightness = 180;
    /// <summary>Brilho máximo de um pixel do contorno na imagem modelo, e no jogo.</summary>
    const int DarkInTemplate = 70, DarkInGame = 110;

    ImageFinder((int, int, int, int, int)[] keys, (int, int)[] dark, int w, int h)
    {
        _keys = keys; _dark = dark; Width = w; Height = h;
        KeyCenter = new Point((int)Math.Round(keys.Average(k => k.Item1)), (int)Math.Round(keys.Average(k => k.Item2)));
        var xs = keys.Select(k => k.Item1).Concat(dark.Select(d => d.Item1)).ToList();
        var ys = keys.Select(k => k.Item2).Concat(dark.Select(d => d.Item2)).ToList();
        Drawn = Rectangle.FromLTRB(xs.Min(), ys.Min(), xs.Max() + 1, ys.Max() + 1);
    }

    /// <summary>Parte da imagem que é comparada (o desenho), sem a sobra de fundo em volta do recorte.</summary>
    public Rectangle Drawn { get; }

    /// <summary>Centro dos pixels comparados (o meio do desenho do item, não do recorte).</summary>
    public Point KeyCenter { get; }

    /// <summary>Carrega a imagem do disco (cache por caminho + data). Retorna null se não existir ou não tiver nada para procurar (imagem lisa).</summary>
    public static ImageFinder? Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var stamp = File.GetLastWriteTimeUtc(path);
            lock (Cache)
            {
                if (Cache.TryGetValue(path, out var c) && c.Stamp == stamp) return c.Finder;
            }
            using var fs = File.OpenRead(path);
            using var img = new Bitmap(fs);
            var keys = new List<(int, int, int, int, int)>();
            var bright = new bool[img.Width, img.Height];
            var lum = new int[img.Width, img.Height];
            var opaque = new bool[img.Width, img.Height];
            for (int y = 0; y < img.Height; y++)
                for (int x = 0; x < img.Width; x++)
                {
                    var p = img.GetPixel(x, y);
                    opaque[x, y] = p.A >= 128; // transparente: ignora
                    lum[x, y] = (p.R + p.G + p.B) / 3;
                    if (opaque[x, y] && lum[x, y] >= KeyBrightness) { keys.Add((x, y, p.R, p.G, p.B)); bright[x, y] = true; }
                }
            // contorno: pixels escuros a 1 px de uma letra
            var dark = new List<(int, int)>();
            for (int y = 0; y < img.Height; y++)
                for (int x = 0; x < img.Width; x++)
                {
                    if (!opaque[x, y] || bright[x, y] || lum[x, y] > DarkInTemplate) continue;
                    bool nearLetter = false;
                    for (int dy = -1; dy <= 1 && !nearLetter; dy++)
                        for (int dx = -1; dx <= 1 && !nearLetter; dx++)
                        {
                            int nx = x + dx, ny = y + dy;
                            if (nx >= 0 && ny >= 0 && nx < img.Width && ny < img.Height && bright[nx, ny]) nearLetter = true;
                        }
                    if (nearLetter) dark.Add((x, y));
                }
            // Ícone/desenho colorido (ex.: um item no inventário): compara os pixels que diferem do fundo
            // (a cor mais comum da imagem), sem exigir contorno escuro.
            if (IsIcon(img, opaque, keys.Count, out var iconKeys))
            {
                keys = iconKeys;
                dark.Clear();
            }
            var finder = keys.Count < 4 ? null : new ImageFinder(keys.ToArray(), dark.ToArray(), img.Width, img.Height);
            lock (Cache) Cache[path] = (stamp, finder);
            return finder;
        }
        catch { return null; }
    }

    static readonly Dictionary<string, (DateTime Stamp, ImageFinder? Finder)> Cache = new();

    /// <summary>
    /// Procura várias imagens; devolve a primeira achada (arquivo e posição) e a lista das que não abriram.
    /// </summary>
    public static (string? Path, Point At, List<string> Bad) FindAny(IEnumerable<string> paths, Bitmap shot, Rectangle? area = null)
    {
        var bad = new List<string>();
        foreach (var p in paths)
        {
            var f = Load(p);
            if (f == null) { bad.Add(p); continue; }
            if (f.Find(shot, area) is { } at) return (p, at, bad);
        }
        return (null, default, bad);
    }

    /// <summary>Diferença mínima (num canal) para um pixel contar como parte do ícone e não do fundo.</summary>
    const int IconDiff = 40;

    /// <summary>
    /// Decide se a imagem é um ícone colorido em vez de texto claro: mais pixels coloridos/diferentes do fundo
    /// do que pixels claros de texto. Devolve os pixels do ícone (os que diferem da cor de fundo).
    /// </summary>
    static bool IsIcon(Bitmap img, bool[,] opaque, int brightCount, out List<(int, int, int, int, int)> keys)
    {
        keys = new();
        // fundo = cor mais comum (agrupando cores parecidas)
        var freq = new Dictionary<int, int>();
        for (int y = 0; y < img.Height; y++)
            for (int x = 0; x < img.Width; x++)
            {
                if (!opaque[x, y]) continue;
                var p = img.GetPixel(x, y);
                int q = (p.R >> 4) << 8 | (p.G >> 4) << 4 | (p.B >> 4);
                freq[q] = freq.GetValueOrDefault(q) + 1;
            }
        if (freq.Count == 0) return false;
        int bq = freq.MaxBy(kv => kv.Value).Key;
        int br = ((bq >> 8) & 15) * 16 + 8, bg = ((bq >> 4) & 15) * 16 + 8, bb = (bq & 15) * 16 + 8;
        var number = StackNumberBox(img, opaque);
        int colored = 0;
        for (int y = 0; y < img.Height; y++)
            for (int x = 0; x < img.Width; x++)
            {
                if (!opaque[x, y] || number.Contains(x, y)) continue;
                var p = img.GetPixel(x, y);
                if (Math.Abs(p.R - br) <= IconDiff && Math.Abs(p.G - bg) <= IconDiff && Math.Abs(p.B - bb) <= IconDiff) continue;
                keys.Add((x, y, p.R, p.G, p.B));
                if (Math.Max(p.R, Math.Max(p.G, p.B)) - Math.Min(p.R, Math.Min(p.G, p.B)) > 60) colored++;
            }
        return keys.Count >= 4 && colored > brightCount;
    }

    /// <summary>
    /// Quantidade do montinho (os números cinza 2, 3, 10... no canto inferior direito do item): devolve o
    /// retângulo onde ela está, para não comparar esses pixels (a mesma comida pode ter outra quantidade).
    /// Vazio se não houver número.
    /// </summary>
    static Rectangle StackNumberBox(Bitmap img, bool[,] opaque)
    {
        int x0 = img.Width * 2 / 5, y0 = img.Height / 2;
        int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1, count = 0;
        for (int y = y0; y < img.Height; y++)
            for (int x = x0; x < img.Width; x++)
            {
                if (!opaque[x, y]) continue;
                var p = img.GetPixel(x, y);
                int hi = Math.Max(p.R, Math.Max(p.G, p.B)), lo = Math.Min(p.R, Math.Min(p.G, p.B));
                if (hi - lo > 12 || (p.R + p.G + p.B) / 3 < 160) continue; // número = cinza claro
                count++;
                minX = Math.Min(minX, x); minY = Math.Min(minY, y); maxX = Math.Max(maxX, x); maxY = Math.Max(maxY, y);
            }
        if (count < 6) return Rectangle.Empty;
        // margem para o contorno e o serrilhado do número
        return Rectangle.FromLTRB(Math.Max(0, minX - 2), Math.Max(0, minY - 2), Math.Min(img.Width, maxX + 3), Math.Min(img.Height, maxY + 3));
    }

    /// <summary>
    /// Procura a imagem em <paramref name="area"/> do print (ou no print inteiro). Retorna o canto superior
    /// esquerdo de onde achou, ou null.
    /// </summary>
    /// <param name="tolerance">diferença máxima por canal (R, G, B).</param>
    /// <param name="minMatch">fração mínima das letras que precisa bater (ex.: 0,9 = 90%).</param>
    public Point? Find(Bitmap shot, Rectangle? area = null, int tolerance = 40, double minMatch = 0.9)
    {
        foreach (var p in FindAll(shot, area, tolerance, minMatch)) return p;
        return null;
    }

    /// <summary>Todos os lugares de <paramref name="area"/> onde a imagem aparece (canto superior esquerdo de cada um).</summary>
    public IEnumerable<Point> FindAll(Bitmap shot, Rectangle? area = null, int tolerance = 40, double minMatch = 0.9)
    {
        var full = new Rectangle(0, 0, shot.Width, shot.Height);
        var search = area is { } a ? Rectangle.Intersect(a, full) : full;
        // só o desenho precisa caber na área: a sobra de fundo do recorte pode ficar para fora (ou até fora do print)
        if (search.Width < Drawn.Width || search.Height < Drawn.Height) yield break;

        var (px, stride) = Pixels(shot);

        var k0 = _keys[0];
        int allowedMiss = (int)Math.Floor((_keys.Length + _dark.Length) * (1 - minMatch));
        for (int y = search.Top - Drawn.Top; y <= search.Bottom - Drawn.Bottom; y++)
        {
            for (int x = search.Left - Drawn.Left; x <= search.Right - Drawn.Right; x++)
            {
                // filtro rápido: o primeiro pixel das letras precisa bater
                if (!Near(px[(y + k0.Dy) * stride + x + k0.Dx], k0.R, k0.G, k0.B, tolerance)) continue;
                int miss = 0;
                for (int i = 1; i < _keys.Length; i++)
                {
                    var k = _keys[i];
                    if (!Near(px[(y + k.Dy) * stride + x + k.Dx], k.R, k.G, k.B, tolerance) && ++miss > allowedMiss) break;
                }
                if (miss > allowedMiss) continue;
                foreach (var d in _dark)
                {
                    int c = px[(y + d.Dy) * stride + x + d.Dx];
                    int l = (((c >> 16) & 0xFF) + ((c >> 8) & 0xFF) + (c & 0xFF)) / 3;
                    if (l > DarkInGame && ++miss > allowedMiss) break;
                }
                if (miss <= allowedMiss) yield return new Point(x, y);
            }
        }
    }

    /// <summary>
    /// Itens (comida): o centro do desenho de cada achado cujo CENTRO está em <paramref name="area"/>. O desenho
    /// pode passar um pouco da borda: um montinho grande na última coluna da mochila sai uns pixels da área
    /// marcada, e exigir o desenho inteiro dentro dela fazia esse montinho sumir.
    /// </summary>
    public IEnumerable<Point> FindCenters(Bitmap shot, Rectangle area)
    {
        var wide = Rectangle.FromLTRB(area.Left - Drawn.Width, area.Top - Drawn.Height, area.Right + Drawn.Width, area.Bottom + Drawn.Height);
        foreach (var at in FindAll(shot, wide))
        {
            var c = new Point(at.X + KeyCenter.X, at.Y + KeyCenter.Y);
            if (area.Contains(c)) yield return c;
        }
    }

    /// <summary>
    /// Quantos itens desta imagem aparecem no print (cada quadradinho da mochila conta 1, mesmo que a imagem bata
    /// em dois pontos vizinhos do mesmo item). Para itens que não empilham, como a blank rune.
    /// </summary>
    public int CountItems(Bitmap shot, Rectangle? area = null) => ItemCenters(shot, area).Count;

    /// <summary>O centro do desenho de cada item desta imagem no print (um por quadradinho da mochila).</summary>
    public List<Point> ItemCenters(Bitmap shot, Rectangle? area = null)
    {
        var seen = new List<Point>();
        foreach (var p in FindAll(shot, area))
            if (!seen.Any(s => Math.Abs(s.X - p.X) < SameSlot && Math.Abs(s.Y - p.Y) < SameSlot)) seen.Add(p);
        return seen.Select(p => new Point(p.X + KeyCenter.X, p.Y + KeyCenter.Y)).ToList();
    }

    /// <summary>Dois pontos estão no mesmo quadradinho da mochila?</summary>
    public static bool SameSlotAs(Point a, Point b) => Math.Abs(a.X - b.X) < SameSlot && Math.Abs(a.Y - b.Y) < SameSlot;

    /// <summary>Como <see cref="FindAny"/>, para comida: devolve a primeira imagem achada e o centro do desenho (ver <see cref="FindCenters"/>).</summary>
    public static (string? Path, Point Center, List<string> Bad) FindAnyItem(IEnumerable<string> paths, Bitmap shot, Rectangle area)
    {
        var bad = new List<string>();
        foreach (var p in paths)
        {
            var f = Load(p);
            if (f == null) { bad.Add(p); continue; }
            foreach (var c in f.FindCenters(shot, area)) return (p, c, bad);
        }
        return (null, default, bad);
    }

    /// <summary>Os pixels do print (ARGB) e a largura de uma linha.</summary>
    internal static (int[] Px, int Stride) Pixels(Bitmap shot)
    {
        var full = new Rectangle(0, 0, shot.Width, shot.Height);
        var data = shot.LockBits(full, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int stride = data.Stride / 4;
            var px = new int[stride * shot.Height];
            Marshal.Copy(data.Scan0, px, 0, px.Length);
            return (px, stride);
        }
        finally { shot.UnlockBits(data); }
    }

    /// <summary>Tamanho do montinho, pelo número no canto inferior direito do item.</summary>
    public enum Stack { Under10, Ten, Over10 }

    /// <summary>
    /// Lê o número do montinho do item cujo desenho tem o centro em <paramref name="center"/> (no print).
    /// O número fica de 3 a 16 pixels à direita e de 5 a 16 abaixo do centro do desenho (medido nas imagens das comidas).
    /// Os números do jogo são cinza claro com contorno escuro; cada algarismo fica separado por uma coluna vazia.
    /// Sem número (1 item) ou 1 algarismo = menos de 10; "10" = 10; 2 algarismos ou mais (fora o 10) = mais de 10.
    /// </summary>
    public static Stack ReadStack(Bitmap shot, Point center)
    {
        var (on, glyphs) = Glyphs(shot, center);
        if (glyphs.Count <= 1) return Stack.Under10;
        if (glyphs.Count == 2 && IsOne(on, glyphs[0]) && IsZero(on, glyphs[1])) return Stack.Ten;
        return Stack.Over10;
    }

    /// <summary>Quantos algarismos tem o número do montinho (0 = sem número, 1 item; 3 = 100, cheio).</summary>
    public static int Digits(Bitmap shot, Point center) => Glyphs(shot, center).List.Count;

    /// <summary>Os algarismos do número do montinho do item com o desenho centrado em <paramref name="center"/>.</summary>
    static (bool[,] On, List<(int X0, int X1, int Y0, int Y1)> List) Glyphs(Bitmap shot, Point center)
    {
        var box = Rectangle.Intersect(
            Rectangle.FromLTRB(center.X - 6, center.Y + 2, center.X + 20, center.Y + 20),
            new Rectangle(0, 0, shot.Width, shot.Height));
        if (box.Width <= 0 || box.Height <= 0) return (new bool[0, 0], new());
        var on = new bool[box.Width, box.Height];
        for (int y = 0; y < box.Height; y++)
            for (int x = 0; x < box.Width; x++)
            {
                var p = shot.GetPixel(box.X + x, box.Y + y);
                int hi = Math.Max(p.R, Math.Max(p.G, p.B)), lo = Math.Min(p.R, Math.Min(p.G, p.B));
                on[x, y] = hi - lo <= 12 && (p.R + p.G + p.B) / 3 >= 160;
            }
        // algarismos = grupos de colunas com pixels do número, separados por coluna vazia
        var glyphs = new List<(int X0, int X1, int Y0, int Y1)>();
        int start = -1;
        for (int x = 0; x <= box.Width; x++)
        {
            bool any = false;
            if (x < box.Width) for (int y = 0; y < box.Height && !any; y++) any = on[x, y];
            if (any && start < 0) start = x;
            if (!any && start >= 0)
            {
                int y0 = int.MaxValue, y1 = -1, n = 0;
                for (int gx = start; gx < x; gx++)
                    for (int y = 0; y < box.Height; y++)
                        if (on[gx, y]) { n++; y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
                if (n >= 5 && y1 - y0 >= 4) glyphs.Add((start, x - 1, y0, y1)); // ignora pontinhos soltos
                start = -1;
            }
        }
        return (on, glyphs);
    }

    /// <summary>
    /// Os itens de cada comida achados na área (centro do desenho de cada um, sem repetir o mesmo item).
    /// As imagens são juntadas pelo nome: "meat", "meat_dois", "meat_dez" e "meat2" são todas a comida "meat"
    /// (o desenho do montinho muda com a quantidade, então cada quantidade tem a sua imagem).
    /// </summary>
    public static (Dictionary<string, List<Point>> Foods, List<string> Bad) ItemsByFood(IEnumerable<string> paths, Bitmap shot, Rectangle area)
    {
        var (found, bad) = FindItems(paths, shot, area);
        var foods = new Dictionary<string, List<Point>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (food, c) in found)
        {
            if (!foods.TryGetValue(food, out var items)) foods[food] = items = new();
            items.Add(c);
        }
        return (foods, bad);
    }

    /// <summary>Distância (px) abaixo da qual dois achados são o mesmo quadradinho da mochila (um quadradinho tem ~34 px).</summary>
    const int SameSlot = 16;

    /// <summary>
    /// Um achado por item da área (comida e centro do desenho). As imagens maiores (montinhos) são procuradas
    /// primeiro: a imagem de 1 maçã também aparece dentro de um montinho de 4 maçãs, em cima de cada maçã,
    /// e se ela ganhasse o item ficaria contado duas vezes e com o centro torto (aí o número do montinho não é lido).
    /// </summary>
    static (List<(string Food, Point At)> Items, List<string> Bad) FindItems(IEnumerable<string> paths, Bitmap shot, Rectangle area)
    {
        var bad = new List<string>();
        var finders = new List<(string Food, ImageFinder F)>();
        foreach (var p in paths)
        {
            var f = Load(p);
            if (f == null) bad.Add(p); else finders.Add((FoodName(p), f));
        }
        var items = new List<(string Food, Point At)>();
        foreach (var (food, f) in finders.OrderByDescending(x => x.F.KeyCount))
            foreach (var c in f.FindCenters(shot, area))
            {
                if (items.Any(s => Math.Abs(s.At.X - c.X) < SameSlot && Math.Abs(s.At.Y - c.Y) < SameSlot)) continue; // mesmo item
                items.Add((food, c));
            }
        return (items, bad);
    }

    /// <summary>Nome da comida pelo arquivo: tira o que vem depois do "_" e os números do fim ("maca_dez", "maca2" → "maca").</summary>
    public static string FoodName(string path)
    {
        var n = Path.GetFileNameWithoutExtension(path).Trim();
        int u = n.IndexOf('_');
        if (u > 0) n = n[..u];
        var t = n.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9', ' ', '-', '(', ')');
        return t.Length > 0 ? t : n;
    }

    /// <summary>
    /// Procura todas as imagens na área e lê o montinho de cada item achado. Devolve o maior montinho,
    /// quantos itens achou e as imagens que não abriram.
    /// </summary>
    public static (Stack Max, int Items, List<string> Bad) BiggestStack(IEnumerable<string> paths, Bitmap shot, Rectangle area)
    {
        var (items, bad) = FindItems(paths, shot, area);
        var max = Stack.Under10;
        foreach (var (_, c) in items)
        {
            var s = ReadStack(shot, c);
            if (s > max) max = s;
        }
        return (max, items.Count, bad);
    }

    /// <summary>"1": um traço fino em pé (sem a ponta de cima, com a bandeirinha, e sem a base) de até 3 colunas.</summary>
    static bool IsOne(bool[,] on, (int X0, int X1, int Y0, int Y1) g)
    {
        int lo = int.MaxValue, hi = -1;
        for (int y = g.Y0 + 3; y < g.Y1; y++)
            for (int x = g.X0; x <= g.X1; x++)
                if (on[x, y]) { lo = Math.Min(lo, x); hi = Math.Max(hi, x); }
        return hi >= 0 && hi - lo <= 2;
    }

    /// <summary>"0": no meio, cada linha tem a borda da esquerda e a da direita acesas e o centro apagado.</summary>
    static bool IsZero(bool[,] on, (int X0, int X1, int Y0, int Y1) g)
    {
        if (g.X1 - g.X0 < 2) return false;
        int mid = (g.X0 + g.X1) / 2;
        for (int y = g.Y0 + 2; y <= g.Y1 - 2; y++)
        {
            bool left = on[g.X0, y] || on[g.X0 + 1, y], right = on[g.X1, y] || on[g.X1 - 1, y];
            if (!left || !right || on[mid, y]) return false;
        }
        return true;
    }

    static bool Near(int argb, int r, int g, int b, int tol) =>
        Math.Abs(((argb >> 16) & 0xFF) - r) <= tol &&
        Math.Abs(((argb >> 8) & 0xFF) - g) <= tol &&
        Math.Abs((argb & 0xFF) - b) <= tol;
}
