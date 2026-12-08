namespace MediviaHelper;

/// <summary>
/// Mostra um print da janela do jogo para escolher um pixel com o mouse.
/// Scroll = zoom ancorado no cursor (o ponto embaixo do cursor fica parado);
/// botão direito/meio + arrastar = mover; clique esquerdo = escolher.
/// No modo área: arrastar com o botão esquerdo marca um retângulo (um clique só = 1 pixel).
/// </summary>
public class PixelPickerForm : Form, IMessageFilter
{
    public Point PickedPoint { get; private set; }
    public Color PickedColor { get; private set; }
    /// <summary>Área escolhida (modo área).</summary>
    public Rectangle PickedArea { get; private set; }
    readonly bool _areaMode;

    readonly Bitmap _image;
    readonly Canvas _canvas;
    readonly Label _info;
    readonly Panel _swatch;
    readonly IReadOnlyList<RegionDef> _regions;

    public PixelPickerForm(Bitmap image, IReadOnlyList<RegionDef> regions, Point? current, Rectangle? currentArea = null, bool areaMode = false, string? title = null)
    {
        _image = image;
        _regions = regions;
        _areaMode = areaMode;
        Text = areaMode
            ? "Escolher área do clique — arraste um retângulo (clique simples = 1 ponto; scroll = zoom, botão direito + arrastar = mover)"
            : "Escolher pixel — clique no pixel (scroll = zoom, botão direito + arrastar = mover)";
        if (title != null) Text = title;
        if (AppIcon.Value != null) Icon = AppIcon.Value;
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;
        Font = new Font("Segoe UI", 9f);
        KeyPreview = true;

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(6), WrapContents = false };
        _swatch = new Panel { Size = new Size(28, 20), BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(3, 4, 6, 3) };
        _info = new Label { AutoSize = true, Margin = new Padding(0, 7, 12, 0), Text = "Passe o mouse sobre o print." };
        var cancel = new Button { Text = "Cancelar", AutoSize = true, DialogResult = DialogResult.Cancel };
        bottom.Controls.AddRange(new Control[] { _swatch, _info, cancel });
        CancelButton = cancel;

        _canvas = new Canvas(this)
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(30, 30, 30),
            Marker = areaMode ? null : current,
            Area = areaMode ? currentArea : null,
        };

        Controls.Add(_canvas);
        Controls.Add(bottom);

        Application.AddMessageFilter(this);
        FormClosed += (_, _) => Application.RemoveMessageFilter(this);
        Shown += (_, _) => _canvas.FitToView();
        Theme.StyleForm(this);
    }

    /// <summary>Scroll do mouse em cima do print = zoom ancorado no cursor.</summary>
    public bool PreFilterMessage(ref Message m)
    {
        const int WM_MOUSEWHEEL = 0x020A;
        if (m.Msg != WM_MOUSEWHEEL || !Visible || Form.ActiveForm != this) return false;
        var pt = Cursor.Position;
        if (!_canvas.RectangleToScreen(_canvas.ClientRectangle).Contains(pt)) return false;
        int delta = (short)(((long)m.WParam >> 16) & 0xFFFF);
        int notches = delta / 120; if (notches == 0) notches = Math.Sign(delta);
        _canvas.ZoomAt(_canvas.PointToClient(pt), notches);
        return true;
    }

    void ShowInfo(Point p)
    {
        if (p.X < 0 || p.Y < 0 || p.X >= _image.Width || p.Y >= _image.Height) return;
        var c = _image.GetPixel(p.X, p.Y);
        _swatch.BackColor = c;
        var region = _regions.LastOrDefault(r => r.Rect.Contains(p));
        _info.Text = $"Pixel ({p.X}, {p.Y})   cor #{c.R:X2}{c.G:X2}{c.B:X2}   R{c.R} G{c.G} B{c.B}   zoom {_canvas.Scale_ * 100:0}%" +
                     (region != null ? $"   — dentro da região \"{region.Name}\"" : "");
    }

    /// <summary>
    /// Área de desenho com zoom/deslocamento próprios: tela = Offset + imagem × Scale.
    /// Só a parte visível da imagem é desenhada (rápido mesmo com zoom alto).
    /// </summary>
    class Canvas : Control
    {
        readonly PixelPickerForm _f;
        public double Scale_ = 1;
        double _offX, _offY;              // posição na tela do canto (0,0) da imagem
        double _fitScale = 1;
        public Point? Marker;
        public Rectangle? Area;
        bool _selecting;
        Point _selStart;
        bool _panning;
        Point _panStartMouse;
        double _panStartOffX, _panStartOffY;

        const double MaxScale = 40;

        public Canvas(PixelPickerForm f)
        {
            _f = f;
            DoubleBuffered = true;
            ResizeRedraw = true;
            Cursor = Cursors.Cross;
        }

        int ImgW => _f._image.Width;
        int ImgH => _f._image.Height;

        Point ToImage(Point p) => new((int)Math.Floor((p.X - _offX) / Scale_), (int)Math.Floor((p.Y - _offY) / Scale_));

        public void FitToView()
        {
            _fitScale = Math.Max(0.02, Math.Min((ClientSize.Width - 4) / (double)ImgW, (ClientSize.Height - 4) / (double)ImgH));
            Scale_ = _fitScale;
            ClampOffset();
            Invalidate();
        }

        /// <summary>Zoom mantendo parado o ponto da imagem que está embaixo de <paramref name="anchor"/>.</summary>
        public void ZoomAt(Point anchor, int notches)
        {
            double old = Scale_;
            double scale = Math.Clamp(old * Math.Pow(1.25, notches), Math.Min(1.0, _fitScale), MaxScale);
            if (Math.Abs(scale - old) < 1e-9) return;
            // ponto da imagem (com fração) sob o cursor, antes do zoom
            double ix = (anchor.X - _offX) / old, iy = (anchor.Y - _offY) / old;
            Scale_ = scale;
            // depois do zoom, o mesmo ponto da imagem continua sob o cursor
            _offX = anchor.X - ix * scale;
            _offY = anchor.Y - iy * scale;
            ClampOffset();
            Invalidate();
            _f.ShowInfo(ToImage(anchor));
        }

        /// <summary>Não deixa a imagem sair da tela; se ela couber inteira num eixo, centraliza nesse eixo.</summary>
        void ClampOffset()
        {
            double w = ImgW * Scale_, h = ImgH * Scale_;
            _offX = w <= ClientSize.Width ? (ClientSize.Width - w) / 2 : Math.Clamp(_offX, ClientSize.Width - w, 0);
            _offY = h <= ClientSize.Height ? (ClientSize.Height - h) / 2 : Math.Clamp(_offY, ClientSize.Height - h, 0);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (ImgW <= 0) return;
            _fitScale = Math.Max(0.02, Math.Min((ClientSize.Width - 4) / (double)ImgW, (ClientSize.Height - 4) / (double)ImgH));
            ClampOffset();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button is MouseButtons.Right or MouseButtons.Middle)
            {
                _panning = true;
                _panStartMouse = e.Location;
                _panStartOffX = _offX; _panStartOffY = _offY;
                Cursor = Cursors.SizeAll;
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            var p = ToImage(e.Location);
            if (p.X < 0 || p.Y < 0 || p.X >= ImgW || p.Y >= ImgH) return;
            if (_f._areaMode)
            {
                _selecting = true;
                _selStart = p;
                Area = new Rectangle(p, new Size(1, 1));
                Invalidate();
                return;
            }
            _f.PickedPoint = p;
            _f.PickedColor = _f._image.GetPixel(p.X, p.Y);
            _f.DialogResult = DialogResult.OK;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_panning)
            {
                _offX = _panStartOffX + (e.X - _panStartMouse.X);
                _offY = _panStartOffY + (e.Y - _panStartMouse.Y);
                ClampOffset();
                Invalidate();
                return;
            }
            var ip = ToImage(e.Location);
            _f.ShowInfo(ip);
            if (_selecting)
            {
                Area = AreaFrom(_selStart, ip);
                var a = Area.Value;
                _f._info.Text = $"Área ({a.X}, {a.Y})  {a.Width} x {a.Height}";
                Invalidate();
            }
        }

        Rectangle AreaFrom(Point a, Point b)
        {
            int x1 = Math.Clamp(Math.Min(a.X, b.X), 0, ImgW - 1), y1 = Math.Clamp(Math.Min(a.Y, b.Y), 0, ImgH - 1);
            int x2 = Math.Clamp(Math.Max(a.X, b.X), 0, ImgW - 1), y2 = Math.Clamp(Math.Max(a.Y, b.Y), 0, ImgH - 1);
            return Rectangle.FromLTRB(x1, y1, x2 + 1, y2 + 1);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_selecting && e.Button == MouseButtons.Left)
            {
                _selecting = false;
                _f.PickedArea = AreaFrom(_selStart, ToImage(e.Location));
                _f.DialogResult = DialogResult.OK;
                return;
            }
            if (_panning && e.Button is MouseButtons.Right or MouseButtons.Middle)
            {
                _panning = false;
                Cursor = Cursors.Cross;
            }
        }

        /// <summary>Retângulo da imagem (em px de imagem) convertido para a tela.</summary>
        RectangleF ToScreen(double x, double y, double w, double h) =>
            new((float)(_offX + x * Scale_), (float)(_offY + y * Scale_), (float)(w * Scale_), (float)(h * Scale_));

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;

            // só a parte visível da imagem
            int sx0 = Math.Clamp((int)Math.Floor(-_offX / Scale_), 0, ImgW);
            int sy0 = Math.Clamp((int)Math.Floor(-_offY / Scale_), 0, ImgH);
            int sx1 = Math.Clamp((int)Math.Ceiling((ClientSize.Width - _offX) / Scale_), 0, ImgW);
            int sy1 = Math.Clamp((int)Math.Ceiling((ClientSize.Height - _offY) / Scale_), 0, ImgH);
            if (sx1 > sx0 && sy1 > sy0)
            {
                g.InterpolationMode = Scale_ >= 1
                    ? System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor
                    : System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                g.DrawImage(_f._image, ToScreen(sx0, sy0, sx1 - sx0, sy1 - sy0),
                            new RectangleF(sx0, sy0, sx1 - sx0, sy1 - sy0), GraphicsUnit.Pixel);
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Default;
            }

            using var regionPen = new Pen(Color.FromArgb(140, Color.DeepSkyBlue)) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot };
            foreach (var r in _f._regions)
            {
                var sr = ToScreen(r.X, r.Y, r.W, r.H);
                g.DrawRectangle(regionPen, sr.X, sr.Y, sr.Width, sr.Height);
            }

            if (Area is { } ar)
            {
                var sr = ToScreen(ar.X, ar.Y, ar.Width, ar.Height);
                if (sr.Width < 3) sr.Width = 3;
                if (sr.Height < 3) sr.Height = 3;
                using (var fill = new SolidBrush(Color.FromArgb(60, Color.Lime))) g.FillRectangle(fill, sr);
                using (var pen = new Pen(Color.Lime, 2)) g.DrawRectangle(pen, sr.X, sr.Y, sr.Width, sr.Height);
            }

            if (Marker is { } m)
            {
                float cx = (float)(_offX + (m.X + 0.5) * Scale_), cy = (float)(_offY + (m.Y + 0.5) * Scale_);
                float s = (float)Math.Max(6, Scale_);
                g.DrawRectangle(Pens.Black, cx - s - 1, cy - s - 1, 2 * s + 2, 2 * s + 2);
                g.DrawRectangle(Pens.Yellow, cx - s, cy - s, 2 * s, 2 * s);
            }
        }
    }
}
