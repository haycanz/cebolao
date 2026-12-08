namespace MediviaHelper;

/// <summary>
/// Faixa piscando no rodapé das janelas de um personagem. Padrão: "MINIMIZADA" em vermelho/amarelo;
/// também usada para o aviso azul de "sem blank rune".
/// </summary>
internal class FocusAlertForm : Form
{
    static readonly Color Red = Color.FromArgb(220, 20, 20);
    static readonly Color Yellow = Color.FromArgb(255, 210, 0);
    readonly Label _label;
    readonly Color _onBack, _offBack, _onText, _offText;
    bool? _blink;

    /// <summary>Faixa azul clara (ex.: "char sem blank rune").</summary>
    public static FocusAlertForm Blue(Action onClick, string text) =>
        new(onClick, text, Color.FromArgb(30, 144, 255), Color.FromArgb(170, 220, 255), Color.White, Color.Black);

    public FocusAlertForm(Action onClick, string text = "⚠ MINIMIZADA · IMAGEM CONGELADA ⚠",
                          Color? onBack = null, Color? offBack = null, Color? onText = null, Color? offText = null)
    {
        _onBack = onBack ?? Red; _offBack = offBack ?? Yellow;
        _onText = onText ?? Color.White; _offText = offText ?? Color.Black;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;

        _label = new Label
        {
            Dock = DockStyle.Fill,
            Text = text,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            Cursor = Cursors.Hand,
        };
        _label.Click += (_, _) => onClick();
        Controls.Add(_label);
        SetBlink(true);
    }

    public void SetBlink(bool on)
    {
        if (_blink == on) return;
        _blink = on;
        _label.BackColor = on ? _onBack : _offBack;
        _label.ForeColor = on ? _onText : _offText;
    }

    /// <summary>Garante que a faixa fique por cima das réplicas e da barra de tarefas.</summary>
    public void KeepOnTop() => Native.BringToTopmost(Handle);

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST;
            return cp;
        }
    }
}
