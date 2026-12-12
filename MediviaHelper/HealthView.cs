namespace MediviaHelper;

/// <summary>
/// Mostra ao vivo a vida, a mana e a capacity de um personagem (da janela "Health" do jogo), embaixo do nome dele no
/// "Auto cast". A imagem é a do próprio Windows (miniatura ao vivo, como as réplicas): três faixas recortadas da
/// janela Health, uma embaixo da outra (sem a barra de título e sem a barra amarela).
/// De tempos em tempos procura o título "Health" na janela do jogo, para seguir se ela mudar de lugar.
/// </summary>
internal sealed class HealthView : Control
{
    public IntPtr SourceHwnd { get; }

    // a partir do canto de cima/esquerda do título "Health": borda de fora da janela Health
    const int LeftDx = -23, TopDy = -3;
    static readonly Size Fallback = new(190, 100);
    // faixas mostradas, a partir do título "Health": (linha de cima, altura)
    static readonly (int Dy, int H)[] Strips = { (18, 19), (38, 19), (77, 18) }; // vida, mana, capacity
    static int StripsHeight => Strips.Sum(s => s.H);
    static readonly Color Border = Color.FromArgb(70, 70, 70);

    readonly IntPtr[] _thumbs = new IntPtr[Strips.Length];
    Rectangle? _src;           // janela Health, em pixels da área cliente do jogo
    bool _busy, _missing;
    readonly System.Windows.Forms.Timer _find = new() { Interval = 3000 };
    readonly List<Control> _watched = new();

    public HealthView(IntPtr sourceHwnd)
    {
        SourceHwnd = sourceHwnd;
        Size = new Size(Fallback.Width - 2, StripsHeight);
        Margin = new Padding(3, 0, 3, 3);
        DoubleBuffered = true;
        _find.Tick += (_, _) => Locate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WatchAncestors();
        _find.Start();
        Locate();
    }

    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);
        if (IsHandleCreated) WatchAncestors();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _find.Stop();
            _find.Dispose();
            Unwatch();
        }
        Unregister();
        base.Dispose(disposing);
    }

    // ---------------------------------------------------------------- onde fica a janela Health no jogo
    async void Locate()
    {
        if (_busy || IsDisposed) return;
        _busy = true;
        var last = _src;
        try
        {
            var found = await Task.Run(() => Find(SourceHwnd, last));
            if (IsDisposed) return;
            if (found is { } r)
            {
                _missing = false;
                _src = r;
                var size = new Size(r.Width - 2, StripsHeight); // sem as bordas da esquerda e da direita
                if (Size != size) Size = size;
            }
            else if (found == null && Native.IsWindow(SourceHwnd) && !Native.IsIconic(SourceHwnd))
            {
                _missing = true; // jogo aberto e à vista, mas sem a janela Health
                _src = null;
            }
            UpdateThumb();
            Invalidate();
        }
        catch { /* tenta de novo no próximo ciclo */ }
        finally { _busy = false; }
    }

    /// <summary>Retângulo da janela Health na área cliente do jogo; null se não achou (ou o jogo está minimizado).</summary>
    static Rectangle? Find(IntPtr hwnd, Rectangle? last)
    {
        if (ImageFinder.Load(ManaReader.AnchorPath) is not { } finder) return null;
        using var shot = Native.CaptureClient(hwnd);
        if (shot == null) return last; // minimizado: fica com o último lugar conhecido
        // primeiro onde estava (rápido); se saiu de lá, procura na janela toda
        Point? a = null;
        if (last is { } l)
        {
            var near = Rectangle.Inflate(new Rectangle(l.X - LeftDx, l.Y - TopDy, 60, 30), 8, 8);
            near.Intersect(new Rectangle(Point.Empty, shot.Size));
            if (near.Width > 0 && near.Height > 0) a = finder.Find(shot, near);
        }
        a ??= finder.Find(shot);
        if (a is not { } p) return null;

        int left = p.X + LeftDx, top = p.Y + TopDy;
        if (left < 0 || top < 0 || left >= shot.Width || top >= shot.Height) return null;
        // largura: a borda de cima vai até o canto da direita
        int right = left;
        while (right + 1 < shot.Width && Near(shot.GetPixel(right + 1, top))) right++;
        int width = right - left + 1;
        // altura: descendo pelo meio, a primeira linha da borda de baixo depois da capacity
        int x = Math.Min(p.X + 50, shot.Width - 1), bottom = -1;
        for (int y = p.Y + 80; y < Math.Min(shot.Height, p.Y + 200); y++)
            if (Near(shot.GetPixel(x, y))) { bottom = y; break; }
        int height = bottom > 0 ? bottom - top + 1 : Fallback.Height;
        if (width < 120 || width > 600) width = Fallback.Width;
        return new Rectangle(left, top, Math.Min(width, shot.Width - left), Math.Min(height, shot.Height - top));
    }

    static bool Near(Color c) =>
        Math.Abs(c.R - Border.R) <= 10 && Math.Abs(c.G - Border.G) <= 10 && Math.Abs(c.B - Border.B) <= 10;

    // ---------------------------------------------------------------- miniatura ao vivo
    void Register()
    {
        if (FindForm() is not { IsHandleCreated: true } form || !Native.IsWindow(SourceHwnd)) return;
        for (int i = 0; i < _thumbs.Length; i++)
            if (_thumbs[i] == IntPtr.Zero && Native.DwmRegisterThumbnail(form.Handle, SourceHwnd, out _thumbs[i]) != 0)
                _thumbs[i] = IntPtr.Zero;
    }

    void Unregister()
    {
        for (int i = 0; i < _thumbs.Length; i++)
        {
            if (_thumbs[i] == IntPtr.Zero) continue;
            Native.DwmUnregisterThumbnail(_thumbs[i]);
            _thumbs[i] = IntPtr.Zero;
        }
    }

    void HideAll()
    {
        foreach (var t in _thumbs) Hide(t);
    }

    static void Hide(IntPtr thumb)
    {
        if (thumb == IntPtr.Zero) return;
        var off = new Native.DWM_THUMBNAIL_PROPERTIES { dwFlags = Native.DWM_TNP_VISIBLE, fVisible = false };
        Native.DwmUpdateThumbnailProperties(thumb, ref off);
    }

    /// <summary>Põe as três faixas em cima deste controle (cortando o que estiver fora da parte visível).</summary>
    void UpdateThumb()
    {
        if (IsDisposed || !IsHandleCreated) return;
        if (_src is not { } src || _missing || !Visible) { HideAll(); return; }
        if (FindForm() is not { } form) return;
        Register();
        // parte deste controle que dá para ver na janela principal
        var area = form.RectangleToClient(RectangleToScreen(ClientRectangle));
        var visible = area;
        for (Control? c = Parent; c != null && c != form; c = c.Parent)
            visible.Intersect(form.RectangleToClient(c.RectangleToScreen(c.ClientRectangle)));
        int anchorY = src.Y - TopDy, y = area.Y;
        for (int i = 0; i < Strips.Length; i++)
        {
            var thumb = _thumbs[i];
            var (dy, h) = Strips[i];
            var dest = new Rectangle(area.X, y, src.Width - 2, h);
            y += h;
            if (thumb == IntPtr.Zero) continue;
            var shown = Rectangle.Intersect(dest, visible);
            if (shown.Width <= 0 || shown.Height <= 0) { Hide(thumb); continue; }
            int sx = src.X + 1 + (shown.X - dest.X), sy = anchorY + dy + (shown.Y - dest.Y);
            var props = new Native.DWM_THUMBNAIL_PROPERTIES
            {
                dwFlags = Native.DWM_TNP_RECTDESTINATION | Native.DWM_TNP_RECTSOURCE |
                          Native.DWM_TNP_VISIBLE | Native.DWM_TNP_SOURCECLIENTAREAONLY | Native.DWM_TNP_OPACITY,
                rcDestination = new Native.RECT(shown.Left, shown.Top, shown.Right, shown.Bottom),
                rcSource = new Native.RECT(sx, sy, sx + shown.Width, sy + shown.Height),
                opacity = 255,
                fVisible = true,
                fSourceClientAreaOnly = true,
            };
            Native.DwmUpdateThumbnailProperties(thumb, ref props);
        }
    }

    // a miniatura é desenhada pela janela principal: precisa acompanhar quando este controle (ou quem o contém) mexe
    void WatchAncestors()
    {
        Unwatch();
        for (Control? c = this; c != null; c = c.Parent)
        {
            c.LocationChanged += OnMoved;
            c.SizeChanged += OnMoved;
            c.VisibleChanged += OnMoved;
            _watched.Add(c);
        }
    }

    void Unwatch()
    {
        foreach (var c in _watched)
        {
            c.LocationChanged -= OnMoved;
            c.SizeChanged -= OnMoved;
            c.VisibleChanged -= OnMoved;
        }
        _watched.Clear();
    }

    void OnMoved(object? s, EventArgs e) => UpdateThumb();

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!_missing && _src != null) return; // a miniatura cobre tudo
        var text = _missing ? "Abra a janela Health no jogo" : "Procurando...";
        using (var p = new Pen(Theme.IsMedivia ? Theme.MBorder : SystemColors.ControlDark))
            e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        TextRenderer.DrawText(e.Graphics, text, Font, ClientRectangle, Theme.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
    }
}
