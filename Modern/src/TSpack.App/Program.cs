namespace TSpack.App;

internal static class Program
{
    /// <summary>
    /// Command line options (all optional):
    ///   --trace           start with the TRACE algorithm selected
    ///   --snapshot x.png  optimise the random instance, save a screenshot of the window to x.png and exit
    /// </summary>
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        int snap = Array.IndexOf(args, "--snapshot");
        var form = new MainForm { SnapshotPath = snap >= 0 && snap + 1 < args.Length ? Path.GetFullPath(args[snap + 1]) : null };
        if (args.Contains("--trace")) form.SelectTrace();
        Application.Run(form);
    }
}
