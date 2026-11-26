using System.Data;
using TSpack.Core;

namespace SBO
{
    // The legacy CutOptimizer expects this interface, which was declared in Form1.cs.
    public interface IProgressCallback
    {
        bool Stop();
        void StepTo(int val);
        void Done(DataTable dt);
    }
}

namespace TSpack.Verify
{
    internal static class Program
    {
        private static int _failures;
        private static int _checks;

        private static int Main()
        {
            ParityTile();
            ParityTrace();
            ValidityRandom();
            CsvRoundTrip();

            Console.WriteLine();
            Console.WriteLine(_failures == 0
                ? $"ALL OK ({_checks} checks)"
                : $"{_failures} FAILURE(S) out of {_checks} checks");
            return _failures == 0 ? 0 : 1;
        }

        private static void Check(bool ok, string what)
        {
            _checks++;
            if (ok) return;
            _failures++;
            Console.WriteLine("  FAIL: " + what);
        }

        // ------------------------------------------------------------------ legacy bridge

        private sealed record LegacyRow(int Id, int RawNo, double X, double Y);

        private static (List<LegacyRow>? rows, double waste) RunLegacy(List<Piece> pieces, List<Stock> stocks, OptimizerSettings s)
        {
            var ds = new DataSet("matds");
            var it = ds.Tables.Add("Items");
            it.Columns.Add("id", typeof(int)); it.Columns.Add("length", typeof(double)); it.Columns.Add("width", typeof(double));
            foreach (var p in pieces) it.Rows.Add(p.Id, p.Length, p.Width);
            var rw = ds.Tables.Add("Raws");
            rw.Columns.Add("id", typeof(int)); rw.Columns.Add("length", typeof(double)); rw.Columns.Add("width", typeof(double));
            foreach (var r in stocks) rw.Rows.Add(r.Id, r.Length, r.Width);

            var co = new SBO.CutOptimizer();
            var dt = co.optimize(ds, s.CutWidth, s.TrimLeft, s.TrimRight, s.TrimTop, s.TrimBottom, s.MinLeftoverLength,
                s.Iterations, out double was, out double total, null, (int)s.Algorithm,
                s.ForbiddenLeftoverEnabled, s.ForbiddenLeftoverFrom, s.ForbiddenLeftoverTo);
            if (dt == null) return (null, was);
            var rows = dt.Rows.Cast<DataRow>().Select(r => new LegacyRow(
                Convert.ToInt32(r["id"]), Convert.ToInt32(r["rawNo"]),
                Convert.ToDouble(r["xBase"]), Convert.ToDouble(r["yBase"]))).ToList();
            return (rows, was);
        }

        private static List<Stock> RandomStocks(Random rnd, int count, bool variable) =>
            Enumerable.Range(1, count).Select(i => new Stock(i,
                variable ? 250 + rnd.Next(200) : 350,
                variable ? 50 + rnd.Next(40) : 60)).ToList();

        // ------------------------------------------------------------------ parity: TILE

        private static void ParityTile()
        {
            Console.WriteLine("Parity TILE (LegacyCompatible) vs original Calculations.cs ...");
            int cases = 0;
            for (int seed = 1; seed <= 60; seed++)
            {
                var rnd = new Random(seed);
                bool variable = seed % 2 == 0;
                int nItems = 20 + rnd.Next(150);
                var (pieces, _) = DataIO.Generate(new DataIO.RandomSpec(PieceCount: nItems), seed);
                var stocks = RandomStocks(rnd, Math.Min(nItems, 5 + rnd.Next(30)), variable);
                var s = new OptimizerSettings
                {
                    Algorithm = Algorithm.Tile,
                    LegacyCompatible = true,
                    CutWidth = new[] { 0, 0.1, 0.5, 1.2 }[seed % 4],
                    TrimLeft = seed % 3, TrimRight = seed % 2, TrimTop = (seed % 5) * 0.5, TrimBottom = seed % 4,
                    MinLeftoverLength = seed % 7 * 5,
                    Iterations = 1 + rnd.Next(40),
                };

                var (legacy, _) = RunLegacy(pieces, stocks, s);
                CutPlan? port = null;
                try { port = CutOptimizer.Optimize(pieces, stocks, s); } catch (OptimizationException) { }

                Check((legacy == null) == (port == null), $"TILE seed {seed}: legacy null={legacy == null}, port null={port == null}");
                if (legacy == null || port == null) continue;
                cases++;
                ComparePlacements($"TILE seed {seed}", legacy, port, byRawId: true);
            }
            Console.WriteLine($"  compared {cases} solved instances");
        }

        // ------------------------------------------------------------------ parity: TRACE

        private static void ParityTrace()
        {
            Console.WriteLine("Parity TRACE (LegacyCompatible) vs original Calculations.cs ...");
            int cases = 0;
            for (int seed = 1; seed <= 40; seed++)
            {
                var rnd = new Random(1000 + seed);
                int nItems = 10 + rnd.Next(70);
                var (pieces, _) = DataIO.Generate(new DataIO.RandomSpec(PieceCount: nItems), 1000 + seed);
                var stocks = RandomStocks(rnd, 1 + rnd.Next(5), variable: seed % 2 == 0);
                var s = new OptimizerSettings
                {
                    Algorithm = Algorithm.Trace,
                    LegacyCompatible = true,
                    CutWidth = new[] { 0, 0.1, 1 }[seed % 3],
                    TrimLeft = seed % 2, TrimTop = seed % 3, TrimBottom = (seed % 4) * 0.5,
                    MinLeftoverLength = 10,
                    Iterations = 1 + rnd.Next(60),
                    ForbiddenLeftoverEnabled = seed % 3 == 0,
                    ForbiddenLeftoverFrom = 20, ForbiddenLeftoverTo = 60 + rnd.Next(60),
                };

                var (legacy, _) = RunLegacy(pieces, stocks, s);
                CutPlan? port = null;
                try { port = CutOptimizer.Optimize(pieces, stocks, s); } catch (OptimizationException) { }

                Check((legacy == null) == (port == null), $"TRACE seed {seed}: legacy null={legacy == null}, port null={port == null}");
                if (legacy == null || port == null) continue;
                cases++;
                ComparePlacements($"TRACE seed {seed}", legacy, port, byRawId: false);
            }
            Console.WriteLine($"  compared {cases} solved instances");
        }

        private static void ComparePlacements(string name, List<LegacyRow> legacy, CutPlan port, bool byRawId)
        {
            // TILE: legacy rawNo is the stock id. TRACE: rawNo is the band number, possibly with gaps,
            // so it is renumbered 1..k in order.
            var bandMap = legacy.Select(r => r.RawNo).Distinct().OrderBy(x => x)
                .Select((raw, i) => (raw, i + 1)).ToDictionary(t => t.raw, t => t.Item2);

            var portRows = port.Sheets.SelectMany(sh => sh.Pieces.Select(p =>
                (p.Piece.Id, Sheet: byRawId ? sh.Stock.Id : sh.Sequence, p.X, p.Y))).ToDictionary(r => r.Id);

            int mismatches = 0;
            foreach (var l in legacy)
            {
                int expectedSheet = byRawId ? l.RawNo : bandMap[l.RawNo];
                if (!portRows.TryGetValue(l.Id, out var p)
                    || p.Sheet != expectedSheet
                    || Math.Abs(p.X - l.X) > 1e-6 || Math.Abs(p.Y - l.Y) > 1e-6)
                {
                    if (mismatches++ < 3)
                        Console.WriteLine($"    {name}: piece {l.Id} legacy (sheet {expectedSheet}, {l.X}, {l.Y}) vs port {(portRows.TryGetValue(l.Id, out var q) ? $"(sheet {q.Sheet}, {q.X}, {q.Y})" : "missing")}");
                }
            }
            Check(mismatches == 0 && portRows.Count == legacy.Count, $"{name}: {mismatches} placement mismatches");
        }

        // ------------------------------------------------------------------ validity (default mode)

        private static void ValidityRandom()
        {
            Console.WriteLine("Validity of default-mode plans (bounds, kerf, guillotine, stock use, waste) ...");
            int solved = 0, total = 0;
            foreach (var alg in new[] { Algorithm.Tile, Algorithm.Trace })
                foreach (var obj in new[] { Objective.FewestSheets, Objective.LeastWaste })
                    for (int seed = 1; seed <= 30; seed++)
                    {
                        if (alg == Algorithm.Trace && obj == Objective.LeastWaste) continue;
                        total++;
                        var rnd = new Random(seed * 7919);
                        int nItems = 20 + rnd.Next(alg == Algorithm.Trace ? 120 : 250);
                        var (pieces, _) = DataIO.Generate(new DataIO.RandomSpec(PieceCount: nItems), seed);
                        // Shuffle so that TRACE has to sort the pieces itself.
                        pieces = pieces.OrderBy(_ => rnd.Next()).ToList();
                        var stocks = RandomStocks(rnd, 10 + rnd.Next(60), variable: seed % 3 != 0);
                        var s = new OptimizerSettings
                        {
                            Algorithm = alg,
                            Objective = obj,
                            CutWidth = new[] { 0, 0.1, 3 }[seed % 3],
                            TrimLeft = seed % 2 * 1.5, TrimRight = seed % 3, TrimTop = seed % 2, TrimBottom = 2,
                            MinLeftoverLength = 15,
                            Iterations = 5 + rnd.Next(50),
                            ForbiddenLeftoverEnabled = seed % 4 == 0,
                            ForbiddenLeftoverFrom = 20, ForbiddenLeftoverTo = 80,
                        };

                        CutPlan plan;
                        try { plan = CutOptimizer.Optimize(pieces, stocks, s); }
                        catch (OptimizationException) { continue; }
                        solved++;
                        ValidatePlan($"{alg}/{obj} seed {seed}", pieces, stocks, s, plan);
                    }
            Console.WriteLine($"  validated {solved}/{total} solved plans");
            Check(solved >= total * 3 / 4, $"too many unsolved instances ({solved}/{total})");
        }

        private static void ValidatePlan(string name, List<Piece> pieces, List<Stock> stocks, OptimizerSettings s, CutPlan plan)
        {
            const double eps = 1e-6;
            double c = s.CutWidth;

            // Every piece placed exactly once.
            var placed = plan.Sheets.SelectMany(x => x.Pieces).Select(p => p.Piece).ToList();
            Check(placed.Count == pieces.Count && pieces.All(p => placed.Contains(p)), $"{name}: pieces placed {placed.Count}/{pieces.Count}");

            // Each stock entry used at most once.
            var usedStocks = plan.Sheets.Select(x => x.Stock).ToList();
            Check(usedStocks.Count == usedStocks.Distinct(ReferenceEqualityComparer.Instance).Count(), $"{name}: a stock sheet is used twice");
            Check(usedStocks.All(st => stocks.Contains(st)), $"{name}: unknown stock sheet used");

            foreach (var sh in plan.Sheets)
            {
                var r = sh.Pieces.Select(p => (x: p.X, y: p.Y, w: p.Piece.Width, h: p.Piece.Length, id: p.Piece.Id)).ToList();
                foreach (var p in r)
                {
                    bool inside = p.x >= s.TrimLeft - eps && p.y >= s.TrimTop - eps
                        && p.x + p.w <= sh.Stock.Width - s.TrimRight + eps
                        && p.y + p.h <= sh.Stock.Length - s.TrimBottom + eps;
                    Check(inside, $"{name}: sheet {sh.Sequence} piece {p.id} outside trimmed area");
                }

                // Kerf: pieces grown by the cut width on their right and bottom edges must not overlap.
                for (int i = 0; i < r.Count; i++)
                    for (int j = i + 1; j < r.Count; j++)
                    {
                        var a = r[i]; var b = r[j];
                        bool overlap = a.x < b.x + b.w + c - eps && b.x < a.x + a.w + c - eps
                                    && a.y < b.y + b.h + c - eps && b.y < a.y + a.h + c - eps;
                        Check(!overlap, $"{name}: sheet {sh.Sequence} pieces {a.id} and {b.id} overlap (kerf {c})");
                    }

                // The leftover lies below every piece.
                if (sh.Leftover is { } lo)
                {
                    Check(r.All(p => p.y + p.h + c <= lo.Y + eps), $"{name}: sheet {sh.Sequence} leftover overlaps a piece");
                    Check(Math.Abs(lo.Y + lo.Length - sh.Stock.Length) < 1e-5, $"{name}: sheet {sh.Sequence} leftover does not end at the sheet edge");
                    Check(lo.Length >= s.MinLeftoverLength - eps, $"{name}: sheet {sh.Sequence} leftover shorter than the minimum");
                }

                Check(IsGuillotine(r.Select(p => (p.x, p.y, p.w + c, p.h + c)).ToList()), $"{name}: sheet {sh.Sequence} layout is not guillotine");
            }

            double waste = plan.TotalArea - plan.UsedArea - plan.ReturnedArea;
            Check(Math.Abs(waste - plan.Waste) < 1e-6 && plan.Waste >= -1e-6, $"{name}: waste accounting");
        }

        /// <summary>
        /// True if the rectangles can be separated by a recursive sequence of straight cuts that run edge to edge.
        /// </summary>
        private static bool IsGuillotine(List<(double x, double y, double w, double h)> rects)
        {
            const double eps = 1e-7;
            if (rects.Count <= 1) return true;
            foreach (bool vertical in new[] { false, true })
            {
                var sorted = rects.OrderBy(r => vertical ? r.x : r.y).ToList();
                double reach = double.MinValue;
                for (int i = 0; i < sorted.Count - 1; i++)
                {
                    var r = sorted[i];
                    reach = Math.Max(reach, vertical ? r.x + r.w : r.y + r.h);
                    double nextStart = vertical ? sorted[i + 1].x : sorted[i + 1].y;
                    if (reach <= nextStart + eps)
                        return IsGuillotine(sorted.Take(i + 1).ToList()) && IsGuillotine(sorted.Skip(i + 1).ToList());
                }
            }
            return false;
        }

        // ------------------------------------------------------------------ CSV

        private static void CsvRoundTrip()
        {
            Console.WriteLine("CSV parsing ...");
            var a = DataIO.ParseRectangles(["id;length;width;qty", "1;10,5;20;2", "7;3;4;"]);
            Check(a.Count == 3 && a[0] == (1, 10.5, 20) && a[1] == (1, 10.5, 20) && a[2] == (7, 3, 4), "semicolon + decimal comma + qty");
            var b = DataIO.ParseRectangles(["12.5,30", "4,5"]);
            Check(b.Count == 2 && b[0] == (1, 12.5, 30) && b[1] == (2, 4, 5), "comma, no header, auto ids");
            var c = DataIO.ParseRectangles(["Width\tLength", "5\t9"]);
            Check(c.Count == 1 && c[0] == (1, 9, 5), "tab, header in another order");
        }
    }
}
