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

    readonly ListView _windows;
    readonly CheckBox _chkAlert, _chkLogout, _chkDrops;
    readonly TwitchDrops _drops = new();
    readonly System.Windows.Forms.Timer _dropsTimer = new() { Interval = 60_000 };
    bool _dropsWarned;
    readonly Label _status;
    bool _suppressCheck;

    // teclas automáticas
    readonly AutoEngine _engine;
    readonly FlowLayoutPanel _charPanel;   // uma caixinha "ligada" por personagem
    readonly Label _pauseHint;            // aviso quando a tecla liga/desliga todos não pôde ser registrada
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
        ClientSize = new Size(600, 700);
        MinimumSize = new Size(460, 600);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(10), ColumnCount = 1, RowCount = 4 };
        // coluna com a largura da janela (sem isso ela cresce até caber a linha mais larga e passa da borda)
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // personagens (altura conforme a quantidade)
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // opções
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));   // teclas automáticas + log (fica com o resto)
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // status

        // atualizar o programa (versão nova no GitHub): fica embaixo do log, à esquerda; só aparece quando tem versão nova
        _updateBtn = new Button { Text = $"Atualizar (v{Updater.Text(Updater.Current)})", AutoSize = true, Margin = new Padding(0, 3, 3, 0), Visible = false };
        _updateBtn.Click += async (_, _) => await CheckForUpdate();

        // lista de janelas
        _windows = new ListView
        {
            Dock = DockStyle.Fill, View = View.Details, CheckBoxes = true, FullRowSelect = true,
            HeaderStyle = ColumnHeaderStyle.None, MultiSelect = false, HideSelection = false,
        };
        _windows.Columns.Add("", 420);
        _windows.ItemChecked += OnWindowChecked;
        _windows.DoubleClick += (_, _) => { if (SelectedWindow is { } w) Native.Activate(w.Hwnd); };
        // a coluna acompanha a largura da lista; ajusta depois do layout terminar (senão pega a largura antiga
        // e aparece uma barra de rolagem lateral que esconde a última linha)
        _windows.SizeChanged += (_, _) => { if (_windows.IsHandleCreated) BeginInvoke(FitWindowColumn); };
        _windowsBox = Section("Personagens", _windows);
        root.Controls.Add(_windowsBox);

        // opções (o resto fica no clique direito e nos botões das janelas dos recortes)
        var opts = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
        _chkAlert = new CheckBox
        {
            Text = "Alertas", AutoSize = true,
            Checked = _cfg.ShowFocusAlert || _cfg.ShowRuneAlert, Margin = new Padding(3, 3, 16, 3),
        };
        _chkAlert.CheckedChanged += (_, _) =>
        {
            _cfg.ShowFocusAlert = _cfg.ShowRuneAlert = _chkAlert.Checked;
            _cfg.Save(); UpdateRuneWatch(); UpdateFocusAlerts();
        };
        _cfg.ShowRuneAlert = _cfg.ShowFocusAlert = _chkAlert.Checked;
        var tips = new ToolTip { AutoPopDelay = 15000 };
        tips.SetToolTip(_chkAlert, "Pisca uma faixa em cima das janelas do personagem quando:\n" +
                                   "• o jogo está minimizado (a imagem fica congelada);\n" +
                                   "• o char está sem blank rune (\"You need a magic item to cast this spell.\").\n" +
                                   "Clicar na faixa leva para o jogo.");
        _chkLogout = new CheckBox { Text = "Deslogar", AutoSize = true, Checked = _cfg.LogoutOnNoRune };
        tips.SetToolTip(_chkLogout, "Desloga o char (aperta Ctrl+Q) quando acabam as blank runes:\n" +
                                    $"no {RuneWatcher.LimitWarnings}º aviso de \"You need a magic item to cast this spell.\".\n" +
                                    "Funciona mesmo com os Alertas desligados.");
        _chkLogout.CheckedChanged += (_, _) => { _cfg.LogoutOnNoRune = _chkLogout.Checked; _cfg.Save(); UpdateRuneWatch(); };
        // procura o "You need a magic item" se precisar para o alerta azul OU para deslogar (cada um funciona sozinho)
        void UpdateRuneWatch() => _rune.Enabled = _cfg.ShowRuneAlert || _cfg.LogoutOnNoRune;
        UpdateRuneWatch();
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
        // Twitch Drops: a extensão do Chrome pergunta aqui se está ligado e abre/confere a live sozinha
        _chkDrops = new CheckBox { Text = "Twitch Drops", AutoSize = true, Checked = _cfg.TwitchDrops, Margin = new Padding(16, 3, 3, 3) };
        tips.SetToolTip(_chkDrops, "Mantém uma live de Medivia Online aberta no Chrome para ganhar os drops da Twitch:\n" +
                                   "se nenhuma aba tiver uma live da categoria Medivia Online no ar, abre uma sozinha\n" +
                                   "(numa janelinha minimizada, sem tirar o foco do jogo).\n" +
                                   "Precisa da extensão do Cebolão no Chrome: clique em \"Baixar extensão\".");
        // fica embaixo do log, ao lado do Atualizar, e só aparece enquanto a extensão não estiver instalada
        _dropsBtn = new Button { Text = "Baixar extensão", AutoSize = true, Margin = new Padding(6, 3, 3, 0), Visible = !_cfg.TwitchExtensionSeen };
        tips.SetToolTip(_dropsBtn, "Salva a extensão do Chrome do Twitch Drops e mostra como instalar.");
        _dropsBtn.Click += (_, _) => InstallDropsExtension();
        _drops.Enabled = _cfg.TwitchDrops;
        _chkDrops.CheckedChanged += (_, _) =>
        {
            _cfg.TwitchDrops = _drops.Enabled = _chkDrops.Checked;
            _cfg.Save();
            _dropsWarned = false;
            AddLog(_chkDrops.Checked ? "Twitch Drops LIGADO: a extensão do Chrome confere a live a cada minuto." : "Twitch Drops desligado.");
            if (_chkDrops.Checked) CheckDrops(justEnabled: true);
        };
        _drops.Seen += () =>
        {
            if (!_cfg.TwitchExtensionSeen) { _cfg.TwitchExtensionSeen = true; _cfg.Save(); }
            _dropsBtn.Visible = false; // a extensão falou com o Cebolão: está instalada
        };
        _drops.Message += m => { if (_cfg.TwitchDrops) AddLog("Twitch Drops: " + m); };
        _dropsTimer.Tick += (_, _) => CheckDrops(false);
        _dropsTimer.Start();
        opts.Controls.AddRange(new Control[] { _chkAlert, _chkLogout, _chkDrops });
        var optsPanel = Section("Opções", opts);
        root.Controls.Add(optsPanel);
        // painel do tema Medivia: altura = a das opções (a linha da tabela é "AutoSize")
        if (optsPanel is GamePanel gp) Load += (_, _) => gp.Height = opts.PreferredSize.Height + gp.Padding.Vertical + gp.Body.Padding.Vertical;

        // teclas automáticas
        _engine = new AutoEngine(_cfg, () => FindWindows().Select(w => new AutoEngine.Target(w.Hwnd, w.Title)).ToList());
        Control auto = Theme.IsMedivia
            ? new GamePanel("Auto cast") { Dock = DockStyle.Fill }
            : new GroupBox { Text = "Auto cast", Dock = DockStyle.Fill, Padding = new Padding(8, 4, 8, 6) };
        // 2 colunas: personagens à esquerda e a engrenagem no canto direito, na altura dos nomes
        var autoTable = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 5 };
        autoTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        autoTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var rulesBtn = new IconButton(IconButton.Gear) { Margin = new Padding(0, 1, 0, 1) };
        _iconTips.SetToolTip(rulesBtn, "Configurar o Auto cast (regras e tecla liga/desliga todos)");
        rulesBtn.Click += (_, _) => EditRules();
        // embaixo da engrenagem: o livro abre o histórico de novidades de todas as versões
        var historyBtn = new IconButton(IconButton.Book) { Margin = new Padding(0, 1, 0, 1) };
        // lixeira: limpa o log (o mesmo tamanho dos outros, para os três ficarem alinhados)
        var clearLog = new IconButton(IconButton.Trash) { Margin = new Padding(0, 1, 0, 1) };
        _iconTips.SetToolTip(clearLog, "Limpar o log");
        // os três ícones um embaixo do outro, no meio (na altura) da faixa dos personagens, no canto direito
        var icons = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Anchor = AnchorStyles.Right,
            Margin = new Padding(2, 0, 0, 0), Padding = Padding.Empty,
        };
        icons.Controls.Add(rulesBtn);
        icons.Controls.Add(historyBtn);
        icons.Controls.Add(clearLog);
        _iconTips.SetToolTip(historyBtn, "Novidades de todas as versões");
        historyBtn.Click += (_, _) => Changelog.ShowAll(this);
        autoTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        autoTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        autoTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        autoTable.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        autoTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var autoTop = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = Padding.Empty, Dock = DockStyle.Fill };
        _pauseHint = new Label { Text = "", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(6, 8, 3, 3) };
        autoTop.Controls.Add(_pauseHint);
        // ligar/desligar a automação em cada personagem
        _charPanel = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 2) };
        // histórico do que a automação fez (mais novo embaixo)
        _autoLog = new LogBox
        {
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 9f), SelectionMode = SelectionMode.MultiExtended,
        };
        clearLog.Click += (_, _) => { _logAll.Clear(); _autoLog.Items.Clear(); };
        // em cima do log: "Ver no log:" Todos / cada personagem
        _logFilter = new LogFilterBar { Dock = DockStyle.Fill };
        _logFilter.Changed += RefillLog;
        // embaixo do log: Atualizar (e Baixar extensão, quando falta a extensão)
        var logBar = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 1, Margin = Padding.Empty };
        logBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var leftBtns = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty, Anchor = AnchorStyles.Top | AnchorStyles.Left };
        leftBtns.Controls.Add(_updateBtn);
        leftBtns.Controls.Add(_dropsBtn);
        logBar.Controls.Add(leftBtns, 0, 0);
        // personagens (com a janela Health) em cima, engrenagem no canto; embaixo, o aviso da tecla liga/desliga (quando tiver)
        autoTable.Controls.Add(_charPanel, 0, 0);
        autoTable.Controls.Add(icons, 1, 0);
        autoTable.Controls.Add(autoTop, 0, 1);
        autoTable.SetColumnSpan(autoTop, 2);
        autoTable.Controls.Add(_logFilter, 0, 2);
        autoTable.Controls.Add(_autoLog, 0, 3);
        autoTable.Controls.Add(logBar, 0, 4);
        autoTable.SetColumnSpan(_logFilter, 2);
        autoTable.SetColumnSpan(_autoLog, 2);
        autoTable.SetColumnSpan(logBar, 2);
        (auto is GamePanel autoPanel ? autoPanel.Body : auto).Controls.Add(autoTable);
        root.Controls.Add(auto);
        AddLog($"Automação desligada. Configure as teclas e marque o personagem que deve rodar (ou aperte {ToggleKeyName} para todos).");
        _engine.Log += AddLog;
        _engine.BlankRemoved += (r, msg) =>
        {
            r.BlankToo = false;
            _cfg.Save(); // continua sem a blank rune se fechar o programa
            AddLog(msg, fancy: true);
        };
        _engine.RuleDisabled += (r, msg) =>
        {
            r.Enabled = false;
            _cfg.Save(); // continua desligada se fechar o programa
            AddLog(msg, fancy: true);
        };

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
        // depois de atualizar: mostra o que mudou (com a janela principal já na tela)
        Shown += (_, _) => BeginInvoke(() => Changelog.ShowIfUpdated(this, _cfg));
        Theme.StyleForm(this);
    }

    readonly ToolTip _iconTips = new() { AutoPopDelay = 15000 };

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
            // trava: só janelas com "Medivia" no título (o CS2 também é SDL_app)
            if (!title.Contains("Medivia", StringComparison.OrdinalIgnoreCase)) return true;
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
            headerH = 0; // lista sem cabeçalho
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
            // primeira vez: abre o editor de recortes direto (não há botão para isso na tela principal)
            BeginInvoke(() =>
            {
                SyncListChecks();
                MessageBox.Show(this,
                    "Você ainda não marcou nenhum recorte.\n\nVou abrir o editor para você marcar as partes do jogo " +
                    "que quer ver (por exemplo: tela do jogo, barra de vida/mana, cooldown). Só precisa fazer isso uma vez.\n\n" +
                    "Depois dá para editar pelo botão ✎ ou pelo clique direito em cima de um recorte.",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                EditRegions(w.Hwnd, null);
                if (_cfg.Regions.Any(r => r.Enabled) && Native.IsWindow(w.Hwnd))
                {
                    OpenReplicas(w);
                    SyncListChecks();
                    SaveOpenWindows();
                    UpdateStatus();
                }
            });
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
        rep.SettingsChanged += OnSettingsChanged;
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
        var line = $"{DateTime.Now:HH:mm:ss}  {msg}";
        object item = fancy ? new LogBox.FancyLine(line) : line;
        // guarda tudo (para trocar o filtro depois); na tela, só o que passa no filtro
        _logAll.Add(item);
        if (_logAll.Count > MaxLogKept) _logAll.RemoveRange(0, _logAll.Count - MaxLogKept);
        if (!PassesFilter(item)) return;
        // só segue o final se a última linha já estava visível
        bool atEnd = _autoLog.AtEnd;
        _autoLog.BeginUpdate();
        _autoLog.Items.Add(item);
        while (_autoLog.Items.Count > MaxLogLines) _autoLog.Items.RemoveAt(0);
        if (atEnd) _autoLog.ScrollToEnd();
        _autoLog.EndUpdate();
    }

    /// <summary>Todas as linhas do log (sem filtro), as mais novas no fim.</summary>
    readonly List<object> _logAll = new();
    const int MaxLogKept = 3000;
    LogFilterBar _logFilter = null!;

    /// <summary>Com um personagem escolhido no filtro, só as linhas que falam dele.</summary>
    bool PassesFilter(object item) =>
        _logFilter?.Selected is not { } name ||
        (item.ToString() ?? "").Contains(name, StringComparison.OrdinalIgnoreCase);

    /// <summary>Monta o log de novo com o filtro escolhido (vai para o fim).</summary>
    void RefillLog()
    {
        _autoLog.BeginUpdate();
        _autoLog.Items.Clear();
        foreach (var item in _logAll.Where(PassesFilter).TakeLast(MaxLogLines)) _autoLog.Items.Add(item);
        _autoLog.ScrollToEnd();
        _autoLog.EndUpdate();
    }

    /// <summary>Opções do filtro: cada personagem aberto (o escolhido continua, mesmo que o jogo tenha fechado).</summary>
    void RefreshLogFilter(IEnumerable<string> titles) =>
        _logFilter.SetNames(titles.Where(t => !AutoEngine.IsLoggedOut(t)).Select(AutoEngine.ShortTitle));

    // ---------------------------------------------------------------- Twitch Drops
    /// <summary>Com o Twitch Drops ligado: abre o Chrome se estiver fechado, ou avisa se a extensão não está respondendo.</summary>
    void CheckDrops(bool justEnabled)
    {
        if (!_cfg.TwitchDrops) return;
        if (!_drops.Listening)
        {
            if (!_dropsWarned) AddLog($"Twitch Drops: não consegui abrir a porta {TwitchDrops.Port} (outro Cebolão aberto?). A extensão não vai conseguir falar com este.");
            _dropsWarned = true;
            return;
        }
        if (!TwitchDrops.ChromeRunning())
        {
            if (_cfg.TwitchExtensionSeen && TwitchDrops.StartChrome())
                AddLog("Twitch Drops: Chrome fechado, abrindo ele minimizado (a extensão abre a live).");
            else if (!_dropsWarned)
            {
                AddLog("Twitch Drops: abra o Chrome com a extensão do Cebolão instalada (botão \"Baixar extensão\").");
                _dropsWarned = true;
            }
            return;
        }
        // Chrome aberto: a extensão pergunta a cada minuto. Sem notícia há 3 minutos = não está instalada/ligada.
        if (!justEnabled && DateTime.Now - _drops.LastSeen > TimeSpan.FromMinutes(3) && !_dropsWarned)
        {
            AddLog("Twitch Drops: a extensão do Chrome não respondeu. Instale pelo botão \"Baixar extensão\" (ou ligue ela em chrome://extensions).");
            _dropsBtn.Visible = true; // pode ter sido removida do Chrome: o botão volta
            _dropsWarned = true;
        }
        else if (DateTime.Now - _drops.LastSeen < TimeSpan.FromMinutes(2)) _dropsWarned = false;
    }

    void InstallDropsExtension()
    {
        string dir;
        try { dir = TwitchDrops.SaveExtension(); }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Não consegui salvar a extensão.\n\n" + ex.Message, "Twitch Drops", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        try { Clipboard.SetText(dir); } catch { }
        try { Process.Start("explorer.exe", $"\"{dir}\""); } catch { }
        var ok = MessageBox.Show(this,
            $"A extensão foi salva na pasta:\n{dir}\n(o caminho já está copiado, é só colar com Ctrl+V)\n\n" +
            "Para instalar no Chrome:\n" +
            "1. Na página de extensões do Chrome (vou abrir ao clicar em OK), ligue o \"Modo do desenvolvedor\" no canto de cima, à direita.\n" +
            "2. Clique em \"Carregar sem compactação\" e escolha a pasta acima (cole o caminho com Ctrl+V).\n" +
            "3. Pronto: aparece \"Cebolão Twitch Drops\". Deixe a caixinha \"Twitch Drops\" marcada no Cebolão.\n\n" +
            "Não apague a pasta depois de instalar (o Chrome usa ela). Esteja logado na sua conta da Twitch no Chrome.",
            "Twitch Drops: instalar a extensão", MessageBoxButtons.OKCancel, MessageBoxIcon.Information);
        if (ok == DialogResult.OK) TwitchDrops.OpenExtensionsPage();
    }

    // ---------------------------------------------------------------- teclas automáticas
    void EditRules()
    {
        ShowMain();
        bool wasRunning = _engine.Running, saved;
        _editingRules = true;
        _engine.SetRunning(false); // nada dispara enquanto as regras são editadas
        using (var f = new RulesForm(_cfg.Rules, _cfg.Regions, () => FindWindows().Select(w => new AutoEngine.Target(w.Hwnd, w.Title)).ToList(),
                   () => ToggleKeyName, ChangeToggleKey))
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
        _pauseHint.Visible = !_hotkeyOk; // sem aviso, a linha some (não deixa espaço vazio acima do log)
        _pauseHint.ForeColor = _hotkeyOk ? Theme.Muted : Theme.Bad;
        return _hotkeyOk;
    }

    /// <summary>Abre a janelinha para escolher outra tecla; se a nova não puder ser registrada, volta para a anterior.</summary>
    void ChangeToggleKey(IWin32Window owner)
    {
        var old = _cfg.ToggleAllHotkey;
        // solta o atalho enquanto escolhe, senão apertar a tecla atual dispararia o liga/desliga
        if (_hotkeyOk) { Native.UnregisterHotKey(Handle, HotkeyId); _hotkeyOk = false; }
        using var f = new HotkeyPickerForm(ToggleKey);
        if (f.ShowDialog(owner) != DialogResult.OK || Hotkey.Format(f.Result) == Hotkey.Format(Hotkey.Parse(old)))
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
            MessageBox.Show(owner, $"Não deu para usar {tried}: outro programa (ou o Windows) já usa essa tecla.\n\nContinua {ToggleKeyName}.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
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
            // nome do char e, embaixo, a janela Health dele ao vivo
            var hwnd = found.First(w => w.Title == title).Hwnd;
            var box = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Margin = new Padding(0, 0, 8, 0) };
            var chk = new GradientCheckBox { Text = AutoEngine.ShortTitle(title), Tag = title, AutoSize = true, Checked = _activeChars.Contains(title), Margin = new Padding(3, 3, 14, 3) };
            StyleCharToggle(chk);
            chk.CheckedChanged += (_, _) =>
            {
                if (_suppressChar) return;
                if (chk.Checked) _activeChars.Add(title); else _activeChars.Remove(title);
                AddLog($"{chk.Text}: automação {(chk.Checked ? "LIGADA" : "desligada")}");
                ApplyActiveChars();
            };
            box.Controls.Add(chk);
            box.Controls.Add(new HealthView(hwnd));
            _charPanel.Controls.Add(box);
        }
        _charPanel.ResumeLayout();
        RefreshLogFilter(titles);
        ApplyActiveChars();
    }
    bool _suppressChar, _editingRules;

    /// <summary>As caixinhas dos personagens (cada uma fica junto com a janela Health do char).</summary>
    IEnumerable<CheckBox> CharChecks() =>
        _charPanel.Controls.Cast<Control>().SelectMany(c => c.Controls.OfType<CheckBox>());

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
        foreach (var chk in CharChecks())
        {
            chk.Checked = _activeChars.Contains((string)chk.Tag!);
            StyleCharToggle(chk);
        }
        _suppressChar = false;
    }

    /// <summary>Tecla liga/desliga todos (padrão Pause): com algum ligado, desliga todos (e lembra quais); com nenhum, religa os lembrados (ou todos).</summary>
    void TogglePauseAll()
    {
        var titles = CharChecks().Select(c => (string)c.Tag!).ToList();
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
    /// <summary>"Baixar extensão" (Twitch Drops): só aparece enquanto a extensão não falou com o Cebolão.</summary>
    Button _dropsBtn = null!;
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
            if (!_updateBtn.Enabled) return; // procurando/baixando agora: não mexe no botão
            _updateBtn.Visible = newer; // o botão só aparece se a pessoa não está na versão mais nova
            if (newer)
            {
                _updateNotice.Text = $"Programa desatualizado: tem a versão {Updater.Text(latest!.Version)} (a sua é {Updater.Text(Updater.Current)}). Clique aqui ou em Atualizar.";
                _updateNotice.ForeColor = Theme.Bad;
                _updateBtn.Text = $"Atualizar p/ v{Updater.Text(latest.Version)}";
                _updateBtnText = _updateBtn.Text;
                // o botão não muda de tamanho com o texto (senão pula para a linha de baixo): largura fixa
                _updateBtn.MinimumSize = Size.Empty;
                _updateBtn.MinimumSize = new Size(_updateBtn.GetPreferredSize(Size.Empty).Width, 0);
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
        _updateBtn.Text = "Procurando...";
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
                await Updater.DownloadAsync(latest, dest, new Progress<int>(p => _updateBtn.Text = $"Baixando {p}%"));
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
        _dropsTimer.Stop();
        _drops.Dispose();
        foreach (var a in _alerts.Values.Concat(_runeAlerts.Values)) a.Close();
        CloseAllReplicas();
        _cfg.Save();
        base.OnFormClosing(e);
    }
}
