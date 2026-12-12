namespace MediviaHelper;

/// <summary>Painéis dos tipos simples de regra (tecla por tempo, pixel, runas, comida).</summary>
public partial class RulesForm
{
    Label _kindTitle = null!;
    Button _test = null!;
    Panel _host = null!;
    Panel _timedPanel = null!, _pixelPanel = null!, _runePanel = null!, _ammoPanel = null!, _foodPanel = null!, _makeFoodPanel = null!;
    // fazer food
    ComboBox _mfKey = null!;
    NumericUpDown _mfMin = null!, _mfMax = null!, _mfCap = null!;
    CheckBox _mfStack = null!;
    string _capLive = "";
    bool _capBusy;
    /// <summary>Mensagem do último teste / conferência (mostrada junto com o "Agora").</summary>
    string _note = "";

    // tecla por tempo
    ComboBox _tKey = null!;
    NumericUpDown _tMin = null!, _tMax = null!;
    // pixel
    Panel _pSwatch = null!;
    Label _pInfo = null!;
    ComboBox _pWhen = null!, _pAction = null!, _pKey = null!;
    NumericUpDown _pTol = null!, _pMin = null!, _pMax = null!;
    // runas e munições: cada painel tem os seus controles; _sp é o do painel à vista
    sealed class SpellUi
    {
        public ComboBox Key = null!;
        public readonly List<RuneTile> Tiles = new();
        public Label Words = null!;
        public NumericUpDown Min = null!, Max = null!, Mana = null!;
        public Control Interval = null!;
        public CheckBox? Spear;
        public Button Check = null!;
    }
    SpellUi _runeUi = null!, _ammoUi = null!, _sp = null!;
    /// <summary>Última leitura da mana (para o "Agora"), e se já tem uma leitura em andamento.</summary>
    string _manaLive = "";
    bool _manaBusy;
    // comida (imagens + área): Comer food e Fazer food têm cada um os seus; _fList/_fRemove/_fAreaLabel são os do painel à vista
    ListBox _fList = null!;
    Button _fRemove = null!;
    Label _fAreaLabel = null!;
    (ListBox List, Button Remove, Label Area) _eatFoodCtl, _makeFoodCtl;
    NumericUpDown _fMin = null!, _fMax = null!, _fPauseMin = null!, _fPauseMax = null!;

    public static string KindTitle(RuleKind k) => k switch
    {
        RuleKind.Timed => "Apertar tecla de tempo em tempo",
        RuleKind.Pixel => "Quando achar um pixel na tela",
        RuleKind.Rune => "Fazer runas",
        RuleKind.Ammo => "Fazer munição",
        RuleKind.Food => "Comer food",
        RuleKind.MakeFood => "Fazer food",
        _ => "Avançada (todas as opções)",
    };

    // ---------------------------------------------------------------- montagem dos painéis
    sealed class Builder
    {
        public readonly TableLayoutPanel T;
        int _row;
        readonly Dictionary<Control, Label> _labels;
        public Builder(Dictionary<Control, Label> labels)
        {
            _labels = labels;
            T = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Padding = new Padding(8, 4, 8, 8) };
            T.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            T.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        }
        public void Row(string label, Control c)
        {
            var l = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left };
            T.Controls.Add(l, 0, _row);
            T.Controls.Add(c, 1, _row);
            _labels[c] = l;
            _row++;
        }
        public void Full(Control c) { T.Controls.Add(c, 0, _row); T.SetColumnSpan(c, 2); _row++; }
        /// <summary>Painel com barra de rolagem (só aparece se o conteúdo não couber).</summary>
        public Panel Done()
        {
            var p = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Visible = false };
            p.Controls.Add(T);
            return p;
        }
        public void Text(string text, bool muted = true, int top = 0) =>
            Full(new Label { AutoSize = true, MaximumSize = new Size(440, 0), ForeColor = muted ? Theme.Muted : Theme.Text, Margin = new Padding(3, top, 3, 8), Text = text });
        public void Section(string text) =>
            Full(new Label { AutoSize = true, MaximumSize = new Size(440, 0), Margin = new Padding(3, 10, 3, 4), Font = new Font("Segoe UI", 9f, FontStyle.Bold), Text = text });
    }

    /// <summary>"de [mín] a [máx] unidade": o mínimo nunca passa do máximo (o outro acompanha).</summary>
    FlowLayoutPanel Range(out NumericUpDown lo, out NumericUpDown hi, decimal min, decimal max, int decimals, decimal inc, string unit,
                          Action<KeyRule, decimal, decimal> set)
    {
        var a = lo = new NumericUpDown { Width = 75, Minimum = min, Maximum = max, DecimalPlaces = decimals, Increment = inc };
        var b = hi = new NumericUpDown { Width = 75, Minimum = min, Maximum = max, DecimalPlaces = decimals, Increment = inc };
        a.ValueChanged += (_, _) => { if (!_suppress && b.Value < a.Value) b.Value = a.Value; Edit(r => set(r, a.Value, b.Value)); };
        b.ValueChanged += (_, _) => { if (!_suppress && a.Value > b.Value) a.Value = b.Value; Edit(r => set(r, a.Value, b.Value)); };
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        row.Controls.Add(new Label { AutoSize = true, Margin = new Padding(0, 6, 4, 0), Text = "de" });
        row.Controls.Add(a);
        row.Controls.Add(new Label { AutoSize = true, Margin = new Padding(4, 6, 4, 0), Text = "a" });
        row.Controls.Add(b);
        row.Controls.Add(new Label { AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(4, 6, 0, 0), Text = unit });
        return row;
    }

    static void SetRange(NumericUpDown lo, NumericUpDown hi, decimal a, decimal b)
    {
        lo.Value = Math.Clamp(Math.Min(a, b), lo.Minimum, lo.Maximum);
        hi.Value = Math.Clamp(Math.Max(a, b), hi.Minimum, hi.Maximum);
    }

    ComboBox KeyCombo(Action<KeyRule, string> set)
    {
        var c = new ComboBox { Width = 120, DropDownStyle = ComboBoxStyle.DropDownList, MaxDropDownItems = 20 };
        c.Items.AddRange(KeyChoices);
        c.SelectedIndexChanged += (_, _) => Edit(r => set(r, (string)c.SelectedItem!));
        return c;
    }

    Panel BuildTimedPanel()
    {
        var b = new Builder(_rowLabels);
        b.Text("O Cebolão aperta a tecla sozinho, de tempo em tempo. A cada vez, espera um tempo sorteado entre o mínimo e o máximo.", top: 6);
        _tKey = KeyCombo((r, k) => r.Key = k);
        b.Row("Tecla:", _tKey);
        b.Row("Apertar a cada:", Range(out _tMin, out _tMax, 0.05m, 3600, 2, 0.5m, "segundos",
            (r, lo, hi) => { r.MinDelayMs = ToMs(lo); r.MaxDelayMs = ToMs(hi); }));
        return b.Done();
    }

    Panel BuildMakeFoodPanel()
    {
        var b = new Builder(_rowLabels);
        b.Text("O Cebolão aperta a hotkey de fazer food sozinho, de tempo em tempo. A cada vez, espera um tempo sorteado entre o mínimo e o máximo.", top: 6);
        _mfKey = new ComboBox { Width = 120, DropDownStyle = ComboBoxStyle.DropDownList, MaxDropDownItems = 20 };
        _mfKey.Items.AddRange(HotkeyWriter.KeyChoices.Select(HotkeyWriter.Label).ToArray<object>());
        _mfKey.SelectedIndexChanged += (_, _) => { if (_mfKey.SelectedIndex >= 0) Edit(r => r.Key = HotkeyWriter.KeyChoices[_mfKey.SelectedIndex]); };
        b.Row("Hotkey de fazer food:", _mfKey);
        b.Row("Apertar a cada:", Range(out _mfMin, out _mfMax, 0.5m, 3600, 1, 1, "segundos",
            (r, lo, hi) => { r.MinDelayMs = ToMs(lo); r.MaxDelayMs = ToMs(hi); }));
        _mfCap = new NumericUpDown { Width = 75, Minimum = 0, Maximum = 100000 };
        _mfCap.ValueChanged += (_, _) => { Edit(r => r.MakeFoodMinCap = (int)_mfCap.Value); if (!_suppress) UpdateLive(); };
        b.Row("Parar se capacity <", _mfCap);
        b.Text("Ele lê a capacity na janela \"Health\" do jogo. Abaixo desse valor, para de apertar até a capacity subir de novo.");
        b.Text("A hotkey precisa ter o texto da magia de food no jogo (Ctrl+K), com \"Send automatically\" marcado.");

        b.Section("Parar se tiver food demais (opcional):");
        b.Text("Ele procura as comidas destas imagens na área que você escolher e lê o número no canto de baixo de cada uma. " +
               "Se alguma tiver mais de 10, para de fazer food até ficar com menos de 10. Sem imagens ou sem área, não confere.");
        _makeFoodCtl = FoodImageRows(b);
        b.Text("Ex.: a mochila onde a food cai. Quanto menor a área, mais rápido.");

        _mfStack = new CheckBox { AutoSize = true, Margin = new Padding(3, 8, 3, 2), Text = "Stack food: juntar a food nova no montinho igual" };
        _mfStack.CheckedChanged += (_, _) => { Edit(r => r.StackFood = _mfStack.Checked); if (!_suppress) RefreshList(); };
        b.Full(_mfStack);
        b.Text("Procura na mesma área (com as mesmas imagens) montinhos separados da mesma comida e arrasta o menor até o maior, " +
               "um por vez, até ficar um montinho só de cada comida. Quando o jogo pergunta a quantidade, confirma com Enter. " +
               "Se arrastar e não juntar, para de empilhar e avisa no registro.");
        return b.Done();
    }

    Panel BuildPixelPanel()
    {
        var b = new Builder(_rowLabels);
        b.Text("Você escolhe um pixel na tela do jogo (ex.: um ponto da barra de vida). Quando a cor daquele pixel aparecer, ou sumir, o Cebolão faz a ação.", top: 6);
        var pick = new Button { Text = "Escolher o pixel na tela do jogo...", AutoSize = true, Font = new Font("Segoe UI", 9f, FontStyle.Bold), Margin = new Padding(3, 3, 3, 8) };
        pick.Click += (_, _) => PickPixelSimple();
        b.Full(pick);
        var info = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        _pSwatch = new Panel { Size = new Size(28, 20), BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(3, 4, 6, 3) };
        _pInfo = new Label { AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
        info.Controls.Add(_pSwatch);
        info.Controls.Add(_pInfo);
        b.Row("Pixel escolhido:", info);

        _pWhen = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _pWhen.Items.AddRange(new object[] { "APARECER (o pixel ficar com essa cor)", "SUMIR (o pixel mudar de cor)" });
        _pWhen.SelectedIndexChanged += (_, _) => { Edit(r => r.Trigger = _pWhen.SelectedIndex == 1 ? TriggerKind.ColorMissing : TriggerKind.ColorPresent); if (!_suppress) UpdateLive(); };
        b.Row("Fazer quando a cor:", _pWhen);

        _pAction = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _pAction.Items.AddRange(new object[] { "Apertar uma tecla", "Clique DIREITO em cima do pixel", "Clique ESQUERDO em cima do pixel" });
        _pAction.SelectedIndexChanged += (_, _) => { Edit(r => r.Action = (ActionKind)_pAction.SelectedIndex); if (!_suppress) UpdatePixelRows(); };
        b.Row("O que fazer:", _pAction);

        _pKey = KeyCombo((r, k) => r.Key = k);
        b.Row("Tecla:", _pKey);

        _pTol = new NumericUpDown { Width = 75, Minimum = 0, Maximum = 255 };
        _pTol.ValueChanged += (_, _) => { Edit(r => r.Tolerance = (int)_pTol.Value); if (!_suppress) UpdateLive(); };
        b.Row("Tolerância:", _pTol);
        b.Text("Quanto a cor pode variar e ainda contar como a mesma (0 = idêntica). 25 é um bom começo.");

        b.Row("Esperar entre ações:", Range(out _pMin, out _pMax, 0.05m, 3600, 2, 0.1m, "segundos",
            (r, lo, hi) => { r.MinDelayMs = ToMs(lo); r.MaxDelayMs = ToMs(hi); }));
        return b.Done();
    }

    Panel BuildRunePanel() => BuildSpellPanel(RuleKind.Rune, out _runeUi);
    Panel BuildAmmoPanel() => BuildSpellPanel(RuleKind.Ammo, out _ammoUi);

    /// <summary>Painel de runas ou de munições (funcionam do mesmo jeito; muda a lista e os textos).</summary>
    Panel BuildSpellPanel(RuleKind kind, out SpellUi ui)
    {
        bool ammo = kind == RuleKind.Ammo;
        string noun = ammo ? "munição" : "runa";
        var u = ui = new SpellUi();
        var b = new Builder(_rowLabels);
        b.Text($"O Cebolão lê a mana na janela \"Health\" do jogo (a barrinha azul). Com mana para a {noun}, ele aperta a hotkey até a mana " +
               $"ficar abaixo do que a {noun} gasta. Aí ele para e espera a mana encher toda antes de voltar.", top: 6);
        b.Text("Só na primeira vez (em cada personagem, desde que o programa abriu), ele abre o Ctrl+K e confere o texto da hotkey. " +
               "Se já estiver certo, só fecha a janela. Se estiver diferente, troca o texto, marca \"Send automatically\" e dá Ok. " +
               "Se você já clicou em \"Conferir a hotkey no jogo agora\", ele não confere de novo.");
        u.Key = new ComboBox { Width = 120, DropDownStyle = ComboBoxStyle.DropDownList, MaxDropDownItems = 20 };
        u.Key.Items.AddRange(HotkeyWriter.KeyChoices.Select(HotkeyWriter.Label).ToArray<object>());
        u.Key.SelectedIndexChanged += (_, _) =>
        {
            if (u.Key.SelectedIndex >= 0) Edit(r => r.Key = HotkeyWriter.KeyChoices[u.Key.SelectedIndex]);
            if (!_suppress) { _note = ""; UpdateLive(); }
        };
        b.Row(ammo ? "Hotkey da munição:" : "Hotkey das runas:", u.Key);

        b.Section($"Qual {noun} fazer (marque uma):");
        var flow = new FlowLayoutPanel { AutoSize = true, WrapContents = true, MaximumSize = new Size(440, 0), Margin = new Padding(0, 0, 0, 6) };
        foreach (var rune in Runes.ListFor(kind))
        {
            var tile = new RuneTile(rune);
            tile.Click += (_, _) =>
            {
                Edit(r => { r.RuneId = rune.Id; r.RuneMana = rune.Mana; AutoRename(r); });
                if (!_suppress) { ShowKind(Selected); _note = ""; UpdateLive(); }
            };
            u.Tiles.Add(tile);
            flow.Controls.Add(tile);
        }
        b.Full(flow);

        if (ammo)
        {
            var spear = u.Spear = new CheckBox { AutoSize = true, Margin = new Padding(3, 4, 3, 6), Text = "Ethereal spear: fazer só uma a cada 30 minutos" };
            spear.CheckedChanged += (_, _) =>
            {
                Edit(r => r.SpearEvery30Min = spear.Checked);
                if (!_suppress) { ShowRow(u.Interval, !spear.Checked); RefreshList(); UpdateLive(); }
            };
            b.Full(spear);
        }

        u.Words = new Label { AutoSize = true, Margin = new Padding(3, 6, 3, 6), Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
        b.Row("Texto da hotkey:", u.Words);
        u.Mana = new NumericUpDown { Width = 75, Minimum = 0, Maximum = 100000 };
        u.Mana.ValueChanged += (_, _) => { Edit(r => r.RuneMana = (int)u.Mana.Value); if (!_suppress) UpdateLive(); };
        b.Row($"Mana por {noun}:", u.Mana);
        u.Interval = Range(out u.Min, out u.Max, 0.1m, 3600, 1, 0.1m, "segundos",
            (r, lo, hi) => { r.MinDelayMs = ToMs(lo); r.MaxDelayMs = ToMs(hi); });
        b.Row("Apertar a hotkey a cada:", u.Interval);

        u.Check = new Button { Text = "Conferir a hotkey no jogo agora", AutoSize = true, Margin = new Padding(3, 10, 3, 3) };
        u.Check.Click += async (_, _) => await CheckHotkeyNow();
        b.Full(u.Check);
        b.Text("A hotkey precisa já existir na lista do Ctrl+K (se não existir, crie uma vez no jogo com o botão Add). " +
               "A janela do jogo não pode estar minimizada. Não mexa no jogo enquanto ele confere (leva uns segundos).", top: 4);
        return b.Done();
    }

    Panel BuildFoodPanel()
    {
        var b = new Builder(_rowLabels);
        b.Text("O Cebolão procura a comida na área que você escolher e clica com o botão DIREITO em cima dela, de tempo em tempo, " +
               "até aparecer \"You are full.\" ou a comida sumir da área. Depois espera um tempo sorteado e volta a tentar.", top: 6);

        _eatFoodCtl = FoodImageRows(b);
        b.Text("Ex.: a mochila onde fica a comida. Quanto menor a área, mais rápido.");

        b.Row("Clicar a cada:", Range(out _fMin, out _fMax, 0.1m, 600, 1, 0.5m, "segundos",
            (r, lo, hi) => { r.MinDelayMs = ToMs(lo); r.MaxDelayMs = ToMs(hi); }));
        b.Row("Voltar a comer depois:", Range(out _fPauseMin, out _fPauseMax, 0.1m, 600, 1, 0.5m, "minutos",
            (r, lo, hi) => { r.FoodPauseMinMs = (int)Math.Round(lo * 60000m); r.FoodPauseMaxMs = (int)Math.Round(hi * 60000m); }));
        b.Text("Para de clicar quando \"You are full.\" aparece na tela (essa imagem já vem com o programa) ou quando nenhuma das comidas está na área.");
        return b.Done();
    }

    /// <summary>Lista de imagens da comida (adicionar, recortar, remover) e a área onde procurar.</summary>
    (ListBox, Button, Label) FoodImageRows(Builder b)
    {
        var list = new ListBox { Dock = DockStyle.Fill, Height = 130, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 36 };
        var remove = new Button { Text = "Remover", AutoSize = true };
        list.DrawItem += DrawFoodItem;
        list.SelectedIndexChanged += (_, _) => { if (!_suppress) remove.Enabled = list.SelectedIndex >= 0; };
        b.Row("Imagens da comida:", list);
        var btns = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = Padding.Empty, MaximumSize = new Size(300, 0) };
        var add = new Button { Text = "Adicionar imagem...", AutoSize = true };
        add.Click += (_, _) => AddFoodFiles();
        var crop = new Button { Text = "Recortar do jogo...", AutoSize = true };
        crop.Click += (_, _) => CropFood();
        remove.Click += (_, _) => RemoveFood();
        btns.Controls.AddRange(new Control[] { add, crop, remove });
        b.Row("", btns);

        var areaBtn = new Button { Text = "Escolher área...", AutoSize = true };
        areaBtn.Click += (_, _) => PickFoodArea();
        var area = new Label { AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Theme.Muted };
        var areaRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        areaRow.Controls.Add(areaBtn);
        areaRow.Controls.Add(area);
        b.Row("Onde procurar:", areaRow);
        return (list, remove, area);
    }

    /// <summary>Passa a usar a lista de imagens/área do painel à vista (Comer food ou Fazer food).</summary>
    void UseFoodControls((ListBox List, Button Remove, Label Area) c) => (_fList, _fRemove, _fAreaLabel) = c;

    // ---------------------------------------------------------------- mostrar a regra
    /// <summary>Mostra o painel do tipo da regra e preenche os campos dele.</summary>
    void ShowKind(KeyRule? r)
    {
        var kind = r?.Kind ?? RuleKind.Advanced;
        _kindTitle.Text = r == null ? "Nenhuma regra selecionada" : "Tipo: " + KindTitle(kind);
        _host.SuspendLayout();
        _side.Visible = r != null && kind == RuleKind.Advanced;
        _timedPanel.Visible = kind == RuleKind.Timed;
        _pixelPanel.Visible = kind == RuleKind.Pixel;
        _runePanel.Visible = kind == RuleKind.Rune;
        _ammoPanel.Visible = kind == RuleKind.Ammo;
        _foodPanel.Visible = kind == RuleKind.Food;
        _makeFoodPanel.Visible = kind == RuleKind.MakeFood;
        _host.ResumeLayout(true);
        _test.Text = kind switch
        {
            RuleKind.Rune => "Fazer 1 runa agora (aperta a hotkey)",
            RuleKind.Ammo => "Fazer 1 munição agora (aperta a hotkey)",
            RuleKind.Food => "Comer 1 vez agora",
            RuleKind.MakeFood => "Apertar a hotkey 1 vez agora",
            _ => "Testar ação agora (envia 1 vez)",
        };
        if (r == null) return;

        bool was = _suppress;
        _suppress = true;
        try
        {
            switch (kind)
            {
                case RuleKind.Timed:
                    _tKey.SelectedItem = KeyChoices.FirstOrDefault(k => k.Equals(r.Key, StringComparison.OrdinalIgnoreCase)) ?? "F1";
                    SetRange(_tMin, _tMax, r.MinDelayMs / 1000m, r.MaxDelayMs / 1000m);
                    break;
                case RuleKind.MakeFood:
                    _mfKey.SelectedIndex = Array.FindIndex(HotkeyWriter.KeyChoices, k => k.Equals(r.Key, StringComparison.OrdinalIgnoreCase));
                    SetRange(_mfMin, _mfMax, r.MinDelayMs / 1000m, r.MaxDelayMs / 1000m);
                    _mfCap.Value = Math.Clamp(r.MakeFoodMinCap, 0, 100000);
                    _mfStack.Checked = r.StackFood;
                    UseFoodControls(_makeFoodCtl);
                    FillFood(r);
                    break;
                case RuleKind.Pixel:
                    _pSwatch.BackColor = r.RefColor;
                    _pInfo.Text = $"({r.PixelX}, {r.PixelY})  cor {r.ColorHex}";
                    _pWhen.SelectedIndex = r.Trigger == TriggerKind.ColorMissing ? 1 : 0;
                    _pAction.SelectedIndex = (int)r.Action;
                    _pKey.SelectedItem = KeyChoices.FirstOrDefault(k => k.Equals(r.Key, StringComparison.OrdinalIgnoreCase)) ?? "F1";
                    _pTol.Value = Math.Clamp(r.Tolerance, 0, 255);
                    SetRange(_pMin, _pMax, r.MinDelayMs / 1000m, r.MaxDelayMs / 1000m);
                    break;
                case RuleKind.Rune:
                case RuleKind.Ammo:
                    var u = _sp = kind == RuleKind.Ammo ? _ammoUi : _runeUi;
                    u.Key.SelectedIndex = Array.FindIndex(HotkeyWriter.KeyChoices, k => k.Equals(r.Key, StringComparison.OrdinalIgnoreCase));
                    foreach (var t in u.Tiles) t.Checked = t.Rune.Id == r.RuneId;
                    u.Words.Text = Runes.Find(r.RuneId) is { } rune ? $"\"{rune.Words}\"" : $"(escolha uma {r.SpellNoun})";
                    u.Mana.Value = Math.Clamp(r.RuneCost, 0, 100000);
                    SetRange(u.Min, u.Max, r.MinDelayMs / 1000m, r.MaxDelayMs / 1000m);
                    if (u.Spear != null)
                    {
                        u.Spear.Checked = r.SpearEvery30Min;
                        ShowRow(u.Spear, r.RuneId == Runes.SpearId); // a opção só aparece com a ethereal spear
                        ShowRow(u.Interval, !r.UsesSpearTimer);
                    }
                    break;
                case RuleKind.Food:
                    UseFoodControls(_eatFoodCtl);
                    FillFood(r);
                    SetRange(_fMin, _fMax, r.MinDelayMs / 1000m, r.MaxDelayMs / 1000m);
                    SetRange(_fPauseMin, _fPauseMax, r.FoodPauseMinMs / 60000m, r.FoodPauseMaxMs / 60000m);
                    break;
            }
        }
        finally { _suppress = was; }
        if (kind == RuleKind.Pixel) UpdatePixelRows();
    }

    void UpdatePixelRows()
    {
        var r = Selected;
        ShowRow(_pKey, r?.Action == ActionKind.Key);
    }

    /// <summary>Regra nova do tipo escolhido, já com valores que fazem sentido.</summary>
    KeyRule NewRule(RuleKind kind)
    {
        var r = new KeyRule { Kind = kind, Name = $"Tecla {Rules.Count + 1}" };
        switch (kind)
        {
            case RuleKind.Timed:
                r.Name = $"Tecla de tempo {Rules.Count + 1}";
                r.Trigger = TriggerKind.Always; r.Action = ActionKind.Key;
                r.MinDelayMs = 5000; r.MaxDelayMs = 8000;
                break;
            case RuleKind.Pixel:
                r.Name = $"Pixel {Rules.Count + 1}";
                r.Trigger = TriggerKind.ColorPresent; r.Action = ActionKind.Key;
                r.SearchInArea = false; r.ClickOnPixel = true;
                r.MinDelayMs = 1000; r.MaxDelayMs = 2000;
                break;
            case RuleKind.Rune:
                r.Trigger = TriggerKind.Always; r.Action = ActionKind.Key;
                r.Key = "F5"; r.RuneId = "uh"; r.RuneMana = Runes.Find("uh")!.Mana;
                r.MinDelayMs = 100; r.MaxDelayMs = 500;
                AutoRename(r, force: true);
                break;
            case RuleKind.Ammo:
                r.Trigger = TriggerKind.Always; r.Action = ActionKind.Key;
                r.Key = "F7"; r.RuneId = "arrow"; r.RuneMana = Runes.Find("arrow")!.Mana;
                r.MinDelayMs = 100; r.MaxDelayMs = 500;
                AutoRename(r, force: true);
                break;
            case RuleKind.MakeFood:
                r.Name = "Fazer food";
                r.Trigger = TriggerKind.Always; r.Action = ActionKind.Key;
                r.Key = "F6";
                r.MinDelayMs = 20000; r.MaxDelayMs = 40000;
                AddBuiltInFoods(r); // para parar com mais de 10: falta só escolher a área
                break;
            case RuleKind.Food:
                r.Name = "Comer food";
                r.Trigger = TriggerKind.Always; r.Action = ActionKind.RightClick;
                r.MinDelayMs = 1000; r.MaxDelayMs = 2500;
                AddBuiltInFoods(r);
                break;
        }
        return r;
    }

    /// <summary>Comidas que vêm com o programa: 1 unidade e os montinhos de 2, 3, 4, 5 e 10.</summary>
    static void AddBuiltInFoods(KeyRule r)
    {
        foreach (var f in new[] { "ham", "maca", "meat" }
            .SelectMany(n => new[] { "", "_dois", "_tres", "_quatro", "_cinco", "_dez" }.Select(s => n + s + ".png")))
        {
            var path = Path.Combine(ImagesDir, f);
            if (File.Exists(path)) r.FoodImages.Add(path);
        }
    }

    /// <summary>Regra de runa/munição com o nome automático ("Runa UH", "Munição Bolt"): acompanha a escolhida.</summary>
    static void AutoRename(KeyRule r, bool force = false)
    {
        string prefix = r.Kind == RuleKind.Ammo ? "Munição " : "Runa ";
        bool auto = force || r.Name.StartsWith(prefix) && Runes.ListFor(r.Kind).Any(x => r.Name == prefix + x.Name);
        if (auto && Runes.Find(r.RuneId) is { } rune) r.Name = prefix + rune.Name;
    }

    // ---------------------------------------------------------------- pixel
    void PickPixelSimple()
    {
        if (Selected is not { } r) return;
        using var shot = ShotFor(r);
        if (shot == null) return;
        using var picker = new PixelPickerForm(shot, _regions, new Point(r.PixelX, r.PixelY),
            title: "Clique no pixel que o Cebolão deve vigiar (scroll = zoom, botão direito + arrastar = mover)");
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        r.PixelX = picker.PickedPoint.X;
        r.PixelY = picker.PickedPoint.Y;
        r.AllColors = new List<string> { KeyRule.ToHex(picker.PickedColor) };
        ShowRule(r);
        RefreshList();
    }

    /// <summary>Print da janela do jogo da regra, ou null (com aviso) se não der.</summary>
    Bitmap? ShotFor(KeyRule r)
    {
        var t = TargetFor(r);
        var shot = t == null ? null : Native.CaptureClient(t.Hwnd);
        if (shot == null)
            MessageBox.Show(this, "Não consegui ler a janela do jogo. Ela precisa estar aberta e NÃO minimizada.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return shot;
    }

    // ---------------------------------------------------------------- runas
    async Task CheckHotkeyNow()
    {
        if (Selected is not { } r || Runes.Find(r.RuneId) is not { } rune) return;
        var t = TargetFor(r);
        if (t == null) { MessageBox.Show(this, "Nenhuma janela do jogo encontrada.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        var check = _sp.Check;
        check.Enabled = false;
        _note = $"Conferindo a hotkey {HotkeyWriter.Label(r.Key)} em \"{ShortTitle(t.Title)}\"... não mexa no jogo.";
        UpdateLive();
        try
        {
            var res = await Task.Run(() => HotkeyWriter.EnsureAsync(t.Hwnd, r.Key, rune.Words));
            if (res.Ok) HotkeyWriter.MarkDone(t.Title, r.Key, rune.Words); // a automação não precisa conferir de novo
            _note = (res.Ok ? "OK: " : "PROBLEMA: ") + res.Message + ".";
        }
        catch (Exception ex) { _note = "PROBLEMA: " + ex.Message; }
        finally { if (!IsDisposed) check.Enabled = true; }
        if (!IsDisposed) UpdateLive();
    }

    // ---------------------------------------------------------------- comida
    readonly Dictionary<string, Image?> _thumbs = new(StringComparer.OrdinalIgnoreCase);

    Image? Thumb(string path)
    {
        if (_thumbs.TryGetValue(path, out var img)) return img;
        try
        {
            using var fs = File.OpenRead(path);
            using var tmp = Image.FromStream(fs);
            img = new Bitmap(tmp);
        }
        catch { img = null; }
        return _thumbs[path] = img;
    }

    void DrawFoodItem(object? sender, DrawItemEventArgs e)
    {
        var list = (ListBox)sender!;
        Theme.DrawItemBack(e, list);
        if (e.Index < 0 || e.Index >= list.Items.Count) return;
        var path = (string)list.Items[e.Index];
        var b = e.Bounds;
        if (Thumb(path) is { } img)
        {
            int h = b.Height - 4;
            int w = Math.Min(h * 2, Math.Max(1, img.Width * h / Math.Max(1, img.Height)));
            e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
            e.Graphics.DrawImage(img, new Rectangle(b.X + 4, b.Y + 2, w, h));
        }
        string name = Path.GetFileNameWithoutExtension(path) + (File.Exists(path) ? "" : "  (arquivo não existe!)");
        TextRenderer.DrawText(e.Graphics, name, e.Font, new Point(b.X + 4 + (b.Height - 4) * 2 + 8, b.Y + (b.Height - e.Font!.Height) / 2), Theme.ItemText(e), TextFormatFlags.NoPrefix);
        e.DrawFocusRectangle();
    }

    void FillFood(KeyRule r)
    {
        bool was = _suppress;
        _suppress = true;
        int sel = _fList.SelectedIndex;
        _fList.Items.Clear();
        foreach (var p in r.FoodImages) _fList.Items.Add(p);
        if (_fList.Items.Count > 0) _fList.SelectedIndex = Math.Clamp(sel, 0, _fList.Items.Count - 1);
        _suppress = was;
        _fRemove.Enabled = _fList.SelectedIndex >= 0;
        _fAreaLabel.Text = $"({r.FoodX}, {r.FoodY})  {r.FoodW} x {r.FoodH}";
    }

    void AddFood(KeyRule r, string path)
    {
        if (!r.FoodImages.Contains(path, StringComparer.OrdinalIgnoreCase)) r.FoodImages.Add(path);
        _thumbs.Remove(path);
        FillFood(r);
        _fList.SelectedIndex = r.FoodImages.FindIndex(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        RefreshList();
        UpdateLive();
    }

    void AddFoodFiles()
    {
        if (Selected is not { } r) return;
        using var dlg = new OpenFileDialog
        {
            Title = "Imagens da comida (pode escolher várias)",
            Filter = "Imagens (*.png;*.bmp;*.jpg)|*.png;*.bmp;*.jpg|Todos os arquivos|*.*",
            Multiselect = true,
            InitialDirectory = Directory.Exists(ImagesDir) ? ImagesDir : AppContext.BaseDirectory,
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        var bad = dlg.FileNames.Where(f => ImageFinder.Load(f) == null).ToList();
        foreach (var f in dlg.FileNames.Except(bad)) AddFood(r, f);
        if (bad.Count > 0)
            MessageBox.Show(this, string.Join(", ", bad.Select(Path.GetFileName)) + ":\n\nEssa imagem é lisa demais (quase tudo da mesma cor): não dá para procurar. Recorte só a comida.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    void CropFood()
    {
        if (Selected is not { } r) return;
        using var shot = ShotFor(r);
        if (shot == null) return;
        using var picker = new PixelPickerForm(shot, _regions, null, null, areaMode: true,
            title: "Recorte a comida — arraste um retângulo bem justo em volta do ícone da comida");
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        var a = picker.PickedArea;
        if (a.Width < 4 || a.Height < 4) { MessageBox.Show(this, "Recorte muito pequeno.", Text); return; }
        Directory.CreateDirectory(ImagesDir);
        using var dlg = new SaveFileDialog
        {
            Title = "Salvar a imagem da comida",
            Filter = "PNG (*.png)|*.png",
            InitialDirectory = ImagesDir,
            FileName = UniqueImageName("comida"),
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        using (var c = shot.Clone(a, shot.PixelFormat)) c.Save(dlg.FileName, System.Drawing.Imaging.ImageFormat.Png);
        if (ImageFinder.Load(dlg.FileName) == null)
        {
            MessageBox.Show(this, "O recorte é liso demais (quase tudo da mesma cor). Recorte em volta do ícone da comida.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        AddFood(r, dlg.FileName);
    }

    void RemoveFood()
    {
        if (Selected is not { } r) return;
        int i = _fList.SelectedIndex;
        if (i < 0 || i >= r.FoodImages.Count) return;
        r.FoodImages.RemoveAt(i);
        FillFood(r);
        RefreshList();
        UpdateLive();
    }

    void PickFoodArea()
    {
        if (Selected is not { } r) return;
        using var shot = ShotFor(r);
        if (shot == null) return;
        using var picker = new PixelPickerForm(shot, _regions, null, r.FoodRect, areaMode: true,
            title: "Área da comida — arraste o retângulo onde a comida fica (ex.: a mochila)");
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        var a = picker.PickedArea;
        r.FoodX = a.X; r.FoodY = a.Y; r.FoodW = Math.Max(1, a.Width); r.FoodH = Math.Max(1, a.Height);
        FillFood(r);
        RefreshList();
        UpdateLive();
    }

    /// <summary>Procura a comida no print: (imagem achada, centro dela) ou null.</summary>
    static (string Path, Point Center)? FindFood(KeyRule r, Bitmap shot)
    {
        var (hit, at, _) = ImageFinder.FindAny(r.FoodImages, shot, r.FoodRect);
        if (hit == null || ImageFinder.Load(hit) is not { } f) return null;
        return (hit, new Point(at.X + f.KeyCenter.X, at.Y + f.KeyCenter.Y));
    }

    void TestFood(KeyRule r)
    {
        var t = TargetFor(r);
        using var shot = t == null ? null : Native.CaptureClient(t.Hwnd);
        if (t == null || shot == null) { _note = "Não consegui ler a janela do jogo (fechada ou minimizada)."; UpdateLive(); return; }
        if (FindFood(r, shot) is not { } food) { _note = "Nenhuma comida achada na área: nada foi clicado."; UpdateLive(); return; }
        AutoEngine.Click(t.Hwnd, true, food.Center.X, food.Center.Y);
        _note = $"Enviado: clique direito em \"{Path.GetFileNameWithoutExtension(food.Path)}\" ({food.Center.X}, {food.Center.Y}) para \"{ShortTitle(t.Title)}\".";
        UpdateLive();
    }

    /// <summary>Lê a capacity do personagem em segundo plano e guarda o texto para o "Agora".</summary>
    async void RefreshCapLive(KeyRule r)
    {
        if (_capBusy) return;
        var t = TargetFor(r);
        var shot = t == null ? null : Native.CaptureClient(t.Hwnd);
        if (shot == null) { _capLive = t == null ? "Janela do jogo não encontrada." : $"[{ShortTitle(t.Title)}] janela minimizada: não dá para ler a capacity."; return; }
        _capBusy = true;
        try
        {
            using (shot)
            {
                var cap = await ManaReader.ReadCapacityAsync(shot);
                _capLive = cap == null
                    ? $"[{ShortTitle(t!.Title)}] não consegui ler a capacity: deixe a janela \"Health\" aberta no jogo."
                    : $"[{ShortTitle(t!.Title)}] capacity {cap}" + (cap >= r.MakeFoodMinCap ? " → faria food" : $" → abaixo de {r.MakeFoodMinCap}: não faz food");
            }
        }
        catch (Exception ex) { _capLive = "Erro ao ler a capacity: " + ex.Message; }
        finally { _capBusy = false; }
    }

    /// <summary>Lê a mana do personagem em segundo plano e guarda o texto para o "Agora".</summary>
    async void RefreshManaLive(KeyRule r)
    {
        if (_manaBusy) return;
        var t = TargetFor(r);
        var shot = t == null ? null : Native.CaptureClient(t.Hwnd);
        if (shot == null) { _manaLive = t == null ? "Janela do jogo não encontrada." : $"[{ShortTitle(t.Title)}] janela minimizada: não dá para ler a mana."; return; }
        _manaBusy = true;
        try
        {
            using (shot)
            {
                var m = await ManaReader.ReadAsync(shot);
                int cost = r.RuneCost;
                _manaLive = m == null
                    ? $"[{ShortTitle(t!.Title)}] não achei a mana: deixe a janela \"Health\" aberta no jogo."
                    : $"[{ShortTitle(t!.Title)}] mana {(m.Estimated ? "~" : "")}{m.Current} / {m.Max}" +
                      (cost <= 0 ? "" : m.Current >= cost ? $" → dá para fazer {r.SpellNoun} ({m.Current / cost} agora)" : $" → abaixo de {cost}: espera encher");
            }
        }
        catch (Exception ex) { _manaLive = "Erro ao ler a mana: " + ex.Message; }
        finally { _manaBusy = false; }
    }

    /// <summary>Fazer food: o que tem na área da food agora (para o "Agora").</summary>
    string StackLive(KeyRule r)
    {
        if (r.FoodImages.Count == 0) return "Sem imagens de comida: não confere a quantidade de food.";
        if (r.FoodX == 0 && r.FoodY == 0) return "Escolha a área da food (\"Escolher área...\") para ele conferir se passou de 10.";
        var t = TargetFor(r);
        using var shot = t == null ? null : Native.CaptureClient(t.Hwnd);
        if (t == null || shot == null) return "";
        var (max, items, _) = ImageFinder.BiggestStack(r.FoodImages, shot, r.FoodRect);
        return items == 0 ? "Nenhuma food na área." : max switch
        {
            ImageFinder.Stack.Over10 => $"Food com mais de 10 na área ({items} achada(s)) → NÃO faz food",
            ImageFinder.Stack.Ten => $"Food com 10 na área ({items} achada(s)) → se já parou, espera ter menos de 10",
            _ => $"Food na área com menos de 10 ({items} achada(s)) → faz food",
        };
    }

    // ---------------------------------------------------------------- "Agora" dos tipos simples
    void UpdateLiveKind(KeyRule r)
    {
        _liveSwatch.Visible = false;
        _live.ForeColor = Theme.Text;
        // depois de um teste, "Enviado: ..." fica na tela (o resto da lógica de teste usa _live direto)
        if (_live.Text.StartsWith("Enviado: ") && _note.Length == 0) { _note = _live.Text; }
        string note = _note.Length > 0 ? "\n" + _note : "";
        switch (r.Kind)
        {
            case RuleKind.MakeFood:
                RefreshCapLive(r);
                _live.Text = $"Aperta a hotkey {HotkeyWriter.Label(r.Key)} (fazer food) a cada {KeyRule.Sec(r.MinDelayMs)} a {KeyRule.Sec(r.MaxDelayMs)} s, se a capacity for {r.MakeFoodMinCap} ou mais.\n{_capLive}\n{StackLive(r)}{note}";
                break;
            case RuleKind.Timed:
                _live.Text = $"Aperta {r.Key} a cada {KeyRule.Sec(r.MinDelayMs)} a {KeyRule.Sec(r.MaxDelayMs)} s (depois de Salvar, com a automação Ligada).{note}";
                break;
            case RuleKind.Rune:
            case RuleKind.Ammo:
                var rune = Runes.Find(r.RuneId);
                string noun = r.SpellNoun;
                RefreshManaLive(r);
                _live.Text = rune == null ? $"Escolha uma {noun}." :
                    r.RuneCost <= 0 ? $"Preencha \"Mana por {noun}\" (quanto de mana a {rune.Name} gasta).{note}" :
                    $"Hotkey {HotkeyWriter.Label(r.Key)} → \"{rune.Words}\", {r.RuneCost} de mana por {noun}" +
                    (r.UsesSpearTimer ? ", uma a cada 30 minutos" : "") + $".\n{_manaLive}{note}";
                if (_note.StartsWith("PROBLEMA") || r.RuneCost <= 0) _live.ForeColor = Theme.Bad;
                else if (_note.StartsWith("OK")) _live.ForeColor = Theme.Good;
                break;
            case RuleKind.Food:
                if (r.FoodImages.Count == 0) { _live.Text = "Adicione pelo menos uma imagem de comida." + note; _live.ForeColor = Theme.Bad; return; }
                if (r.FoodX == 0 && r.FoodY == 0) { _live.Text = "Clique em \"Escolher área...\" e marque onde fica a comida (ex.: a mochila)." + note; _live.ForeColor = Theme.Bad; return; }
                var t = TargetFor(r);
                using (var shot = t == null ? null : Native.CaptureClient(t.Hwnd))
                {
                    if (shot == null) { _live.Text = (t == null ? "Janela do jogo não encontrada." : $"[{ShortTitle(t.Title)}] janela minimizada: não dá para ver.") + note; return; }
                    bool full = ImageFinder.Load(AutoEngine.FullImagePath)?.Find(shot) != null;
                    var food = FindFood(r, shot);
                    string state = full ? "\"You are full.\" na tela → não come agora"
                                 : food is { } f ? $"comida \"{Path.GetFileNameWithoutExtension(f.Path)}\" achada em ({f.Center.X}, {f.Center.Y}) → COMERIA"
                                 : "nenhuma comida na área → não come";
                    _live.Text = $"[{ShortTitle(t!.Title)}] {state}{note}";
                    _live.ForeColor = !full && food != null ? Theme.Bad : Theme.Good;
                }
                break;
        }
    }
}

/// <summary>Quadradinho de uma runa (imagem, nome e palavras) que dá para marcar. Só um fica marcado.</summary>
internal sealed class RuneTile : Control
{
    public RuneInfo Rune { get; }
    bool _checked, _hover;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Checked { get => _checked; set { if (_checked != value) { _checked = value; Invalidate(); } } }

    public RuneTile(RuneInfo rune)
    {
        Rune = rune;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Size = new Size(206, 64);
        Margin = new Padding(3);
        Cursor = Cursors.Hand;
        MouseEnter += (_, _) => { _hover = true; Invalidate(); };
        MouseLeave += (_, _) => { _hover = false; Invalidate(); };
        // GIF animada (munições): troca de quadro sozinha
        if (rune.Image is { } img && ImageAnimator.CanAnimate(img)) ImageAnimator.Animate(img, OnFrame);
    }

    void OnFrame(object? sender, EventArgs e)
    {
        if (IsHandleCreated && !IsDisposed) BeginInvoke(Invalidate);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && Rune.Image is { } img && ImageAnimator.CanAnimate(img)) ImageAnimator.StopAnimate(img, OnFrame);
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var back = Theme.IsMedivia ? (_checked ? Theme.MSelect : Theme.MPanel) : _checked ? Color.FromArgb(255, 236, 200) : SystemColors.Window;
        if (!Theme.IsMedivia && Theme.Dark) back = _checked ? Color.FromArgb(80, 60, 30) : Color.FromArgb(45, 45, 45);
        g.Clear(back);
        var border = _checked ? Theme.MOrange : _hover ? Color.FromArgb(160, 160, 160) : Color.FromArgb(90, 90, 90);
        using (var p = new Pen(border, _checked ? 2 : 1)) g.DrawRectangle(p, 1, 1, Width - 3, Height - 3);

        double k = DeviceDpi / 96.0;
        int sz = (int)Math.Round(13 * k);
        if (Theme.IsMedivia) Theme.DrawCheckGlyph(g, new Rectangle(8, (Height - sz) / 2, sz, sz), _checked, Enabled, _hover);
        else CheckBoxRenderer.DrawCheckBox(g, new Point(8, (Height - sz) / 2),
            _checked ? System.Windows.Forms.VisualStyles.CheckBoxState.CheckedNormal : System.Windows.Forms.VisualStyles.CheckBoxState.UncheckedNormal);
        int x = 8 + sz + 6;
        if (Rune.Image is { } img)
        {
            ImageAnimator.UpdateFrames(img);
            int h = Math.Min(40, Height - 10);
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(img, new Rectangle(x, (Height - h) / 2, h, h));
            x += h + 8;
        }
        var text = Theme.IsMedivia || Theme.Dark ? Color.FromArgb(235, 235, 235) : SystemColors.ControlText;
        using var bold = new Font(Font, FontStyle.Bold);
        // 3 linhas: nome, palavras, mana
        int lh = (Height - 8) / 3;
        const TextFormatFlags tf = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
        TextRenderer.DrawText(g, Rune.Name, bold, new Rectangle(x, 4, Width - x - 4, lh), text, tf);
        TextRenderer.DrawText(g, Rune.Words, Font, new Rectangle(x, 4 + lh, Width - x - 4, lh), Theme.Muted, tf);
        TextRenderer.DrawText(g, Rune.Mana > 0 ? $"{Rune.Mana} de mana" : "mana: preencher", Font, new Rectangle(x, 4 + 2 * lh, Width - x - 4, lh),
            Rune.Mana > 0 ? (Theme.IsMedivia ? Theme.MOrange : Color.FromArgb(40, 70, 200)) : Theme.Bad, tf);
    }
}

/// <summary>Janela "O que você quer fazer?" ao criar uma regra.</summary>
internal sealed class NewRuleForm : Form
{
    public RuleKind Chosen { get; private set; }

    public NewRuleForm()
    {
        Text = "Nova regra";
        if (AppIcon.Value != null) Icon = AppIcon.Value;
        Font = new Font("Segoe UI", 9f);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        var flow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Padding = new Padding(12), Dock = DockStyle.Fill };
        flow.Controls.Add(new Label { AutoSize = true, Text = "O que você quer que o Cebolão faça?", Font = new Font("Segoe UI", 11f, FontStyle.Bold), Margin = new Padding(3, 0, 3, 10) });
        void Option(RuleKind k, string desc)
        {
            var b = new Button
            {
                Text = RulesForm.KindTitle(k) + "\n" + desc,
                Size = new Size(500, 58), TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(10, 0, 0, 0),
                Margin = new Padding(3, 3, 3, 6),
                // ícone no meio da esquerda (as GIFs ficam animadas); sem ícone, um espaço vazio para os textos ficarem alinhados
                Image = KindIcon(k) ?? new Bitmap(32, 32),
                ImageAlign = ContentAlignment.MiddleLeft, TextImageRelation = TextImageRelation.ImageBeforeText,
            };
            b.Click += (_, _) => { Chosen = k; DialogResult = DialogResult.OK; };
            flow.Controls.Add(b);
        }
        Option(RuleKind.Timed, "Aperta uma tecla sozinho, com um tempo sorteado entre um mínimo e um máximo.");
        Option(RuleKind.Rune, "Escolha a runa e a hotkey; ele lê a mana na janela Health e faz runas até a mana acabar.");
        Option(RuleKind.Ammo, "Escolha a munição e a hotkey; ele lê a mana na janela Health e faz munição até a mana acabar.");
        Option(RuleKind.MakeFood, "Aperta a hotkey de fazer food, com um tempo sorteado entre um mínimo e um máximo.");
        Option(RuleKind.Food, "Clica com o botão direito na comida até aparecer \"You are full.\".");
        Option(RuleKind.Advanced, "Todas as opções: área de busca, várias cores, exigir cor, bloquear por imagem...");
        var cancel = new Button { Text = "Cancelar", AutoSize = true, DialogResult = DialogResult.Cancel, Anchor = AnchorStyles.Right };
        flow.Controls.Add(cancel);
        CancelButton = cancel;
        Controls.Add(flow);
        Theme.StyleForm(this);
    }

    /// <summary>Ícone de cada tipo na janela "Nova regra".</summary>
    static Image? KindIcon(RuleKind k) => k switch
    {
        RuleKind.Timed => Hourglass(Theme.Text),
        RuleKind.Rune => Embedded.Image("icones/runa.png"),
        RuleKind.Ammo => Runes.Find("bolt")?.Image,
        RuleKind.MakeFood => Embedded.Image("icones/fazer_food.gif"),
        RuleKind.Food => Embedded.Image("icones/comer_food.png"),
        _ => null,
    };

    /// <summary>Ampulheta simples: só o contorno, fundo transparente.</summary>
    static Bitmap Hourglass(Color color)
    {
        var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var pen = new Pen(color, 2f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round, LineJoin = System.Drawing.Drawing2D.LineJoin.Round };
        g.DrawLine(pen, 8, 4, 24, 4);    // tampa de cima
        g.DrawLine(pen, 8, 28, 24, 28);  // base
        using var glass = new System.Drawing.Drawing2D.GraphicsPath();
        glass.AddBezier(10, 4, 10, 11, 14.5f, 13, 14.5f, 16);   // lado esquerdo, metade de cima
        glass.AddBezier(14.5f, 16, 14.5f, 19, 10, 21, 10, 28);  // lado esquerdo, metade de baixo
        g.DrawPath(pen, glass);
        using var right = new System.Drawing.Drawing2D.GraphicsPath();
        right.AddBezier(22, 4, 22, 11, 17.5f, 13, 17.5f, 16);
        right.AddBezier(17.5f, 16, 17.5f, 19, 22, 21, 22, 28);
        g.DrawPath(pen, right);
        return bmp;
    }
}
