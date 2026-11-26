namespace TSpack.Core;

/// <summary>
/// The legacy "TILE" algorithm (CutOptimizer.optimize, que == 3): a hybrid level heuristic with guillotine cuts.
///
/// One run (HNextFit):
///   pieces are sorted by width, then length, both descending. Each piece goes onto the current level ("shelf")
///   of the current sheet if it fits there. Otherwise the sheets are scanned from the smallest, and the piece goes
///   on the first one with room, either on the current level or on a new level below it. Right after a piece is
///   placed, the rest of the level is filled with later pieces whose length h satisfies L/kk &lt; h &lt;= L,
///   where L is the length of the piece just placed.
///   Within a level, longer pieces are kept to the left.
///
/// The optimizer repeats the run for <see cref="OptimizerSettings.Iterations"/> values of the tolerance kk,
/// from 1.0001 up to about 9. It keeps the plan that uses the fewest sheets, and among those the one with the least waste.
///
/// Sheets of different sizes are supported, each sheet is used at most once, and they are tried in order of
/// length ascending, then width descending.
/// </summary>
public sealed class TileOptimizer
{
    private sealed class Bin
    {
        public double Width, Height, WLeft, HLeft, CurrX, CurrH;
        public int NItem;
        public int[] LevItNo = [];
    }

    private readonly OptimizerSettings _o;
    private readonly double _cut;
    private Bin[] _bins = [];
    private int _ub;

    private TileOptimizer(OptimizerSettings o)
    {
        _o = o;
        _cut = o.CutWidth;
    }

    public static CutPlan Optimize(IReadOnlyList<Piece> pieces, IReadOnlyList<Stock> stocks, OptimizerSettings settings,
        IProgress<double>? progress = null, CancellationToken ct = default)
        => new TileOptimizer(settings).Run(pieces, stocks, progress, ct);

    private CutPlan Run(IReadOnlyList<Piece> pieces, IReadOnlyList<Stock> stocks, IProgress<double>? progress, CancellationToken ct)
    {
        int n = pieces.Count;
        if (n == 0) return new CutPlan { Sheets = [], Settings = _o };
        if (stocks.Count == 0) throw new OptimizationException("No stock sheets were given.");

        // Legacy: dtR.Select("", "Length ASC, width DESC"). LINQ's sort is stable, like DataView's.
        var sortedStocks = stocks.OrderBy(s => s.Length).ThenByDescending(s => s.Width).ToArray();

        var w = new double[2][] { new double[n], new double[n] };
        for (int i = 0; i < n; i++)
        {
            w[0][i] = pieces[i].Width + _cut;
            w[1][i] = pieces[i].Length + _cut;
        }

        int strength = Math.Max(1, _o.Iterations);
        double[] ff = BuildToleranceTable(strength);

        int minUb = n;
        double minWaste = double.MaxValue;
        int[]? bestB = null;
        double[][]? bestX = null;
        double[]? bestHLeft = null;

        var b = new int[n];
        var x = new double[2][] { new double[n], new double[n] };

        for (int outer = 0; outer < strength; outer++)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report((double)outer / strength);

            InitBins(sortedStocks, n);
            int ub = HNextFit(n, w, x, b, ff[outer]);
            if (ub <= 0) continue;

            double waste = CalcWaste(b, w, ub, n);
            bool better = _o.Objective == Objective.LeastWaste && !_o.LegacyCompatible
                ? waste < minWaste || (waste == minWaste && ub < minUb)
                : ub < minUb || (ub == minUb && waste < minWaste);
            if (better)
            {
                minUb = ub;
                minWaste = waste;
                bestB = (int[])b.Clone();
                bestX = [(double[])x[0].Clone(), (double[])x[1].Clone()];
                bestHLeft = _bins.Select(bin => bin.HLeft).ToArray();
            }
        }

        progress?.Report(1);

        if (bestB is null || bestX is null || bestHLeft is null)
            throw new OptimizationException(DescribeShortage(pieces, sortedStocks));

        var sheets = new List<SheetPlan>();
        var usedBins = bestB.Distinct()
            .OrderBy(bi => sortedStocks[bi].Id)   // legacy output order: rawNo ASC
            .ToList();
        int seq = 1;
        foreach (int bi in usedBins)
        {
            var placed = Enumerable.Range(0, n)
                .Where(i => bestB[i] == bi)
                .Select(i => (pieces[i], bestX[0][i], bestX[1][i]));
            sheets.Add(SheetGeometry.Build(seq++, sortedStocks[bi], placed, bestHLeft[bi], _o));
        }

        return new CutPlan { Sheets = sheets, Settings = _o };
    }

    /// <summary>
    /// The tolerance values kk. This reproduces the legacy loop <c>ff[idx++] = f(idx)</c>, where idx is already
    /// incremented when f is evaluated.
    /// </summary>
    internal static double[] BuildToleranceTable(int strength)
    {
        var ff = new double[strength];
        ff[0] = 1.0001;
        for (int k = 1; k < strength; k++)
        {
            int idx = k + 1;
            ff[k] = 1.0001 + (8.0 * (double)idx / (double)strength) * ((double)idx / (double)strength);
        }
        return ff;
    }

    private static string DescribeShortage(IReadOnlyList<Piece> pieces, Stock[] stocks)
    {
        var tooBig = pieces.Where(p => !stocks.Any(s => p.Length <= s.Length && p.Width <= s.Width)).ToList();
        return tooBig.Count > 0
            ? $"Not enough material. {tooBig.Count} piece(s) do not fit on any sheet, e.g. #{tooBig[0].Id} ({tooBig[0].Length} x {tooBig[0].Width})."
            : "Not enough material. The pieces do not fit on the available sheets.";
    }

    private void InitBins(Stock[] sortedStocks, int n)
    {
        // The legacy code allocated n bins and crashed when there were more sheets than pieces.
        // Here we allocate one bin per sheet.
        _bins = new Bin[sortedStocks.Length];
        for (int a = 0; a < _bins.Length; a++)
        {
            var s = sortedStocks[a];
            var bin = new Bin
            {
                Height = SheetGeometry.WorkLength(s, _o),
                Width = SheetGeometry.WorkWidth(s, _o),
                LevItNo = new int[n + 1],
            };
            bin.HLeft = bin.Height;
            bin.WLeft = bin.Width;
            Array.Fill(bin.LevItNo, -1);
            _bins[a] = bin;
        }
    }

    // Legacy CalcWaste / CalcUsed. The arithmetic is kept exactly the same so that tie-breaks match.
    private double CalcWaste(int[] b, double[][] w, int ub, int n)
    {
        IEnumerable<int> binsToCount = _o.LegacyCompatible
            ? Enumerable.Range(0, ub)          // legacy quirk: assumes bins 0..ub-1 are the used ones
            : b.Take(n).Distinct();            // the bins actually used

        double waste = 0;
        foreach (int a in binsToCount)
        {
            var bin = _bins[a];
            double total = (bin.Width - _cut + _o.TrimLeft + _o.TrimRight) * (bin.Height - _cut + _o.TrimBottom + _o.TrimTop);
            double reuse = bin.HLeft + _o.TrimBottom - _cut < _o.MinLeftoverLength
                ? 0
                : (bin.Width - _cut + _o.TrimLeft + _o.TrimRight) * (bin.HLeft + _o.TrimBottom - _cut);

            double used = 0;
            for (int aa = 0; aa < n; aa++)
                if (b[aa] == a)
                    used += (w[0][aa] - _cut) * (w[1][aa] - _cut);

            waste += total - reuse - used;
        }
        return waste;
    }

    private int HNextFit(int n, double[][] w, double[][] x, int[] b, double kk)
    {
        _ub = 0;
        var pw = new double[2][] { new double[n], new double[n] };
        var px = new double[2][] { new double[n], new double[n] };
        var pb = new int[n];
        Array.Fill(pb, -1);

        // Legacy sortDT: "wx DESC, wy DESC", which is width, then length.
        int[] ord = Enumerable.Range(0, n)
            .OrderByDescending(k => w[0][k])
            .ThenByDescending(k => w[1][k])
            .ToArray();

        for (int i = 0; i < n; i++)
            for (int j = 0; j < 2; j++)
                pw[j][i] = w[j][ord[i]];

        var packedAsFiller = new bool[n];   // legacy Hashtable "ooo"
        int idBin = 0;

        for (int i = 0; i < n; i++)
        {
            if (packedAsFiller[i]) continue;

            if (FitSameLevel(i, idBin, pw))
            {
                Pack(i, idBin, pb, pw, px, curLevel: true);
                FillLevel(i, idBin, n, pw, px, pb, packedAsFiller, kk);
                continue;
            }

            bool placed = false;
            for (idBin = 0; idBin < _bins.Length; idBin++)
            {
                if (FitSameLevel(i, idBin, pw))
                {
                    Pack(i, idBin, pb, pw, px, curLevel: true);
                    FillLevel(i, idBin, n, pw, px, pb, packedAsFiller, kk);
                    placed = true;
                    break;
                }

                if (FitNextLevel(i, idBin, pw))
                {
                    Pack(i, idBin, pb, pw, px, curLevel: false);
                    FillLevel(i, idBin, n, pw, px, pb, packedAsFiller, kk);
                    placed = true;
                    break;
                }
            }

            if (!placed) return -1;
        }

        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < 2; j++) x[j][ord[i]] = px[j][i];
            b[ord[i]] = pb[i];
        }

        return _ub;
    }

    private void FillLevel(int i, int idBin, int n, double[][] pw, double[][] px, int[] pb, bool[] packedAsFiller, double kk)
    {
        int ii = i + 1;
        while (TryFind(ref ii, pw, idBin, n, i, kk))
        {
            if (!packedAsFiller[ii])
            {
                Pack(ii, idBin, pb, pw, px, curLevel: true);
                packedAsFiller[ii] = true;
            }
            ii++;
        }
    }

    private bool FitSameLevel(int iItem, int iBin, double[][] items)
    {
        var bin = _bins[iBin];
        return bin.WLeft >= items[0][iItem] && bin.Height - bin.CurrH >= items[1][iItem];
    }

    private bool FitNextLevel(int iItem, int iBin, double[][] items)
    {
        var bin = _bins[iBin];
        return bin.Width >= items[0][iItem] && bin.HLeft >= items[1][iItem];
    }

    private bool TryFind(ref int ii, double[][] pw, int idBin, int n, int i, double kk)
    {
        var bin = _bins[idBin];
        if (bin.WLeft <= 0)
        {
            ii = n;
            return false;
        }
        while (ii < n)
        {
            if (pw[0][ii] <= bin.Width - bin.CurrX && pw[1][ii] <= pw[1][i] && pw[1][ii] > pw[1][i] / kk)
                return true;
            ii++;
        }
        return false;
    }

    private void Pack(int iItem, int iBin, int[] pb, double[][] items, double[][] coords, bool curLevel)
    {
        var bin = _bins[iBin];
        var lev = bin.LevItNo;

        if (curLevel && bin.NItem > 0)
        {
            // Stay on the current level, keeping longer pieces to the left.
            double curTempX = 0;
            int i = bin.NItem;
            while (lev[i] == -1 && i > 0) i--;
            int aa = i;

            bool inside = false;
            while (i >= 0 && items[1][lev[i]] < items[1][iItem])
            {
                curTempX += items[0][lev[i]];
                i--;
                inside = true;
            }

            if (inside)
            {
                i++;
                coords[0][iItem] = bin.CurrX - curTempX;
                for (int a = aa; a >= i; a--)
                {
                    double coo = coords[0][lev[a]];
                    lev[a + 1] = lev[a];
                    coords[0][lev[a + 1]] = coo + items[0][iItem];
                }
            }
            else
            {
                i++;
                coords[0][iItem] = bin.CurrX;
            }

            lev[i] = iItem;
            bin.CurrX += items[0][iItem];
            coords[1][iItem] = bin.CurrH;
            bin.WLeft -= items[0][iItem];
            double hlTemp = bin.Height - (bin.CurrH + items[1][iItem]);
            if (bin.HLeft > hlTemp) bin.HLeft = hlTemp;
        }
        else
        {
            // Start a new level.
            lev[0] = iItem;
            for (int a = 1; a < bin.NItem + 1; a++) lev[a] = -1;
            coords[0][iItem] = 0;
            bin.CurrH = bin.Height - bin.HLeft;
            bin.HLeft -= items[1][iItem];
            coords[1][iItem] = bin.CurrH;
            bin.CurrX = items[0][iItem];
            bin.WLeft = bin.Width - bin.CurrX;
        }

        pb[iItem] = iBin;
        if (bin.NItem++ == 0) _ub++;
    }
}
