namespace TSpack.Core;

/// <summary>
/// The legacy "TRACE" algorithm (CutOptimizer.PackBrutal / PackBin, que == 1): a backtracking search that fills
/// one band at a time with full-width strips.
///
/// A strip is opened by a "lead" piece at X = 0, and its length is that piece's length. The rest of the strip's width
/// is filled greedily with later pieces that are no longer than the lead (PackRight). Leads are chosen depth-first so
/// that the band is used up exactly (leftover 0). When the backtrack budget runs out, a second pass aims for the
/// smallest leftover found in the first pass. If the forbidden leftover range is enabled and that leftover falls
/// inside it, the target is raised to the top of the range.
///
/// Sheets:
///   by default each band is taken from the stock list, smallest length first, and each stock entry is used once.
///   This is the variable-size extension the legacy code left as a TODO.
///   In <see cref="OptimizerSettings.LegacyCompatible"/> mode, it behaves as in 2008: an unlimited supply of the
///   first (shortest) stock size.
/// </summary>
public sealed class TraceOptimizer
{
    private const double NoValue = 10000000000.0;   // legacy sentinel 1e10

    private readonly OptimizerSettings _o;
    private readonly bool _compat;
    private readonly double _od, _do;
    private readonly IProgress<double>? _progress;
    private readonly CancellationToken _ct;

    // pieces in working space
    private int _n;
    private double[] _h = [], _w = [], _x = [], _y = [];
    private int[] _bin = [];

    // current band in working space
    private double _length, _width;

    // search state, same names as the legacy fields
    private bool _found;
    private int _iter, _iterMax;
    private double _lowest, _tempLowest;

    // fallback snapshots (non-legacy mode)
    private bool _snapshotting;
    private double _bestAnyLen, _bestValidLen;
    private List<(int i, double x, double y)>? _bestAny, _bestValid;

    private int _packedCount;
    private long _lastReport;

    private TraceOptimizer(OptimizerSettings o, IProgress<double>? progress, CancellationToken ct)
    {
        _o = o;
        _compat = o.LegacyCompatible;
        _od = Math.Round(o.ForbiddenLeftoverFrom, 6);
        _do = Math.Round(o.ForbiddenLeftoverTo, 6);
        _iterMax = Math.Max(1, o.Iterations);
        _progress = progress;
        _ct = ct;
    }

    public static CutPlan Optimize(IReadOnlyList<Piece> pieces, IReadOnlyList<Stock> stocks, OptimizerSettings settings,
        IProgress<double>? progress = null, CancellationToken ct = default)
        => new TraceOptimizer(settings, progress, ct).Run(pieces, stocks);

    private CutPlan Run(IReadOnlyList<Piece> input, IReadOnlyList<Stock> stocks)
    {
        if (input.Count == 0) return new CutPlan { Sheets = [], Settings = _o };
        if (stocks.Count == 0) throw new OptimizationException("No stock sheets were given.");

        var sortedStocks = stocks.OrderBy(s => s.Length).ThenByDescending(s => s.Width).ToArray();

        // The search only works well with pieces sorted by length, descending. The legacy random generator
        // always produced them in that order. Legacy mode keeps the caller's order.
        var pieces = _compat
            ? input.ToArray()
            : input.OrderByDescending(p => p.Length).ThenByDescending(p => p.Width).ToArray();

        _n = pieces.Length;
        _h = pieces.Select(p => p.Length + _o.CutWidth).ToArray();
        _w = pieces.Select(p => p.Width + _o.CutWidth).ToArray();
        _x = new double[_n];
        _y = new double[_n];
        _bin = Enumerable.Repeat(-1, _n).ToArray();

        var bandStocks = new List<Stock>();
        if (_compat) RunLegacyLoop(sortedStocks[0], bandStocks);
        else RunVariableLoop(sortedStocks, bandStocks);

        _progress?.Report(1);

        if (_bin.Any(b => b == -1))
        {
            int missing = Array.IndexOf(_bin, -1);
            int count = _bin.Count(b => b == -1);
            throw new OptimizationException(
                $"Not enough material. {count} piece(s) could not be placed, e.g. #{pieces[missing].Id} ({pieces[missing].Length} x {pieces[missing].Width}).");
        }

        // Build sheets, numbering the non-empty bands consecutively.
        var sheets = new List<SheetPlan>();
        int seq = 1;
        for (int bi = 1; bi <= bandStocks.Count; bi++)
        {
            var idx = Enumerable.Range(0, _n).Where(i => _bin[i] == bi).ToList();
            if (idx.Count == 0) continue;
            var stock = bandStocks[bi - 1];
            double workLen = SheetGeometry.WorkLength(stock, _o);
            double hleft = workLen - idx.Max(i => _y[i] + _h[i]);
            sheets.Add(SheetGeometry.Build(seq++, stock, idx.Select(i => (pieces[i], _x[i], _y[i])), hleft, _o));
        }

        return new CutPlan { Sheets = sheets, Settings = _o };
    }

    /// <summary>A faithful port of the legacy PackBrutal loop, quirks included.</summary>
    private void RunLegacyLoop(Stock stock, List<Stock> bandStocks)
    {
        _length = SheetGeometry.WorkLength(stock, _o);
        _width = SheetGeometry.WorkWidth(stock, _o);
        _lowest = 0;
        _tempLowest = 100000000000.0;   // legacy: initialised to 1e11 but compared with 1e10

        for (int bi = 1; bi <= 2 * _n; bi++)
        {
            bandStocks.Add(stock);
            _found = false;
            _iter = 0;
            if (!PackBin(bi, _length, 0))
            {
                Unpack(bi);
                if (_tempLowest == NoValue) break;
                _lowest = _tempLowest;
                if (_o.ForbiddenLeftoverEnabled && _lowest < _do && _lowest > _od)
                    _lowest = _tempLowest = _do;

                _iter = 0;
                PackBin(bi, _length, 0);
                if (_tempLowest < _lowest) _lowest = _tempLowest;
                _tempLowest = NoValue;
            }
            if (_tempLowest < _lowest) _lowest = _tempLowest;
        }
    }

    /// <summary>
    /// The same search, with per-band state reset properly and the bands taken from the real stock list.
    /// </summary>
    private void RunVariableLoop(Stock[] sortedStocks, List<Stock> bandStocks)
    {
        var remaining = sortedStocks.ToList();
        int bi = 0;

        while (_bin.Any(b => b == -1) && remaining.Count > 0)
        {
            _ct.ThrowIfCancellationRequested();

            // Use the first remaining stock (shortest, then widest) that can take at least one remaining piece.
            int si = remaining.FindIndex(s => Enumerable.Range(0, _n).Any(i => _bin[i] == -1
                && _h[i] <= SheetGeometry.WorkLength(s, _o) && _w[i] <= SheetGeometry.WorkWidth(s, _o)));
            if (si < 0) break;
            var stock = remaining[si];
            remaining.RemoveAt(si);

            bi++;
            bandStocks.Add(stock);
            _length = SheetGeometry.WorkLength(stock, _o);
            _width = SheetGeometry.WorkWidth(stock, _o);

            _found = false;
            _iter = 0;
            _lowest = 0;
            _tempLowest = NoValue;
            _bestAny = _bestValid = null;
            _bestAnyLen = _bestValidLen = double.MaxValue;
            _snapshotting = true;

            if (PackBin(bi, _length, 0)) continue;

            Unpack(bi);
            _snapshotting = false;
            if (_tempLowest == NoValue) break;   // nothing fits (cannot happen after the check above)

            _lowest = _tempLowest;
            if (_o.ForbiddenLeftoverEnabled && _lowest < _do && _lowest > _od)
                _lowest = _tempLowest = _do;

            _found = false;
            _iter = 0;
            if (PackBin(bi, _length, 0)) continue;

            // The second pass ran out of budget. Fall back to the best layout the first pass found.
            Unpack(bi);
            var snap = _bestValid ?? _bestAny;
            if (snap is null) break;
            foreach (var (i, x, y) in snap)
            {
                _bin[i] = bi;
                _x[i] = x;
                _y[i] = y;
            }
        }
    }

    private void Unpack(int bi)
    {
        for (int i = 0; i < _n; i++)
            if (_bin[i] == bi)
            {
                _bin[i] = -1;
                _x[i] = 0;
                _y[i] = 0;
            }
    }

    private void TakeSnapshot(int nb, double len)
    {
        bool valid = !(_o.ForbiddenLeftoverEnabled && len < _do && len > _od);
        if (len < _bestAnyLen)
        {
            _bestAnyLen = len;
            _bestAny = Capture(nb);
        }
        if (valid && len < _bestValidLen)
        {
            _bestValidLen = len;
            _bestValid = Capture(nb);
        }
    }

    private List<(int, double, double)> Capture(int nb)
    {
        var list = new List<(int, double, double)>();
        for (int i = 0; i < _n; i++)
            if (_bin[i] == nb) list.Add((i, _x[i], _y[i]));
        return list;
    }

    private void PackRight(double widItem, double yBase, double height, int index, int bin)
    {
        double widLeft = _width - widItem;
        while (++index < _n)
        {
            if (_bin[index] != -1) continue;
            if (_h[index] > height) continue;
            if (_w[index] > widLeft) continue;

            _bin[index] = bin;
            _y[index] = yBase;
            _x[index] = _width - widLeft;
            widLeft -= _w[index];
            _packedCount++;
            if (widLeft == 0) break;
        }
    }

    private void UnPackRight(double yBase, int bin, int ind)
    {
        for (int a = 0; a < _n; a++)
        {
            if (_y[a] == yBase && _bin[a] == bin && a != ind && _x[a] != 0)
            {
                _bin[a] = -1;
                _y[a] = 0;
                _x[a] = 0;
                _packedCount--;
            }
        }
    }

    private static double R(double v) => Math.Round(v, 6);

    private bool PackBin(int nb, double len, int nit)
    {
        if (_found) return true;
        if (_iter > _iterMax) return false;

        int a = 0;
        while (nit + a < _n && _bin[nit + a] != -1) a++;
        if (nit + a == _n) return false;

        while (len > _lowest && nit + a < _n && !_found)
        {
            int k = nit + a;
            double hk = R(_h[k]);
            if ((hk <= R(len - _lowest) || (hk > R(len - _od) && hk <= R(len))) && _bin[k] == -1)
            {
                _y[k] = _length - len;
                len -= _h[k];
                _bin[k] = nb;
                _packedCount++;

                PackRight(_w[k], _y[k], _h[k], k, nb);

                if (len < _tempLowest)
                {
                    _tempLowest = len;
                    _iter = 0;
                }
                if (_snapshotting) TakeSnapshot(nb, len);

                ReportProgress();

                if (len <= _lowest)
                {
                    _found = true;
                    return true;
                }

                if (!PackBin(nb, len, k + 1))
                {
                    double curh = _h[k];
                    _bin[k] = -1;
                    _packedCount--;
                    UnPackRight(_y[k], nb, k);
                    _y[k] = 0;
                    len += curh;

                    // Skip the remaining pieces of the same length; they would give the same result.
                    while (++nit + a < _n && (_h[nit + a] == curh || _bin[nit + a] != -1)) { }

                    _iter++;
                    if (_iter > _iterMax) return false;
                }
            }
            else
            {
                nit++;
            }
        }

        if (_found) return true;
        if (nit + a >= _n) return false;
        _found = true;
        return true;
    }

    private void ReportProgress()
    {
        _ct.ThrowIfCancellationRequested();
        if (_progress is null) return;
        long now = Environment.TickCount64;
        if (now - _lastReport < 50) return;
        _lastReport = now;
        _progress.Report((double)_packedCount / _n);
    }
}
