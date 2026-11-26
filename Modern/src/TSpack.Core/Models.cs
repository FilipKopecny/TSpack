namespace TSpack.Core;

// Coordinate convention (same as the 2008 tool):
//   Width  = X, across the band. Guillotine cuts run across the full width.
//   Length = Y, along the band.
// All dimensions are in the same unit (the old UI assumed millimetres).

/// <summary>A rectangle to be cut out (legacy table "Items", Slovak "výrobky").</summary>
public sealed record Piece(int Id, double Length, double Width);

/// <summary>A stock band/sheet to cut from (legacy table "Raws", Slovak "polotovary").</summary>
public sealed record Stock(int Id, double Length, double Width);

public enum Algorithm
{
    /// <summary>Multi-start level ("shelf") heuristic with guillotine cuts. Legacy "TILE" (que = 3).</summary>
    Tile = 3,

    /// <summary>Backtracking strip filler. Legacy "TRACE" (que = 1).</summary>
    Trace = 1,
}

public enum Objective
{
    /// <summary>Fewest sheets, then least waste. This is the legacy rule.</summary>
    FewestSheets,

    /// <summary>Least waste. Better for variable-size stock, where two small sheets can beat one big one.</summary>
    LeastWaste,
}

public sealed record OptimizerSettings
{
    public Algorithm Algorithm { get; init; } = Algorithm.Tile;

    /// <summary>TILE only: how the best of the multi-start runs is chosen.</summary>
    public Objective Objective { get; init; } = Objective.FewestSheets;

    /// <summary>Saw kerf width (legacy "Šírka rezu").</summary>
    public double CutWidth { get; init; } = 0.1;

    /// <summary>Edge trim on the left (legacy "Orez L").</summary>
    public double TrimLeft { get; init; }

    /// <summary>Edge trim on the right (legacy "Orez P").</summary>
    public double TrimRight { get; init; }

    /// <summary>Edge trim at the top, where Y starts (legacy "Orez H").</summary>
    public double TrimTop { get; init; }

    /// <summary>Edge trim at the bottom, where Y ends (legacy "Orez D").</summary>
    public double TrimBottom { get; init; }

    /// <summary>
    /// The minimum length a leftover strip needs to go back to stock. A shorter one is waste.
    /// Legacy "min.Y->skl".
    /// </summary>
    public double MinLeftoverLength { get; init; }

    /// <summary>
    /// TILE: the number of tolerance values tried.
    /// TRACE: the backtracking budget, as backtracks allowed without improvement. Legacy "Iterácií".
    /// </summary>
    public int Iterations { get; init; } = 10;

    /// <summary>TRACE only: forbid leftover lengths in the open range (From, To). Legacy "Zak. dĺžka".</summary>
    public bool ForbiddenLeftoverEnabled { get; init; }

    /// <summary>
    /// TRACE only: the lower bound of the forbidden range. A strip may also overshoot the target leftover
    /// if what remains is shorter than this. That happens even when the range is disabled, as in the legacy code.
    /// </summary>
    public double ForbiddenLeftoverFrom { get; init; } = 20;

    /// <summary>TRACE only: the upper bound of the forbidden range.</summary>
    public double ForbiddenLeftoverTo { get; init; } = 150;

    /// <summary>
    /// Reproduce the 2008 search exactly, including its known quirks (see README). Default off.
    /// </summary>
    public bool LegacyCompatible { get; init; }
}

public sealed record PlacedPiece(Piece Piece, double X, double Y);

public sealed record Leftover(double Y, double Length, double Width);

public sealed class SheetPlan
{
    public required int Sequence { get; init; }
    public required Stock Stock { get; init; }
    public required IReadOnlyList<PlacedPiece> Pieces { get; init; }

    /// <summary>The usable remainder strip at the end of the band, or null if it is waste.</summary>
    public Leftover? Leftover { get; init; }

    /// <summary>Y positions of the full-width guillotine cuts (strip boundaries), in sheet coordinates.</summary>
    public IReadOnlyList<double> StripCuts { get; init; } = [];

    public double Area => Stock.Length * Stock.Width;
    public double UsedArea => Pieces.Sum(p => p.Piece.Length * p.Piece.Width);
}

public sealed class CutPlan
{
    public required IReadOnlyList<SheetPlan> Sheets { get; init; }
    public required OptimizerSettings Settings { get; init; }

    public double TotalArea => Sheets.Sum(s => s.Area);
    public double UsedArea => Sheets.Sum(s => s.UsedArea);
    public double ReturnedArea => Sheets.Sum(s => s.Leftover is { } l ? l.Length * l.Width : 0);
    public double Waste => TotalArea - UsedArea - ReturnedArea;
    public double WastePercent => TotalArea > 0 ? 100.0 * Waste / TotalArea : 0;
}

public sealed class OptimizationException(string message) : Exception(message);
