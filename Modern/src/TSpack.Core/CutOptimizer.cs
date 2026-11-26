namespace TSpack.Core;

/// <summary>The entry point: runs the selected algorithm.</summary>
public static class CutOptimizer
{
    public static CutPlan Optimize(IReadOnlyList<Piece> pieces, IReadOnlyList<Stock> stocks, OptimizerSettings settings,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        Validate(pieces, stocks, settings);
        return settings.Algorithm switch
        {
            Algorithm.Trace => TraceOptimizer.Optimize(pieces, stocks, settings, progress, ct),
            _ => TileOptimizer.Optimize(pieces, stocks, settings, progress, ct),
        };
    }

    /// <summary>
    /// Runs the optimizer on a dedicated thread with a large stack, because TRACE recurses once per strip.
    /// </summary>
    public static Task<CutPlan> OptimizeAsync(IReadOnlyList<Piece> pieces, IReadOnlyList<Stock> stocks,
        OptimizerSettings settings, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        var tcs = new TaskCompletionSource<CutPlan>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { tcs.SetResult(Optimize(pieces, stocks, settings, progress, ct)); }
            catch (OperationCanceledException) { tcs.SetCanceled(ct); }
            catch (Exception ex) { tcs.SetException(ex); }
        }, maxStackSize: 256 * 1024 * 1024)
        {
            IsBackground = true,
            Name = "TSpack optimizer",
        };
        thread.Start();
        return tcs.Task;
    }

    private static void Validate(IReadOnlyList<Piece> pieces, IReadOnlyList<Stock> stocks, OptimizerSettings s)
    {
        if (pieces.Any(p => p.Length <= 0 || p.Width <= 0))
            throw new OptimizationException("All pieces must have a positive length and width.");
        if (stocks.Any(p => p.Length <= 0 || p.Width <= 0))
            throw new OptimizationException("All stock sheets must have a positive length and width.");
        if (s.CutWidth < 0 || s.TrimLeft < 0 || s.TrimRight < 0 || s.TrimTop < 0 || s.TrimBottom < 0)
            throw new OptimizationException("The cut width and trims cannot be negative.");
    }
}
