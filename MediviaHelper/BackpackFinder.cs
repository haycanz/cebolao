namespace MediviaHelper;

/// <summary>
/// Acha backpacks abertas no jogo pelos quadradinhos vazios (imagens/slot vazio.png, que vem dentro do exe).
/// O título da janela muda com a cor da backpack (Blue backpack, Grey backpack...), mas os quadradinhos são
/// sempre iguais: 5 colunas x 4 linhas, de 34 em 34 pixels. Backpack vazia = os 20 quadradinhos vazios.
/// </summary>
internal static class BackpackFinder
{
    public const int Cols = 5, Rows = 4, Pitch = 34, SlotSize = 32;
    /// <summary>Diferença máxima por canal e quantos pixels podem não bater (o fundo tem um pouco de ruído).</summary>
    const int Tolerance = 14, MaxMiss = 30;

    static int[]? _template;

    /// <summary>Os pixels (ARGB) do quadradinho vazio, 32x32.</summary>
    static int[]? Template()
    {
        if (_template != null) return _template;
        using var img = Embedded.Image("imagens/slot vazio.png") as Bitmap;
        if (img == null || img.Width < SlotSize || img.Height < SlotSize) return null;
        var t = new int[SlotSize * SlotSize];
        for (int y = 0; y < SlotSize; y++)
            for (int x = 0; x < SlotSize; x++)
                t[y * SlotSize + x] = img.GetPixel(x, y).ToArgb();
        return _template = t;
    }

    static bool Near(int a, int b) =>
        Math.Abs(((a >> 16) & 0xFF) - ((b >> 16) & 0xFF)) <= Tolerance &&
        Math.Abs(((a >> 8) & 0xFF) - ((b >> 8) & 0xFF)) <= Tolerance &&
        Math.Abs((a & 0xFF) - (b & 0xFF)) <= Tolerance;

    /// <summary>O quadradinho com o canto de cima/esquerda em (x, y) está vazio?</summary>
    static bool IsEmpty(int[] px, int stride, int w, int h, int[] t, int x, int y)
    {
        if (x < 0 || y < 0 || x + SlotSize > w || y + SlotSize > h) return false;
        // filtro rápido: borda da esquerda, meio e borda da direita, na linha do meio
        int mid = (y + SlotSize / 2) * stride;
        int tm = SlotSize / 2 * SlotSize;
        if (!Near(px[mid + x], t[tm]) || !Near(px[mid + x + SlotSize / 2], t[tm + SlotSize / 2]) ||
            !Near(px[mid + x + SlotSize - 1], t[tm + SlotSize - 1])) return false;
        int miss = 0;
        for (int dy = 0; dy < SlotSize; dy++)
        {
            int row = (y + dy) * stride + x, trow = dy * SlotSize;
            for (int dx = 0; dx < SlotSize; dx++)
                if (!Near(px[row + dx], t[trow + dx]) && ++miss > MaxMiss) return false;
        }
        return true;
    }

    /// <summary>Canto de cima/esquerda de cada quadradinho vazio no print.</summary>
    static HashSet<Point> EmptySlots(int[] px, int stride, int w, int h, int[] t)
    {
        var found = new HashSet<Point>();
        for (int y = 0; y + SlotSize <= h; y++)
            for (int x = 0; x + SlotSize <= w; x++)
                if (IsEmpty(px, stride, w, h, t, x, y)) found.Add(new Point(x, y));
        return found;
    }

    /// <summary>Canto de cima/esquerda do primeiro quadradinho de uma backpack toda vazia (null se não tiver).</summary>
    public static Point? FindEmpty(Bitmap shot)
    {
        if (Template() is not { } t) return null;
        var (px, stride) = ImageFinder.Pixels(shot);
        var slots = EmptySlots(px, stride, shot.Width, shot.Height, t);
        foreach (var o in slots.OrderBy(p => p.Y).ThenBy(p => p.X))
        {
            bool all = true;
            for (int r = 0; r < Rows && all; r++)
                for (int c = 0; c < Cols && all; c++)
                    all = slots.Contains(new Point(o.X + c * Pitch, o.Y + r * Pitch));
            if (all) return o;
        }
        return null;
    }

    /// <summary>
    /// Backpack para guardar blank runes: uma em que cada quadradinho está vazio ou tem uma blank rune (centros em
    /// <paramref name="blanks"/>), com pelo menos um vazio. Entre elas, a que já tem mais blank runes (assim continua
    /// a que estava enchendo, mesmo depois de reabrir o programa); sem nenhuma começada, uma toda vazia.
    /// Devolve o canto do primeiro quadradinho, ou null.
    /// </summary>
    public static Point? FindFillable(Bitmap shot, IReadOnlyList<Point> blanks)
    {
        Point? best = null;
        int bestBlanks = -1;
        foreach (var (o, n, empty) in BlankBackpacks(shot, blanks))
        {
            if (empty == 0 || n <= bestBlanks) continue;
            best = o;
            bestBlanks = n;
        }
        return best;
    }

    /// <summary>
    /// Backpacks só de blank runes: cada um dos 20 quadradinhos vazio ou com blank rune (inclusive as cheias, com 20
    /// blank runes, e as vazias). Devolve o canto do primeiro quadradinho, quantas blank runes e quantos vazios.
    /// Blank rune fora delas está "solta" (ex.: na mochila principal, junto com outras coisas).
    /// </summary>
    public static List<(Point Origin, int Blanks, int Empty)> BlankBackpacks(Bitmap shot, IReadOnlyList<Point> blanks)
    {
        var list = new List<(Point, int, int)>();
        if (Template() is not { } t) return list;
        var (px, stride) = ImageFinder.Pixels(shot);
        var slots = EmptySlots(px, stride, shot.Width, shot.Height, t);
        bool HasBlank(int x, int y) => blanks.Any(b => Math.Abs(b.X - (x + SlotSize / 2)) < 12 && Math.Abs(b.Y - (y + SlotSize / 2)) < 12);
        // pontos de partida: quadradinhos vazios e quadradinhos com blank rune
        var seeds = slots.Concat(blanks.Select(b => new Point(b.X - SlotSize / 2, b.Y - SlotSize / 2))).ToList();
        var tried = new HashSet<Point>();
        var taken = new List<Rectangle>();
        foreach (var e in seeds.OrderBy(p => p.Y).ThenBy(p => p.X))
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    var o = new Point(e.X - c * Pitch, e.Y - r * Pitch); // e é o quadradinho (c, r) desta backpack
                    if (!tried.Add(o)) continue;
                    int n = 0, empty = 0;
                    bool ok = true;
                    for (int rr = 0; rr < Rows && ok; rr++)
                        for (int cc = 0; cc < Cols && ok; cc++)
                        {
                            int x = o.X + cc * Pitch, y = o.Y + rr * Pitch;
                            if (slots.Contains(new Point(x, y))) { empty++; continue; }
                            if (HasBlank(x, y)) n++; else ok = false;
                        }
                    if (!ok) continue;
                    var area = Area(o);
                    if (taken.Any(a => a.IntersectsWith(area))) continue; // a mesma backpack já entrou
                    taken.Add(area);
                    list.Add((o, n, empty));
                }
        return list;
    }

    /// <summary>
    /// Primeiro quadradinho vazio da backpack que começa em <paramref name="origin"/> (centro dele), ou null se
    /// ela encheu (ou foi fechada/arrastada: aí não tem mais quadradinho vazio onde ela estava).
    /// </summary>
    public static Point? FreeSlot(Bitmap shot, Point origin)
    {
        if (Template() is not { } t) return null;
        var (px, stride) = ImageFinder.Pixels(shot);
        for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Cols; c++)
            {
                int x = origin.X + c * Pitch, y = origin.Y + r * Pitch;
                if (IsEmpty(px, stride, shot.Width, shot.Height, t, x, y)) return new Point(x + SlotSize / 2, y + SlotSize / 2);
            }
        return null;
    }

    /// <summary>A área dos 20 quadradinhos da backpack que começa em <paramref name="origin"/>.</summary>
    public static Rectangle Area(Point origin) =>
        new(origin.X, origin.Y, (Cols - 1) * Pitch + SlotSize, (Rows - 1) * Pitch + SlotSize);
}
