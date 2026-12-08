using System.Drawing.Imaging;

namespace MediviaHelper;

/// <summary>Resultado de checar a cor de uma regra num print da janela.</summary>
/// <param name="Ok">false se não deu para checar (pixel/área fora da janela).</param>
/// <param name="Match">a cor "apareceu": pixel bate (modo pixel) ou pelo menos MinMatches pixels batem (modo área).</param>
/// <param name="Count">quantos pixels bateram.</param>
/// <param name="At">onde a cor foi achada (para clicar); null se não achou.</param>
/// <param name="Sample">cor para mostrar (a do pixel, ou a de onde achou).</param>
/// <param name="MatchIndex">qual cor da lista bateu (0 = primeira), -1 se nenhuma.</param>
public record CheckResult(bool Ok, bool Match, int Count, Point? At, Color Sample, int MatchIndex, string? Error = null);

public static class ColorCheck
{
    public static CheckResult Evaluate(KeyRule r, Bitmap shot)
    {
        if (!r.SearchInArea)
        {
            if (r.PixelX < 0 || r.PixelY < 0 || r.PixelX >= shot.Width || r.PixelY >= shot.Height)
                return new CheckResult(false, false, 0, null, Color.Black, -1, "Pixel fora da janela.");
            var c = shot.GetPixel(r.PixelX, r.PixelY);
            int mi = r.MatchIndex(c);
            return new CheckResult(true, mi >= 0, mi >= 0 ? 1 : 0, new Point(r.PixelX, r.PixelY), c, mi);
        }

        var area = Rectangle.Intersect(r.SearchRect, new Rectangle(0, 0, shot.Width, shot.Height));
        if (area.Width <= 0 || area.Height <= 0)
            return new CheckResult(false, false, 0, null, Color.Black, -1, "Área de busca fora da janela.");
        var (count, center) = CountInArea(shot, area, r.AllColors, r.Tolerance);
        bool match = count >= Math.Max(1, r.MinMatches);
        Point? at = center;
        var sample = at is { } a ? shot.GetPixel(a.X, a.Y) : shot.GetPixel(area.X + area.Width / 2, area.Y + area.Height / 2);
        int idx = at is not null ? r.MatchIndex(sample) : -1;
        return new CheckResult(true, match, count, match ? at : null, sample, idx);
    }

    /// <summary>
    /// Conta os pixels da área que batem com alguma das cores (dentro da tolerância) e devolve também o pixel
    /// achado mais perto do "centro" dos achados (cai em cima do objeto, não numa borda).
    /// </summary>
    public static (int Count, Point? Center) CountInArea(Bitmap shot, Rectangle area, IEnumerable<string> colors, int tol)
    {
        area = Rectangle.Intersect(area, new Rectangle(0, 0, shot.Width, shot.Height));
        if (area.Width <= 0 || area.Height <= 0) return (0, null);
        var refs = colors.Select(h => { try { return ColorTranslator.FromHtml(h); } catch { return Color.Black; } }).ToArray();
        var matches = new List<Point>();
        long sumX = 0, sumY = 0;

        var data = shot.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var row = new byte[area.Width * 4];
            for (int y = 0; y < area.Height; y++)
            {
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                for (int x = 0; x < area.Width; x++)
                {
                    int b = row[x * 4], g = row[x * 4 + 1], rr = row[x * 4 + 2];
                    foreach (var c in refs)
                    {
                        if (Math.Abs(rr - c.R) <= tol && Math.Abs(g - c.G) <= tol && Math.Abs(b - c.B) <= tol)
                        {
                            var p = new Point(area.X + x, area.Y + y);
                            matches.Add(p);
                            sumX += p.X; sumY += p.Y;
                            break;
                        }
                    }
                }
            }
        }
        finally { shot.UnlockBits(data); }

        if (matches.Count == 0) return (0, null);
        double cx = sumX / (double)matches.Count, cy = sumY / (double)matches.Count;
        return (matches.Count, matches.MinBy(p => (p.X - cx) * (p.X - cx) + (p.Y - cy) * (p.Y - cy)));
    }

    /// <summary>Condição extra da regra: quantos pixels da cor exigida há na área e se isso basta.</summary>
    public static (bool Ok, int Count) CheckRequire(KeyRule r, Bitmap shot)
    {
        var (count, _) = CountInArea(shot, r.RequireRect, r.RequireColors, r.Tolerance);
        return (count >= Math.Max(1, r.RequireMinMatches), count);
    }
}
