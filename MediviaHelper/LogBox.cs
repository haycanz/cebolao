namespace MediviaHelper;

/// <summary>
/// Lista do log que quebra as mensagens compridas em várias linhas (sem barra de rolagem lateral).
/// Cada item é "HH:mm:ss  mensagem"; as linhas de continuação ficam alinhadas depois do horário.
/// </summary>
internal class LogBox : ListBox
{
    const int Gap = 2; // espaço entre um item e outro
    int _measuredWidth;

    /// <summary>Linha de destaque: a mensagem é desenhada em negrito com um degradê laranja animado.</summary>
    public sealed record FancyLine(string Text) { public override string ToString() => Text; }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool InvalidateRect(IntPtr hWnd, ref Native.RECT rect, bool erase);

    public LogBox()
    {
        DrawMode = DrawMode.OwnerDrawVariable;
        IntegralHeight = false;
        HorizontalScrollbar = false;
        OrangeGradient.Tick += AnimateFancy; // repinta só as linhas de destaque visíveis
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) OrangeGradient.Tick -= AnimateFancy;
        base.Dispose(disposing);
    }

    void AnimateFancy()
    {
        if (!IsHandleCreated || !Visible || Items.Count == 0) return;
        for (int i = TopIndex; i < Items.Count; i++)
        {
            var r = GetItemRectangle(i);
            if (r.Top > ClientSize.Height) break;
            if (Items[i] is not FancyLine) continue;
            var rc = new Native.RECT(r.Left, r.Top, r.Right, r.Bottom);
            InvalidateRect(Handle, ref rc, false); // sem apagar o fundo antes: não pisca
        }
    }

    Font? _bold;
    Font BoldFont => _bold != null && _bold.Size == Font.Size && _bold.FontFamily.Equals(Font.FontFamily) ? _bold : (_bold = new Font(Font, FontStyle.Bold));

    int TextWidth => Math.Max(40, ClientSize.Width - 6);

    static (string Time, string Msg) Split(string s) =>
        s.Length > 10 && s[8] == ' ' && s[9] == ' ' ? (s[..10], s[10..]) : ("", s);

    int PrefixWidth(Graphics? g, string time) =>
        time.Length == 0 ? 0 : TextRenderer.MeasureText(time, Font, Size.Empty, TextFormatFlags.NoPadding).Width;

    const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.TextBoxControl;

    protected override void OnMeasureItem(MeasureItemEventArgs e)
    {
        base.OnMeasureItem(e);
        if (e.Index < 0 || e.Index >= Items.Count) return;
        var (time, msg) = Split(GetItemText(Items[e.Index]) ?? "");
        int pw = PrefixWidth(e.Graphics, time);
        int w = Math.Max(20, TextWidth - pw);
        int h = Items[e.Index] is FancyLine
            ? (int)Math.Ceiling(e.Graphics.MeasureString(msg.Length == 0 ? " " : msg, BoldFont, w, OrangeGradient.Format).Height)
            : TextRenderer.MeasureText(e.Graphics, msg.Length == 0 ? " " : msg, Font, new Size(w, 0), Wrap).Height;
        e.ItemHeight = Math.Min(255, Math.Max(Font.Height, h) + Gap); // 255: limite do Windows por item
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count || e.Bounds.Width <= 0 || e.Bounds.Height <= 0) { Theme.DrawItemBack(e, this); return; }
        // desenha a linha numa imagem do tamanho dela e copia de uma vez (a linha animada não pisca).
        // Coordenadas locais (0,0): o TextRenderer ignora deslocamentos do Graphics.
        // Imagem sem transparência: com transparência o Windows desliga a suavização do texto (ClearType) e as letras serrilham.
        using var bmp = new Bitmap(e.Bounds.Width, e.Bounds.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        using (var g = Graphics.FromImage(bmp))
            DrawLine(new DrawItemEventArgs(g, e.Font, new Rectangle(Point.Empty, e.Bounds.Size), e.Index, e.State, e.ForeColor, e.BackColor));
        e.Graphics.DrawImageUnscaled(bmp, e.Bounds.Location);
    }

    void DrawLine(DrawItemEventArgs e)
    {
        Theme.DrawItemBack(e, this);
        var (time, msg) = Split(GetItemText(Items[e.Index]) ?? "");
        var color = Theme.ItemText(e);
        int x = e.Bounds.X + 3, y = e.Bounds.Y + Gap / 2;
        int pw = PrefixWidth(e.Graphics, time);
        if (time.Length > 0)
            TextRenderer.DrawText(e.Graphics, time, Font, new Point(x, y), Theme.IsMedivia && (e.State & DrawItemState.Selected) == 0 ? Theme.MOrange : color, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        var rect = new Rectangle(x + pw, y, Math.Max(20, TextWidth - pw), e.Bounds.Height - Gap);
        if (Items[e.Index] is FancyLine)
        {
            OrangeGradient.DrawString(e.Graphics, msg, BoldFont, rect); // degradê laranja animado
        }
        else TextRenderer.DrawText(e.Graphics, msg, Font, rect, color, Wrap);
    }

    /// <summary>A última linha está visível (o usuário não rolou para ver coisas antigas)?</summary>
    public bool AtEnd => Items.Count == 0 || GetItemRectangle(Items.Count - 1).Bottom <= ClientSize.Height + 2;

    /// <summary>Rola para mostrar o fim da lista.</summary>
    public void ScrollToEnd()
    {
        if (Items.Count == 0) return;
        int h = 0, i = Items.Count - 1;
        for (; i >= 0; i--)
        {
            h += GetItemHeight(i);
            if (h > ClientSize.Height) { i++; break; }
        }
        TopIndex = Math.Clamp(i, 0, Items.Count - 1);
    }

    /// <summary>Mudou a largura: mede de novo (as quebras de linha mudam).</summary>
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (!IsHandleCreated || ClientSize.Width == _measuredWidth || ClientSize.Width <= 0) return;
        _measuredWidth = ClientSize.Width;
        Remeasure();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        if (IsHandleCreated) Remeasure();
    }

    void Remeasure()
    {
        if (Items.Count == 0) { Invalidate(); return; }
        bool atEnd = AtEnd;
        int top = TopIndex;
        var items = Items.Cast<object>().ToArray();
        BeginUpdate();
        Items.Clear();
        Items.AddRange(items); // OwnerDrawVariable só mede ao adicionar
        if (atEnd) ScrollToEnd(); else TopIndex = Math.Min(top, Items.Count - 1);
        EndUpdate();
    }
}
