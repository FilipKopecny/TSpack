using System.ComponentModel;
using System.Drawing.Drawing2D;
using TSpack.Core;

namespace TSpack.App;

/// <summary>
/// Draws a cutting plan: the sheets side by side, each with its length running down the screen,
/// as in the legacy visualisation.
///   red    : waste;
///   orange : pieces, each with its id;
///   green  : the leftover strip that goes back to stock;
///   dashed : the full-width guillotine cuts between strips.
/// Ctrl + mouse wheel zooms.
/// </summary>
internal sealed class PlanCanvas : ScrollableControl
{
    private const int Gap = 14, Margin0 = 12, Header = 18;

    private CutPlan? _plan;
    private float _scale = 1f;
    private string? _message;
    private readonly ToolTip _tip = new() { InitialDelay = 150, ReshowDelay = 50 };
    private string? _tipText;

    private static readonly Color Back = Color.FromArgb(28, 30, 34);
    private static readonly Color WasteFill = Color.FromArgb(150, 52, 52);
    private static readonly Color PieceFill = Color.FromArgb(240, 160, 50);
    private static readonly Color PieceEdge = Color.FromArgb(120, 70, 10);
    private static readonly Color LeftFill = Color.FromArgb(70, 150, 90);
    private static readonly Color CutLine = Color.FromArgb(230, 230, 210);
    private static readonly Color TrimFill = Color.FromArgb(60, 255, 255, 255);

    public event EventHandler? ScaleChanged;

    public PlanCanvas()
    {
        DoubleBuffered = true;
        AutoScroll = true;
        BackColor = Back;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public CutPlan? Plan
    {
        get => _plan;
        set { _plan = value; _message = null; UpdateExtent(); Invalidate(); }
    }

    /// <summary>Pixels per unit of length.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float Zoom
    {
        get => _scale;
        set
        {
            float v = Math.Clamp(value, 0.02f, 40f);
            if (Math.Abs(v - _scale) < 1e-6) return;
            _scale = v;
            UpdateExtent();
            Invalidate();
            ScaleChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void ShowMessage(string? text)
    {
        _plan = null;
        _message = text;
        UpdateExtent();
        Invalidate();
    }

    /// <summary>Picks a zoom that makes the longest sheet fit the visible height.</summary>
    public void FitHeight()
    {
        if (_plan is null || _plan.Sheets.Count == 0) return;
        double maxLen = _plan.Sheets.Max(s => s.Stock.Length);
        float avail = ClientSize.Height - Margin0 * 2 - Header - SystemInformation.HorizontalScrollBarHeight;
        Zoom = (float)Math.Max(0.02, avail / maxLen);
    }

    private IEnumerable<(SheetPlan sheet, RectangleF rect)> SheetLayout()
    {
        if (_plan is null) yield break;
        float x = Margin0;
        foreach (var s in _plan.Sheets)
        {
            var r = new RectangleF(x, Margin0 + Header, (float)(s.Stock.Width * _scale), (float)(s.Stock.Length * _scale));
            yield return (s, r);
            x += r.Width + Gap;
        }
    }

    private void UpdateExtent()
    {
        if (_plan is null || _plan.Sheets.Count == 0)
        {
            AutoScrollMinSize = Size.Empty;
            return;
        }
        var last = SheetLayout().Last().rect;
        float h = SheetLayout().Max(l => l.rect.Bottom);
        AutoScrollMinSize = new Size((int)Math.Ceiling(last.Right + Margin0), (int)Math.Ceiling(h + Margin0));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Back);

        if (_plan is null)
        {
            if (_message is not null)
            {
                using var f = new Font(Font.FontFamily, 16f, FontStyle.Bold);
                TextRenderer.DrawText(g, _message, f, new Point(20, 20), Color.FromArgb(255, 110, 110));
            }
            return;
        }

        g.TranslateTransform(AutoScrollPosition.X, AutoScrollPosition.Y);
        var clip = e.ClipRectangle;
        clip.Offset(-AutoScrollPosition.X, -AutoScrollPosition.Y);

        var o = _plan.Settings;
        using var wasteBrush = new SolidBrush(WasteFill);
        using var pieceBrush = new SolidBrush(PieceFill);
        using var piecePen = new Pen(PieceEdge, 1f);
        using var leftBrush = new SolidBrush(LeftFill);
        using var trimBrush = new SolidBrush(TrimFill);
        using var cutPen = new Pen(CutLine, 1f) { DashStyle = DashStyle.Dash };
        using var smallFont = new Font(Font.FontFamily, Math.Clamp(7f * _scale / 1.2f, 6f, 10f));
        using var headFont = new Font(Font.FontFamily, 8.5f);

        bool drawIds = _scale >= 0.35f;

        foreach (var (sheet, r) in SheetLayout())
        {
            if (r.Right < clip.Left - Gap || r.Left > clip.Right + Gap) continue;

            TextRenderer.DrawText(g, $"{sheet.Sequence}", headFont, new Point((int)r.X, (int)r.Y - Header + 2), Color.FromArgb(120, 170, 255));
            string sid = $"#{sheet.Stock.Id}";
            var sz = TextRenderer.MeasureText(sid, headFont);
            if (sz.Width + 14 < r.Width)
                TextRenderer.DrawText(g, sid, headFont, new Point((int)(r.Right - sz.Width), (int)r.Y - Header + 2), Color.FromArgb(90, 190, 180));

            g.FillRectangle(wasteBrush, r);

            // The trim margins, shaded.
            float tl = (float)(o.TrimLeft * _scale), tr = (float)(o.TrimRight * _scale);
            float tt = (float)(o.TrimTop * _scale), tb = (float)(o.TrimBottom * _scale);
            if (tl > 0) g.FillRectangle(trimBrush, r.X, r.Y, tl, r.Height);
            if (tr > 0) g.FillRectangle(trimBrush, r.Right - tr, r.Y, tr, r.Height);
            if (tt > 0) g.FillRectangle(trimBrush, r.X + tl, r.Y, r.Width - tl - tr, tt);

            if (sheet.Leftover is { } lo)
                g.FillRectangle(leftBrush, r.X, r.Y + (float)(lo.Y * _scale), r.Width, (float)(lo.Length * _scale));
            else if (tb > 0)
                g.FillRectangle(trimBrush, r.X + tl, r.Bottom - tb, r.Width - tl - tr, tb);

            foreach (var p in sheet.Pieces)
            {
                var pr = new RectangleF(r.X + (float)(p.X * _scale), r.Y + (float)(p.Y * _scale),
                    (float)(p.Piece.Width * _scale), (float)(p.Piece.Length * _scale));
                g.FillRectangle(pieceBrush, pr);
                if (pr.Width > 3 && pr.Height > 3)
                    g.DrawRectangle(piecePen, pr.X, pr.Y, pr.Width - 1, pr.Height - 1);
                if (drawIds && pr.Width > 10 && pr.Height > 9)
                    TextRenderer.DrawText(g, p.Piece.Id.ToString(), smallFont,
                        new Rectangle((int)pr.X + 1, (int)pr.Y, (int)pr.Width - 1, (int)pr.Height),
                        Color.FromArgb(40, 25, 5), TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            }

            foreach (double y in sheet.StripCuts)
            {
                float yy = r.Y + (float)(y * _scale);
                g.DrawLine(cutPen, r.X, yy, r.Right, yy);
            }
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if ((ModifierKeys & Keys.Control) != 0)
        {
            Zoom *= e.Delta > 0 ? 1.15f : 1 / 1.15f;
            return;
        }
        base.OnMouseWheel(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        string? text = HitTest(new PointF(e.X - AutoScrollPosition.X, e.Y - AutoScrollPosition.Y));
        if (text == _tipText) return;
        _tipText = text;
        if (text is null) _tip.Hide(this);
        else _tip.Show(text, this, e.X + 16, e.Y + 16, 8000);
    }

    private string? HitTest(PointF pt)
    {
        foreach (var (sheet, r) in SheetLayout())
        {
            if (!r.Contains(pt)) continue;
            double ux = (pt.X - r.X) / _scale, uy = (pt.Y - r.Y) / _scale;
            var hit = sheet.Pieces.FirstOrDefault(p => ux >= p.X && ux <= p.X + p.Piece.Width && uy >= p.Y && uy <= p.Y + p.Piece.Length);
            string head = $"Sheet {sheet.Sequence} (stock #{sheet.Stock.Id}, {sheet.Stock.Length:0.##} x {sheet.Stock.Width:0.##})";
            if (hit is not null)
                return $"{head}\nPiece #{hit.Piece.Id}: {hit.Piece.Length:0.##} x {hit.Piece.Width:0.##}\nat x = {hit.X:0.##}, y = {hit.Y:0.##}";
            if (sheet.Leftover is { } lo && uy >= lo.Y)
                return $"{head}\nLeftover to stock: {lo.Length:0.##} x {lo.Width:0.##}";
            return $"{head}\n{sheet.Pieces.Count} pieces, used {100 * sheet.UsedArea / sheet.Area:0.#} %";
        }
        return null;
    }

    /// <summary>Renders the whole plan to a bitmap, for export.</summary>
    public Bitmap RenderToBitmap()
    {
        var size = AutoScrollMinSize;
        var bmp = new Bitmap(Math.Max(1, size.Width), Math.Max(1, size.Height));
        var savedPos = AutoScrollPosition;
        using (var g = Graphics.FromImage(bmp))
        {
            AutoScrollPosition = Point.Empty;
            OnPaint(new PaintEventArgs(g, new Rectangle(Point.Empty, bmp.Size)));
        }
        AutoScrollPosition = new Point(-savedPos.X, -savedPos.Y);
        return bmp;
    }
}
