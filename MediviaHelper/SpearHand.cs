namespace MediviaHelper;

/// <summary>
/// "Puxar spear para a mão": acha o lugar da mão vazio (imagens/mao_set.png, recortada do jogo) e as ethereal
/// spears na tela (pela GIF animada da munição, comparando com cada quadro da animação: a spear brilha e muda de cor).
/// </summary>
public static class SpearHand
{
    /// <summary>Lugar da mão vazio no inventário, que vem com o programa.</summary>
    public static string HandImagePath => Path.Combine(AppContext.BaseDirectory, "imagens", "mao_set.png");

    record struct Key(int Dx, int Dy, int R, int G, int B);

    /// <summary>Mão vazia: os pixels do desenho da mão (sem a moldura do quadradinho, que é igual em todos) e todos os pixels.</summary>
    static Key[]? _handDraw, _handAll;
    static int _handW, _handH;
    static DateTime _handStamp;

    /// <summary>Um jogo de pixels coloridos por quadro da animação da spear.</summary>
    static List<(Key[] Keys, Point Center)>? _spear;

    static readonly object Lock = new();

    static bool LoadHand()
    {
        var path = HandImagePath;
        if (!File.Exists(path)) return false;
        var stamp = File.GetLastWriteTimeUtc(path);
        lock (Lock)
        {
            if (_handDraw != null && stamp == _handStamp) return true;
            try
            {
                using var fs = File.OpenRead(path);
                using var img = new Bitmap(fs);
                // fundo do lugar da mão: a cor mais comum (cinza bem escuro)
                var freq = new Dictionary<int, int>();
                for (int y = 0; y < img.Height; y++)
                    for (int x = 0; x < img.Width; x++)
                    {
                        int c = img.GetPixel(x, y).ToArgb();
                        freq[c] = freq.GetValueOrDefault(c) + 1;
                    }
                var bg = Color.FromArgb(freq.MaxBy(kv => kv.Value).Key);
                // a moldura do quadradinho fica nas bordas: o desenho da mão é só o miolo
                var inner = Rectangle.FromLTRB(4, 3, img.Width - 4, img.Height - 3);
                var draw = new List<Key>();
                var all = new List<Key>();
                for (int y = 0; y < img.Height; y++)
                    for (int x = 0; x < img.Width; x++)
                    {
                        var p = img.GetPixel(x, y);
                        if (p.A < 128) continue;
                        var k = new Key(x, y, p.R, p.G, p.B);
                        all.Add(k);
                        bool background = Math.Abs(p.R - bg.R) <= 3 && Math.Abs(p.G - bg.G) <= 3 && Math.Abs(p.B - bg.B) <= 3;
                        if (!background && inner.Contains(x, y)) draw.Add(k);
                    }
                if (draw.Count < 10) { _handDraw = null; return false; }
                // o pixel mais claro primeiro (filtro rápido)
                _handDraw = draw.OrderByDescending(k => k.R + k.G + k.B).ToArray();
                _handAll = all.ToArray();
                _handW = img.Width; _handH = img.Height; _handStamp = stamp;
                return true;
            }
            catch { _handDraw = null; return false; }
        }
    }

    static bool LoadSpear()
    {
        lock (Lock)
        {
            if (_spear != null) return _spear.Count > 0;
            _spear = new();
            try
            {
                using var gif = Embedded.Image("municoes/" + Runes.Find(Runes.SpearId)!.ImageFile);
                if (gif == null) return false;
                var dim = new System.Drawing.Imaging.FrameDimension(gif.FrameDimensionsList[0]);
                int frames = gif.GetFrameCount(dim);
                for (int f = 0; f < frames; f++)
                {
                    gif.SelectActiveFrame(dim, f);
                    using var bmp = new Bitmap(gif);
                    var keys = new List<Key>();
                    for (int y = 0; y < bmp.Height; y++)
                        for (int x = 0; x < bmp.Width; x++)
                        {
                            var p = bmp.GetPixel(x, y);
                            // só o desenho colorido: o contorno preto bate em qualquer lugar escuro
                            if (p.A >= 128 && (p.R + p.G + p.B) / 3 > 40) keys.Add(new Key(x, y, p.R, p.G, p.B));
                        }
                    if (keys.Count < 10) continue;
                    var center = new Point((int)Math.Round(keys.Average(k => k.Dx)), (int)Math.Round(keys.Average(k => k.Dy)));
                    _spear.Add((keys.OrderByDescending(k => k.R + k.G + k.B).ToArray(), center));
                }
                return _spear.Count > 0;
            }
            catch { return false; }
        }
    }

    /// <summary>Tem a imagem da mão vazia na pasta imagens?</summary>
    public static bool HasHandImage => LoadHand();

    /// <summary>Centro do lugar da mão, se estiver vazio na tela. null = mão ocupada (ou fora da tela).</summary>
    public static Point? EmptyHand(Bitmap shot)
    {
        if (!LoadHand()) return null;
        var (px, stride) = ImageFinder.Pixels(shot);
        // o desenho da mão tem que bater quase todo (com pouca folga: ele é só um pouco diferente do fundo) e o resto também
        foreach (var at in FindAll(px, stride, shot.Width, shot.Height, _handDraw!, _handW, _handH, tolerance: 8, minMatch: 0.9))
            if (Score(px, stride, at, _handAll!, 10) >= 0.85)
                return new Point(at.X + _handW / 2, at.Y + _handH / 2);
        return null;
    }

    /// <summary>Centro de cada ethereal spear na tela (uma por quadradinho).</summary>
    public static List<Point> Spears(Bitmap shot)
    {
        var list = new List<Point>();
        if (!LoadSpear()) return list;
        var (px, stride) = ImageFinder.Pixels(shot);
        foreach (var (keys, center) in _spear!)
            foreach (var at in FindAll(px, stride, shot.Width, shot.Height, keys, 32, 32, tolerance: 35, minMatch: 0.8))
            {
                var c = new Point(at.X + center.X, at.Y + center.Y);
                if (!list.Any(s => ImageFinder.SameSlotAs(s, c))) list.Add(c);
            }
        return list;
    }

    static bool Near(int c, Key k, int tol) =>
        Math.Abs(((c >> 16) & 0xFF) - k.R) <= tol && Math.Abs(((c >> 8) & 0xFF) - k.G) <= tol && Math.Abs((c & 0xFF) - k.B) <= tol;

    static double Score(int[] px, int stride, Point at, Key[] keys, int tol)
    {
        int ok = 0;
        foreach (var k in keys) if (Near(px[(at.Y + k.Dy) * stride + at.X + k.Dx], k, tol)) ok++;
        return (double)ok / keys.Length;
    }

    static IEnumerable<Point> FindAll(int[] px, int stride, int width, int height, Key[] keys, int w, int h, int tolerance, double minMatch)
    {
        int allowed = (int)Math.Floor(keys.Length * (1 - minMatch));
        var k0 = keys[0];
        for (int y = 0; y + h <= height; y++)
            for (int x = 0; x + w <= width; x++)
            {
                if (!Near(px[(y + k0.Dy) * stride + x + k0.Dx], k0, tolerance)) continue;
                int miss = 0;
                for (int i = 1; i < keys.Length; i++)
                    if (!Near(px[(y + keys[i].Dy) * stride + x + keys[i].Dx], keys[i], tolerance) && ++miss > allowed) break;
                if (miss <= allowed) yield return new Point(x, y);
            }
    }
}
