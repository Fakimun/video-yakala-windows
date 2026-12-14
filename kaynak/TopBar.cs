using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

/// Üst çubuk için ortak çizim yardımcıları
static class UI
{
    public static readonly Color Bar = Color.FromArgb(20, 20, 27), Pill = Color.FromArgb(36, 36, 47), PillHover = Color.FromArgb(44, 44, 57),
        PillEdit = Color.FromArgb(30, 30, 40), Text = Color.FromArgb(236, 236, 242), Dim = Color.FromArgb(140, 140, 158),
        A1 = Color.FromArgb(255, 92, 110), A2 = Color.FromArgb(124, 77, 255), Line = Color.FromArgb(40, 40, 52);
    public const string Icons = "Segoe MDL2 Assets";

    public static GraphicsPath Round(RectangleF r, float rad)
    {
        GraphicsPath p = new GraphicsPath();
        float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void Glyph(Graphics g, string glyph, float size, Color c, RectangleF r)
    {
        using (Font f = new Font(Icons, size))
        using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        using (SolidBrush b = new SolidBrush(c))
        {
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.DrawString(glyph, f, b, r, sf);
        }
    }
}

/// Yuvarlak, üzerine gelince hafifçe aydınlanan simge düğmesi (Segoe MDL2 simgeleri)
class IconButton : Control
{
    public string Glyph = "", ActiveGlyph;
    public float GlyphSize = 11f;
    public Color Normal = Color.FromArgb(215, 215, 226), ActiveColor = UI.A1, HoverBack = Color.FromArgb(48, 48, 62);
    bool active, hover, down;

    public bool Active { get { return active; } set { if (active != value) { active = value; Invalidate(); } } }

    public IconButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        SetStyle(ControlStyles.Selectable, false);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        TabStop = false;
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = Math.Min(Width, Height) - 2;
        RectangleF c = new RectangleF((Width - s) / 2f, (Height - s) / 2f, s, s);
        if (Enabled && (hover || down))
            using (SolidBrush b = new SolidBrush(down ? ControlPaint.Light(HoverBack, 0.25f) : HoverBack)) g.FillEllipse(b, c);
        Color fg = !Enabled ? Color.FromArgb(75, 75, 90) : active ? ActiveColor : Normal;
        UI.Glyph(g, active && ActiveGlyph != null ? ActiveGlyph : Glyph, GlyphSize, fg, new RectangleF(c.X, c.Y + 0.5f, c.Width, c.Height));
    }
}

/// Uygulama logosu (ana sayfaya döner)
class LogoButton : Control
{
    Image logo;
    bool hover;

    public LogoButton(Image logo)
    {
        this.logo = logo;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        SetStyle(ControlStyles.Selectable, false);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        float s = Math.Min(Width, Height) * (hover ? 0.78f : 0.72f);
        if (logo != null) g.DrawImage(logo, new RectangleF((Width - s) / 2f, (Height - s) / 2f, s, s));
    }
}

/// Akıllı adres kutusu: düzenlenmezken site simgesi + kalın site adı + soluk sayfa yolu gösterir,
/// tıklanınca tam adres düzenlenir. İçinde favori ve hızlı erişim düğmeleri durur.
class Omnibox : Control
{
    public readonly TextBox Edit;
    public readonly IconButton Fav, Pin;
    public event Action<string> Submit;
    public string Placeholder = "Ara ya da site adresi yazın";
    public Image Favicon;
    string url = "";
    bool editing, hover;

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);

    public bool Editing { get { return editing; } }
    public string Url
    {
        get { return url; }
        set { url = value ?? ""; if (!editing) Edit.Text = url; Invalidate(); }
    }

    public Omnibox()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.IBeam;
        Edit = new TextBox
        {
            BorderStyle = BorderStyle.None, BackColor = UI.PillEdit, ForeColor = UI.Text, Font = new Font("Segoe UI", 11f),
            Visible = false
        };
        Fav = new IconButton { Glyph = "", ActiveGlyph = "", GlyphSize = 11.5f, HoverBack = Color.FromArgb(58, 58, 74) };
        Pin = new IconButton { Glyph = "", ActiveGlyph = "", GlyphSize = 11.5f, HoverBack = Color.FromArgb(58, 58, 74) };
        Controls.Add(Edit); Controls.Add(Fav); Controls.Add(Pin);
        // kutu boşken yazarken de ipucu görünsün
        Edit.HandleCreated += delegate { SendMessage(Edit.Handle, 0x1501, (IntPtr)1, Placeholder); };
        Edit.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; string t = Edit.Text; EndEdit(); if (Submit != null) Submit(t); }
            else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; EndEdit(); }
        };
        Edit.LostFocus += delegate { if (editing) EndEdit(); };
    }

    public void BeginEdit()
    {
        if (editing) { Edit.Focus(); Edit.SelectAll(); return; }
        editing = true;
        Edit.Text = url;
        Edit.Visible = true;
        PerformLayout();
        Invalidate();
        Edit.Focus();
        BeginInvoke(new Action(Edit.SelectAll));
    }

    public void EndEdit()
    {
        if (!editing) return;
        editing = false;
        Edit.Visible = false;
        Edit.Text = url;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) BeginEdit(); base.OnMouseDown(e); }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

    int Btn { get { return Height - Program.S(8); } }

    protected override void OnLayout(LayoutEventArgs e)
    {
        int b = Btn, pad = Program.S(4);
        Pin.SetBounds(Width - pad - b, (Height - b) / 2, b, b);
        Fav.SetBounds(Width - pad - 2 * b, (Height - b) / 2, b, b);
        int left = Height;   // site simgesi alanı
        int eh = Edit.PreferredHeight;
        Edit.SetBounds(left, (Height - eh) / 2 + 1, Fav.Left - left - Program.S(6), eh);
        base.OnLayout(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (GraphicsPath p = UI.Round(r, r.Height / 2))
        {
            using (SolidBrush b = new SolidBrush(editing ? UI.PillEdit : hover ? UI.PillHover : UI.Pill)) g.FillPath(b, p);
            if (editing)
                using (LinearGradientBrush lb = new LinearGradientBrush(r, UI.A1, UI.A2, LinearGradientMode.Horizontal))
                using (Pen pen = new Pen(lb, 1.6f)) g.DrawPath(pen, p);
        }
        // sol simge: site simgesi, yoksa kilit / arama
        float ic = Height * 0.42f;
        RectangleF ir = new RectangleF((Height - ic) / 2f + Program.S(4), (Height - ic) / 2f, ic, ic);
        bool web = url.StartsWith("http");
        if (Favicon != null && web && !editing) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(Favicon, ir); }
        else
        {
            string glyph = !web || editing ? "" : url.StartsWith("https") ? "" : "";
            UI.Glyph(g, glyph, 10f, UI.Dim, new RectangleF(ir.X - 4, ir.Y - 4, ir.Width + 8, ir.Height + 8));
        }
        if (editing) return;
        // metin: kalın site adı + soluk yol
        float x = Height;
        RectangleF tr = new RectangleF(x, 0, Fav.Left - x - Program.S(8), Height);
        TextFormatFlags fl = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
        using (Font f = new Font("Segoe UI", 11f))
        using (Font fb = new Font("Segoe UI Semibold", 11f))
        {
            if (!web)
            {
                TextRenderer.DrawText(g, Placeholder, f, Rectangle.Round(tr), UI.Dim, fl);
                return;
            }
            string host, rest;
            try
            {
                Uri u = new Uri(url);
                host = u.Host.StartsWith("www.") ? u.Host.Substring(4) : u.Host;
                if (!u.IsDefaultPort) host += ":" + u.Port;
                rest = Uri.UnescapeDataString(u.PathAndQuery);
                if (rest == "/") rest = "";
            }
            catch { host = url; rest = ""; }
            Size hs = TextRenderer.MeasureText(g, host, fb, Size.Empty, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, host, fb, Rectangle.Round(tr), UI.Text, fl);
            if (rest.Length > 0 && hs.Width + 20 < tr.Width)
                TextRenderer.DrawText(g, rest, f, new Rectangle((int)(tr.X + hs.Width + 1), (int)tr.Y, (int)(tr.Width - hs.Width - 1), (int)tr.Height), UI.Dim, fl);
        }
    }
}

/// Sayfanın altında birkaç saniye görünen küçük bildirim (eski durum çubuğunun yerine).
/// İsteğe bağlı bir eylem düğmesi taşır (ör. engellenen pencereyi "Aç").
class Notice : Control
{
    string text = "", action;
    Action onAction;
    readonly Timer hide = new Timer();
    RectangleF actionRect;
    bool hoverAction;

    public Notice()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        Visible = false;
        BackColor = Color.FromArgb(34, 34, 44);
        hide.Tick += delegate { hide.Stop(); Visible = false; };
    }

    public void Show(string message, string actionText = null, Action act = null, int ms = 3500)
    {
        if (string.IsNullOrEmpty(message)) return;
        text = message; action = actionText; onAction = act;
        using (Graphics g = CreateGraphics())
        using (Font f = new Font("Segoe UI", 10f))
        using (Font fb = new Font("Segoe UI Semibold", 10f))
        {
            int w = TextRenderer.MeasureText(g, text, f).Width + Program.S(36);
            if (action != null) w += TextRenderer.MeasureText(g, action, fb).Width + Program.S(26);
            int maxW = Parent != null ? Parent.ClientSize.Width - Program.S(40) : 800;
            Size = new Size(Math.Min(w, maxW), Program.S(40));
        }
        Reposition();
        using (GraphicsPath p = UI.Round(new RectangleF(0, 0, Width, Height), Height / 2f)) Region = new Region(p);
        Visible = true; BringToFront(); Invalidate();
        hide.Stop(); hide.Interval = act != null ? Math.Max(ms, 6000) : ms; hide.Start();
    }

    public void Reposition()
    {
        if (Parent == null) return;
        Location = new Point((Parent.ClientSize.Width - Width) / 2, Parent.ClientSize.Height - Height - Program.S(22));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        bool h = action != null && actionRect.Contains(e.Location);
        if (h != hoverAction) { hoverAction = h; Cursor = h ? Cursors.Hand : Cursors.Default; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (action != null && actionRect.Contains(e.Location) && onAction != null) { Visible = false; onAction(); }
        else Visible = false;
        base.OnMouseClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        using (GraphicsPath p = UI.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Height / 2f))
        using (Pen pen = new Pen(Color.FromArgb(60, 60, 76))) g.DrawPath(pen, p);
        using (Font f = new Font("Segoe UI", 10f))
        using (Font fb = new Font("Segoe UI Semibold", 10f))
        {
            int pad = Program.S(18);
            int aw = action != null ? TextRenderer.MeasureText(g, action, fb).Width + Program.S(18) : 0;
            Rectangle tr = new Rectangle(pad, 0, Width - pad * 2 - (aw > 0 ? aw + Program.S(8) : 0), Height);
            TextRenderer.DrawText(g, text, f, tr, UI.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            if (action != null)
            {
                actionRect = new RectangleF(Width - pad - aw + Program.S(6), Program.S(7), aw, Height - Program.S(14));
                using (GraphicsPath ap = UI.Round(actionRect, actionRect.Height / 2))
                using (LinearGradientBrush lb = new LinearGradientBrush(actionRect, hoverAction ? ControlPaint.Light(UI.A1, .15f) : UI.A1, UI.A2, LinearGradientMode.Horizontal))
                    g.FillPath(lb, ap);
                TextRenderer.DrawText(g, action, fb, Rectangle.Round(actionRect), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
    }

    protected override void Dispose(bool disposing) { if (disposing) hide.Dispose(); base.Dispose(disposing); }
}

/// Üst çubuğun zemini: alt çizgi ve sayfa yüklenirken akan renkli çizgi
class TopBarPanel : Panel
{
    bool loading;
    float phase;
    readonly Timer anim = new Timer { Interval = 30 };

    public TopBarPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = UI.Bar;
        anim.Tick += delegate { phase = (phase + 0.018f) % 1.4f; Invalidate(new Rectangle(0, Height - 3, Width, 3)); };
    }

    public bool Loading
    {
        get { return loading; }
        set
        {
            if (loading == value) return;
            loading = value;
            if (loading) { phase = 0; anim.Start(); } else anim.Stop();
            Invalidate(new Rectangle(0, Height - 3, Width, 3));
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        using (Pen p = new Pen(UI.Line)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
        if (!loading) return;
        float w = Width * 0.35f, x = (phase - 0.3f) * Width;
        RectangleF r = new RectangleF(x, Height - 2.5f, w, 2.5f);
        using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(x - 1, 0, w + 2, 1), Color.FromArgb(0, UI.A1), UI.A2, LinearGradientMode.Horizontal))
        {
            ColorBlend cb = new ColorBlend(4);
            cb.Colors = new[] { Color.FromArgb(0, UI.A1), UI.A1, UI.A2, Color.FromArgb(0, UI.A2) };
            cb.Positions = new[] { 0f, 0.35f, 0.75f, 1f };
            b.InterpolationColors = cb;
            g.FillRectangle(b, r);
        }
    }

    protected override void Dispose(bool disposing) { if (disposing) anim.Dispose(); base.Dispose(disposing); }
}
