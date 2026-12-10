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

    ImageFinder((int, int, int, int, int)[] keys, (int, int)[] dark, int w, int h) { _keys = keys; _dark = dark; Width = w; Height = h; }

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
        var full = new Rectangle(0, 0, shot.Width, shot.Height);
        var search = area is { } a ? Rectangle.Intersect(a, full) : full;
        if (search.Width < Width || search.Height < Height) return null;

        var data = shot.LockBits(full, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        int[] px;
        int stride;
        try
        {
            stride = data.Stride / 4;
            px = new int[stride * shot.Height];
            Marshal.Copy(data.Scan0, px, 0, px.Length);
        }
        finally { shot.UnlockBits(data); }

        var k0 = _keys[0];
        int allowedMiss = (int)Math.Floor((_keys.Length + _dark.Length) * (1 - minMatch));
        for (int y = search.Top; y <= search.Bottom - Height; y++)
        {
            for (int x = search.Left; x <= search.Right - Width; x++)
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
                if (miss <= allowedMiss) return new Point(x, y);
            }
        }
        return null;
    }

    static bool Near(int argb, int r, int g, int b, int tol) =>
        Math.Abs(((argb >> 16) & 0xFF) - r) <= tol &&
        Math.Abs(((argb >> 8) & 0xFF) - g) <= tol &&
        Math.Abs((argb & 0xFF) - b) <= tol;
}
