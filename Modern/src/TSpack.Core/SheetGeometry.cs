namespace TSpack.Core;

/// <summary>
/// Converts between real sheet coordinates and the "working space" both algorithms pack in.
/// Working space, as in the legacy code:
///   each piece grows by one kerf: (L + cut) x (W + cut);
///   each sheet loses its trims and gains one kerf, so the last piece in a row or column needs no kerf after it:
///   (L + cut - trimTop - trimBottom) x (W + cut - trimLeft - trimRight).
/// </summary>
internal static class SheetGeometry
{
    public static double WorkLength(Stock s, OptimizerSettings o) => s.Length + o.CutWidth - o.TrimBottom - o.TrimTop;
    public static double WorkWidth(Stock s, OptimizerSettings o) => s.Width + o.CutWidth - o.TrimLeft - o.TrimRight;

    /// <summary>The real length of the strip left at the end of the band after packing.</summary>
    public static double LeftoverLength(double hleft, OptimizerSettings o) => hleft + o.TrimBottom - o.CutWidth;

    public static bool IsReturnedToStock(double leftoverLength, OptimizerSettings o) =>
        leftoverLength > 1e-9 && leftoverLength >= o.MinLeftoverLength;

    /// <summary>Waste of one sheet, using the same formula as the legacy CalcWaste.</summary>
    public static double SheetWaste(Stock s, double usedArea, double hleft, OptimizerSettings o)
    {
        double left = LeftoverLength(hleft, o);
        double reuse = IsReturnedToStock(left, o) ? s.Width * left : 0;
        return s.Length * s.Width - reuse - usedArea;
    }

    /// <summary>
    /// Builds the public sheet plan from working-space placements.
    /// <paramref name="hleft"/> is the working length still free at the end of the band.
    /// </summary>
    public static SheetPlan Build(int sequence, Stock stock, IEnumerable<(Piece piece, double x, double y)> placed,
        double hleft, OptimizerSettings o)
    {
        var pieces = placed
            .Select(p => new PlacedPiece(p.piece, Math.Round(p.x + o.TrimLeft, 6), Math.Round(p.y + o.TrimTop, 6)))
            .OrderBy(p => p.Y).ThenBy(p => p.X)
            .ToList();

        double workLen = WorkLength(stock, o);
        double leftLen = Math.Round(LeftoverLength(hleft, o), 6);
        double leftY = Math.Round(workLen - hleft + o.TrimTop, 6);

        Leftover? leftover = IsReturnedToStock(leftLen, o)
            ? new Leftover(leftY, leftLen, stock.Width)
            : null;

        var cuts = pieces.Select(p => p.Y).Where(y => y > 1e-9).Distinct().ToList();
        if (leftY > 1e-9 && leftY < stock.Length - 1e-9 && !cuts.Contains(leftY))
            cuts.Add(leftY);
        cuts.Sort();

        return new SheetPlan
        {
            Sequence = sequence,
            Stock = stock,
            Pieces = pieces,
            Leftover = leftover,
            StripCuts = cuts,
        };
    }
}
