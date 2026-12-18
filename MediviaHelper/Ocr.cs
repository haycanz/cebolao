using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace MediviaHelper;

/// <summary>
/// Lê texto de um pedaço do print usando o leitor de texto (OCR) que já vem no Windows 10/11.
/// Usado só para ler o texto das hotkeys na janela do Ctrl+K.
/// </summary>
internal static class Ocr
{
    /// <summary>Uma linha lida: o texto e onde ela está (coordenadas do print).</summary>
    public record Line(string Text, Rectangle Bounds);

    static OcrEngine? _engine;

    /// <summary>
    /// O leitor do Windows faz uma leitura por vez ("another RecognizeAsync operation is already running"): com dois
    /// personagens (ou a janela de regras lendo a mana junto), as leituras esperam a vez nesta fila.
    /// </summary>
    static readonly SemaphoreSlim Turn = new(1, 1);

    static OcrEngine? Engine => _engine ??=
        OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("en-US"))
        ?? OcrEngine.TryCreateFromUserProfileLanguages();

    public static bool Available => Engine != null;

    /// <summary>Lê as linhas de texto da área <paramref name="area"/> do print (ampliada 2x, que lê melhor).</summary>
    /// <param name="whiteText">o texto é branco em cima de uma barra colorida (vida/mana): deixa só as letras brancas, em preto no branco.</param>
    /// <param name="scale">quanto ampliar antes de ler (2 ou 3 costuma ler melhor que o tamanho original).</param>
    public static async Task<List<Line>> ReadAsync(Bitmap shot, Rectangle area, bool whiteText = false, int scale = 2)
    {
        var result = new List<Line>();
        var engine = Engine;
        area = Rectangle.Intersect(area, new Rectangle(0, 0, shot.Width, shot.Height));
        if (engine == null || area.Width <= 0 || area.Height <= 0) return result;

        using var big = new Bitmap(area.Width * scale, area.Height * scale, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(big))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(shot, new Rectangle(0, 0, big.Width, big.Height), area, GraphicsUnit.Pixel);
        }
        var data = big.LockBits(new Rectangle(0, 0, big.Width, big.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        byte[] bytes;
        try
        {
            bytes = new byte[data.Stride * big.Height];
            Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
        }
        finally { big.UnlockBits(data); }
        // o print não tem transparência: força alfa opaco
        for (int i = 3; i < bytes.Length; i += 4) bytes[i] = 255;
        if (whiteText)
            for (int i = 0; i < bytes.Length; i += 4)
            {
                // branco/cinza claro (os 3 canais altos) = letra; o resto (azul, vermelho, fundo) = papel
                int min = Math.Min(bytes[i], Math.Min(bytes[i + 1], bytes[i + 2]));
                byte v = min >= 150 ? (byte)0 : (byte)255;
                bytes[i] = bytes[i + 1] = bytes[i + 2] = v;
            }

        using var sb = SoftwareBitmap.CreateCopyFromBuffer(bytes.AsBuffer(), BitmapPixelFormat.Bgra8, big.Width, big.Height, BitmapAlphaMode.Premultiplied);
        OcrResult res;
        await Turn.WaitAsync();
        try { res = await engine.RecognizeAsync(sb); }
        finally { Turn.Release(); }
        foreach (var l in res.Lines)
        {
            if (l.Words.Count == 0) continue;
            double x0 = l.Words.Min(w => w.BoundingRect.X), y0 = l.Words.Min(w => w.BoundingRect.Y);
            double x1 = l.Words.Max(w => w.BoundingRect.X + w.BoundingRect.Width), y1 = l.Words.Max(w => w.BoundingRect.Y + w.BoundingRect.Height);
            result.Add(new Line(l.Text, new Rectangle(area.X + (int)(x0 / scale), area.Y + (int)(y0 / scale),
                                                      (int)Math.Ceiling((x1 - x0) / scale), (int)Math.Ceiling((y1 - y0) / scale))));
        }
        return result;
    }
}
