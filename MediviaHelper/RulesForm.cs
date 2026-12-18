namespace MediviaHelper;

/// <summary>Edita a lista de teclas automáticas (regras).</summary>
public partial class RulesForm : Form
{
    public List<KeyRule> Rules { get; }

    readonly Func<List<AutoEngine.Target>> _findWindows;
    readonly IReadOnlyList<RegionDef> _regions;
    readonly ListBox _list;
    readonly TextBox _name, _hex;
    readonly CheckBox _enabled;
    readonly ComboBox _window, _readFrom, _action, _key, _trigger;
    const string LastUsed = "(o personagem usado por último)";
    readonly Button _pickArea;
    readonly Label _areaLabel;
    readonly CheckBox _clickOnPixel;
    readonly ComboBox _where;
    readonly Button _pickSearch;
    readonly Label _searchLabel;
    readonly NumericUpDown _minMatches;
    readonly Label _blockAreaLabel;
    readonly ListBox _blockList;
    readonly Button _blockPick, _blockCrop, _blockClear, _blockAreaBtn;
    readonly ComboBox _blockWhere;
    readonly CheckBox _reqEnabled;
    readonly ListBox _reqColors;
    readonly Button _reqAdd, _reqRemove, _reqAreaBtn;
    readonly Label _reqAreaLabel;
    readonly NumericUpDown _reqMin;
    readonly NumericUpDown _blockPause;
    readonly NumericUpDown _px, _py, _tol, _min, _max, _repeat, _repeatMin;
    readonly Panel _liveSwatch;
    readonly ListBox _colors;
    readonly Button _addCurrent, _addFromShot, _removeColor;
    readonly Label _live;
    /// <summary>Rodapé com o botão de testar (nas runas/munição o botão fica dentro do painel, embaixo do Conferir).</summary>
    TableLayoutPanel _footer = null!;
    readonly Button _pick;
    readonly Control[] _colorControls;
    readonly System.Windows.Forms.Timer _liveTimer = new() { Interval = 400 };
    bool _suppress;
    readonly Dictionary<Control, Label> _rowLabels = new();
    /// <summary>Campo que está junto com um ícone "?": o conjunto (esconder o campo esconde o conjunto todo).</summary>
    readonly Dictionary<Control, Control> _rowHosts = new();
    readonly TableLayoutPanel _side;
    readonly FlowLayoutPanel _areaRow, _searchRow, _colorBtns, _reqBtns, _reqAreaRow, _blockBtns, _blockAreaRow;

    static readonly string[] KeyChoices = BuildKeyChoices();

    static string[] BuildKeyChoices()
    {
        var l = new List<string>();
        for (int i = 1; i <= 12; i++) l.Add($"F{i}");
        for (int i = 0; i <= 9; i++) l.Add($"D{i}");
        for (char c = 'A'; c <= 'Z'; c++) l.Add(c.ToString());
        for (int i = 0; i <= 9; i++) l.Add($"NumPad{i}");
        l.AddRange(new[] { "Space", "Enter", "Tab", "Escape", "Insert", "Delete", "Home", "End",
                           "PageUp", "PageDown", "Up", "Down", "Left", "Right",
                           "Multiply", "Add", "Subtract", "Decimal", "Divide" });
        return l.ToArray();
    }

    static readonly string[] ActionNames = { "Apertar tecla", "Clique DIREITO do mouse", "Clique ESQUERDO do mouse" };
    static readonly string[] TriggerNames = { "Sempre (só pelo tempo)", "Quando a cor SUMIR", "Quando a cor APARECER" };

    public RulesForm(IEnumerable<KeyRule> rules, IReadOnlyList<RegionDef> regions, Func<List<AutoEngine.Target>> findWindows,
                     Func<string> toggleKeyText, Action<IWin32Window> changeToggleKey)
    {
        // regra de só blank rune fora do lugar (ex.: versão anterior jogou ela para o topo de tudo): volta para junto do personagem dela
        Load += (_, _) => ArrangeRules();
        Rules = rules.Select(r => r.Clone()).ToList();
        _regions = regions;
        _findWindows = findWindows;

        Text = "Auto cast";
        if (AppIcon.Value != null) Icon = AppIcon.Value;
        Font = new Font("Segoe UI", 9f);
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(1000, 1000);
        MinimumSize = new Size(860, 700);

        // ----- esquerda: lista -----
        var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(8) };
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new Size(420, 0), Margin = new Padding(0, 0, 0, 6),
            Text = "A ordem é a prioridade: a regra de cima ganha quando duas estão prontas ao mesmo tempo " +
                   "(no máximo uma tecla por personagem a cada 0,1 s).",
        });
        _list = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 24 };
        _list.DrawItem += DrawRuleItem;
        // regra selecionada: brilho passando em looping
        LightSweep.Tick += SweepSelected;
        FormClosed += (_, _) => LightSweep.Tick -= SweepSelected;
        _list.SelectedIndexChanged += (_, _) => { if (!_suppress) ShowRule(Selected); };
        left.Controls.Add(_list);
        var listBtns = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        Button B(string t, Action a) { var b = new Button { Text = t, AutoSize = true }; b.Click += (_, _) => a(); listBtns.Controls.Add(b); return b; }
        var add = B("+ Nova regra...", AddRule);
        add.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        B("Duplicar", DuplicateRule);
        B("Remover", RemoveRule);
        B("▲", () => MoveRule(-1));
        B("▼", () => MoveRule(1));
        left.Controls.Add(listBtns);

        // tecla que liga/desliga a automação em todos os chars: ícone de teclado + a tecla (clique para trocar;
        // vale na hora, não depende do Salvar)
        var keyRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Left, Margin = new Padding(0), Cursor = Cursors.Hand };
        var keyIcon = new IconButton(IconButton.Keyboard, 24) { Margin = new Padding(0, 0, 4, 0) };
        var keyText = new Label { AutoSize = true, Margin = new Padding(0, 4, 0, 0), Cursor = Cursors.Hand, Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
        var keyHint = new Label { AutoSize = true, Margin = new Padding(4, 4, 0, 0), Cursor = Cursors.Hand, ForeColor = Theme.Muted, Text = "liga/desliga todos" };
        void ShowKey() => keyText.Text = toggleKeyText();
        void ChangeKey() { changeToggleKey(this); ShowKey(); }
        ShowKey();
        var tips = new ToolTip();
        foreach (Control c in new Control[] { keyRow, keyIcon, keyText, keyHint })
        {
            c.Click += (_, _) => ChangeKey();
            tips.SetToolTip(c, "Tecla que liga/desliga a automação em todos os personagens. Clique para trocar.");
        }
        keyRow.Controls.AddRange(new Control[] { keyIcon, keyText, keyHint });

        // ----- direita: edição -----
        // cabeçalho (vale para todos os tipos): tipo, nome, ativa, personagem
        var header = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(8, 8, 8, 0), ColumnCount = 2 };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 135));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        int hrow = 0;
        void HRow(string label, Control c)
        {
            var l = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left };
            header.Controls.Add(l, 0, hrow);
            header.Controls.Add(c, 1, hrow);
            _rowLabels[c] = l;
            hrow++;
        }
        _kindTitle = new Label { AutoSize = true, Font = new Font("Segoe UI", 11f, FontStyle.Bold), Margin = new Padding(3, 0, 3, 6) };
        header.Controls.Add(_kindTitle, 0, hrow); header.SetColumnSpan(_kindTitle, 2); hrow++;

        // painel "Avançada": todas as opções (regras antigas)
        var side = _side = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(8), ColumnCount = 2, AutoScroll = true, Visible = false };
        side.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 135));
        side.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        int row = 0;
        void Row(string label, Control c)
        {
            var l = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left };
            side.Controls.Add(l, 0, row);
            side.Controls.Add(c, 1, row);
            _rowLabels[c] = l;
            row++;
        }
        void Full(Control c) { side.Controls.Add(c, 0, row); side.SetColumnSpan(c, 2); row++; }

        _name = new TextBox { Dock = DockStyle.Fill };
        _name.TextChanged += (_, _) => Edit(r => r.Name = _name.Text);
        HRow("Nome:", _name);

        _enabled = new CheckBox { Text = "Ativa", AutoSize = true };
        _enabled.CheckedChanged += (_, _) => Edit(r => r.Enabled = _enabled.Checked);
        HRow("", _enabled);

        _window = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _window.SelectedIndexChanged += (_, _) =>
        {
            Edit(r => r.WindowTitle = _window.SelectedIndex <= 0 ? "" : (string)_window.SelectedItem!);
            UpdateReadFrom();
            if (!_suppress) ArrangeRules(); // trocou de personagem: arruma a ordem dentro do personagem novo
        };
        HRow("Personagem:", _window);

        // de qual janela ler a cor / testar quando a regra vale para todos os personagens
        _readFrom = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _readFrom.SelectedIndexChanged += (_, _) => { if (!_suppress) UpdateLive(); };
        HRow("Ler/testar no:", _readFrom);

        _action = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _action.Items.AddRange(ActionNames);
        _action.SelectedIndexChanged += (_, _) => { Edit(r => r.Action = (ActionKind)_action.SelectedIndex); UpdateColorEnabled(); };
        Row("Ação:", _action);

        _key = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, MaxDropDownItems = 20 };
        _key.Items.AddRange(KeyChoices);
        _key.SelectedIndexChanged += (_, _) => Edit(r => r.Key = (string)_key.SelectedItem!);
        Row("Tecla:", _key);

        // de [mín] a [máx] vezes: sorteia entre os dois. Um não passa do outro (o outro acompanha).
        _repeatMin = new NumericUpDown { Width = 55, Minimum = 1, Maximum = 50 };
        _repeat = new NumericUpDown { Width = 55, Minimum = 1, Maximum = 50 };
        _repeatMin.ValueChanged += (_, _) =>
        {
            if (!_suppress && _repeat.Value < _repeatMin.Value) _repeat.Value = _repeatMin.Value;
            Edit(r => r.RepeatMin = (int)_repeatMin.Value);
        };
        _repeat.ValueChanged += (_, _) =>
        {
            if (!_suppress && _repeatMin.Value > _repeat.Value) _repeatMin.Value = _repeat.Value;
            Edit(r => r.RepeatMax = (int)_repeat.Value);
        };
        var repeatRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        repeatRow.Controls.Add(new Label { AutoSize = true, Margin = new Padding(0, 6, 4, 0), Text = "de" });
        repeatRow.Controls.Add(_repeatMin);
        repeatRow.Controls.Add(new Label { AutoSize = true, Margin = new Padding(4, 6, 4, 0), Text = "a" });
        repeatRow.Controls.Add(_repeat);
        repeatRow.Controls.Add(new Label { AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(4, 6, 0, 0), Text = "vezes" });
        Row("Repetir:", repeatRow);

        _pickArea = new Button { Text = "Escolher área do clique...", AutoSize = true };
        _pickArea.Click += (_, _) => PickArea();
        _areaLabel = new Label { AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Theme.Muted };
        _areaRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        _areaRow.Controls.Add(_pickArea);
        _areaRow.Controls.Add(_areaLabel);
        Row("Área do clique:", _areaRow);

        _clickOnPixel = new CheckBox { Text = "Clicar no mesmo pixel da cor", AutoSize = true };
        _clickOnPixel.CheckedChanged += (_, _) => { Edit(r => r.ClickOnPixel = _clickOnPixel.Checked); UpdateColorEnabled(); };
        Row("", _clickOnPixel);

        _trigger = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _trigger.Items.AddRange(TriggerNames);
        _trigger.SelectedIndexChanged += (_, _) => { Edit(r => r.Trigger = (TriggerKind)_trigger.SelectedIndex); UpdateColorEnabled(); };
        Row("Quando:", _trigger);

        // intervalos em segundos (com 2 casas); na configuração continuam guardados em milissegundos
        _min = new NumericUpDown { Dock = DockStyle.Fill, Minimum = 0.05m, Maximum = 3600, Increment = 0.1m, DecimalPlaces = 2 };
        _max = new NumericUpDown { Dock = DockStyle.Fill, Minimum = 0.05m, Maximum = 3600, Increment = 0.1m, DecimalPlaces = 2 };
        _min.ValueChanged += (_, _) => { if (_max.Value < _min.Value) _max.Value = _min.Value; Edit(r => r.MinDelayMs = ToMs(_min.Value)); };
        _max.ValueChanged += (_, _) => { if (_min.Value > _max.Value) _min.Value = _max.Value; Edit(r => r.MaxDelayMs = ToMs(_max.Value)); };
        Row("Intervalo mín. (s):", _min);
        var maxHost = Help.With(_max, "Depois de cada ação, espera um tempo sorteado entre o mínimo e o máximo (em segundos) antes de poder repetir.", out _);
        Row("Intervalo máx. (s):", maxHost);
        _rowLabels[_max] = _rowLabels[maxHost];
        _rowHosts[_max] = maxHost;

        _where = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _where.Items.AddRange(new object[] { "Em um pixel", "Em uma área (procurar a cor)" });
        _where.SelectedIndexChanged += (_, _) =>
        {
            Edit(r =>
            {
                r.SearchInArea = _where.SelectedIndex == 1;
                // primeira vez no modo área: começa com uma área em volta do pixel
                if (r.SearchInArea && r.SearchX == 0 && r.SearchY == 0)
                {
                    r.SearchX = Math.Max(0, r.PixelX - r.SearchW / 2);
                    r.SearchY = Math.Max(0, r.PixelY - r.SearchH / 2);
                }
            });
            if (!_suppress) { UpdateColorEnabled(); UpdateLive(); }
        };
        Row("Onde procurar:", _where);

        _pick = new Button { Text = "Escolher pixel no print do jogo... (troca a cor selecionada)", AutoSize = true };
        _pick.Click += (_, _) => PickPixel();
        Full(_pick);

        _px = new NumericUpDown { Dock = DockStyle.Fill, Minimum = 0, Maximum = 20000 };
        _py = new NumericUpDown { Dock = DockStyle.Fill, Minimum = 0, Maximum = 20000 };
        _px.ValueChanged += (_, _) => { Edit(r => r.PixelX = (int)_px.Value); if (!_suppress) UpdateColorEnabled(); };
        _py.ValueChanged += (_, _) => { Edit(r => r.PixelY = (int)_py.Value); if (!_suppress) UpdateColorEnabled(); };
        Row("Pixel X:", _px);
        Row("Pixel Y:", _py);

        _pickSearch = new Button { Text = "Escolher área de busca...", AutoSize = true };
        _pickSearch.Click += (_, _) => PickSearchArea();
        _searchLabel = new Label { AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Theme.Muted };
        _searchRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        _searchRow.Controls.Add(_pickSearch);
        _searchRow.Controls.Add(_searchLabel);
        Row("Área de busca:", _searchRow);

        _minMatches = new NumericUpDown { Dock = DockStyle.Fill, Minimum = 1, Maximum = 1_000_000 };
        _minMatches.ValueChanged += (_, _) => { Edit(r => r.MinMatches = (int)_minMatches.Value); };
        Row("Mínimo de pixels:", _minMatches);

        // lista de cores: o pixel "bate" se estiver em QUALQUER uma delas
        _colors = new ListBox
        {
            Dock = DockStyle.Fill, Height = 92, IntegralHeight = false,
            DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 22,
        };
        _colors.DrawItem += DrawColorItem;
        _colors.SelectedIndexChanged += (_, _) =>
        {
            if (_suppress) return;
            _suppress = true;
            _hex!.Text = _colors.SelectedItem as string ?? "";
            _suppress = false;
            UpdateColorButtons();
        };
        Row("Cores:", _colors);

        _colorBtns = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = Padding.Empty, MaximumSize = new Size(270, 0) };
        _addCurrent = new Button { Text = "+ Cor atual do pixel", AutoSize = true };
        _addCurrent.Click += (_, _) => AddCurrentColor();
        _addFromShot = new Button { Text = "+ Cor do print...", AutoSize = true };
        _addFromShot.Click += (_, _) => AddColorFromShot();
        _removeColor = new Button { Text = "Remover cor", AutoSize = true };
        _removeColor.Click += (_, _) => RemoveColor();
        _colorBtns.Controls.AddRange(new Control[] { _addCurrent, _addFromShot, _removeColor });
        Row("", _colorBtns);

        _hex = new TextBox { Width = 80 };
        _hex.TextChanged += (_, _) =>
        {
            if (_suppress || Selected == null || _colors.SelectedIndex < 0) return;
            try
            {
                var hex = KeyRule.ToHex(ColorTranslator.FromHtml(_hex.Text.Trim()));
                SetColorAt(_colors.SelectedIndex, hex);
            }
            catch { }
        };
        Row("Editar cor (hex):", _hex);

        _tol = new NumericUpDown { Dock = DockStyle.Fill, Minimum = 0, Maximum = 255 };
        _tol.ValueChanged += (_, _) => Edit(r => r.Tolerance = (int)_tol.Value);
        Row("Tolerância:", _tol);

        // ----- exigência: só executa se uma cor estiver numa área -----
        Full(new Label
        {
            AutoSize = true, MaximumSize = new Size(390, 0), Margin = new Padding(3, 12, 3, 2),
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Text = "Exigir (opcional): só executar se esta cor estiver numa área",
        });
        _reqEnabled = new CheckBox { Text = "Exigir cor na área", AutoSize = true };
        _reqEnabled.CheckedChanged += (_, _) => { Edit(r => r.RequireEnabled = _reqEnabled.Checked); if (!_suppress) { UpdateRequireControls(); RefreshList(); UpdateLive(); } };
        Row("", _reqEnabled);
        _reqColors = new ListBox { Dock = DockStyle.Fill, Height = 64, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 20, IntegralHeight = false };
        _reqColors.DrawItem += DrawColorItem;
        Row("Cores exigidas:", _reqColors);
        _reqBtns = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = Padding.Empty, MaximumSize = new Size(270, 0) };
        _reqAdd = new Button { Text = "+ Cor do print...", AutoSize = true };
        _reqAdd.Click += (_, _) => AddRequireColor();
        _reqRemove = new Button { Text = "Remover cor", AutoSize = true };
        _reqRemove.Click += (_, _) => RemoveRequireColor();
        _reqBtns.Controls.AddRange(new Control[] { _reqAdd, _reqRemove });
        Row("", _reqBtns);
        _reqAreaBtn = new Button { Text = "Escolher área...", AutoSize = true };
        _reqAreaBtn.Click += (_, _) => PickRequireArea();
        _reqAreaLabel = new Label { AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Theme.Muted };
        _reqAreaRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        _reqAreaRow.Controls.Add(_reqAreaBtn);
        _reqAreaRow.Controls.Add(_reqAreaLabel);
        Row("Área:", _reqAreaRow);
        _reqMin = new NumericUpDown { Dock = DockStyle.Fill, Minimum = 1, Maximum = 1000000 };
        _reqMin.ValueChanged += (_, _) => { Edit(r => r.RequireMinMatches = (int)_reqMin.Value); if (!_suppress) UpdateLive(); };
        Row("Mínimo de pixels:", _reqMin);

        // ----- bloqueio por imagem (ex.: "You are full.") -----
        Full(new Label
        {
            AutoSize = true, MaximumSize = new Size(390, 0), Margin = new Padding(3, 12, 3, 2),
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Text = "Bloqueio (opcional): não executar se QUALQUER destas imagens estiver na tela",
        });
        _blockList = new ListBox { Dock = DockStyle.Fill, Height = 64, IntegralHeight = false, HorizontalScrollbar = true };
        _blockList.SelectedIndexChanged += (_, _) => { if (!_suppress && _blockClear != null) _blockClear.Enabled = _blockList.SelectedIndex >= 0; };
        Row("Imagens:", _blockList);
        _blockBtns = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = Padding.Empty, MaximumSize = new Size(270, 0) };
        _blockPick = new Button { Text = "Escolher arquivo...", AutoSize = true };
        _blockPick.Click += (_, _) => PickBlockImage();
        _blockCrop = new Button { Text = "Recortar do jogo...", AutoSize = true };
        _blockCrop.Click += (_, _) => CropBlockImage();
        _blockClear = new Button { Text = "Remover imagem", AutoSize = true };
        _blockClear.Click += (_, _) => RemoveBlockImage();
        _blockBtns.Controls.AddRange(new Control[] { _blockPick, _blockCrop, _blockClear });
        Row("", _blockBtns);

        _blockWhere = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _blockWhere.Items.AddRange(new object[] { "Na janela inteira", "Só numa área" });
        _blockWhere.SelectedIndexChanged += (_, _) => { Edit(r => r.BlockInArea = _blockWhere.SelectedIndex == 1); if (!_suppress) UpdateBlockControls(); };
        Row("Procurar a imagem:", _blockWhere);
        _blockAreaBtn = new Button { Text = "Escolher área...", AutoSize = true };
        _blockAreaBtn.Click += (_, _) => PickBlockArea();
        _blockAreaLabel = new Label { AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Theme.Muted };
        _blockAreaRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        _blockAreaRow.Controls.Add(_blockAreaBtn);
        _blockAreaRow.Controls.Add(_blockAreaLabel);
        Row("", _blockAreaRow);
        _blockPause = new NumericUpDown { Dock = DockStyle.Fill, Minimum = 0, Maximum = 3600, Increment = 5, DecimalPlaces = 1 };
        _blockPause.ValueChanged += (_, _) => Edit(r => r.BlockPauseMs = ToMs(_blockPause.Value));
        Row("Ao achar, pausar (s):", _blockPause);

        var liveRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        _liveSwatch = new Panel { Size = new Size(28, 20), BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(3, 4, 4, 3) };
        _live = new Label { AutoSize = true, MaximumSize = new Size(380, 0), Margin = new Padding(0, 6, 0, 0) };
        liveRow.Controls.Add(_liveSwatch);
        liveRow.Controls.Add(_live);

        _colorControls = new Control[] { _where, _pick, _px, _py, _pickSearch, _minMatches, _colors, _addCurrent, _addFromShot, _removeColor, _hex, _tol };

        _test = new Button { Text = "Testar ação agora (envia 1 vez)", AutoSize = true, Margin = new Padding(3, 8, 3, 3) };
        _test.Click += (_, _) => TestKey();

        // rodapé do painel da direita: só o botão de testar (o texto "Agora:" saiu; _live continua sendo
        // atualizado por dentro, mas não aparece)
        var footer = _footer = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(8, 4, 8, 4), ColumnCount = 1 };
        footer.Controls.Add(_test, 0, 0);

        // tipos simples: cada um com só as opções dele
        _timedPanel = BuildTimedPanel();
        _pixelPanel = BuildPixelPanel();
        _runePanel = BuildRunePanel();
        _ammoPanel = BuildAmmoPanel();
        _foodPanel = BuildFoodPanel();
        _makeFoodPanel = BuildMakeFoodPanel();
        _host = new Panel { Dock = DockStyle.Fill };
        _host.Controls.AddRange(new Control[] { side, _timedPanel, _pixelPanel, _runePanel, _ammoPanel, _foodPanel, _makeFoodPanel });

        var right = new TableLayoutPanel { Dock = DockStyle.Right, Width = 490, ColumnCount = 1, RowCount = 3 };
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.Controls.Add(header, 0, 0);
        right.Controls.Add(_host, 0, 1);
        right.Controls.Add(footer, 0, 2);

        // Salvar/Cancelar numa barra fixa no rodapé (sempre visível, mesmo se o painel rolar)
        // liga/desliga todos fica sempre no canto de baixo à esquerda; Salvar/Cancelar à direita
        var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 2, RowCount = 1, Padding = new Padding(16, 6, 8, 8) };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Margin = Padding.Empty };
        bottom.Controls.Add(keyRow, 0, 0);
        bottom.Controls.Add(buttons, 1, 0);
        var cancel = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel, AutoSize = true };
        var ok = new Button { Text = "Salvar", DialogResult = DialogResult.OK, AutoSize = true, Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
        buttons.Controls.Add(cancel); buttons.Controls.Add(ok);
        CancelButton = cancel;

        Controls.Add(left);
        Controls.Add(right);
        Controls.Add(bottom);
        // aviso: enquanto esta janela está aberta a automação não roda, e nada vale até salvar
        Controls.Add(new Label
        {
            Dock = DockStyle.Top, AutoSize = false, Height = 30, TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Theme.BannerBack, ForeColor = Theme.BannerFore,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Text = "A automação fica PAUSADA enquanto esta janela está aberta. As mudanças só valem depois de clicar em Salvar.",
        });

        FillWindows();
        RefreshList();
        ShowRule(Rules.FirstOrDefault());

        _liveTimer.Tick += (_, _) => UpdateLive();
        _liveTimer.Start();
        FormClosed += (_, _) => _liveTimer.Dispose();

        Theme.StyleForm(this);
    }

    KeyRule? Selected => _list.SelectedItem as KeyRule;

    static int ToMs(decimal seconds) => (int)Math.Round(seconds * 1000m);

    void Edit(Action<KeyRule> a)
    {
        if (_suppress || Selected == null) return;
        a(Selected);
        RefreshList();
    }

    void FillWindows()
    {
        var titles = _findWindows().Select(t => t.Title)
            .Concat(Rules.Select(r => r.WindowTitle).Where(t => t.Length > 0))
            .Distinct().OrderBy(t => t).ToList();
        _window.Items.Clear();
        _window.Items.Add("(todos os personagens)");
        foreach (var t in titles) _window.Items.Add(t);
        _readFrom.Items.Clear();
        _readFrom.Items.Add(LastUsed);
        foreach (var t in titles) _readFrom.Items.Add(t);
        _readFrom.SelectedIndex = 0;
    }

    void RefreshList()
    {
        _suppress = true;
        var sel = Selected;
        _list.BeginUpdate();
        // atualiza o texto sem perder a seleção
        if (_list.Items.Count == Rules.Count && Rules.SequenceEqual(_list.Items.Cast<KeyRule>()))
            for (int i = 0; i < Rules.Count; i++) _list.Items[i] = Rules[i];
        else
        {
            _list.Items.Clear();
            foreach (var r in Rules) _list.Items.Add(r);
        }
        _list.SelectedItem = sel;
        _list.EndUpdate();
        _suppress = false;
    }

    void ShowRule(KeyRule? r)
    {
        _suppress = true;
        _list.SelectedItem = r;
        bool has = r != null;
        foreach (Control c in new Control[] { _name, _enabled, _window, _action, _repeat, _repeatMin, _key, _pickArea, _trigger, _min, _max, _where, _pick, _px, _py, _pickSearch, _minMatches, _colors, _addCurrent, _addFromShot, _removeColor, _hex, _tol, _blockPick, _blockCrop, _blockClear, _blockWhere, _blockAreaBtn, _blockPause, _reqEnabled, _reqColors, _reqAdd, _reqRemove, _reqAreaBtn, _reqMin })
            c.Enabled = has;
        if (r != null)
        {
            _name.Text = r.Name;
            _enabled.Checked = r.Enabled;
            if (r.WindowTitle.Length > 0 && !_window.Items.Contains(r.WindowTitle)) _window.Items.Add(r.WindowTitle);
            _window.SelectedIndex = r.WindowTitle.Length == 0 ? 0 : _window.Items.IndexOf(r.WindowTitle);
            _action.SelectedIndex = (int)r.Action;
            _repeat.Value = Math.Clamp(Math.Max(r.RepeatMax, r.RepeatMin), 1, 50);
            _repeatMin.Value = Math.Clamp(Math.Min(r.RepeatMin, r.RepeatMax), 1, 50);
            _clickOnPixel.Checked = r.ClickOnPixel;
            _where.SelectedIndex = r.SearchInArea ? 1 : 0;
            _minMatches.Value = Math.Clamp(r.MinMatches, 1, 1_000_000);
            _blockWhere.SelectedIndex = r.BlockInArea ? 1 : 0;
            _blockPause.Value = Math.Clamp(r.BlockPauseMs / 1000m, 0, 3600);
            _key.SelectedItem = KeyChoices.FirstOrDefault(k => k.Equals(r.Key, StringComparison.OrdinalIgnoreCase)) ?? "F1";
            _trigger.SelectedIndex = (int)r.Trigger;
            _min.Value = Math.Clamp(r.MinDelayMs / 1000m, _min.Minimum, _min.Maximum);
            _max.Value = Math.Clamp(r.MaxDelayMs / 1000m, _max.Minimum, _max.Maximum);
            _px.Value = Math.Clamp(r.PixelX, 0, 20000);
            _py.Value = Math.Clamp(r.PixelY, 0, 20000);
            FillColors(r, 0);
            _tol.Value = Math.Clamp(r.Tolerance, 0, 255);
        }
        _suppress = false;
        UpdateBlockControls();
        UpdateRequireControls();
        UpdateReadFrom();
        _live.Text = "";
        _note = "";
        ShowKind(r);
        UpdateColorEnabled();
        UpdateLive();
    }

    void UpdateRequireControls()
    {
        var r = Selected;
        bool was = _suppress;
        _suppress = true;
        try
        {
            _reqEnabled.Checked = r?.RequireEnabled == true;
            _reqMin.Value = Math.Clamp(r?.RequireMinMatches ?? 1, 1, 1000000);
            int sel = _reqColors.SelectedIndex;
            _reqColors.Items.Clear();
            if (r != null) foreach (var c in r.RequireColors) _reqColors.Items.Add(c);
            if (_reqColors.Items.Count > 0) _reqColors.SelectedIndex = Math.Clamp(sel, 0, _reqColors.Items.Count - 1);
        }
        finally { _suppress = was; }
        bool on = r?.RequireEnabled == true;
        _reqColors.Enabled = _reqAdd.Enabled = _reqAreaBtn.Enabled = _reqMin.Enabled = on;
        _reqRemove.Enabled = on && _reqColors.Items.Count > 0;
        _reqAreaLabel.Text = r == null ? "" : $"({r.RequireX}, {r.RequireY})  {r.RequireW} x {r.RequireH}";
        UpdateVisibility();
    }

    /// <summary>Adiciona uma cor exigida clicando num pixel do print.</summary>
    void AddRequireColor()
    {
        if (Selected is not { } r) return;
        var t = TargetFor(r);
        using var shot = t == null ? null : Native.CaptureClient(t.Hwnd);
        if (shot == null)
        {
            MessageBox.Show(this, "Não consegui ler a janela do jogo. Ela precisa estar aberta e NÃO minimizada.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        var near = new Point(r.RequireX + r.RequireW / 2, r.RequireY + r.RequireH / 2);
        using var picker = new PixelPickerForm(shot, _regions, near,
            title: "Cor exigida — clique num pixel com a cor que precisa estar na área");
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        var hex = KeyRule.ToHex(picker.PickedColor);
        if (!r.RequireColors.Contains(hex)) r.RequireColors.Add(hex);
        UpdateRequireControls();
        _reqColors.SelectedIndex = r.RequireColors.IndexOf(hex);
        RefreshList();
        UpdateLive();
    }

    void RemoveRequireColor()
    {
        if (Selected is not { } r) return;
        int i = _reqColors.SelectedIndex;
        if (i < 0 || i >= r.RequireColors.Count) return;
        r.RequireColors.RemoveAt(i);
        UpdateRequireControls();
        RefreshList();
        UpdateLive();
    }

    void PickRequireArea()
    {
        if (Selected is not { } r) return;
        var t = TargetFor(r);
        using var shot = t == null ? null : Native.CaptureClient(t.Hwnd);
        if (shot == null)
        {
            MessageBox.Show(this, "Não consegui ler a janela do jogo. Ela precisa estar aberta e NÃO minimizada.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        using var picker = new PixelPickerForm(shot, _regions, null, r.RequireRect, areaMode: true,
            title: "Área exigida — arraste o retângulo onde a cor exigida precisa aparecer");
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        var a = picker.PickedArea;
        r.RequireX = a.X; r.RequireY = a.Y; r.RequireW = Math.Max(1, a.Width); r.RequireH = Math.Max(1, a.Height);
        UpdateRequireControls();
        RefreshList();
        UpdateLive();
    }

    void UpdateColorEnabled()
    {
        bool color = Selected != null && Selected.Trigger != TriggerKind.Always;
        foreach (var c in _colorControls) c.Enabled = color;
        UpdateColorButtons();
        bool click = Selected != null && Selected.Action != ActionKind.Key;
        _key.Enabled = Selected != null && !click;
        // modo área: usa a área de busca; modo pixel: usa o pixel
        bool area = Selected?.SearchInArea == true;
        _pick.Enabled = _px.Enabled = _py.Enabled = _addCurrent.Enabled = color && !area;
        _pickSearch.Enabled = _minMatches.Enabled = color && area;
        if (Selected != null)
            _searchLabel.Text = $"({Selected.SearchX}, {Selected.SearchY})  {Selected.SearchW} x {Selected.SearchH}";
        _clickOnPixel.Text = area ? "Clicar onde a cor for achada" : "Clicar no mesmo pixel da cor";

        bool onPixel = Selected?.UsesPixelClick == true;
        _clickOnPixel.Enabled = click && color;
        _pickArea.Enabled = click && !onPixel;
        _areaLabel.Visible = click;
        if (Selected != null) _areaLabel.Text = AreaText(Selected);
        UpdateVisibility();
    }

    static readonly KeyRule Blank = new();

    /// <summary>Esconde uma linha do painel (o controle e o rótulo dela).</summary>
    void ShowRow(Control c, bool visible)
    {
        c.Visible = visible;
        if (_rowLabels.TryGetValue(c, out var l)) l.Visible = visible;
        if (_rowHosts.TryGetValue(c, out var h)) h.Visible = visible;
    }

    /// <summary>Só mostra as opções que valem para o que está escolhido (ex.: modo pixel esconde a área de busca).</summary>
    void UpdateVisibility()
    {
        var r = Selected ?? Blank;
        bool color = r.Trigger != TriggerKind.Always;
        bool area = r.SearchInArea;
        bool click = r.Action != ActionKind.Key;
        _side.SuspendLayout();
        ShowRow(_readFrom, r.WindowTitle.Length == 0);
        ShowRow(_key, !click);
        ShowRow(_areaRow, click);
        ShowRow(_clickOnPixel, click && color);
        ShowRow(_where, color);
        ShowRow(_pick, color && !area);
        ShowRow(_px, color && !area);
        ShowRow(_py, color && !area);
        ShowRow(_searchRow, color && area);
        ShowRow(_minMatches, color && area);
        ShowRow(_colors, color);
        ShowRow(_colorBtns, color);
        _addCurrent.Visible = !area;
        ShowRow(_hex, color);
        ShowRow(_tol, color);
        bool req = r.RequireEnabled;
        ShowRow(_reqColors, req);
        ShowRow(_reqBtns, req);
        ShowRow(_reqAreaRow, req);
        ShowRow(_reqMin, req);
        bool block = r.HasBlockImage;
        ShowRow(_blockWhere, block);
        ShowRow(_blockAreaRow, block && r.BlockInArea);
        ShowRow(_blockPause, block);
        _side.ResumeLayout(true);
    }

    static string AreaText(KeyRule r) =>
        r.UsesPixelClick ? (r.SearchInArea ? "= onde achar a cor" : "= pixel da cor") :
        r.ClickW <= 1 && r.ClickH <= 1 ? $"ponto ({r.ClickX}, {r.ClickY})" : $"({r.ClickX}, {r.ClickY})  {r.ClickW} x {r.ClickH}";

    // ---------------------------------------------------------------- bloqueio por imagem
    /// <summary>Pasta onde ficam as imagens recortadas do jogo.</summary>
    static string ImagesDir => Path.Combine(AppContext.BaseDirectory, "imagens");

    void UpdateBlockControls()
    {
        var r = Selected;
        bool has = r?.HasBlockImage == true;
        bool was = _suppress;
        _suppress = true;
        int sel = _blockList.SelectedIndex;
        _blockList.Items.Clear();
        if (r != null)
            foreach (var p in r.BlockImages)
                _blockList.Items.Add(Path.GetFileName(p) + (File.Exists(p) ? "" : "  (arquivo não existe!)"));
        if (_blockList.Items.Count > 0) _blockList.SelectedIndex = Math.Clamp(sel < 0 ? _blockList.Items.Count - 1 : sel, 0, _blockList.Items.Count - 1);
        _suppress = was;
        _blockClear.Enabled = has && _blockList.SelectedIndex >= 0;
        _blockWhere.Enabled = _blockPause.Enabled = has;
        _blockAreaBtn.Enabled = has && r!.BlockInArea;
        _blockAreaLabel.Text = r != null && r.BlockInArea ? $"({r.BlockX}, {r.BlockY})  {r.BlockW} x {r.BlockH}" : "";
        UpdateVisibility();
    }

    void PickBlockImage()
    {
        if (Selected is not { } r) return;
        using var dlg = new OpenFileDialog
        {
            Title = "Imagem que bloqueia a regra (ex.: o texto \"You are full.\")",
            Filter = "Imagens (*.png;*.bmp;*.jpg)|*.png;*.bmp;*.jpg|Todos os arquivos|*.*",
            Multiselect = true,
            InitialDirectory = r.HasBlockImage && File.Exists(r.BlockImages[^1]) ? Path.GetDirectoryName(r.BlockImages[^1])
                             : Directory.Exists(ImagesDir) ? ImagesDir : AppContext.BaseDirectory,
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        var bad = dlg.FileNames.Where(f => ImageFinder.Load(f) == null).ToList();
        foreach (var f in dlg.FileNames.Except(bad)) AddBlockImage(r, f);
        if (bad.Count > 0)
        {
            MessageBox.Show(this, (bad.Count == 1 ? Path.GetFileName(bad[0]) : string.Join(", ", bad.Select(Path.GetFileName))) + ":\n\nEssa imagem é lisa demais (quase tudo da mesma cor): não tem texto nem ícone para procurar. Recorte uma parte com o texto ou ícone bem visível.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        UpdateBlockControls();
        RefreshList();
        UpdateLive();
    }

    /// <summary>"nome.png", ou "nome 2.png", "nome 3.png"... se já existir (cada recorte num arquivo novo).</summary>
    static string UniqueImageName(string baseName)
    {
        for (int i = 1; ; i++)
        {
            var name = (i == 1 ? baseName : $"{baseName} {i}") + ".png";
            if (!File.Exists(Path.Combine(ImagesDir, name))) return name;
        }
    }

    void AddBlockImage(KeyRule r, string path)
    {
        if (!r.BlockImages.Contains(path, StringComparer.OrdinalIgnoreCase)) r.BlockImages.Add(path);
        UpdateBlockControls();
        _blockList.SelectedIndex = r.BlockImages.FindIndex(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        RefreshList();
        UpdateLive();
    }

    void RemoveBlockImage()
    {
        if (Selected is not { } r) return;
        int i = _blockList.SelectedIndex;
        if (i < 0 || i >= r.BlockImages.Count) return;
        r.BlockImages.RemoveAt(i);
        UpdateBlockControls();
        RefreshList();
        UpdateLive();
    }

    /// <summary>Recorta a imagem de bloqueio direto do print do jogo e salva em "imagens".</summary>
    void CropBlockImage()
    {
        if (Selected is not { } r) return;
        var t = TargetFor(r);
        using var shot = t == null ? null : Native.CaptureClient(t.Hwnd);
        if (shot == null)
        {
            MessageBox.Show(this, "Não consegui ler a janela do jogo. Ela precisa estar aberta e NÃO minimizada.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        using var picker = new PixelPickerForm(shot, _regions, null, null, areaMode: true,
            title: "Recorte a imagem de bloqueio — arraste em volta do texto/ícone (ex.: \"You are full.\")");
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        var a = picker.PickedArea;
        if (a.Width < 4 || a.Height < 4) { MessageBox.Show(this, "Recorte muito pequeno.", Text); return; }
        Directory.CreateDirectory(ImagesDir);
        using var dlg = new SaveFileDialog
        {
            Title = "Salvar a imagem recortada",
            Filter = "PNG (*.png)|*.png",
            InitialDirectory = ImagesDir,
            FileName = UniqueImageName(string.Join("_", r.Name.Split(Path.GetInvalidFileNameChars())) + " - bloqueio"),
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        using (var crop = shot.Clone(a, shot.PixelFormat)) crop.Save(dlg.FileName, System.Drawing.Imaging.ImageFormat.Png);
        if (ImageFinder.Load(dlg.FileName) == null)
        {
            MessageBox.Show(this, "O recorte é liso demais (quase tudo da mesma cor): não tem texto nem ícone para procurar. Recorte em volta de um texto ou ícone.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        AddBlockImage(r, dlg.FileName);
    }

    void PickBlockArea()
    {
        if (Selected is not { } r) return;
        var t = TargetFor(r);
        using var shot = t == null ? null : Native.CaptureClient(t.Hwnd);
        if (shot == null)
        {
            MessageBox.Show(this, "Não consegui ler a janela do jogo. Ela precisa estar aberta e NÃO minimizada.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        using var picker = new PixelPickerForm(shot, _regions, null, r.BlockRect, areaMode: true,
            title: "Área onde procurar a imagem de bloqueio — arraste o retângulo (onde a mensagem costuma aparecer)");
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        var a = picker.PickedArea;
        r.BlockX = a.X; r.BlockY = a.Y; r.BlockW = Math.Max(1, a.Width); r.BlockH = Math.Max(1, a.Height);
        UpdateBlockControls();
        UpdateLive();
    }

    void PickSearchArea()
    {
        if (Selected is not { } r) return;
        var t = TargetFor(r);
        using var shot = t == null ? null : Native.CaptureClient(t.Hwnd);
        if (shot == null)
        {
            MessageBox.Show(this, "Não consegui ler a janela do jogo. Ela precisa estar aberta e NÃO minimizada.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        using var picker = new PixelPickerForm(shot, _regions, null, r.SearchRect, areaMode: true,
            title: "Área de busca — arraste o retângulo onde a cor deve ser procurada (scroll = zoom, botão direito + arrastar = mover)");
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        var a = picker.PickedArea;
        r.SearchX = a.X; r.SearchY = a.Y; r.SearchW = Math.Max(1, a.Width); r.SearchH = Math.Max(1, a.Height);
        UpdateColorEnabled();
        RefreshList();
        UpdateLive();
    }

    void PickArea()
    {
        if (Selected is not { } r) return;
        var t = TargetFor(r);
        using var shot = t == null ? null : Native.CaptureClient(t.Hwnd);
        if (shot == null)
        {
            MessageBox.Show(this, "Não consegui ler a janela do jogo. Ela precisa estar aberta e NÃO minimizada.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        using var picker = new PixelPickerForm(shot, _regions, null,
            new Rectangle(r.ClickX, r.ClickY, Math.Max(1, r.ClickW), Math.Max(1, r.ClickH)), areaMode: true);
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        var a = picker.PickedArea;
        r.ClickX = a.X; r.ClickY = a.Y; r.ClickW = Math.Max(1, a.Width); r.ClickH = Math.Max(1, a.Height);
        _areaLabel.Text = AreaText(r);
        RefreshList();
    }

    void AddRule()
    {
        using var dlg = new NewRuleForm();
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        var r = NewRule(dlg.Chosen);
        Rules.Add(r);
        RefreshList();
        ShowRule(r);
        ArrangeRules();
        _name.Focus(); _name.SelectAll();
    }

    void DuplicateRule()
    {
        if (Selected == null) return;
        var r = Selected.Clone();
        r.Id = Guid.NewGuid().ToString("N");
        r.Name += " (cópia)";
        Rules.Insert(Rules.IndexOf(Selected) + 1, r);
        RefreshList();
        ShowRule(r);
        ArrangeRules();
    }

    void RemoveRule()
    {
        if (Selected == null) return;
        int i = Rules.IndexOf(Selected);
        Rules.RemoveAt(i);
        RefreshList();
        ShowRule(Rules.Count == 0 ? null : Rules[Math.Min(i, Rules.Count - 1)]);
    }

    /// <summary>
    /// Ordem fixa dentro de cada personagem (ver <see cref="RuleOrder"/>): só blank rune primeiro, Fazer food antes do
    /// Comer food. Não passa na frente das regras dos outros personagens.
    /// </summary>
    void ArrangeRules()
    {
        if (!RuleOrder.Arrange(Rules, (a, b) => a.WindowTitle == b.WindowTitle)) return;
        var sel = Selected;
        RefreshList();
        ShowRule(sel);
    }

    void MoveRule(int dir)
    {
        if (Selected == null) return;
        var r = Selected;
        int i = Rules.IndexOf(r), j = i + dir;
        if (j < 0 || j >= Rules.Count) return;
        Rules.RemoveAt(i);
        Rules.Insert(j, r);
        RefreshList();
        ArrangeRules(); // a ordem fixa continua valendo (é a ordem que a automação usa)
        ShowRule(r);
    }

    /// <summary>Janela usada para escolher pixel / testar: a do personagem da regra, ou a primeira encontrada.</summary>
    AutoEngine.Target? TargetFor(KeyRule r)
    {
        var all = _findWindows();
        if (r.WindowTitle.Length > 0) return all.FirstOrDefault(t => t.Title == r.WindowTitle);
        if (_readFrom.SelectedItem is string pick && pick != LastUsed)
            return all.FirstOrDefault(t => t.Title == pick);
        // "todos": usa a janela do jogo que está mais na frente (a usada por último)
        return all.OrderBy(t => Native.ZOrder(t.Hwnd)).FirstOrDefault();
    }

    /// <summary>"Ler/testar no" só faz sentido quando a regra vale para todos os personagens.</summary>
    void UpdateReadFrom()
    {
        _readFrom.Enabled = Selected != null && Selected.WindowTitle.Length == 0;
        UpdateVisibility();
        _list.Invalidate(); // a cor/etiqueta do personagem na lista pode ter mudado
    }

    static string ShortTitle(string title) =>
        title.StartsWith("Medivia - ", StringComparison.OrdinalIgnoreCase) ? title[10..] : title;

    void PickPixel()
    {
        if (Selected is not { } r) return;
        var t = TargetFor(r);
        using var shot = t == null ? null : Native.CaptureClient(t.Hwnd);
        if (shot == null)
        {
            MessageBox.Show(this, "Não consegui ler a janela do jogo. Ela precisa estar aberta e NÃO minimizada.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        using var picker = new PixelPickerForm(shot, _regions, new Point(r.PixelX, r.PixelY));
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        r.PixelX = picker.PickedPoint.X;
        r.PixelY = picker.PickedPoint.Y;
        // troca a cor selecionada da lista (ou a primeira) pela cor do pixel escolhido
        var all = r.AllColors;
        int idx = Math.Clamp(_colors.SelectedIndex, 0, all.Count - 1);
        all[idx] = KeyRule.ToHex(picker.PickedColor);
        r.AllColors = all;
        ShowRule(r);
        FillColors(r, idx);
        RefreshList();
    }

    void TestKey()
    {
        if (Selected is not { } r) return;
        if (r.Kind == RuleKind.Food) { TestFood(r); return; }
        var t = TargetFor(r);
        if (t == null)
        {
            MessageBox.Show(this, "Nenhuma janela do jogo encontrada.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        Point? found = null;
        if (r.Trigger != TriggerKind.Always)
        {
            using var shot = Native.CaptureClient(t.Hwnd);
            if (shot != null) found = ColorCheck.Evaluate(r, shot).At;
        }
        var (_, what) = AutoEngine.Execute(t.Hwnd, r, found);
        _live.Text = $"Enviado: {what} para \"{t.Title}\". Confira no jogo se a ação aconteceu.";
    }

    // ---------------------------------------------------------------- lista de regras (cor por personagem)
    static readonly Color[] CharPalette =
    {
        Color.FromArgb(52, 120, 230),  // azul
        Color.FromArgb(230, 120, 30),  // laranja
        Color.FromArgb(40, 170, 80),   // verde
        Color.FromArgb(150, 80, 200),  // roxo
        Color.FromArgb(215, 55, 60),   // vermelho
        Color.FromArgb(20, 165, 165),  // turquesa
        Color.FromArgb(200, 160, 0),   // amarelo
        Color.FromArgb(220, 70, 150),  // rosa
    };

    /// <summary>Cor fixa de cada personagem (cinza = regra para todos).</summary>
    Color CharColor(string title)
    {
        if (title.Length == 0) return Color.FromArgb(120, 120, 120);
        int i = _window.Items.IndexOf(title) - 1;
        if (i < 0) i = (int)((uint)title.GetHashCode() % CharPalette.Length);
        return CharPalette[i % CharPalette.Length];
    }

    static string CharTag(KeyRule r) => r.WindowTitle.Length == 0 ? "Todos" : ShortTitle(r.WindowTitle);

    void DrawRuleItem(object? sender, DrawItemEventArgs e)
    {
        Theme.DrawItemBack(e, _list);
        if (e.Index < 0 || e.Index >= _list.Items.Count) return;
        var r = (KeyRule)_list.Items[e.Index];
        var g = e.Graphics;
        var b = e.Bounds;
        var col = CharColor(r.WindowTitle);
        using var bold = new Font(_list.Font, FontStyle.Bold);
        const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

        // a etiqueta tem a largura da maior, para o texto das regras ficar alinhado
        int tagW = _list.Items.Cast<KeyRule>().Select(x => TextRenderer.MeasureText(g, CharTag(x), bold, Size.Empty, flags).Width).DefaultIfEmpty(0).Max() + 12;

        // faixa colorida na borda + etiqueta com o nome do personagem
        using (var br = new SolidBrush(col)) g.FillRectangle(br, b.X, b.Y, 5, b.Height);
        var chip = new Rectangle(b.X + 9, b.Y + 3, tagW, b.Height - 6);
        using (var br = new SolidBrush(r.Enabled ? col : Color.FromArgb(110, col))) g.FillRectangle(br, chip);
        TextRenderer.DrawText(g, CharTag(r), bold, chip, Color.White,
            flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

        bool sel = (e.State & DrawItemState.Selected) != 0;
        // só o nome da regra (os detalhes ficam no painel da direita); desligada fica apagada
        var text = r.Name;
        var textColor = !r.Enabled && !sel ? Theme.Muted : Theme.ItemText(e);
        var at = new Point(chip.Right + 8, b.Y + (b.Height - _list.Font.Height) / 2);
        TextRenderer.DrawText(g, text, _list.Font, at, textColor, TextFormatFlags.NoPrefix);

        int w = at.X - b.X + TextRenderer.MeasureText(g, text, _list.Font).Width + 6;
        if (w > _list.HorizontalExtent) _list.HorizontalExtent = w;
        e.DrawFocusRectangle();
        if (sel) LightSweep.Draw(g, b);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool InvalidateRect(IntPtr hWnd, ref Native.RECT rect, bool erase);

    /// <summary>Repinta só a regra selecionada (sem apagar o fundo antes: não pisca).</summary>
    void SweepSelected()
    {
        if (!_list.IsHandleCreated || _list.SelectedIndex < 0) return;
        var r = _list.GetItemRectangle(_list.SelectedIndex);
        var rc = new Native.RECT(r.Left, r.Top, r.Right, r.Bottom);
        InvalidateRect(_list.Handle, ref rc, false);
    }

    // ---------------------------------------------------------------- lista de cores
    void FillColors(KeyRule r, int select)
    {
        bool old = _suppress;
        _suppress = true;
        _colors.BeginUpdate();
        _colors.Items.Clear();
        foreach (var c in r.AllColors) _colors.Items.Add(c);
        _colors.SelectedIndex = Math.Clamp(select, 0, _colors.Items.Count - 1);
        _colors.EndUpdate();
        _hex.Text = _colors.SelectedItem as string ?? "";
        _suppress = old;
        UpdateColorButtons();
    }

    void UpdateColorButtons()
    {
        bool color = Selected != null && Selected.Trigger != TriggerKind.Always;
        _removeColor.Enabled = color && _colors.Items.Count > 1 && _colors.SelectedIndex >= 0;
    }

    void SetColorAt(int index, string hex)
    {
        if (Selected is not { } r) return;
        var all = r.AllColors;
        if (index < 0 || index >= all.Count) return;
        all[index] = hex;
        r.AllColors = all;
        bool old = _suppress;
        _suppress = true;
        _colors.Items[index] = hex;
        _colors.SelectedIndex = index;
        _suppress = old;
        RefreshList();
    }

    void AddColor(KeyRule r, Color c)
    {
        var all = r.AllColors;
        all.Add(KeyRule.ToHex(c));
        r.AllColors = all;
        FillColors(r, all.Count - 1);
        RefreshList();
    }

    /// <summary>Adiciona a cor que o pixel escolhido tem AGORA no jogo.</summary>
    void AddCurrentColor()
    {
        if (Selected is not { } r) return;
        var t = TargetFor(r);
        using var shot = t == null ? null : Native.CaptureClient(t.Hwnd);
        if (shot == null || r.PixelX >= shot.Width || r.PixelY >= shot.Height)
        {
            MessageBox.Show(this, "Não consegui ler o pixel. A janela do jogo precisa estar aberta e NÃO minimizada.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        AddColor(r, shot.GetPixel(r.PixelX, r.PixelY));
    }

    /// <summary>Adiciona a cor de qualquer pixel clicado no print (o pixel da regra NÃO muda).</summary>
    void AddColorFromShot()
    {
        if (Selected is not { } r) return;
        var t = TargetFor(r);
        using var shot = t == null ? null : Native.CaptureClient(t.Hwnd);
        if (shot == null)
        {
            MessageBox.Show(this, "Não consegui ler a janela do jogo. Ela precisa estar aberta e NÃO minimizada.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        using var picker = new PixelPickerForm(shot, _regions, new Point(r.PixelX, r.PixelY),
            title: "Adicionar cor — clique em qualquer pixel com a cor desejada (o pixel da regra continua o mesmo)");
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        AddColor(r, picker.PickedColor);
    }

    void RemoveColor()
    {
        if (Selected is not { } r) return;
        var all = r.AllColors;
        int i = _colors.SelectedIndex;
        if (all.Count <= 1 || i < 0 || i >= all.Count) return;
        all.RemoveAt(i);
        r.AllColors = all;
        FillColors(r, Math.Min(i, all.Count - 1));
        RefreshList();
    }

    void DrawColorItem(object? sender, DrawItemEventArgs e)
    {
        var box = sender as ListBox ?? _colors;
        Theme.DrawItemBack(e, box);
        if (e.Index < 0) return;
        if (e.Index >= box.Items.Count) return;
        var hex = (string)box.Items[e.Index];
        Color c;
        try { c = ColorTranslator.FromHtml(hex); } catch { c = Color.Black; }
        var sw = new Rectangle(e.Bounds.X + 4, e.Bounds.Y + 3, 30, e.Bounds.Height - 6);
        using (var b = new SolidBrush(c)) e.Graphics.FillRectangle(b, sw);
        e.Graphics.DrawRectangle(Pens.Gray, sw);
        var textColor = Theme.ItemText(e);
        TextRenderer.DrawText(e.Graphics, $"Cor {e.Index + 1}:  {hex}", e.Font, new Point(sw.Right + 8, e.Bounds.Y + 3), textColor);
        e.DrawFocusRectangle();
    }

    /// <summary>Mostra a cor atual do pixel no jogo e se a regra dispararia agora.</summary>
    void UpdateLive()
    {
        if (Selected is { Kind: RuleKind.Timed or RuleKind.Rune or RuleKind.Ammo or RuleKind.Food or RuleKind.MakeFood } k) { UpdateLiveKind(k); return; }
        if (Selected is not { } r || (r.Trigger == TriggerKind.Always && !r.HasBlockImage && !r.HasRequire))
        {
            _liveSwatch.Visible = false;
            _live.ForeColor = Theme.Text;
            if (!_live.Text.StartsWith("Enviado: ")) _live.Text = Selected == null ? "" : "Sem condição de cor: aperta sempre que o intervalo passar.";
            return;
        }
        var t = TargetFor(r);
        using var shot = t == null ? null : Native.CaptureClient(t.Hwnd);
        if (shot == null) { _liveSwatch.Visible = false; _live.Text = t == null ? "Janela do jogo não encontrada." : $"[{ShortTitle(t.Title)}] janela minimizada: não dá para ler a cor."; return; }

        // imagem de bloqueio na tela?
        string blockText = "";
        bool blocked = false;
        if (r.HasBlockImage)
        {
            var (hit, seen, bad) = ImageFinder.FindAny(r.BlockImages, shot, r.BlockInArea ? r.BlockRect : null);
            blocked = hit != null;
            blockText = blocked ? $"  | BLOQUEADA: \"{Path.GetFileNameWithoutExtension(hit)}\" na tela em ({seen.X}, {seen.Y})"
                      : r.BlockImages.Count == 1 ? "  | imagem de bloqueio não está na tela" : "  | nenhuma imagem de bloqueio na tela";
            if (bad.Count > 0) blockText += bad.Count == 1 ? "  | 1 imagem não abriu!" : $"  | {bad.Count} imagens não abriram!";
        }
        // cor exigida na área?
        bool missingReq = false;
        if (r.HasRequire)
        {
            var (ok, n) = ColorCheck.CheckRequire(r, shot);
            missingReq = !ok;
            blockText = $"  | exige: {n} px na área (mín {Math.Max(1, r.RequireMinMatches)}) {(ok ? "OK" : "FALTA")}" + blockText;
        }
        if (r.Trigger == TriggerKind.Always)
        {
            blocked |= missingReq;
            _liveSwatch.Visible = false;
            _live.Text = $"[{ShortTitle(t!.Title)}] sem condição de cor{blockText}" + (blocked ? " → não executa" : " → executaria pelo tempo");
            _live.ForeColor = blocked ? Theme.Good : Theme.Bad;
            return;
        }
        var res = ColorCheck.Evaluate(r, shot);
        if (!res.Ok) { _liveSwatch.Visible = false; _live.Text = res.Error ?? ""; return; }
        bool match = res.Match;
        bool fire = r.Trigger == TriggerKind.ColorMissing ? !match : match;
        _liveSwatch.Visible = true;
        _liveSwatch.BackColor = res.Sample;
        string state;
        if (r.SearchInArea)
            state = (res.Count == 1 ? "1 pixel bate na área" : $"{res.Count} pixels batem na área") + $" (mínimo {Math.Max(1, r.MinMatches)})" +
                    (res.At is { } a ? $", achou em ({a.X}, {a.Y})" : "");
        else
            state = $"{KeyRule.ToHex(res.Sample)} — " + (match
                ? (r.ExtraColors.Count == 0 ? "bate com a cor" : $"bate com a cor {res.MatchIndex + 1}")
                : "NÃO bate com nenhuma");
        if (blocked || missingReq) fire = false;
        _live.Text = $"[{ShortTitle(t!.Title)}] {state}{blockText} → {(fire ? "EXECUTARIA a ação (depois de Salvar, com a automação Ligada)" : "não executa")}";
        _live.ForeColor = fire ? Theme.Bad : Theme.Good;
    }
}
