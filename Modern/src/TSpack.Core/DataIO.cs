using System.Globalization;
using System.Text;

namespace TSpack.Core;

/// <summary>CSV import and export, plus the legacy random instance generator.</summary>
public static class DataIO
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // ---------------- reading ----------------

    /// <summary>
    /// Reads rectangles from CSV. The delimiter may be ';', tab or ',', and decimals may use a comma or a dot
    /// (a comma only when the delimiter is not ',').
    /// With a header, the columns are matched by name: id, length (or len, l, dlzka), width (or wid, w, sirka),
    /// and an optional quantity (qty, count, ks, pocet).
    /// Without a header, the layout is "length,width", "id,length,width" or "id,length,width,qty".
    /// </summary>
    public static List<(int Id, double Length, double Width)> ReadRectangles(string path)
        => ParseRectangles(File.ReadAllLines(path));

    public static List<Piece> ReadPieces(string path) => ReadRectangles(path).Select(r => new Piece(r.Id, r.Length, r.Width)).ToList();
    public static List<Stock> ReadStocks(string path) => ReadRectangles(path).Select(r => new Stock(r.Id, r.Length, r.Width)).ToList();

    public static List<(int Id, double Length, double Width)> ParseRectangles(IEnumerable<string> lines)
    {
        var rows = lines.Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')).ToList();
        var result = new List<(int, double, double)>();
        if (rows.Count == 0) return result;

        char delim = rows[0].Contains(';') ? ';' : rows[0].Contains('\t') ? '\t' : ',';
        string[] Split(string l) => l.Split(delim).Select(c => c.Trim().Trim('"')).ToArray();

        int iId = -1, iLen = -1, iWid = -1, iQty = -1;
        var first = Split(rows[0]);
        bool header = first.Any(c => c.Length > 0 && !TryNum(c, delim, out _));
        if (header)
        {
            for (int c = 0; c < first.Length; c++)
            {
                string h = first[c].ToLowerInvariant();
                if (h is "id" or "no" or "nr" or "cislo") iId = c;
                else if (h is "length" or "len" or "l" or "dlzka" or "y" or "height" or "h") iLen = c;
                else if (h is "width" or "wid" or "w" or "sirka" or "x") iWid = c;
                else if (h is "qty" or "quantity" or "count" or "ks" or "pocet" or "pcs") iQty = c;
            }
            if (iLen < 0 || iWid < 0)
                throw new FormatException("The CSV header must contain 'length' and 'width' columns.");
            rows.RemoveAt(0);
        }
        else
        {
            switch (first.Length)
            {
                case 2: iLen = 0; iWid = 1; break;
                case 3: iId = 0; iLen = 1; iWid = 2; break;
                default: iId = 0; iLen = 1; iWid = 2; iQty = 3; break;
            }
        }

        int nextId = 1;
        int lineNo = header ? 1 : 0;
        foreach (var row in rows)
        {
            lineNo++;
            var cells = Split(row);
            double Get(int c, string name) =>
                c < cells.Length && TryNum(cells[c], delim, out var v)
                    ? v
                    : throw new FormatException($"Line {lineNo}: invalid {name} '{(c < cells.Length ? cells[c] : "")}'.");

            double len = Get(iLen, "length");
            double wid = Get(iWid, "width");
            int id = iId >= 0 ? (int)Get(iId, "id") : nextId;
            int qty = iQty >= 0 && iQty < cells.Length && cells[iQty].Length > 0 ? (int)Get(iQty, "quantity") : 1;
            for (int q = 0; q < qty; q++) result.Add((id, len, wid));
            nextId = Math.Max(nextId, id) + 1;
        }
        return result;
    }

    private static bool TryNum(string s, char delim, out double v)
    {
        if (delim != ',') s = s.Replace(',', '.');
        return double.TryParse(s, NumberStyles.Float, Inv, out v);
    }

    // ---------------- writing ----------------

    public static void WriteRectangles(string path, IEnumerable<(int Id, double Length, double Width)> rows)
    {
        var sb = new StringBuilder("id;length;width\n");
        foreach (var r in rows) sb.Append(Inv, $"{r.Id};{r.Length};{r.Width}\n");
        File.WriteAllText(path, sb.ToString());
    }

    /// <summary>Writes the cutting plan: one row per piece, followed by the leftovers going back to stock.</summary>
    public static void WritePlan(string path, CutPlan plan)
    {
        var sb = new StringBuilder();
        sb.Append("type;sheet;stockId;stockLength;stockWidth;pieceId;length;width;x;y\n");
        foreach (var s in plan.Sheets)
        {
            foreach (var p in s.Pieces)
                sb.Append(Inv, $"piece;{s.Sequence};{s.Stock.Id};{s.Stock.Length};{s.Stock.Width};{p.Piece.Id};{p.Piece.Length};{p.Piece.Width};{p.X};{p.Y}\n");
            if (s.Leftover is { } l)
                sb.Append(Inv, $"leftover;{s.Sequence};{s.Stock.Id};{s.Stock.Length};{s.Stock.Width};;{l.Length};{l.Width};0;{l.Y}\n");
        }
        sb.Append(Inv, $"# sheets={plan.Sheets.Count};total={plan.TotalArea};used={plan.UsedArea};returned={plan.ReturnedArea};waste={plan.Waste};wastePct={plan.WastePercent:F4}\n");
        File.WriteAllText(path, sb.ToString());
    }

    // ---------------- random instance (legacy "Rataj" button) ----------------

    public sealed record RandomSpec(
        int PieceCount = 300, int PieceLength = 20, int PieceLengthRnd = 40, int PieceWidth = 5, int PieceWidthRnd = 30,
        int StockCount = 20, int StockLength = 350, int StockLengthRnd = 0, int StockWidth = 60, int StockWidthRnd = 0);

    /// <summary>
    /// Generates a random instance the same way the legacy form did: stock first, then pieces, with the pieces
    /// sorted by length, then width, both descending, and renumbered 1..n.
    /// </summary>
    public static (List<Piece> Pieces, List<Stock> Stocks) Generate(RandomSpec spec, int? seed = null)
    {
        var rr = seed is { } s ? new Random(s) : new Random();
        var stocks = new List<Stock>();
        for (int a = 0; a < spec.StockCount; a++)
        {
            double len = spec.StockLength + rr.Next(spec.StockLengthRnd);
            double wid = spec.StockWidth + rr.Next(spec.StockWidthRnd);
            stocks.Add(new Stock(a + 1, len, wid));
        }

        var raw = new List<(double L, double W)>();
        for (int a = 0; a < spec.PieceCount; a++)
        {
            double len = spec.PieceLength + rr.Next(spec.PieceLengthRnd);
            double wid = spec.PieceWidth + rr.Next(spec.PieceWidthRnd);
            raw.Add((len, wid));
        }

        var pieces = raw.OrderByDescending(r => r.L).ThenByDescending(r => r.W)
            .Select((r, i) => new Piece(i + 1, r.L, r.W)).ToList();
        return (pieces, stocks);
    }
}
