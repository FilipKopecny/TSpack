using System.Globalization;

namespace TSpack.App;

/// <summary>Startup options, mostly for producing reproducible screenshots.</summary>
public sealed record StartupOptions
{
    public bool Trace { get; init; }
    public bool MixedStock { get; init; }
    public int? Seed { get; init; }
    public float? Zoom { get; init; }
    public int? Tab { get; init; }
    public string? SnapshotPath { get; init; }
}

internal static class Program
{
    /// <summary>
    /// Command line options (all optional):
    ///   --trace           start with the TRACE algorithm selected
    ///   --mixed-stock     generate stock sheets of varying sizes (30 sheets, length 350+rnd 250, width 60+rnd 40)
    ///   --seed n          seed for the random instance, so runs are reproducible
    ///   --zoom z          plan zoom in pixels per unit, applied after optimizing
    ///   --tab i           tab to show after optimizing (0 plan, 1 stock, 2 pieces, 3 solution, 4 leftovers)
    ///   --snapshot x.png  optimize, save a screenshot of the window to x.png and exit
    /// </summary>
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        string? Arg(string name)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        var options = new StartupOptions
        {
            Trace = args.Contains("--trace"),
            MixedStock = args.Contains("--mixed-stock"),
            Seed = int.TryParse(Arg("--seed"), out int seed) ? seed : null,
            Zoom = float.TryParse(Arg("--zoom"), NumberStyles.Float, CultureInfo.InvariantCulture, out float zoom) ? zoom : null,
            Tab = int.TryParse(Arg("--tab"), out int tab) ? tab : null,
            SnapshotPath = Arg("--snapshot") is { } p ? Path.GetFullPath(p) : null,
        };

        Application.Run(new MainForm(options));
    }
}
