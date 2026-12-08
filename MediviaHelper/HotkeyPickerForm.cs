namespace MediviaHelper;

/// <summary>Atalho global: tecla + modificadores (Ctrl/Alt/Shift), gravado como texto, ex.: "Ctrl+Shift+F9".</summary>
public static class Hotkey
{
    /// <summary>Lê "Ctrl+Alt+F9" (ou "Pause"). Texto inválido = Pause.</summary>
    public static Keys Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Keys.Pause;
        Keys mods = Keys.None, key = Keys.None;
        foreach (var part in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (part.ToLowerInvariant())
            {
                case "ctrl": case "control": mods |= Keys.Control; break;
                case "alt": mods |= Keys.Alt; break;
                case "shift": mods |= Keys.Shift; break;
                default:
                    if (!Enum.TryParse(part, true, out key)) return Keys.Pause;
                    break;
            }
        }
        return key == Keys.None || IsModifierKey(key) ? Keys.Pause : key | mods;
    }

    public static string Format(Keys k)
    {
        var parts = new List<string>();
        if (k.HasFlag(Keys.Control)) parts.Add("Ctrl");
        if (k.HasFlag(Keys.Alt)) parts.Add("Alt");
        if (k.HasFlag(Keys.Shift)) parts.Add("Shift");
        parts.Add((k & Keys.KeyCode).ToString());
        return string.Join("+", parts);
    }

    public static uint Modifiers(Keys k) =>
        (k.HasFlag(Keys.Control) ? Native.MOD_CONTROL : 0) |
        (k.HasFlag(Keys.Alt) ? Native.MOD_ALT : 0) |
        (k.HasFlag(Keys.Shift) ? Native.MOD_SHIFT : 0) |
        Native.MOD_NOREPEAT; // segurar a tecla não fica liga/desliga sem parar

    public static uint VirtualKey(Keys k) => (uint)(k & Keys.KeyCode);

    public static bool IsModifierKey(Keys code) => code is Keys.ControlKey or Keys.LControlKey or Keys.RControlKey
        or Keys.ShiftKey or Keys.LShiftKey or Keys.RShiftKey or Keys.Menu or Keys.LMenu or Keys.RMenu
        or Keys.LWin or Keys.RWin;

    /// <summary>Teclas de digitar: sozinhas viram atalho global e o jogo/chat deixa de recebê-las.</summary>
    public static bool NeedsModifier(Keys code) =>
        code is >= Keys.A and <= Keys.Z or >= Keys.D0 and <= Keys.D9
            or Keys.Space or Keys.Enter or Keys.Back or Keys.Tab or Keys.Escape
            or >= Keys.Oem1 and <= Keys.Oem102 or Keys.OemMinus or Keys.Oemplus or Keys.Oemcomma or Keys.OemPeriod;
}

/// <summary>Janelinha "aperte a nova tecla" para o atalho de liga/desliga todos.</summary>
internal class HotkeyPickerForm : Form
{
    readonly Label _shown, _hint;
    readonly Button _ok;
    public Keys Result { get; private set; }

    public HotkeyPickerForm(Keys current)
    {
        Result = current;
        Text = "Tecla liga/desliga todos";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 9f);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        KeyPreview = true;

        var table = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Padding = new Padding(14), Dock = DockStyle.Fill };
        table.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new Size(340, 0),
            Text = "Aperte a nova tecla (pode combinar com Ctrl, Alt ou Shift).\nEla funciona em qualquer janela, até com o jogo na frente.",
        });
        _shown = new Label
        {
            AutoSize = false, Size = new Size(340, 40), TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI", 14f, FontStyle.Bold), BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(3, 10, 3, 4), Text = Hotkey.Format(current),
        };
        table.Controls.Add(_shown);
        _hint = new Label { AutoSize = true, MaximumSize = new Size(340, 0), ForeColor = Theme.Muted, Text = " " };
        table.Controls.Add(_hint);

        var btns = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, Margin = new Padding(0, 8, 0, 0) };
        var cancel = new Button { Text = "Cancelar", AutoSize = true, DialogResult = DialogResult.Cancel };
        _ok = new Button { Text = "OK", AutoSize = true, DialogResult = DialogResult.OK };
        var reset = new Button { Text = "Voltar para Pause", AutoSize = true };
        reset.Click += (_, _) => SetKey(Keys.Pause);
        btns.Controls.AddRange(new Control[] { cancel, _ok, reset });
        table.Controls.Add(btns);
        Controls.Add(table);
        CancelButton = cancel;
        Theme.StyleForm(this);
    }

    void SetKey(Keys k)
    {
        Result = k;
        _shown.Text = Hotkey.Format(k);
        _hint.ForeColor = Theme.Muted;
        _hint.Text = "Clique em OK para usar esta tecla.";
    }

    /// <summary>Pega a tecla antes dos botões (senão Enter/Espaço/setas mexeriam nos botões).</summary>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        var code = keyData & Keys.KeyCode;
        if (Hotkey.IsModifierKey(code)) return true;          // esperando a tecla de verdade
        if (keyData == Keys.Escape) return base.ProcessCmdKey(ref msg, keyData); // Esc = cancelar
        bool hasMod = (keyData & (Keys.Control | Keys.Alt | Keys.Shift)) != 0;
        if (!hasMod && Hotkey.NeedsModifier(code))
        {
            _hint.ForeColor = Theme.Bad;
            _hint.Text = $"\"{code}\" sozinha atrapalharia digitar no jogo: use com Ctrl, Alt ou Shift (ou uma tecla como F1-F12, Pause, Insert...).";
            return true;
        }
        SetKey(keyData & (Keys.KeyCode | Keys.Control | Keys.Alt | Keys.Shift));
        return true;
    }
}
