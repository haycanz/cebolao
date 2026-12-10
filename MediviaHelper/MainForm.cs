using System.Diagnostics;

namespace MediviaHelper;

public class MainForm : Form
{
    readonly AppConfig _cfg = AppConfig.Load();
    readonly List<ReplicaForm> _replicas = new();
    readonly System.Windows.Forms.Timer _watch = new() { Interval = 2000 };
    readonly System.Windows.Forms.Timer _focusTimer = new() { Interval = 250 };
    readonly Dictionary<IntPtr, FocusAlertForm> _alerts = new();
    // faixa azul "char sem blank rune" (por personagem) e quem procura o texto no jogo
    readonly Dictionary<IntPtr, FocusAlertForm> _runeAlerts = new();
    readonly RuneWatcher _rune; // criado no construtor (precisa da thread da interface já pronta)
    bool _capturing;

    // Alinhamento entre personagens: posição/tamanho de cada recorte relativo à réplica principal
    // (a maior, ex.: "boneco"). X/Y/W em frações da largura/altura da principal.
    readonly Dictionary<string, (double X, double Y, double W)> _rel = new();
    bool _aligning;
    int _blinkTick;

    readonly TextBox _filter;
    readonly ListView _windows;
    readonly CheckBox _chkGo, _chkClick, _chkLock, _chkAuto, _chkAlert, _chkAlign, _chkRune, _chkLogout;
    readonly Label _status;
    bool _suppressCheck;

    // teclas automáticas
    readonly AutoEngine _engine;
    readonly FlowLayoutPanel _charPanel;   // uma caixinha "ligada" por personagem
    readonly Label _pauseHint;            // aviso quando a tecla liga/desliga todos não pôde ser registrada
    readonly Button _toggleKeyBtn;        // mostra/troca a tecla liga/desliga todos
    // personagens (título da janela) com a automação ligada; a tecla Pause desliga todos e depois religa os mesmos
    readonly HashSet<string> _activeChars = new();
    HashSet<string> _lastActive = new();
    readonly LogBox _autoLog;
    readonly Control _windowsBox; // a lista de personagens (ou o painel em volta dela, no tema Medivia)
    const int MaxLogLines = 500;
    const int HotkeyId = 0xCE01;
    bool _hotkeyOk;

    record WinInfo(IntPtr Hwnd, string Title);

    public MainForm()
    {
        Text = "Cebolão";
        _rune = new RuneWatcher();
        if (AppIcon.Value != null) Icon = AppIcon.Value;
        Font = new Font("Segoe UI", 9f);
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(640, 800);
        MinimumSize = new Size(460, 600);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(10), ColumnCount = 1, RowCount = 7 };
        // coluna com a largura da janela (sem isso ela cresce até caber a linha mais larga e passa da borda)
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // filtro
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // personagens (altura conforme a quantidade)
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // botões
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // opções
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));   // teclas automáticas + log (fica com o resto)
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // status
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // filtro
        var top = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true }; // quebra se faltar espaço
        top.Controls.Add(new Label { Text = "Título do jogo contém:", AutoSize = true, Margin = new Padding(0, 7, 4, 0) });
        _filter = new TextBox { Text = _cfg.WindowFilter, Width = 140 };
        _filter.TextChanged += (_, _) => { _cfg.WindowFilter = _filter.Text; };
        var refresh = new Button { Text = "Atualizar", AutoSize = true };
        refresh.Click += (_, _) => RefreshWindows();
        var theme = new Button { Text = "🎨 Tema: " + Theme.Label(Theme.Kind) + " ▾", AutoSize = true, Margin = new Padding(12, 3, 3, 3) };
        var themeMenu = new ContextMenuStrip();
        foreach (var k in Enum.GetValues<ThemeKind>())
        {
            var item = new ToolStripMenuItem(Theme.Label(k)) { Checked = k == Theme.Kind };
            item.Click += (_, _) => ChangeTheme(k);
            themeMenu.Items.Add(item);
        }
        Theme.StyleMenu(themeMenu);
        theme.Click += (_, _) => themeMenu.Show(theme, new Point(0, theme.Height));
        top.Controls.Add(_filter);
        top.Controls.Add(refresh);
        top.Controls.Add(theme);
        root.Controls.Add(top);

        // lista de janelas
        _windows = new ListView
        {
            Dock = DockStyle.Fill, View = View.Details, CheckBoxes = true, FullRowSelect = true,
            HeaderStyle = ColumnHeaderStyle.Nonclickable, MultiSelect = false, HideSelection = false,
        };
        _windows.Columns.Add("Marque para mostrar as janelas (duplo clique = ir para o jogo)", 420);
        _windows.ItemChecked += OnWindowChecked;
        _windows.DoubleClick += (_, _) => { if (SelectedWindow is { } w) Native.Activate(w.Hwnd); };
        // a coluna acompanha a largura da lista; ajusta depois do layout terminar (senão pega a largura antiga
        // e aparece uma barra de rolagem lateral que esconde a última linha)
        _windows.SizeChanged += (_, _) => { if (_windows.IsHandleCreated) BeginInvoke(FitWindowColumn); };
        _windowsBox = Section("Personagens", _windows);
        root.Controls.Add(_windowsBox);

        // botões
        var btns = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        var edit = new Button { Text = "Editar regiões...", AutoSize = true };
        edit.Click += (_, _) => EditRegions(SelectedWindow?.Hwnd, null);
        var save = new Button { Text = "💾 Salvar posições", AutoSize = true };
        save.Click += (_, _) => SaveAllPositions();
        var reset = new Button { Text = "Voltar todas p/ posição salva", AutoSize = true };
        reset.Click += (_, _) =>
        {
            foreach (var r in _replicas.ToList()) ResetToSaved(r, align: false);
            RebuildRel(); AlignAll(); UpdateDirty();
        };
        btns.Controls.AddRange(new Control[] { edit, save, reset });
        root.Controls.Add(btns);

        // opções
        var opts = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        _chkGo = new CheckBox { Text = "Mostrar botões salvar/travar/editar na maior janela de cada personagem", AutoSize = true, Checked = _cfg.ShowGoButton };
        _chkClick = new CheckBox { Text = "Clicar numa janela leva para o jogo daquele personagem", AutoSize = true, Checked = _cfg.ClickToActivate };
        _chkLock = new CheckBox { Text = "Travar posições (arrastar move todas; Ctrl+arrastar só o personagem)", AutoSize = true, Checked = _cfg.Locked };
        _chkAuto = new CheckBox { Text = "Reabrir janelas automaticamente ao iniciar", AutoSize = true, Checked = _cfg.AutoOpenOnStart };
        _chkGo.CheckedChanged += (_, _) => { _cfg.ShowGoButton = _chkGo.Checked; OnSettingsChanged(); };
        _chkClick.CheckedChanged += (_, _) => { _cfg.ClickToActivate = _chkClick.Checked; OnSettingsChanged(); };
        _chkLock.CheckedChanged += (_, _) => { _cfg.Locked = _chkLock.Checked; OnSettingsChanged(); };
        _chkAuto.CheckedChanged += (_, _) => { _cfg.AutoOpenOnStart = _chkAuto.Checked; _cfg.Save(); };
        _chkAlert = new CheckBox { Text = "Alerta piscando quando o jogo estiver minimizado (imagem congelada)", AutoSize = true, Checked = _cfg.ShowFocusAlert };
        _chkAlert.CheckedChanged += (_, _) => { _cfg.ShowFocusAlert = _chkAlert.Checked; _cfg.Save(); UpdateFocusAlerts(); };
        _chkRune = new CheckBox { Text = "Alerta azul quando o char estiver sem blank rune", AutoSize = true, Checked = _cfg.ShowRuneAlert };
        _chkRune.CheckedChanged += (_, _) => { _cfg.ShowRuneAlert = _rune.Enabled = _chkRune.Checked; _cfg.Save(); UpdateFocusAlerts(); };
        _rune.Enabled = _cfg.ShowRuneAlert;
        _chkLogout = new CheckBox { Text = $"Deslogar (Ctrl+Q) no {RuneWatcher.LimitWarnings}º aviso de char sem blank rune", AutoSize = true, Checked = _cfg.LogoutOnNoRune };
        _chkLogout.CheckedChanged += (_, _) => { _cfg.LogoutOnNoRune = _chkLogout.Checked; _cfg.Save(); };
        string CharName(IntPtr hwnd) =>
            AutoEngine.ShortTitle(_replicas.FirstOrDefault(r => r.SourceHwnd == hwnd)?.WindowTitle ?? Native.GetTitle(hwnd));
        _rune.Started += hwnd =>
            AddLog($"{CharName(hwnd)}: char sem blank rune (\"You need a magic item to cast this spell.\")");
        _rune.Counted += (hwnd, n) =>
        {
            if (n > 1) AddLog($"{CharName(hwnd)}: aviso de sem blank rune nº {n}" +
                              (_cfg.LogoutOnNoRune && n < RuneWatcher.LimitWarnings ? $" (no {RuneWatcher.LimitWarnings}º desloga)" : ""));
        };
        _rune.LimitReached += async hwnd =>
        {
            if (!_cfg.LogoutOnNoRune) return;
            var name = CharName(hwnd);
            if (!Native.IsMediviaWindow(hwnd)) { AddLog($"{name}: ia deslogar, mas a janela não é mais do Medivia"); return; }
            AddLog($"{name} DESLOGADO com Ctrl+Q ({RuneWatcher.LimitWarnings} avisos de char sem blank rune)", fancy: true);
            await AutoEngine.PressComboAsync(hwnd, Keys.ControlKey, Keys.Q);
        };
        _chkAlign = new CheckBox { Text = "Manter personagens alinhados (pela maior janela, ex.: boneco)", AutoSize = true, Checked = _cfg.AlignCharacters };
        _chkAlign.CheckedChanged += (_, _) =>
        {
            _cfg.AlignCharacters = _chkAlign.Checked; _cfg.Save();
            if (_cfg.AlignCharacters) { RebuildRel(); AlignAll(); UpdateDirty(); }
        };
        opts.Controls.AddRange(new Control[] { _chkGo, _chkClick, _chkLock, _chkAlign, _chkAlert, _chkRune, _chkLogout, _chkAuto });
        var optsPanel = Section("Opções", opts);
        root.Controls.Add(optsPanel);
        // painel do tema Medivia: altura = a das opções (a linha da tabela é "AutoSize")
        if (optsPanel is GamePanel gp) Load += (_, _) => gp.Height = opts.PreferredSize.Height + gp.Padding.Vertical + gp.Body.Padding.Vertical;
        // largura mínima da janela: a opção mais comprida precisa caber inteira (os botões quebram de linha)
        Load += (_, _) => FitMinimumWidth(opts);

        // teclas automáticas
        _engine = new AutoEngine(_cfg, () => FindWindows().Select(w => new AutoEngine.Target(w.Hwnd, w.Title)).ToList());
        Control auto = Theme.IsMedivia
            ? new GamePanel("Teclas automáticas") { Dock = DockStyle.Fill }
            : new GroupBox { Text = "Teclas automáticas", Dock = DockStyle.Fill, Padding = new Padding(8, 4, 8, 6) };
        var autoTable = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        autoTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        autoTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        autoTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        autoTable.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var autoTop = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = Padding.Empty, Dock = DockStyle.Fill };
        var rulesBtn = new Button { Text = "Configurar", AutoSize = true };
        rulesBtn.Click += (_, _) => EditRules();
        _pauseHint = new Label { Text = "", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(6, 8, 3, 3) };
        var clearLog = new Button { Text = "Limpar log", AutoSize = true, Margin = new Padding(10, 3, 3, 3) };
        _toggleKeyBtn = new Button { AutoSize = true, Margin = new Padding(10, 3, 3, 3) };
        _toggleKeyBtn.Click += (_, _) => ChangeToggleKey();
        UpdateToggleKeyText();
        autoTop.Controls.Add(rulesBtn);
        autoTop.Controls.Add(clearLog);
        autoTop.Controls.Add(_toggleKeyBtn);
        _updateBtn = new Button { Text = $"Atualizar (v{Updater.Text(Updater.Current)})", AutoSize = true, Margin = new Padding(10, 3, 3, 3) };
        _updateBtn.Click += async (_, _) => await CheckForUpdate();
        autoTop.Controls.Add(_updateBtn);
        autoTop.Controls.Add(_pauseHint);
        // ligar/desligar a automação em cada personagem
        _charPanel = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 2) };
        // histórico do que a automação fez (mais novo embaixo)
        _autoLog = new LogBox
        {
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 9f), SelectionMode = SelectionMode.MultiExtended,
        };
        clearLog.Click += (_, _) => _autoLog.Items.Clear();
        autoTable.Controls.Add(autoTop, 0, 0);
        autoTable.Controls.Add(_charPanel, 0, 1);
        autoTable.Controls.Add(_autoLog, 0, 2);
        (auto is GamePanel autoPanel ? autoPanel.Body : auto).Controls.Add(autoTable);
        root.Controls.Add(auto);
        AddLog($"Automação desligada. Configure as teclas e marque o personagem que deve rodar (ou aperte {ToggleKeyName} para todos).");
        _engine.Log += AddLog;

        _status = new Label { AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(3, 6, 3, 0) };
        // aviso de versão nova no rodapé (escondido até achar uma versão mais nova no GitHub); clicar atualiza
        _updateNotice = new Label
        {
            AutoSize = true, Visible = false, Cursor = Cursors.Hand, Margin = new Padding(12, 6, 3, 0),
            Font = new Font("Segoe UI", 9f, FontStyle.Bold | FontStyle.Underline),
        };
        _updateNotice.Click += async (_, _) => await CheckForUpdate();
        var footer = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
        footer.Controls.Add(_status);
        footer.Controls.Add(_updateNotice);
        root.Controls.Add(footer);
        // procura versão nova ao abrir e depois a cada 3 horas (sem avisar nada se estiver sem internet)
        var updateTimer = new System.Windows.Forms.Timer { Interval = 3 * 60 * 60 * 1000 };
        updateTimer.Tick += async (_, _) => await CheckUpdateQuietly();
        Load += async (_, _) => { updateTimer.Start(); await CheckUpdateQuietly(); };

        Controls.Add(root);

        _watch.Tick += (_, _) => Watchdog();
        _focusTimer.Tick += (_, _) => UpdateFocusAlerts();
        Load += (_, _) => OnStart();
        Theme.StyleForm(this);
    }

    /// <summary>Não deixa a janela ficar mais estreita que a opção (caixinha) mais comprida.</summary>
    void FitMinimumWidth(Control opts)
    {
        int widest = opts.Controls.Cast<Control>().Select(c => c.PreferredSize.Width + c.Margin.Horizontal).DefaultIfEmpty(0).Max();
        // quanto sobra dos dois lados: distância do painel de opções até a borda esquerda da janela (vale igual à direita)
        int side = PointToClient(opts.PointToScreen(Point.Empty)).X;
        int client = widest + side * 2 + 4;
        MinimumSize = new Size(Math.Max(380, client + (Width - ClientSize.Width)), MinimumSize.Height);
    }

    /// <summary>No tema Medivia, põe o controle dentro de um painel com barra de título (como as janelinhas do jogo).</summary>
    static Control Section(string title, Control content) =>
        Theme.IsMedivia ? new GamePanel(title, content) { Dock = DockStyle.Fill } : content;

    WinInfo? SelectedWindow =>
        _windows.SelectedItems.Count > 0 ? _windows.SelectedItems[0].Tag as WinInfo
        : _windows.Items.Count > 0 ? _windows.Items[0].Tag as WinInfo : null;

    void OnStart()
    {
        RefreshWindows(); // já ajusta a altura da lista de personagens
        if (_cfg.AutoOpenOnStart)
        {
            // cópia: abrir cada janela regrava OpenWindows, o que apagava os outros personagens
            var toOpen = _cfg.OpenWindows.ToList();
            foreach (ListViewItem it in _windows.Items)
                if (toOpen.Contains(((WinInfo)it.Tag!).Title))
                    it.Checked = true; // dispara OnWindowChecked -> abre réplicas
            SaveOpenWindows();
        }
        _watch.Start();
        _focusTimer.Start();
        UpdateStatus();
    }

    // ---------------------------------------------------------------- janelas
    List<WinInfo> FindWindows()
    {
        var result = new List<WinInfo>();
        string filter = _cfg.WindowFilter.Trim();
        int myPid = Environment.ProcessId;
        Native.EnumWindows((h, _) =>
        {
            if (!Native.IsWindowVisible(h)) return true;
            // descarta as janelas do próprio programa ANTES de ler o título: ler o título de uma janela nossa
            // a partir da thread da automação esperaria pela thread da interface (podia travar ao desligar)
            Native.GetWindowThreadProcessId(h, out int pid);
            if (pid == myPid) return true;
            string title = Native.GetTitle(h);
            if (string.IsNullOrWhiteSpace(title)) return true;
            if (!IsGameWindow(h)) return true; // vídeo, navegador, pasta... com "medivia" no título
            // trava: só janelas com "Medivia" no título, mesmo com o filtro vazio (o CS2 também é SDL_app)
            if (!title.Contains("Medivia", StringComparison.OrdinalIgnoreCase)) return true;
            if (filter.Length == 0 || title.Contains(filter, StringComparison.OrdinalIgnoreCase))
                result.Add(new WinInfo(h, title));
            return true;
        }, IntPtr.Zero);
        return result.OrderBy(w => w.Title).ToList();
    }

    /// <summary>
    /// Só a janela do cliente do jogo (SDL2, classe "SDL_app"). Reconhece pela classe da janela, sem
    /// abrir/consultar processo nenhum (nem o do jogo). Assim um vídeo ou aba do navegador com "Medivia"
    /// no título não aparece na lista.
    /// </summary>
    static bool IsGameWindow(IntPtr h) => Native.GetClass(h) == "SDL_app";

    void RefreshWindows()
    {
        var found = FindWindows();
        _suppressCheck = true;
        _windows.BeginUpdate();
        _windows.Items.Clear();
        foreach (var w in found)
        {
            var it = new ListViewItem(AutoEngine.DisplayTitle(w.Title)) { Tag = w };
            it.Checked = _replicas.Any(r => r.SourceHwnd == w.Hwnd);
            _windows.Items.Add(it);
        }
        _windows.EndUpdate();
        _suppressCheck = false;
        FitWindowList();
        RebuildCharToggles(found);
        UpdateStatus();
    }

    void FitWindowColumn()
    {
        if (_windows.IsDisposed || _windows.Columns.Count == 0) return;
        int w = Math.Max(50, _windows.ClientSize.Width - 2);
        if (_windows.Columns[0].Width != w) _windows.Columns[0].Width = w;
    }

    /// <summary>Altura da lista de personagens: cabe 2 linhas; com mais personagens, cresce (até 8, depois rola).</summary>
    void FitWindowList()
    {
        if (!_windows.IsHandleCreated) return;
        int rows = Math.Clamp(_windows.Items.Count, 2, 8);
        int rowH, headerH;
        if (_windows.Items.Count > 0)
        {
            var r = _windows.GetItemRect(0);
            rowH = r.Height; headerH = r.Top;
        }
        else
        {
            rowH = _windows.Font.Height + 4;
            headerH = _windows.Font.Height + 8;
        }
        int border = _windows.Height - _windows.ClientSize.Height;
        int listH = headerH + rows * rowH + border + 6;
        if (_windowsBox is GamePanel gp)
            gp.Height = listH + gp.Padding.Vertical + gp.Body.Padding.Vertical;
        else
            _windows.Height = listH;
    }

    void OnWindowChecked(object? sender, ItemCheckedEventArgs e)
    {
        if (_suppressCheck) return;
        var w = (WinInfo)e.Item.Tag!;
        if (e.Item.Checked) OpenReplicas(w);
        else CloseReplicas(w.Hwnd);
        SaveOpenWindows();
        UpdateStatus();
    }

    // ---------------------------------------------------------------- réplicas
    void OpenReplicas(WinInfo w)
    {
        if (_cfg.Regions.Count == 0)
        {
            MessageBox.Show(this,
                "Você ainda não marcou nenhuma região.\n\nClique em \"Editar regiões...\" para marcar " +
                "(por exemplo: tela do jogo, barra de vida/mana, cooldown). Só precisa fazer isso uma vez.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            BeginInvoke(SyncListChecks);
            return;
        }
        int windowIndex = _replicas.Select(r => r.SourceHwnd).Distinct().Count();
        var enabled = _cfg.Regions.Where(r => r.Enabled).ToList();
        // a maior região (ex.: a tela do boneco) é a que recebe a barrinha de botões
        var primaryId = enabled.MaxBy(r => r.W * r.H)?.Id;
        foreach (var region in enabled)
        {
            if (_replicas.Any(r => r.SourceHwnd == w.Hwnd && r.CropRegion.Id == region.Id)) continue;
            var rep = CreateReplica(w, region);
            rep.IsPrimary = region.Id == primaryId;
            var saved = _cfg.FindLayout(w.Title, region.Id);
            if (saved != null && IsOnScreen(new Rectangle(saved.X, saved.Y, saved.W, saved.H)))
            {
                // altura recalculada pela proporção (layouts antigos incluíam a barra de título)
                // e desce a janela o tamanho da barra antiga, para a imagem ficar no mesmo lugar
                int h = (int)Math.Round(saved.W * (double)region.H / Math.Max(1, region.W));
                int oldHeader = Math.Clamp(saved.H - h, 0, 40);
                rep.Bounds = new Rectangle(saved.X, saved.Y + oldHeader, saved.W, h);
                _cfg.SetLayout(w.Title, region.Id, rep.Bounds);
            }
            else
                rep.Bounds = DefaultBounds(rep, windowIndex);
            rep.Show();
        }
        RebuildRel();
        AlignAll();
        UpdateDirty();
    }

    // ---------------------------------------------------------------- posições salvas
    /// <summary>Grava a posição/tamanho atual de todas as réplicas abertas. O programa sempre abre nessa posição.</summary>
    void SaveAllPositions()
    {
        foreach (var r in _replicas) _cfg.SetLayout(r.WindowTitle, r.CropRegion.Id, r.Bounds);
        _cfg.Save();
        UpdateDirty();
        foreach (var r in _replicas) r.FlashSaved();
        _status.Text = $"Posições salvas ({DateTime.Now:HH:mm:ss}).";
    }

    /// <summary>Volta um recorte para a posição/tamanho salvos (ou para a posição padrão, se nunca foi salvo).</summary>
    void ResetToSaved(ReplicaForm r) => ResetToSaved(r, align: true);

    void ResetToSaved(ReplicaForm r, bool align)
    {
        var saved = _cfg.FindLayout(r.WindowTitle, r.CropRegion.Id);
        if (saved != null)
        {
            int h = (int)Math.Round(saved.W * (double)r.CropRegion.H / Math.Max(1, r.CropRegion.W));
            r.Bounds = new Rectangle(saved.X, saved.Y, saved.W, h);
        }
        else
        {
            int idx = _replicas.Select(x => x.SourceHwnd).Distinct().ToList().IndexOf(r.SourceHwnd);
            r.Bounds = DefaultBounds(r, Math.Max(0, idx));
        }
        if (align) AlignFrom(r);
        UpdateDirty();
    }

    // ---------------------------------------------------------------- alinhamento entre personagens
    ReplicaForm? PrimaryOf(IntPtr hwnd) =>
        _replicas.FirstOrDefault(r => r.SourceHwnd == hwnd && r.IsPrimary && !r.IsDisposed);

    void CaptureRel(ReplicaForm sat, ReplicaForm p) =>
        _rel[sat.CropRegion.Id] = ((sat.Left - p.Left) / (double)Math.Max(1, p.Width),
                                   (sat.Top - p.Top) / (double)Math.Max(1, p.Height),
                                   sat.Width / (double)Math.Max(1, p.Width));

    /// <summary>Lê o layout de referência (personagem mais à esquerda) para replicar nos outros.</summary>
    void RebuildRel()
    {
        _rel.Clear();
        var p = _replicas.Where(r => r.IsPrimary).OrderBy(r => r.Left).FirstOrDefault();
        if (p == null) return;
        foreach (var s in _replicas.Where(r => r.SourceHwnd == p.SourceHwnd && !r.IsPrimary))
            CaptureRel(s, p);
    }

    void AlignAll()
    {
        var p = _replicas.Where(r => r.IsPrimary).OrderBy(r => r.Left).FirstOrDefault();
        if (p != null) AlignFrom(p);
    }

    /// <summary>
    /// Depois que <paramref name="src"/> mudou: as réplicas principais de todos os personagens ficam com o
    /// mesmo tamanho e a mesma altura (Y) da principal de src, e cada recorte menor fica na mesma posição
    /// relativa à principal do seu personagem.
    /// </summary>
    void AlignFrom(ReplicaForm src)
    {
        if (!_cfg.AlignCharacters || _aligning) return;
        var p = PrimaryOf(src.SourceHwnd);
        if (p == null) return;
        _aligning = true;
        try
        {
            if (src != p) CaptureRel(src, p);   // mexeu num recorte menor: vale para todos
            else if (_rel.Count == 0) RebuildRel();

            foreach (var o in _replicas.Where(r => r.IsPrimary && r != p).ToList())
            {
                var b = new Rectangle(o.Left, p.Top, p.Width, p.Height);
                if (o.Bounds != b) o.Bounds = b;
            }

            foreach (var prim in _replicas.Where(r => r.IsPrimary).ToList())
                foreach (var s in _replicas.Where(r => r.SourceHwnd == prim.SourceHwnd && !r.IsPrimary).ToList())
                {
                    if (s == src || !_rel.TryGetValue(s.CropRegion.Id, out var rel)) continue;
                    int w = Math.Max(8, (int)Math.Round(rel.W * prim.Width));
                    int h = (int)Math.Round(w * (double)s.CropRegion.H / Math.Max(1, s.CropRegion.W));
                    var b = new Rectangle(prim.Left + (int)Math.Round(rel.X * prim.Width),
                                          prim.Top + (int)Math.Round(rel.Y * prim.Height), w, h);
                    if (s.Bounds != b) s.Bounds = b;
                }
        }
        finally { _aligning = false; }
    }

    /// <summary>Destaca o botão salvar quando há réplicas fora da posição salva.</summary>
    void UpdateDirty()
    {
        bool dirty = _replicas.Any(r =>
        {
            var l = _cfg.FindLayout(r.WindowTitle, r.CropRegion.Id);
            return l == null || l.X != r.Left || l.Y != r.Top || l.W != r.Width;
        });
        foreach (var r in _replicas) r.SetDirty(dirty);
    }

    ReplicaForm CreateReplica(WinInfo w, RegionDef region)
    {
        var rep = new ReplicaForm(_cfg, w.Hwnd, w.Title, region);
        rep.GetGroup = () => _replicas.Where(r => r.Visible).ToList();
        // mexer numa réplica NÃO salva: só o botão "Salvar" grava a posição usada ao abrir
        rep.LayoutChanged += r => { AlignFrom(r); UpdateDirty(); };
        rep.Moving += AlignFrom;
        // o aviso de "minimizada" acompanha a réplica no mesmo instante, inclusive durante o arraste
        rep.LocationChanged += (_, _) => FollowAlert(rep.SourceHwnd);
        rep.SizeChanged += (_, _) => FollowAlert(rep.SourceHwnd);
        rep.EditRequested += r => EditRegions(r.SourceHwnd, r.CropRegion.Id);
        rep.SaveRequested += SaveAllPositions;
        rep.ResetRequested += ResetToSaved;
        rep.ShowMainRequested += ShowMain;
        rep.SettingsChanged += () => { SyncChecks(); OnSettingsChanged(); };
        rep.FormClosed += (_, _) => { _replicas.Remove(rep); SyncListChecks(); UpdateStatus(); };
        _replicas.Add(rep);
        return rep;
    }

    void CloseReplicas(IntPtr hwnd)
    {
        foreach (var r in _replicas.Where(r => r.SourceHwnd == hwnd).ToList())
            r.Close();
    }

    /// <summary>
    /// Para cada personagem com réplicas abertas: se a janela dele estiver minimizada (imagem congelada),
    /// mostra uma faixa piscando logo abaixo das réplicas dele (ou acima, se não couber).
    /// </summary>
    void UpdateFocusAlerts()
    {
        _blinkTick++;
        bool blinkOn = (_blinkTick / 2) % 2 == 0; // alterna a cada ~500 ms

        // ordem de cima para baixo: botões salvar/travar/editar > recortes menores (vida, food...) > boneco.
        // Os menores ficam por cima porque normalmente estão posicionados em cima do boneco.
        foreach (var r in _replicas.Where(r => !r.IsPrimary)) r.BringAbove();
        foreach (var r in _replicas) r.RaiseToolbar();

        var groups = _replicas.Where(r => r.Visible).GroupBy(r => r.SourceHwnd).ToDictionary(g => g.Key, g => g.ToList());

        _rune.SetTargets(groups.Keys); // procura o "You need a magic item" só nos personagens com janelas abertas

        // remove alertas de personagens que não têm mais réplicas
        foreach (var dict in new[] { _alerts, _runeAlerts })
            foreach (var h in dict.Keys.Where(h => !groups.ContainsKey(h)).ToList())
            {
                dict[h].Close();
                dict.Remove(h);
            }

        foreach (var (hwnd, reps) in groups)
        {
            // janela minimizada = o Windows para de atualizar a imagem (réplica congelada)
            bool frozen = _cfg.ShowFocusAlert && !_capturing && Native.IsWindow(hwnd) && Native.IsIconic(hwnd);
            ShowAlert(_alerts, hwnd, reps, frozen, 0, blinkOn, () => new FocusAlertForm(() => Native.Activate(hwnd)));
            // sem blank rune: faixa azul, logo depois da de "minimizada" (se ela estiver aparecendo)
            bool rune = _cfg.ShowRuneAlert && !_capturing && _rune.Active(hwnd);
            ShowAlert(_runeAlerts, hwnd, reps, rune, frozen ? 1 : 0, blinkOn,
                () => FocusAlertForm.Blue(() => Native.Activate(hwnd), "⚠ CHAR SEM BLANK RUNE ⚠"));
        }
    }

    void ShowAlert(Dictionary<IntPtr, FocusAlertForm> dict, IntPtr hwnd, List<ReplicaForm> reps, bool show, int slot,
                   bool blinkOn, Func<FocusAlertForm> create)
    {
        if (!dict.TryGetValue(hwnd, out var alert))
        {
            if (!show) return;
            alert = create();
            dict[hwnd] = alert;
        }
        if (!show) { if (alert.Visible) alert.Hide(); return; }

        var bounds = AlertBounds(reps, slot);
        if (alert.Bounds != bounds) alert.Bounds = bounds;

        alert.SetBlink(blinkOn);
        if (!alert.Visible) alert.Show();
        alert.KeepOnTop();
    }

    /// <summary>Faixa de aviso: largura da réplica principal, colada embaixo do conjunto (ou em cima, se não couber).</summary>
    /// <param name="slot">0 = colada no conjunto; 1 = a seguinte (quando há duas faixas ao mesmo tempo).</param>
    Rectangle AlertBounds(List<ReplicaForm> reps, int slot = 0)
    {
        var main = reps.FirstOrDefault(r => r.IsPrimary) ?? reps.OrderByDescending(r => r.Width * r.Height).First();
        var union = reps.Select(r => r.Bounds).Aggregate(Rectangle.Union);
        int h = (int)Math.Round(20 * DeviceDpi / 96.0);
        var wa = Screen.FromRectangle(union).WorkingArea;
        int y = union.Bottom + h * (slot + 1) <= wa.Bottom ? union.Bottom + h * slot : union.Top - h * (slot + 1);
        return new Rectangle(main.Left, y, main.Width, h);
    }

    /// <summary>Reposiciona o aviso na hora em que uma réplica se move/redimensiona (sem esperar o timer).</summary>
    void FollowAlert(IntPtr hwnd)
    {
        var reps = _replicas.Where(r => r.SourceHwnd == hwnd && r.Visible).ToList();
        if (reps.Count == 0) return;
        bool frozenShown = _alerts.TryGetValue(hwnd, out var alert) && !alert.IsDisposed && alert.Visible;
        if (frozenShown)
        {
            var bounds = AlertBounds(reps);
            if (alert!.Bounds != bounds) alert.Bounds = bounds;
        }
        if (_runeAlerts.TryGetValue(hwnd, out var rune) && !rune.IsDisposed && rune.Visible)
        {
            var bounds = AlertBounds(reps, frozenShown ? 1 : 0);
            if (rune.Bounds != bounds) rune.Bounds = bounds;
        }
    }

    void CloseAllReplicas()
    {
        foreach (var r in _replicas.ToList()) r.Close();
    }

    static bool IsOnScreen(Rectangle r) =>
        Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(r));

    /// <summary>Posição padrão: em fila no canto inferior esquerdo da tela, uma "coluna" por personagem.</summary>
    Rectangle DefaultBounds(ReplicaForm rep, int windowIndex)
    {
        var wa = Screen.PrimaryScreen!.WorkingArea;
        var size = rep.SizeForZoom(1.0);
        // empilha as regiões de um mesmo char verticalmente, chars lado a lado
        int x = wa.Left + 8, y = wa.Bottom - 8;
        int colWidth = _cfg.Regions.Where(r => r.Enabled).Select(r => r.W).DefaultIfEmpty(200).Max() + 8;
        x += windowIndex * colWidth;
        foreach (var other in _replicas.Where(r => r.SourceHwnd == rep.SourceHwnd && r != rep && r.Visible))
            y = Math.Min(y, other.Top - 4);
        return new Rectangle(x, y - size.Height, size.Width, size.Height);
    }

    void OnSettingsChanged()
    {
        foreach (var r in _replicas)
        {
            r.ApplySettings();
            // ajusta a altura para a barra que apareceu/sumiu, mantendo a largura
            r.Height = r.SizeForZoom(r.Width / (double)Math.Max(1, r.CropRegion.W)).Height;
            r.Invalidate();
        }
        _cfg.Save();
    }

    void SyncChecks()
    {
        _chkGo.Checked = _cfg.ShowGoButton;
        _chkClick.Checked = _cfg.ClickToActivate;
        _chkLock.Checked = _cfg.Locked;
        _chkAlign.Checked = _cfg.AlignCharacters;
    }

    void SyncListChecks()
    {
        _suppressCheck = true;
        foreach (ListViewItem it in _windows.Items)
            it.Checked = _replicas.Any(r => r.SourceHwnd == ((WinInfo)it.Tag!).Hwnd);
        _suppressCheck = false;
    }

    void SaveOpenWindows()
    {
        _cfg.OpenWindows = _replicas.Select(r => r.WindowTitle).Distinct().ToList();
        _cfg.Save();
    }

    /// <summary>Se o cliente do jogo foi fechado/reaberto, reconecta as réplicas pelo título da janela.</summary>
    void Watchdog()
    {
        List<WinInfo>? found = FindWindows();
        foreach (var r in _replicas.ToList())
        {
            if (Native.IsWindow(r.SourceHwnd))
            {
                // título mudou (ex.: trocou de personagem)? atualiza o rótulo
                var t = Native.GetTitle(r.SourceHwnd);
                if (t.Length > 0 && t != r.WindowTitle) r.SetSource(r.SourceHwnd, t);
                continue;
            }
            var match = found.FirstOrDefault(w => w.Title == r.WindowTitle
                                               && !_replicas.Any(o => o.SourceHwnd == w.Hwnd && o.CropRegion.Id == r.CropRegion.Id));
            if (match != null) r.SetSource(match.Hwnd, match.Title);
            r.Invalidate();
        }
        // janela abriu/fechou ou trocou de personagem (título)
        var listed = _windows.Items.Cast<ListViewItem>().Select(i => (WinInfo)i.Tag!).ToList();
        if (!listed.SequenceEqual(found)) RefreshWindows();
    }

    // ---------------------------------------------------------------- editor de regiões
    void EditRegions(IntPtr? hwnd, string? selectId)
    {
        if (hwnd == null || !Native.IsWindow(hwnd.Value))
        {
            MessageBox.Show(this, "Abra o jogo e clique em \"Atualizar\". Depois selecione o personagem na lista.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        Bitmap? shot = CaptureWindow(hwnd.Value);
        if (shot == null)
        {
            MessageBox.Show(this, "Não consegui tirar o print do jogo (ele não pode estar minimizado).", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        ShowMain(); // o editor é filho do painel: se o painel estiver minimizado, o editor some junto
        using (shot)
        using (var editor = new RegionEditorForm(shot, _cfg.Regions, selectId))
        {
            if (editor.ShowDialog(this) != DialogResult.OK) return;
            _cfg.Regions = editor.Regions;
            var ids = _cfg.Regions.Select(r => r.Id).ToHashSet();
            _cfg.Layouts.RemoveAll(l => !ids.Contains(l.RegionId));
            _cfg.Save();
        }

        // reabre as réplicas com as novas regiões, mantendo posição e escala atuais (não as salvas)
        var open = _replicas.Select(r => new WinInfo(r.SourceHwnd, r.WindowTitle)).DistinctBy(x => x.Hwnd).ToList();
        var current = _replicas.ToDictionary(r => (r.SourceHwnd, r.CropRegion.Id),
                                             r => (r.Bounds, Scale: r.Width / (double)Math.Max(1, r.CropRegion.W)));
        CloseAllReplicas();
        foreach (var o in open) OpenReplicas(o);
        foreach (var r in _replicas)
            if (current.TryGetValue((r.SourceHwnd, r.CropRegion.Id), out var c))
            {
                int w = Math.Max(8, (int)Math.Round(r.CropRegion.W * c.Scale));
                int h = (int)Math.Round(w * (double)r.CropRegion.H / Math.Max(1, r.CropRegion.W));
                r.Bounds = new Rectangle(c.Bounds.X, c.Bounds.Y, w, h);
            }
        RebuildRel();
        AlignAll();
        UpdateDirty();
        SyncListChecks();
        SaveOpenWindows();
        UpdateStatus();
    }

    /// <summary>Traz o jogo para frente, esconde as réplicas e tira um print da área cliente.</summary>
    Bitmap? CaptureWindow(IntPtr hwnd)
    {
        var hidden = _replicas.Where(r => r.Visible).ToList();
        foreach (var r in hidden) r.Hide();
        _capturing = true;
        foreach (var a in _alerts.Values.Concat(_runeAlerts.Values)) a.Hide();
        var oldState = WindowState;
        WindowState = FormWindowState.Minimized;
        try
        {
            Native.Activate(hwnd);
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 600) { Application.DoEvents(); Thread.Sleep(20); }

            var rect = Native.GetClientScreenRect(hwnd);
            if (rect.Width <= 0 || rect.Height <= 0) return null;
            var bmp = new Bitmap(rect.Width, rect.Height);
            using (var g = Graphics.FromImage(bmp))
                g.CopyFromScreen(rect.Location, Point.Empty, rect.Size);
            return bmp;
        }
        catch { return null; }
        finally
        {
            foreach (var r in hidden) r.Show();
            _capturing = false;
            WindowState = oldState;
            Activate();
        }
    }

    // ---------------------------------------------------------------- log
    /// <summary>Adiciona uma linha ao log (com horário) e rola para ela, a menos que o usuário esteja vendo linhas antigas.</summary>
    void AddLog(string msg) => AddLog(msg, false);

    /// <param name="fancy">linha de destaque (degradê laranja animado), ex.: o char deslogou.</param>
    void AddLog(string msg, bool fancy)
    {
        if (_autoLog.IsDisposed) return;
        // só segue o final se a última linha já estava visível
        bool atEnd = _autoLog.AtEnd;
        _autoLog.BeginUpdate();
        var line = $"{DateTime.Now:HH:mm:ss}  {msg}";
        _autoLog.Items.Add(fancy ? new LogBox.FancyLine(line) : line);
        while (_autoLog.Items.Count > MaxLogLines) _autoLog.Items.RemoveAt(0);
        if (atEnd) _autoLog.ScrollToEnd();
        _autoLog.EndUpdate();
    }

    // ---------------------------------------------------------------- tema
    /// <summary>Troca o tema. O WinForms só aplica o tema ao iniciar, então o programa reinicia.</summary>
    void ChangeTheme(ThemeKind kind)
    {
        if (kind == Theme.Kind) return;
        var msg = $"Trocar para o tema {Theme.Label(kind)}?" +
                  "\n\nO programa vai reiniciar para trocar o tema (as janelas reabrem sozinhas" +
                  (_engine.Running ? "; a automação volta DESLIGADA em todos" : "") + ").";
        if (MessageBox.Show(this, msg, Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        _cfg.ThemeKind = kind;
        _cfg.Save();
        Application.Restart();
    }

    // ---------------------------------------------------------------- teclas automáticas
    void EditRules()
    {
        ShowMain();
        bool wasRunning = _engine.Running, saved;
        _editingRules = true;
        _engine.SetRunning(false); // nada dispara enquanto as regras são editadas
        using (var f = new RulesForm(_cfg.Rules, _cfg.Regions, () => FindWindows().Select(w => new AutoEngine.Target(w.Hwnd, w.Title)).ToList()))
        {
            saved = f.ShowDialog(this) == DialogResult.OK;
            if (saved)
            {
                _cfg.Rules = f.Rules;
                _cfg.Save();
            }
        }
        AddLog(saved ? "Regras salvas." : "Edição cancelada: regras sem mudança.");
        _editingRules = false;
        ApplyActiveChars();
        if (!wasRunning && _activeChars.Count == 0 && saved && _cfg.Rules.Any(r => r.Enabled))
            AddLog($"Automação DESLIGADA: marque o personagem (ou aperte {ToggleKeyName} para todos) para as regras rodarem.");
    }

    // ---------------------------------------------------------------- tecla liga/desliga todos
    Keys ToggleKey => Hotkey.Parse(_cfg.ToggleAllHotkey);
    string ToggleKeyName => Hotkey.Format(ToggleKey);

    void UpdateToggleKeyText() => _toggleKeyBtn.Text = $"⌨ {ToggleKeyName} liga/desliga todos";

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        RegisterToggleKey();
    }

    bool RegisterToggleKey()
    {
        if (_hotkeyOk) { Native.UnregisterHotKey(Handle, HotkeyId); _hotkeyOk = false; }
        var k = ToggleKey;
        _hotkeyOk = Native.RegisterHotKey(Handle, HotkeyId, Hotkey.Modifiers(k), Hotkey.VirtualKey(k));
        _pauseHint.Text = _hotkeyOk ? "" : $"tecla {ToggleKeyName} indisponível: outro programa já usa";
        _pauseHint.ForeColor = _hotkeyOk ? Theme.Muted : Theme.Bad;
        return _hotkeyOk;
    }

    /// <summary>Abre a janelinha para escolher outra tecla; se a nova não puder ser registrada, volta para a anterior.</summary>
    void ChangeToggleKey()
    {
        var old = _cfg.ToggleAllHotkey;
        // solta o atalho enquanto escolhe, senão apertar a tecla atual dispararia o liga/desliga
        if (_hotkeyOk) { Native.UnregisterHotKey(Handle, HotkeyId); _hotkeyOk = false; }
        using var f = new HotkeyPickerForm(ToggleKey);
        if (f.ShowDialog(this) != DialogResult.OK || Hotkey.Format(f.Result) == Hotkey.Format(Hotkey.Parse(old)))
        {
            RegisterToggleKey();
            return;
        }
        _cfg.ToggleAllHotkey = Hotkey.Format(f.Result);
        if (RegisterToggleKey())
        {
            _cfg.Save();
            AddLog($"Tecla liga/desliga todos agora é {ToggleKeyName}");
        }
        else
        {
            var tried = _cfg.ToggleAllHotkey;
            _cfg.ToggleAllHotkey = old;
            RegisterToggleKey();
            MessageBox.Show(this, $"Não deu para usar {tried}: outro programa (ou o Windows) já usa essa tecla.\n\nContinua {ToggleKeyName}.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        UpdateToggleKeyText();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WM_HOTKEY && (int)m.WParam == HotkeyId)
        {
            TogglePauseAll();
            return;
        }
        base.WndProc(ref m);
    }

    /// <summary>Uma caixinha por personagem encontrado. Personagem que sumiu da lista é desligado.</summary>
    void RebuildCharToggles(List<WinInfo> found)
    {
        var titles = found.Select(w => w.Title).Distinct().ToList();
        foreach (var gone in _activeChars.Where(t => !titles.Contains(t)).ToList())
        {
            _activeChars.Remove(gone);
            AddLog($"{AutoEngine.ShortTitle(gone)}: jogo fechado, automação desligada nele");
        }
        _charPanel.SuspendLayout();
        foreach (Control c in _charPanel.Controls.Cast<Control>().ToList()) c.Dispose();
        _charPanel.Controls.Clear();
        if (titles.Count == 0)
            _charPanel.Controls.Add(new Label { Text = "Nenhum personagem aberto.", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(3, 4, 3, 3) });
        foreach (var title in titles)
        {
            var chk = new GradientCheckBox { Text = AutoEngine.ShortTitle(title), Tag = title, AutoSize = true, Checked = _activeChars.Contains(title), Margin = new Padding(3, 3, 14, 3) };
            StyleCharToggle(chk);
            chk.CheckedChanged += (_, _) =>
            {
                if (_suppressChar) return;
                if (chk.Checked) _activeChars.Add(title); else _activeChars.Remove(title);
                AddLog($"{chk.Text}: automação {(chk.Checked ? "LIGADA" : "desligada")}");
                ApplyActiveChars();
            };
            _charPanel.Controls.Add(chk);
        }
        _charPanel.ResumeLayout();
        ApplyActiveChars();
    }
    bool _suppressChar, _editingRules;

    void StyleCharToggle(CheckBox chk)
    {
        // nome sempre em negrito com degradê laranja animado (GradientCheckBox); marcado = caixinha marcada
        if (!chk.Font.Bold) chk.Font = new Font(Font, FontStyle.Bold);
    }

    /// <summary>Passa os personagens ligados para a automação e liga/desliga o motor conforme sobrou algum.</summary>
    void ApplyActiveChars()
    {
        _engine.ActiveTitles = _activeChars;
        _engine.SetRunning(_activeChars.Count > 0 && !_editingRules); // editando regras: nada dispara
        _suppressChar = true;
        foreach (var chk in _charPanel.Controls.OfType<CheckBox>())
        {
            chk.Checked = _activeChars.Contains((string)chk.Tag!);
            StyleCharToggle(chk);
        }
        _suppressChar = false;
    }

    /// <summary>Tecla liga/desliga todos (padrão Pause): com algum ligado, desliga todos (e lembra quais); com nenhum, religa os lembrados (ou todos).</summary>
    void TogglePauseAll()
    {
        var titles = _charPanel.Controls.OfType<CheckBox>().Select(c => (string)c.Tag!).ToList();
        if (_activeChars.Count > 0)
        {
            _lastActive = new HashSet<string>(_activeChars);
            _activeChars.Clear();
            AddLog($"{ToggleKeyName}: automação desligada em todos");
        }
        else
        {
            var back = titles.Where(_lastActive.Contains).ToList();
            if (back.Count == 0) back = titles;
            foreach (var t in back) _activeChars.Add(t);
            AddLog(back.Count == 0 ? $"{ToggleKeyName}: nenhum personagem aberto"
                : $"{ToggleKeyName}: automação LIGADA em " + string.Join(", ", back.Select(AutoEngine.ShortTitle)));
        }
        ApplyActiveChars();
    }

    // ---------------------------------------------------------------- misc
    void ShowMain()
    {
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Show();
        Activate();
    }

    void UpdateStatus()
    {
        int chars = _windows.Items.Count, regs = _cfg.Regions.Count, wins = _replicas.Count;
        _status.Text = $"{chars} {(chars == 1 ? "personagem encontrado" : "personagens encontrados")} · " +
                       $"{regs} {(regs == 1 ? "região" : "regiões")} · " +
                       $"{wins} {(wins == 1 ? "janela aberta" : "janelas abertas")}";
    }

    Button _updateBtn = null!;
    Label _updateNotice = null!;

    /// <summary>Vê no GitHub se tem versão nova e, se tiver, mostra o aviso no rodapé. Erros (sem internet) são ignorados.</summary>
    async Task CheckUpdateQuietly()
    {
        try
        {
            var latest = await Updater.GetLatestAsync();
            if (IsDisposed) return;
            bool newer = latest != null && latest.Version > Updater.Current;
            _updateNotice.Visible = newer;
            if (newer)
            {
                _updateNotice.Text = $"Programa desatualizado: tem a versão {Updater.Text(latest!.Version)} (a sua é {Updater.Text(Updater.Current)}). Clique aqui ou em Atualizar.";
                _updateNotice.ForeColor = Theme.Bad;
                _updateBtn.Text = $"Atualizar para v{Updater.Text(latest.Version)}";
                _updateBtnText = _updateBtn.Text;
            }
        }
        catch { } // sem internet / GitHub fora: tenta de novo mais tarde
    }

    string? _updateBtnText;

    /// <summary>Procura a versão mais nova no GitHub e, se a pessoa quiser, baixa, troca o exe e abre de novo.</summary>
    async Task CheckForUpdate()
    {
        string old = _updateBtnText ?? _updateBtn.Text;
        _updateBtn.Enabled = false;
        _updateBtn.Text = "Procurando versão nova...";
        try
        {
            Updater.Release? latest;
            try { latest = await Updater.GetLatestAsync(); }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Não consegui ver qual é a versão mais nova no GitHub (sem internet?).\n\n" + ex.Message,
                    "Atualizar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            var cur = Updater.Current;
            if (latest == null || latest.Version <= cur)
            {
                MessageBox.Show(this, $"Você já está na versão mais recente ({Updater.Text(cur)}).", "Atualizar",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            // notas da release sem as marcações do GitHub (##, **, `)
            var notes = System.Text.RegularExpressions.Regex.Replace(latest.Notes, @"(?m)^#+\s*", "").Replace("**", "").Replace("`", "").Replace("*", "").Trim();
            if (notes.Length > 1500) notes = notes[..1500] + "...";
            var ask = MessageBox.Show(this,
                $"Tem versão nova: {Updater.Text(latest.Version)} (a sua é {Updater.Text(cur)}).\n\n{notes}\n\n" +
                "Baixar e atualizar agora? O Cebolão vai fechar e abrir de novo sozinho (a automação fica desligada).",
                "Atualizar", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (ask != DialogResult.Yes) return;

            var dest = Updater.NewPath;
            try
            {
                await Updater.DownloadAsync(latest, dest, new Progress<int>(p => _updateBtn.Text = $"Baixando... {p}%"));
                Updater.Install(dest);
            }
            catch (Exception ex)
            {
                try { if (File.Exists(dest)) File.Delete(dest); } catch { }
                MessageBox.Show(this, "Não consegui atualizar. O programa continua na versão de antes.\n\n" + ex.Message,
                    "Atualizar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            AddLog($"Atualizado para a versão {Updater.Text(latest.Version)}. Abrindo de novo...", fancy: true);
            Updater.Restart();
            Close();
        }
        finally
        {
            if (!IsDisposed) { _updateBtn.Enabled = true; _updateBtn.Text = old; }
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        SaveOpenWindows(); // posições NÃO são salvas ao fechar: só pelo botão "Salvar"
        _engine.SetRunning(false);
        _engine.Dispose();
        if (_hotkeyOk) Native.UnregisterHotKey(Handle, HotkeyId);
        _watch.Stop();
        _focusTimer.Stop();
        _rune.Dispose();
        foreach (var a in _alerts.Values.Concat(_runeAlerts.Values)) a.Close();
        CloseAllReplicas();
        _cfg.Save();
        base.OnFormClosing(e);
    }
}
