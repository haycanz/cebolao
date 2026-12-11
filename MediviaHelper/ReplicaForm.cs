namespace MediviaHelper;

/// <summary>
/// Janela "sempre no topo" que mostra, ao vivo, uma região de outra janela (DWM thumbnail).
/// - Sem barra de título: só a imagem.
/// - A réplica "principal" (a maior região de cada personagem) tem uma barrinha flutuante no canto (salvar · travar · editar).
/// - Clique (sem arrastar) na imagem => vai para a janela de origem (opcional).
/// - Arrastar => move. Canto inferior direito => redimensiona (mantém proporção).
/// - Botão direito => menu.
/// </summary>
public class ReplicaForm : Form
{
    readonly AppConfig _cfg;
    IntPtr _thumb = IntPtr.Zero;

    public IntPtr SourceHwnd { get; private set; }
    public string WindowTitle { get; private set; }
    public RegionDef CropRegion { get; private set; }

    /// <summary>Se true, esta réplica mostra a barrinha de botões (é a maior região do personagem).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool IsPrimary { get; set; }

    /// <summary>Todas as réplicas que se movem juntas quando a posição está travada.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Func<IEnumerable<ReplicaForm>>? GetGroup { get; set; }

    public event Action<ReplicaForm>? LayoutChanged;
    public event Action? ShowMainRequested;
    public event Action? SettingsChanged;
    public event Action? SaveRequested;
    public event Action<ReplicaForm>? ResetRequested;
    public event Action<ReplicaForm>? EditRequested;
    /// <summary>Disparado enquanto a réplica é arrastada sozinha (para alinhar as outras ao vivo).</summary>
    public event Action<ReplicaForm>? Moving;

    bool _dirty;

    readonly ContextMenuStrip _menu;
    GoButtonForm? _goForm;

    // arraste
    bool _mouseDown;
    bool _dragging;
    Point _downScreen;
    Point _downLocation;
    Dictionary<ReplicaForm, Point>? _groupStart; // posições iniciais ao arrastar em grupo
    bool _ctrlAtDown;  // Ctrl estava pressionado no clique (lido da própria mensagem do mouse)
    bool _ctrlDrag;    // travado + Ctrl: move só os recortes deste personagem

    public ReplicaForm(AppConfig cfg, IntPtr source, string windowTitle, RegionDef region)
    {
        _cfg = cfg;
        SourceHwnd = source;
        WindowTitle = windowTitle;
        CropRegion = region;

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Theme.IsMedivia ? Theme.MBorderLight : Color.FromArgb(24, 24, 24); // Medivia: vira a borda fina
        MinimumSize = new Size(24, 24);
        DoubleBuffered = true;
        Text = $"{windowTitle} - {region.Name}";

        _menu = BuildMenu();
        Theme.StyleMenu(_menu);
        ContextMenuStrip = _menu;

        ApplySettings();
    }

    // Não rouba o foco do jogo ao clicar; não aparece no Alt+Tab.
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

    ContextMenuStrip BuildMenu()
    {
        var m = new ContextMenuStrip();
        m.Items.Add("Ir para o jogo deste personagem", null, (_, _) => Native.Activate(SourceHwnd));
        m.Items.Add(new ToolStripSeparator());

        var size = new ToolStripMenuItem("Tamanho");
        foreach (var pct in new[] { 50, 75, 100, 125, 150, 200, 300 })
            size.DropDownItems.Add($"{pct}%", null, (_, _) => SetZoom(pct / 100.0));
        m.Items.Add(size);

        // opacidade deste recorte (vale para o mesmo recorte de todos os personagens)
        var opacity = new ToolStripMenuItem("Opacidade");
        foreach (var pct in new[] { 100, 90, 80, 70, 60, 50, 40, 30, 20 })
        {
            var item = new ToolStripMenuItem($"{pct}%") { Tag = pct };
            item.Click += (_, _) => SetOpacity(pct);
            opacity.DropDownItems.Add(item);
        }
        opacity.DropDownOpening += (_, _) =>
        {
            foreach (ToolStripMenuItem it in opacity.DropDownItems) it.Checked = (int)it.Tag! == CropRegion.Opacity;
        };
        m.Items.Add(opacity);

        var go = new ToolStripMenuItem("Mostrar botões salvar/travar/editar (na maior janela)") { CheckOnClick = true };
        var click = new ToolStripMenuItem("Clicar numa janela leva para o jogo") { CheckOnClick = true };
        var lockItem = new ToolStripMenuItem("Travar posições (arrastar move todas; Ctrl+arrastar só este personagem)") { CheckOnClick = true };
        go.Click += (_, _) => { _cfg.ShowGoButton = go.Checked; SettingsChanged?.Invoke(); };
        click.Click += (_, _) => { _cfg.ClickToActivate = click.Checked; SettingsChanged?.Invoke(); };
        lockItem.Click += (_, _) => { _cfg.Locked = lockItem.Checked; SettingsChanged?.Invoke(); };
        m.Items.Add(go);
        m.Items.Add(click);
        m.Items.Add(lockItem);
        var align = new ToolStripMenuItem("Manter personagens alinhados (pela maior janela)") { CheckOnClick = true };
        align.Click += (_, _) => { _cfg.AlignCharacters = align.Checked; SettingsChanged?.Invoke(); };
        m.Items.Add(align);
        var autoOpen = new ToolStripMenuItem("Reabrir estas janelas ao abrir o programa") { CheckOnClick = true };
        autoOpen.Click += (_, _) => { _cfg.AutoOpenOnStart = autoOpen.Checked; _cfg.Save(); };
        m.Items.Add(autoOpen);
        m.Opening += (_, _) =>
        {
            go.Checked = _cfg.ShowGoButton;
            click.Checked = _cfg.ClickToActivate;
            lockItem.Checked = _cfg.Locked;
            align.Checked = _cfg.AlignCharacters;
            autoOpen.Checked = _cfg.AutoOpenOnStart;
        };

        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("💾 Salvar posições (o programa abre assim)", null, (_, _) => SaveRequested?.Invoke());
        m.Items.Add("↺ Resetar este recorte para a posição salva", null, (_, _) => ResetRequested?.Invoke(this));
        m.Items.Add("✎ Editar este recorte...", null, (_, _) => EditRequested?.Invoke(this));
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("Abrir painel principal", null, (_, _) => ShowMainRequested?.Invoke());
        m.Items.Add("Fechar esta janela", null, (_, _) => Close());
        return m;
    }

    public void ApplySettings()
    {
        Cursor = _cfg.ClickToActivate ? Cursors.Hand : Cursors.Default;
        // a região salva na config é a fonte da verdade (a desta janela pode ser uma cópia antiga)
        var saved = _cfg.Regions.FirstOrDefault(r => r.Id == CropRegion.Id);
        if (saved != null) CropRegion.Opacity = saved.Opacity;
        double op = Math.Clamp(CropRegion.Opacity, 10, 100) / 100.0;
        if (Math.Abs(Opacity - op) > 0.001) Opacity = op;
        UpdateThumbnail();
        UpdateGoButton();
    }

    /// <summary>Tamanho da janela para um zoom (mesma proporção da região).</summary>
    public Size SizeForZoom(double zoom) =>
        new((int)Math.Round(CropRegion.W * zoom), (int)Math.Round(CropRegion.H * zoom));

    void SetOpacity(int pct)
    {
        CropRegion.Opacity = pct;
        var saved = _cfg.Regions.FirstOrDefault(r => r.Id == CropRegion.Id);
        if (saved != null) saved.Opacity = pct;
        SettingsChanged?.Invoke(); // aplica em todos os personagens e salva
    }

    public void SetZoom(double zoom)
    {
        Size = SizeForZoom(zoom);
        LayoutChanged?.Invoke(this);
    }

    public void SetSource(IntPtr hwnd, string title)
    {
        SourceHwnd = hwnd;
        WindowTitle = title;
        RegisterThumbnail();
        ApplySettings();
    }

    // ---------- Barrinha de botões flutuante ----------
    // A miniatura do DWM é desenhada por cima de qualquer controle dentro da janela,
    // então o botão é uma janelinha própria, "pertencente" à réplica, posicionada no canto.
    void UpdateGoButton()
    {
        bool want = IsPrimary && _cfg.ShowGoButton && Visible;
        if (!want)
        {
            _goForm?.Hide();
            return;
        }
        if (_goForm == null || _goForm.IsDisposed)
            _goForm = new GoButtonForm(
                onToggleLock: () => { _cfg.Locked = !_cfg.Locked; SettingsChanged?.Invoke(); },
                onSave: () => SaveRequested?.Invoke(),
                onEdit: () => EditRequested?.Invoke(this),
                isLocked: () => _cfg.Locked);
        _goForm.RefreshLock();
        _goForm.SetDirty(_dirty);
        PositionGoButton();
        if (!_goForm.Visible) _goForm.Show(this);
        _goForm.KeepOnTop();
    }

    /// <summary>Traz a barrinha de botões para a frente (as outras janelas recortadas também são "sempre no topo").</summary>
    public void RaiseToolbar()
    {
        if (_goForm != null && !_goForm.IsDisposed && _goForm.Visible) _goForm.KeepOnTop();
    }

    /// <summary>Traz esta janela recortada para a frente das outras (sem foco e sem arrastar a barrinha junto).</summary>
    public void BringAbove()
    {
        if (IsHandleCreated && Visible) Native.BringToTopmost(Handle);
    }

    void PositionGoButton()
    {
        if (_goForm == null || _goForm.IsDisposed) return;
        double s = DeviceDpi / 96.0;
        var size = new Size((int)Math.Round(72 * s), (int)Math.Round(22 * s)); // 3 botões de 24
        int margin = (int)Math.Round(4 * s);
        _goForm.Bounds = new Rectangle(Right - size.Width - margin, Top + margin, size.Width, size.Height);
    }

    public void SetDirty(bool dirty)
    {
        _dirty = dirty;
        if (_goForm != null && !_goForm.IsDisposed) _goForm.SetDirty(dirty);
    }

    public void FlashSaved()
    {
        if (_goForm != null && !_goForm.IsDisposed && _goForm.Visible) _goForm.FlashSaved();
    }

    // ---------- Zoom pelo scroll do mouse ----------
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_cfg.Locked || CropRegion.W <= 0) return; // travado: tamanho fixo
        int notches = e.Delta / 120;
        if (notches == 0) notches = Math.Sign(e.Delta);
        double f = Math.Pow(1.1, notches); // scroll p/ cima = maior, p/ baixo = menor

        int newW = (int)Math.Round(Width * f);
        if (newW == Width) newW += Math.Sign(notches);
        newW = Math.Clamp(newW, 24, CropRegion.W * 8);
        int newH = (int)Math.Round(newW * (double)CropRegion.H / CropRegion.W);

        // mantém fixo o ponto que está embaixo do mouse
        double rx = e.X / (double)Math.Max(1, Width), ry = e.Y / (double)Math.Max(1, Height);
        int newX = Left + e.X - (int)Math.Round(rx * newW);
        int newY = Top + e.Y - (int)Math.Round(ry * newH);
        Bounds = new Rectangle(newX, newY, newW, newH);
        LayoutChanged?.Invoke(this);
    }

    protected override void OnLocationChanged(EventArgs e) { base.OnLocationChanged(e); PositionGoButton(); }
    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); UpdateGoButton(); }

    // ---------- Miniatura DWM ----------
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        RegisterThumbnail();
    }

    void RegisterThumbnail()
    {
        UnregisterThumbnail();
        if (!IsHandleCreated || !Native.IsWindow(SourceHwnd)) return;
        if (Native.DwmRegisterThumbnail(Handle, SourceHwnd, out _thumb) != 0)
            _thumb = IntPtr.Zero;
        UpdateThumbnail();
    }

    void UnregisterThumbnail()
    {
        if (_thumb != IntPtr.Zero)
        {
            Native.DwmUnregisterThumbnail(_thumb);
            _thumb = IntPtr.Zero;
        }
    }

    public bool HasLiveSource => _thumb != IntPtr.Zero && Native.IsWindow(SourceHwnd);

    void UpdateThumbnail()
    {
        if (_thumb == IntPtr.Zero) return;
        var props = new Native.DWM_THUMBNAIL_PROPERTIES
        {
            dwFlags = Native.DWM_TNP_RECTDESTINATION | Native.DWM_TNP_RECTSOURCE |
                      Native.DWM_TNP_VISIBLE | Native.DWM_TNP_SOURCECLIENTAREAONLY | Native.DWM_TNP_OPACITY,
            // tema Medivia: 1 px de borda em volta da imagem, como os painéis do jogo
            rcDestination = Theme.IsMedivia
                ? new Native.RECT(1, 1, ClientSize.Width - 1, ClientSize.Height - 1)
                : new Native.RECT(0, 0, ClientSize.Width, ClientSize.Height),
            rcSource = new Native.RECT(CropRegion.X, CropRegion.Y, CropRegion.X + CropRegion.W, CropRegion.Y + CropRegion.H),
            opacity = 255,
            fVisible = true,
            fSourceClientAreaOnly = true,
        };
        Native.DwmUpdateThumbnailProperties(_thumb, ref props);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdateThumbnail();
        PositionGoButton();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!HasLiveSource)
        {
            TextRenderer.DrawText(e.Graphics, "jogo não encontrado", Font, ClientRectangle,
                Color.Gray, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        UnregisterThumbnail();
        _goForm?.Close();
        base.OnFormClosed(e);
    }

    // ---------- Mouse: clique = ir para janela, arrastar = mover ----------
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        _mouseDown = true;
        _dragging = false;
        _downScreen = Cursor.Position;
        _downLocation = Location;
        // travado: arrasta todas juntas; com Ctrl, só as réplicas deste mesmo personagem
        _ctrlDrag = _cfg.Locked && _ctrlAtDown;
        _groupStart = _cfg.Locked && GetGroup != null
            ? GetGroup().Where(r => !_ctrlDrag || r.SourceHwnd == SourceHwnd).ToDictionary(r => r, r => r.Location)
            : null;
    }

    public void NotifyLayoutChanged() => LayoutChanged?.Invoke(this);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_mouseDown) return;
        var p = Cursor.Position;
        int dx = p.X - _downScreen.X, dy = p.Y - _downScreen.Y;
        if (!_dragging && Math.Abs(dx) + Math.Abs(dy) < 5) return;
        _dragging = true;
        if (_groupStart != null)
        {
            // Ctrl + alinhamento ligado: só na horizontal, para os personagens continuarem no mesmo topo
            if (_ctrlDrag && _cfg.AlignCharacters) dy = 0;
            // travado: move as réplicas do grupo juntas, mantendo a posição entre elas
            foreach (var (r, start) in _groupStart)
                if (!r.IsDisposed) r.Location = new Point(start.X + dx, start.Y + dy);
        }
        else
        {
            Location = new Point(_downLocation.X + dx, _downLocation.Y + dy);
            Moving?.Invoke(this);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || !_mouseDown) return;
        _mouseDown = false;
        if (_dragging)
        {
            _dragging = false;
            if (_groupStart != null)
                foreach (var r in _groupStart.Keys.Where(r => !r.IsDisposed)) r.NotifyLayoutChanged();
            else
                LayoutChanged?.Invoke(this);
            _groupStart = null;
        }
        else if (_cfg.ClickToActivate)
        {
            Native.Activate(SourceHwnd);
        }
    }

    // ---------- Redimensionar pelo canto inferior direito mantendo proporção ----------
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WM_LBUTTONDOWN)
            _ctrlAtDown = ((long)m.WParam & Native.MK_CONTROL) != 0;
        if (m.Msg == Native.WM_MOUSEACTIVATE)
        {
            m.Result = Native.MA_NOACTIVATE; // clicar na réplica nunca tira o foco do jogo
            return;
        }
        if (m.Msg == Native.WM_NCHITTEST && !_cfg.Locked)
        {
            base.WndProc(ref m);
            var p = PointToClient(Cursor.Position);
            int grip = (int)Math.Round(10 * DeviceDpi / 96.0);
            if (p.X >= ClientSize.Width - grip && p.Y >= ClientSize.Height - grip)
                m.Result = Native.HTBOTTOMRIGHT;
            return;
        }
        if (m.Msg == Native.WM_SIZING && CropRegion.W > 0)
        {
            var r = System.Runtime.InteropServices.Marshal.PtrToStructure<Native.RECT>(m.LParam);
            int w = Math.Max(MinimumSize.Width, r.Width);
            r.Bottom = r.Top + (int)Math.Round(w * (double)CropRegion.H / CropRegion.W);
            r.Right = r.Left + w;
            System.Runtime.InteropServices.Marshal.StructureToPtr(r, m.LParam, false);
            m.Result = 1;
            return;
        }
        if (m.Msg == Native.WM_EXITSIZEMOVE)
        {
            LayoutChanged?.Invoke(this);
        }
        base.WndProc(ref m);
    }
}

/// <summary>
/// Barra de botões flutuante no canto da réplica principal:
/// salvar · travar · editar recortes · ir para a janela.
/// Os botões não pegam foco, então clicar neles não tira o foco do jogo.
/// </summary>
internal class GoButtonForm : Form
{
    // tema Medivia: botões escuros, no estilo do jogo
    static readonly Color Gray = Theme.IsMedivia ? Theme.MButton : Color.FromArgb(70, 70, 70);
    static readonly Color GrayHover = Theme.IsMedivia ? Theme.MButtonHover : Color.FromArgb(110, 110, 110);
    // o fundo é sempre o mesmo (como o do lápis); o estado aparece na cor do ícone
    static readonly Color LockedColor = Color.FromArgb(255, 150, 30);
    static readonly Color DirtyColor = Color.FromArgb(255, 215, 0);
    static readonly Color SavedColor = Color.FromArgb(80, 220, 100);

    readonly FlatIconButton _save, _lock, _edit;
    readonly ToolTip _tip = new() { ShowAlways = true, InitialDelay = 300 }; // ShowAlways: janela nunca fica ativa
    readonly Func<bool> _isLocked;
    readonly System.Windows.Forms.Timer _flash = new() { Interval = 1200 };
    bool _dirty;

    public GoButtonForm(Action onToggleLock, Action onSave, Action onEdit, Func<bool> isLocked)
    {
        _isLocked = isLocked;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Gray;
        Opacity = 0.9;

        int iconW = (int)Math.Round(24 * DeviceDpi / 96.0);
        var icons = new Font("Segoe MDL2 Assets", 9f);

        // ícones da fonte de símbolos do Windows: E70F = lápis, E72E/E785 = cadeado fechado/aberto, E74E = disquete
        _edit = new FlatIconButton("", icons, Gray, GrayHover) { Dock = DockStyle.Left, Width = iconW };
        _edit.Click += (_, _) => onEdit();
        _tip.SetToolTip(_edit, "Editar recortes: abre um print do jogo com todos os recortes para mover/redimensionar");

        _lock = new FlatIconButton("", icons, Gray, GrayHover) { Dock = DockStyle.Left, Width = iconW };
        _lock.Click += (_, _) => onToggleLock();

        _save = new FlatIconButton("", icons, Gray, GrayHover) { Dock = DockStyle.Left, Width = iconW };
        _save.Click += (_, _) => onSave();
        _flash.Tick += (_, _) => { _flash.Stop(); SetDirty(_dirty); };

        // Dock: o último adicionado fica mais à esquerda -> [salvar][trava][lápis]
        // (não tem mais botão "Ir": clicar na imagem da réplica já vai para a janela)
        Controls.Add(_edit);
        Controls.Add(_lock);
        Controls.Add(_save);
        RefreshLock();
        SetDirty(false);
    }

    public void SetDirty(bool dirty)
    {
        _dirty = dirty;
        if (_flash.Enabled) return;
        _save.ForeColor = dirty ? DirtyColor : Color.White;
        _tip.SetToolTip(_save, dirty
            ? "Salvar posições (há mudanças não salvas) — o programa sempre abre assim"
            : "Salvar posições — o programa sempre abre assim");
    }

    public void FlashSaved()
    {
        _save.ForeColor = SavedColor;
        _flash.Stop();
        _flash.Start();
    }

    public void RefreshLock()
    {
        bool locked = _isLocked();
        _lock.Text = locked ? "" : "";
        _lock.ForeColor = locked ? LockedColor : Color.White;
        _tip.SetToolTip(_lock, locked
            ? "Posições travadas: arrastar move todas juntas.\n" +
              "Segure Ctrl ao arrastar para mover só os recortes deste personagem.\n" +
              "(clique para destravar)"
            : "Travar posições: arrastar uma janela move todas juntas.\n" +
              "Travado, segure Ctrl ao arrastar para mover só os recortes de um personagem.");
    }

    /// <summary>Põe a barrinha por cima de todas as janelas "sempre no topo" (sem pegar o foco).</summary>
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

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WM_MOUSEACTIVATE) { m.Result = Native.MA_NOACTIVATE; return; }
        base.WndProc(ref m);
    }
}

/// <summary>Botão simples desenhado à mão que nunca recebe foco (não é "Selectable").</summary>
internal class FlatIconButton : Control
{
    Color _base;
    bool _hover;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color HoverColor { get; set; }

    public FlatIconButton(string text, Font font, Color baseColor, Color hover)
    {
        SetStyle(ControlStyles.Selectable, false);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        Text = text;
        Font = font;
        ForeColor = Color.White;
        _base = baseColor;
        HoverColor = hover;
        Cursor = Cursors.Hand;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color BaseColor { get => _base; set { _base = value; Invalidate(); } }

    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
    protected override void OnForeColorChanged(EventArgs e) { base.OnForeColorChanged(e); Invalidate(); }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        using (var b = new SolidBrush(_hover ? HoverColor : _base)) e.Graphics.FillRectangle(b, ClientRectangle);
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}
