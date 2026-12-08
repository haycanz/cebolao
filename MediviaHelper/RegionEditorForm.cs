namespace MediviaHelper;

/// <summary>
/// Mostra um print da janela do jogo e permite desenhar/mover/redimensionar as regiões.
/// As regiões ficam salvas e servem para TODAS as janelas (todos os personagens).
/// </summary>
public class RegionEditorForm : Form, IMessageFilter
{
    public List<RegionDef> Regions { get; }

    readonly Bitmap _image;
    readonly Canvas _canvas;
    readonly Panel _scroll;
    readonly ListBox _list;
    readonly TextBox _name;
    readonly NumericUpDown _x, _y, _w, _h;
    readonly CheckBox _enabled;
    readonly ComboBox _zoom;
    readonly Label _zoomLabel;
    bool _suppress;
    bool _suppressZoom;

    public RegionEditorForm(Bitmap image, IEnumerable<RegionDef> regions, string? selectId = null)
    {
        _image = image;
        Regions = regions.Select(r => r.Clone()).ToList();

        Text = "Editar regiões";
        if (AppIcon.Value != null) Icon = AppIcon.Value;
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;
        KeyPreview = true;
        Font = new Font("Segoe UI", 9f);

        // ----- lado direito -----
        var side = new TableLayoutPanel
        {
            Dock = DockStyle.Right, Width = 290, Padding = new Padding(8), ColumnCount = 2,
            AutoScroll = true,
        };
        side.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70));
        side.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var help = new Label
        {
            Text = "• Arraste numa área vazia do print para criar uma região.\n" +
                   "• Clique numa região para selecionar e arraste para mover.\n" +
                   "• Arraste qualquer borda ou canto para redimensionar.\n" +
                   "• Del apaga a região selecionada.\n" +
                   "• Scroll do mouse: zoom no ponto do mouse (p/ cima aproxima, p/ baixo afasta).\n" +
                   "• Botão direito ou do meio + arrastar: mover a imagem com zoom.\n\n" +
                   "As regiões valem para todos os personagens.",
            AutoSize = true, MaximumSize = new Size(270, 0), Margin = new Padding(0, 0, 0, 8),
        };
        side.Controls.Add(help, 0, 0); side.SetColumnSpan(help, 2);

        side.Controls.Add(new Label { Text = "Zoom:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        _zoom = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
        _zoom.Items.AddRange(new object[] { "Ajustar", "50%", "100%", "150%", "200%" });
        _zoom.SelectedIndex = 0;
        _zoom.SelectedIndexChanged += (_, _) => { if (!_suppressZoom && _zoom.SelectedIndex >= 0) ApplyZoom(); };
        side.Controls.Add(_zoom, 1, 1);
        _zoomLabel = new Label { AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(3, 0, 3, 6) };

        side.Controls.Add(_zoomLabel, 0, 2); side.SetColumnSpan(_zoomLabel, 2);

        _list = new ListBox { Dock = DockStyle.Fill, Height = 160, IntegralHeight = false };
        _list.SelectedIndexChanged += (_, _) => { if (!_suppress) Select(_list.SelectedItem as RegionDef); };
        side.Controls.Add(_list, 0, 3); side.SetColumnSpan(_list, 2);

        side.Controls.Add(new Label { Text = "Nome:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 4);
        _name = new TextBox { Dock = DockStyle.Fill };
        _name.TextChanged += (_, _) => { if (!_suppress && Selected != null) { Selected.Name = _name.Text; RefreshList(); } };
        side.Controls.Add(_name, 1, 4);

        NumericUpDown Num(string label, int row)
        {
            side.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
            var n = new NumericUpDown { Dock = DockStyle.Fill, Minimum = 0, Maximum = 10000 };
            n.ValueChanged += (_, _) => FromNumerics();
            side.Controls.Add(n, 1, row);
            return n;
        }
        _x = Num("X:", 5); _y = Num("Y:", 6); _w = Num("Largura:", 7); _h = Num("Altura:", 8);

        _enabled = new CheckBox { Text = "Região ativa (mostrar janela)", AutoSize = true };
        _enabled.CheckedChanged += (_, _) => { if (!_suppress && Selected != null) { Selected.Enabled = _enabled.Checked; RefreshList(); _canvas!.Invalidate(); } };
        side.Controls.Add(_enabled, 0, 9); side.SetColumnSpan(_enabled, 2);

        var del = new Button { Text = "Excluir região", AutoSize = true };
        del.Click += (_, _) => DeleteSelected();
        side.Controls.Add(del, 0, 10); side.SetColumnSpan(del, 2);

        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0, 16, 0, 1) };
        var cancel = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel, AutoSize = true };
        var ok = new Button { Text = "Salvar", DialogResult = DialogResult.OK, AutoSize = true };
        buttons.Controls.Add(cancel); buttons.Controls.Add(ok);
        side.Controls.Add(buttons, 0, 11); side.SetColumnSpan(buttons, 2);
        AcceptButton = ok; CancelButton = cancel;

        // ----- área do print -----
        _scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.FromArgb(30, 30, 30) };
        _canvas = new Canvas(this) { Location = Point.Empty };
        _scroll.Controls.Add(_canvas);
        _scroll.Resize += (_, _) => { if (_zoom.SelectedIndex == 0) ApplyZoom(); };

        // o scroll do mouse vira zoom em cima do print (em vez de rolar a imagem)
        Application.AddMessageFilter(this);
        FormClosed += (_, _) => Application.RemoveMessageFilter(this);

        Controls.Add(_scroll);
        Controls.Add(side);

        RefreshList();
        Select(Regions.FirstOrDefault(r => r.Id == selectId) ?? Regions.FirstOrDefault());
        Shown += (_, _) => ApplyZoom();
        Theme.StyleForm(this);
    }

    RegionDef? Selected { get; set; }

    void ApplyZoom()
    {
        double scale = _zoom.SelectedIndex switch
        {
            1 => 0.5, 2 => 1, 3 => 1.5, 4 => 2,
            _ => Math.Min((_scroll.ClientSize.Width - 4) / (double)_image.Width,
                          (_scroll.ClientSize.Height - 4) / (double)_image.Height),
        };
        if (scale <= 0) scale = 0.1;
        SetScale(scale);
    }

    double FitScale => Math.Min((_scroll.ClientSize.Width - 4) / (double)_image.Width,
                                (_scroll.ClientSize.Height - 4) / (double)_image.Height);

    void SetScale(double scale)
    {
        _canvas.Scale_ = scale;
        _canvas.Size = new Size((int)(_image.Width * scale), (int)(_image.Height * scale));
        _canvas.Invalidate();
        _zoomLabel.Text = $"Zoom atual: {scale * 100:0}%  (use o scroll do mouse no print)";
    }

    /// <summary>Zoom mantendo fixo o ponto da imagem que está embaixo do mouse.</summary>
    void ZoomAt(Point screenPt, int delta)
    {
        int notches = delta / 120;
        if (notches == 0) notches = Math.Sign(delta);
        double old = _canvas.Scale_;
        double fit = FitScale;
        double min = Math.Min(1.0, Math.Max(0.05, fit));   // afastar até caber a janela inteira
        double scale = Math.Clamp(old * Math.Pow(1.25, notches), min, 10.0);
        if (Math.Abs(scale - old) < 1e-6) return;

        var cp = _canvas.PointToClient(screenPt);
        double imgX = cp.X / old, imgY = cp.Y / old;   // ponto da imagem sob o mouse

        _suppressZoom = true;
        _zoom.SelectedIndex = Math.Abs(scale - fit) < 1e-6 ? 0 : -1;
        _suppressZoom = false;
        SetScale(scale);

        var pp = _scroll.PointToClient(screenPt);
        _scroll.AutoScrollPosition = new Point(
            Math.Max(0, (int)Math.Round(imgX * scale - pp.X)),
            Math.Max(0, (int)Math.Round(imgY * scale - pp.Y)));
    }

    /// <summary>Intercepta o scroll do mouse sobre o print e transforma em zoom.</summary>
    public bool PreFilterMessage(ref Message m)
    {
        const int WM_MOUSEWHEEL = 0x020A;
        if (m.Msg != WM_MOUSEWHEEL || !Visible || Form.ActiveForm != this) return false;
        var pt = Cursor.Position;
        if (!_scroll.RectangleToScreen(_scroll.ClientRectangle).Contains(pt)) return false;
        int delta = (short)(((long)m.WParam >> 16) & 0xFFFF);
        ZoomAt(pt, delta);
        return true;
    }

    void RefreshList()
    {
        _suppress = true;
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var r in Regions) _list.Items.Add(r);
        _list.SelectedItem = Selected;
        _list.EndUpdate();
        _suppress = false;
    }

    void Select(RegionDef? r)
    {
        Selected = r;
        _suppress = true;
        _list.SelectedItem = r;
        bool has = r != null;
        _name.Enabled = _x.Enabled = _y.Enabled = _w.Enabled = _h.Enabled = _enabled.Enabled = has;
        if (r != null)
        {
            _name.Text = r.Name;
            _x.Value = r.X; _y.Value = r.Y; _w.Value = r.W; _h.Value = r.H;
            _enabled.Checked = r.Enabled;
        }
        _suppress = false;
        _canvas?.Invalidate();
    }

    void ToNumerics()
    {
        if (Selected == null) return;
        _suppress = true;
        _x.Value = Math.Clamp(Selected.X, 0, 10000); _y.Value = Math.Clamp(Selected.Y, 0, 10000);
        _w.Value = Math.Clamp(Selected.W, 0, 10000); _h.Value = Math.Clamp(Selected.H, 0, 10000);
        _suppress = false;
    }

    void FromNumerics()
    {
        if (_suppress || Selected == null) return;
        Selected.X = (int)_x.Value; Selected.Y = (int)_y.Value;
        Selected.W = Math.Max(1, (int)_w.Value); Selected.H = Math.Max(1, (int)_h.Value);
        RefreshList();
        _canvas.Invalidate();
    }

    void DeleteSelected()
    {
        if (Selected == null) return;
        int i = Regions.IndexOf(Selected);
        Regions.Remove(Selected);
        RefreshList();
        Select(Regions.Count == 0 ? null : Regions[Math.Min(i, Regions.Count - 1)]);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Delete && !_name.Focused && !(ActiveControl is NumericUpDown))
        {
            DeleteSelected();
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    // =====================================================================
    class Canvas : Control
    {
        readonly RegionEditorForm _f;
        public double Scale_ = 1;

        // bordas que estão sendo puxadas
        [Flags] enum Edge { None = 0, Left = 1, Top = 2, Right = 4, Bottom = 8 }

        enum Mode { None, Create, Move, Resize }
        Mode _mode;
        Edge _edges;
        Point _start;          // em coordenadas da imagem
        Rectangle _origRect;
        Rectangle _creating;
        const int Grip = 6;    // distância (px de tela) para pegar uma borda
        bool _panning;
        Point _panStartScreen, _panStartScroll;

        public Canvas(RegionEditorForm f)
        {
            _f = f;
            DoubleBuffered = true;
            Cursor = Cursors.Cross;
        }

        Point ToImage(Point p) => new((int)Math.Round(p.X / Scale_), (int)Math.Round(p.Y / Scale_));
        Rectangle ToScreen(Rectangle r) => new((int)(r.X * Scale_), (int)(r.Y * Scale_), (int)(r.Width * Scale_), (int)(r.Height * Scale_));

        static Rectangle Normalize(Point a, Point b) =>
            Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));

        /// <summary>Quais bordas da região estão sob o mouse (em px de tela).</summary>
        Edge HitEdges(RegionDef r, Point screen)
        {
            var s = ToScreen(r.Rect);
            var outer = Rectangle.Inflate(s, Grip, Grip);
            if (!outer.Contains(screen)) return Edge.None;
            Edge e = Edge.None;
            if (Math.Abs(screen.X - s.Left) <= Grip) e |= Edge.Left;
            else if (Math.Abs(screen.X - s.Right) <= Grip) e |= Edge.Right;
            if (Math.Abs(screen.Y - s.Top) <= Grip) e |= Edge.Top;
            else if (Math.Abs(screen.Y - s.Bottom) <= Grip) e |= Edge.Bottom;
            return e;
        }

        /// <summary>Região + bordas sob o mouse: primeiro a selecionada, depois as outras (a de cima primeiro).</summary>
        (RegionDef? r, Edge e) HitResize(Point screen)
        {
            if (_f.Selected != null)
            {
                var e = HitEdges(_f.Selected, screen);
                if (e != Edge.None) return (_f.Selected, e);
            }
            foreach (var r in Enumerable.Reverse(_f.Regions))
            {
                var e = HitEdges(r, screen);
                if (e != Edge.None) return (r, e);
            }
            return (null, Edge.None);
        }

        static Cursor CursorFor(Edge e) => e switch
        {
            Edge.Left or Edge.Right => Cursors.SizeWE,
            Edge.Top or Edge.Bottom => Cursors.SizeNS,
            Edge.Left | Edge.Top or Edge.Right | Edge.Bottom => Cursors.SizeNWSE,
            _ => Cursors.SizeNESW,
        };

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button is MouseButtons.Right or MouseButtons.Middle)
            {
                // arrastar para mover a imagem quando está com zoom
                _panning = true;
                _panStartScreen = Cursor.Position;
                var sp = _f._scroll.AutoScrollPosition;
                _panStartScroll = new Point(-sp.X, -sp.Y);
                Cursor = Cursors.SizeAll;
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            var p = ToImage(e.Location);
            _start = p;

            var (rr, edges) = HitResize(e.Location);
            if (rr != null)
            {
                _f.Select(rr);
                _mode = Mode.Resize; _edges = edges; _origRect = rr.Rect; return;
            }
            var hit = _f.Regions.LastOrDefault(r => r.Rect.Contains(p));
            if (hit != null)
            {
                _f.Select(hit);
                _mode = Mode.Move; _origRect = hit.Rect; return;
            }
            _mode = Mode.Create;
            _creating = new Rectangle(p, Size.Empty);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_panning)
            {
                var c = Cursor.Position;
                _f._scroll.AutoScrollPosition = new Point(
                    Math.Max(0, _panStartScroll.X - (c.X - _panStartScreen.X)),
                    Math.Max(0, _panStartScroll.Y - (c.Y - _panStartScreen.Y)));
                return;
            }
            var p = ToImage(e.Location);
            if (_mode == Mode.None)
            {
                var (rr, edges) = HitResize(e.Location);
                Cursor = rr != null ? CursorFor(edges)
                       : _f.Regions.Any(r => r.Rect.Contains(p)) ? Cursors.SizeAll : Cursors.Cross;
                return;
            }
            int dx = p.X - _start.X, dy = p.Y - _start.Y;
            switch (_mode)
            {
                case Mode.Create:
                    _creating = Normalize(_start, p);
                    break;
                case Mode.Move when _f.Selected != null:
                    _f.Selected.Rect = new Rectangle(_origRect.X + dx, _origRect.Y + dy, _origRect.Width, _origRect.Height);
                    _f.ToNumerics();
                    break;
                case Mode.Resize when _f.Selected != null:
                {
                    int l = _origRect.Left, t = _origRect.Top, r = _origRect.Right, b = _origRect.Bottom;
                    const int min = 4;
                    if (_edges.HasFlag(Edge.Left)) l = Math.Min(l + dx, r - min);
                    if (_edges.HasFlag(Edge.Right)) r = Math.Max(r + dx, l + min);
                    if (_edges.HasFlag(Edge.Top)) t = Math.Min(t + dy, b - min);
                    if (_edges.HasFlag(Edge.Bottom)) b = Math.Max(b + dy, t + min);
                    _f.Selected.Rect = Rectangle.FromLTRB(Math.Max(0, l), Math.Max(0, t), r, b);
                    _f.ToNumerics();
                    break;
                }
            }
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_panning)
            {
                if (e.Button is MouseButtons.Right or MouseButtons.Middle)
                {
                    _panning = false;
                    Cursor = Cursors.Cross;
                }
                return;
            }
            if (_mode == Mode.Create && _creating.Width >= 4 && _creating.Height >= 4)
            {
                var r = new RegionDef { Name = $"Região {_f.Regions.Count + 1}", Rect = _creating };
                _f.Regions.Add(r);
                _f.RefreshList();
                _f.Select(r);
                _f._name.Focus();
                _f._name.SelectAll();
            }
            else if (_mode is Mode.Move or Mode.Resize)
            {
                _f.RefreshList();
            }
            _mode = Mode.None;
            _edges = Edge.None;
            _creating = Rectangle.Empty;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.InterpolationMode = Scale_ >= 1
                ? System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor
                : System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(_f._image, new Rectangle(0, 0, Width, Height));

            using var font = new Font("Segoe UI", 9f, FontStyle.Bold);
            foreach (var r in _f.Regions)
            {
                bool sel = r == _f.Selected;
                var s = ToScreen(r.Rect);
                var color = !r.Enabled ? Color.Gray : sel ? Color.Gold : Color.DeepSkyBlue;
                using (var fill = new SolidBrush(Color.FromArgb(40, color))) g.FillRectangle(fill, s);
                using (var pen = new Pen(color, sel ? 2 : 1)) g.DrawRectangle(pen, s);

                var label = $"{r.Name}  {r.W}x{r.H}";
                var textSize = g.MeasureString(label, font);
                var tr = new RectangleF(s.X, s.Y - textSize.Height, textSize.Width, textSize.Height);
                if (tr.Y < 0) tr.Y = s.Y;
                using (var bg = new SolidBrush(Color.FromArgb(180, 0, 0, 0))) g.FillRectangle(bg, tr);
                using (var tb = new SolidBrush(color)) g.DrawString(label, font, tb, tr.Location);

                // alças nos 4 cantos e no meio das 4 bordas
                int hs = sel ? 8 : 6;
                var pts = new[]
                {
                    new Point(s.Left, s.Top), new Point(s.Left + s.Width / 2, s.Top), new Point(s.Right, s.Top),
                    new Point(s.Left, s.Top + s.Height / 2), new Point(s.Right, s.Top + s.Height / 2),
                    new Point(s.Left, s.Bottom), new Point(s.Left + s.Width / 2, s.Bottom), new Point(s.Right, s.Bottom),
                };
                using var hb = new SolidBrush(color);
                foreach (var pt in pts)
                {
                    var h = new Rectangle(pt.X - hs / 2, pt.Y - hs / 2, hs, hs);
                    g.FillRectangle(hb, h);
                    g.DrawRectangle(Pens.Black, h);
                }
            }
            if (_mode == Mode.Create && !_creating.IsEmpty)
            {
                using var pen = new Pen(Color.Lime, 2) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
                g.DrawRectangle(pen, ToScreen(_creating));
            }
        }
    }
}
