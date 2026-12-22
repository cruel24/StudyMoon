using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

/// <summary>Full-screen dimmed overlay for picking a question region (WPS / browser / PDF).</summary>
class SnipOverlay : Form
{
    public Rectangle Selection;
    public bool Picked;
    readonly Bitmap shot;
    Point start;
    bool dragging;

    public SnipOverlay(Bitmap screenShot, Rectangle virtualScreen)
    {
        shot = screenShot;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = virtualScreen;
        TopMost = true;
        ShowInTaskbar = false;
        KeyPreview = true;
        Cursor = Cursors.Cross;
        DoubleBuffered = true;
        BackColor = Color.Black;
        Text = "星月截图";
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape) { Picked = false; DialogResult = DialogResult.Cancel; Close(); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) { Picked = false; DialogResult = DialogResult.Cancel; Close(); return; }
        dragging = true;
        start = e.Location;
        Selection = new Rectangle(e.Location, Size.Empty);
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!dragging) return;
        int x = Math.Min(start.X, e.X), y = Math.Min(start.Y, e.Y);
        int w = Math.Abs(e.X - start.X), h = Math.Abs(e.Y - start.Y);
        Selection = new Rectangle(x, y, w, h);
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!dragging) return;
        dragging = false;
        if (Selection.Width < 8 || Selection.Height < 8)
        {
            Selection = Rectangle.Empty;
            Invalidate();
            return;
        }
        Picked = true;
        DialogResult = DialogResult.OK;
        Close();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.DrawImageUnscaled(shot, 0, 0);
        Rectangle all = new Rectangle(0, 0, Width, Height);
        using (SolidBrush dim = new SolidBrush(Color.FromArgb(120, 8, 10, 22)))
        {
            if (Selection.Width > 0 && Selection.Height > 0)
            {
                using (Region rg = new Region(all))
                {
                    rg.Exclude(Selection);
                    g.FillRegion(dim, rg);
                }
                using (Pen border = new Pen(Color.FromArgb(180, 161, 255), 2f))
                {
                    g.DrawRectangle(border, Selection.X, Selection.Y, Selection.Width, Selection.Height);
                }
                int k = 7;
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(180, 161, 255)))
                {
                    g.FillRectangle(hb, Selection.Left - k / 2, Selection.Top - k / 2, k, k);
                    g.FillRectangle(hb, Selection.Right - k / 2, Selection.Top - k / 2, k, k);
                    g.FillRectangle(hb, Selection.Left - k / 2, Selection.Bottom - k / 2, k, k);
                    g.FillRectangle(hb, Selection.Right - k / 2, Selection.Bottom - k / 2, k, k);
                }
                string label = Selection.Width + " × " + Selection.Height;
                using (Font f = new Font("Segoe UI", 9f))
                using (SolidBrush tb = new SolidBrush(Color.White))
                {
                    SizeF sz = g.MeasureString(label, f);
                    float lx = Math.Min(Width - sz.Width - 12, Selection.X);
                    float ly = Selection.Y - sz.Height - 6;
                    if (ly < 4) ly = Selection.Y + 6;
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(215, 16, 18, 28)))
                    {
                        g.FillRectangle(bg, lx - 5, ly - 2, sz.Width + 10, sz.Height + 4);
                    }
                    g.DrawString(label, f, tb, lx, ly);
                }
            }
            else
            {
                g.FillRectangle(dim, all);
                string hint = "拖动鼠标框选题目区域    ·    Esc 取消";
                using (Font f = new Font("Microsoft YaHei UI", 14f))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(245, 245, 255)))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                    g.DrawString(hint, f, tb, new RectangleF(0, 0, Width, Height), sf);
                }
            }
        }
    }
}

static class Snipper
{
    /// <summary>Shows the overlay on all screens; returns the cropped bitmap or null when cancelled.</summary>
    public static Bitmap Snip()
    {
        Rectangle vs = SystemInformation.VirtualScreen;
        using (Bitmap full = new Bitmap(vs.Width, vs.Height, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(full))
            {
                g.CopyFromScreen(vs.Left, vs.Top, 0, 0, vs.Size, CopyPixelOperation.SourceCopy);
            }
            using (SnipOverlay overlay = new SnipOverlay(full, vs))
            {
                Application.DoEvents();
                DialogResult dr = overlay.ShowDialog();
                if (dr != DialogResult.OK || !overlay.Picked) return null;
                Rectangle r = overlay.Selection;
                r.Intersect(new Rectangle(0, 0, full.Width, full.Height));
                if (r.Width < 4 || r.Height < 4) return null;
                return full.Clone(r, PixelFormat.Format32bppArgb);
            }
        }
    }
}