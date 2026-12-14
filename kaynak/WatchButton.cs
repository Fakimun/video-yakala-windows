using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text.RegularExpressions;
using System.Windows.Forms;

/// Sağ üstteki "İzle" düğmesi — sade, tek satır:
///   bekliyor:     ● Video bekleniyor
///   hazır:        ▶ İzle  [1080p]  (3)
///   oynatılıyor:  ▮▮▮ Oynatılıyor  [720p]
/// Ayrıntılar (ses, altyazı, süre…) düğmenin ipucunda gösterilir.
class WatchButton : Control
{
    public enum Mode { Waiting, Ready, Playing }

    Mode mode = Mode.Waiting;
    string title = "Video bekleniyor", chip;
    int count;
    bool hover, down;
    float pulse;
    readonly Timer anim = new Timer { Interval = 70 };

    public WatchButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        SetStyle(ControlStyles.Selectable, false);
        Cursor = Cursors.Hand;
        anim.Tick += delegate
        {
            // yalnızca görünürken ve canlandırma gereken durumda çiz
            if (mode == Mode.Ready || !Visible) return;
            Form f = FindForm();
            if (f == null || f.WindowState == FormWindowState.Minimized || !f.Visible) return;
            pulse = (pulse + 0.06f) % 1f; Invalidate();
        };
        anim.Start();
    }

    /// chips: ilk eleman küçük etiket olarak gösterilir (kalite); badge: "3 video" gibi → sayı rozeti
    public void SetState(Mode m, string title, string sub, string[] chips, string badge)
    {
        mode = m; this.title = title;
        chip = null;
        if (chips != null && chips.Length > 0 && Regex.IsMatch(chips[0], @"^\d{3,4}p$")) chip = chips[0];
        count = 0;
        if (badge != null) { Match mm = Regex.Match(badge, @"\d+"); if (mm.Success) count = int.Parse(mm.Value); }
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void Dispose(bool disposing) { if (disposing) anim.Dispose(); base.Dispose(disposing); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent != null ? Parent.BackColor : UI.Bar);
        float s = Program.Scale;
        float h = Math.Min(Height - 4, 40 * s);
        RectangleF r = new RectangleF(1, (Height - h) / 2f, Width - 3, h);
        if (down) r.Inflate(-1.5f, -1.5f);

        // zemin
        using (GraphicsPath path = UI.Round(r, r.Height / 2))
        {
            if (mode == Mode.Waiting)
            {
                using (SolidBrush b = new SolidBrush(hover ? UI.PillHover : UI.Pill)) g.FillPath(b, path);
            }
            else
            {
                Color a = mode == Mode.Playing ? Color.FromArgb(28, 170, 128) : UI.A1;
                Color b2 = mode == Mode.Playing ? Color.FromArgb(46, 116, 214) : UI.A2;
                if (hover) { a = ControlPaint.Light(a, 0.12f); b2 = ControlPaint.Light(b2, 0.12f); }
                using (LinearGradientBrush lb = new LinearGradientBrush(r, a, b2, LinearGradientMode.Horizontal)) g.FillPath(lb, path);
            }
        }

        // içerik ölçüleri: [simge] [yazı] [etiket] — ortalı
        using (Font tf = new Font(mode == Mode.Waiting ? "Segoe UI" : "Segoe UI Semibold", mode == Mode.Waiting ? 9.5f : 11f))
        using (Font cf = new Font("Segoe UI Semibold", 8f))
        {
            const TextFormatFlags nf = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            float icon = 14 * s, gap = 8 * s;
            Size ts = TextRenderer.MeasureText(g, title, tf, Size.Empty, nf);
            Size cs = chip != null ? TextRenderer.MeasureText(g, chip, cf, Size.Empty, nf) : Size.Empty;
            float chipW = chip != null ? cs.Width + 10 * s : 0;
            float total = icon + gap + ts.Width + (chip != null ? gap + chipW : 0);
            float maxRight = r.Right - (count > 1 ? 30 * s : 14 * s);
            float x = Math.Max(r.X + 14 * s, r.X + (r.Width - total) / 2f - (count > 1 ? 8 * s : 0));
            if (x + total > maxRight) x = Math.Max(r.X + 12 * s, maxRight - total);
            float cy = r.Y + r.Height / 2f;

            // simge
            if (mode == Mode.Waiting)
            {
                float pr = 3.5f * s + 5 * s * pulse;
                using (SolidBrush pb = new SolidBrush(Color.FromArgb((int)(110 * (1 - pulse)), UI.A1)))
                    g.FillEllipse(pb, x + icon / 2 - pr, cy - pr, pr * 2, pr * 2);
                using (SolidBrush db = new SolidBrush(UI.A1)) g.FillEllipse(db, x + icon / 2 - 3.5f * s, cy - 3.5f * s, 7 * s, 7 * s);
            }
            else if (mode == Mode.Playing)
            {
                for (int i = 0; i < 3; i++)
                {
                    float bh = (5 + 8 * (float)Math.Abs(Math.Sin((pulse + i * 0.33) * Math.PI))) * s;
                    g.FillRectangle(Brushes.White, x + 1 * s + i * 4.5f * s, cy + 6.5f * s - bh, 3 * s, bh);
                }
            }
            else
            {
                PointF[] tri = { new PointF(x + 2 * s, cy - 6.5f * s), new PointF(x + 2 * s, cy + 6.5f * s), new PointF(x + 13 * s, cy) };
                g.FillPolygon(Brushes.White, tri);
            }

            // yazı
            float tx = x + icon + gap;
            Color tc = mode == Mode.Waiting ? UI.Dim : Color.White;
            TextRenderer.DrawText(g, title, tf, new Rectangle((int)tx, (int)(cy - ts.Height / 2f), (int)Math.Max(10, maxRight - tx), ts.Height + 2), tc,
                nf | TextFormatFlags.EndEllipsis);

            // kalite etiketi
            if (chip != null && tx + ts.Width + gap + chipW <= maxRight + 1)
            {
                RectangleF cr = new RectangleF(tx + ts.Width + gap, cy - (cs.Height + 4 * s) / 2f, chipW, cs.Height + 4 * s);
                using (GraphicsPath cp = UI.Round(cr, cr.Height / 2))
                using (SolidBrush cb = new SolidBrush(Color.FromArgb(60, 0, 0, 0))) g.FillPath(cb, cp);
                TextRenderer.DrawText(g, chip, cf, Rectangle.Round(cr), Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | nf);
            }

            // birden çok video: sayı rozeti
            if (count > 1 && mode != Mode.Waiting)
            {
                float bd = 20 * s;
                RectangleF br = new RectangleF(r.Right - bd - 7 * s, cy - bd / 2, bd, bd);
                using (SolidBrush bb = new SolidBrush(Color.FromArgb(235, 255, 255, 255))) g.FillEllipse(bb, br);
                using (Font bf = new Font("Segoe UI Semibold", 8f))
                    TextRenderer.DrawText(g, count > 9 ? "9+" : count.ToString(), bf, Rectangle.Round(br), Color.FromArgb(90, 50, 160),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | nf);
            }
        }
    }
}
