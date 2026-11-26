using System.ComponentModel;
using System.Drawing.Imaging;
using TSpack.Core;

namespace TSpack.App;

/// <summary>An editable grid row for pieces and stock.</summary>
public sealed class RectRow
{
    public int Id { get; set; }
    public double Length { get; set; }
    public double Width { get; set; }
}

public sealed record SolutionRow(int Sheet, int StockId, double StockLength, double StockWidth, int PieceId, double Length, double Width, double X, double Y);
public sealed record LeftoverRow(int Sheet, int StockId, double Y, double Length, double Width);

/// <summary>The main window, a port of the legacy "Rez" form.</summary>
public sealed class MainForm : Form
{
    // data
    private readonly BindingList<RectRow> _pieces = new() { AllowNew = true, AllowRemove = true };
    private readonly BindingList<RectRow> _stocks = new() { AllowNew = true, AllowRemove = true };
    private CutPlan? _plan;
    private CancellationTokenSource? _cts;

    // controls: cutting parameters
    private readonly NumericUpDown _kerf = Num(0, 50, 0.1m, 2, 0.05m);
    private readonly NumericUpDown _trimL = Num(0, 1000, 0, 1, 0.5m);
    private readonly NumericUpDown _trimR = Num(0, 1000, 0, 1, 0.5m);
    private readonly NumericUpDown _trimT = Num(0, 1000, 0, 1, 0.5m);
    private readonly NumericUpDown _trimB = Num(0, 1000, 0, 1, 0.5m);
    private readonly NumericUpDown _minLeft = Num(0, 100000, 0, 1, 1);

    // controls: optimizer
    private readonly RadioButton _rTile = new() { Text = "TILE (level heuristic)", Checked = true, AutoSize = true };
    private readonly RadioButton _rTrace = new() { Text = "TRACE (backtracking)", AutoSize = true };
    private readonly NumericUpDown _iter = Num(1, 200000, 10, 0, 1);
    private readonly ComboBox _objective = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private readonly CheckBox _forbid = new() { Text = "Forbidden leftover", AutoSize = true };
    private readonly NumericUpDown _forbidFrom = Num(0, 100000, 20, 1, 1);
    private readonly NumericUpDown _forbidTo = Num(0, 100000, 150, 1, 1);
    private readonly CheckBox _legacy = new() { Text = "Legacy-compatible (2008 quirks)", AutoSize = true };

    // controls: random instance
    private readonly NumericUpDown _nPieces = Num(1, 10000, 300, 0, 1);
    private readonly NumericUpDown _pLen = Num(1, 100000, 20, 0, 1);
    private readonly NumericUpDown _pLenR = Num(0, 100000, 40, 0, 1);
    private readonly NumericUpDown _pWid = Num(1, 100000, 5, 0, 1);
    private readonly NumericUpDown _pWidR = Num(0, 100000, 30, 0, 1);
    private readonly NumericUpDown _nStocks = Num(1, 1000, 20, 0, 1);
    private readonly NumericUpDown _sLen = Num(1, 100000, 350, 0, 1);
    private readonly NumericUpDown _sLenR = Num(0, 100000, 0, 0, 1);
    private readonly NumericUpDown _sWid = Num(1, 100000, 60, 0, 1);
    private readonly NumericUpDown _sWidR = Num(0, 100000, 0, 0, 1);

    // actions
    private readonly Button _btnRun = new() { Text = "Optimize  (F5)", Height = 34, Dock = DockStyle.Top };
    private readonly Button _btnStop = new() { Text = "Stop  (Esc)", Height = 28, Dock = DockStyle.Top, Enabled = false };

    // views
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly PlanCanvas _canvas = new() { Dock = DockStyle.Fill };
    private readonly TrackBar _zoom = new() { Minimum = 1, Maximum = 400, TickStyle = TickStyle.None, Width = 220, Value = 100 };
    private readonly Label _zoomLabel = new() { AutoSize = true, Padding = new Padding(0, 6, 0, 0) };
    private readonly DataGridView _gridStocks = Grid(editable: true);
    private readonly DataGridView _gridPieces = Grid(editable: true);
    private readonly DataGridView _gridSolution = Grid(editable: false);
    private readonly DataGridView _gridLeftovers = Grid(editable: false);
    private readonly ToolStripProgressBar _progress = new() { Width = 220, Maximum = 1000 };
    private readonly ToolStripStatusLabel _status = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolTip _tips = new();

    private readonly StartupOptions _startup;

    public MainForm() : this(new StartupOptions()) { }

    public MainForm(StartupOptions startup)
    {
        _startup = startup;
        Text = "TSpack: guillotine cut optimizer";
        MinimumSize = new Size(1000, 640);
        Size = new Size(1360, 820);
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;
        Font = new Font("Segoe UI", 9f);

        _objective.Items.AddRange(["Fewest sheets", "Least waste"]);
        _objective.SelectedIndex = 0;

        BuildLayout();
        WireEvents();
        ApplyTooltips();

        _gridStocks.DataSource = _stocks;
        _gridPieces.DataSource = _pieces;
        if (startup.Trace) _rTrace.Checked = true;
        if (startup.MixedStock)
        {
            _nStocks.Value = 30;
            _sLenR.Value = 250;
            _sWidR.Value = 40;
        }

        GenerateRandom(startup.Seed);
        Shown += async (_, _) =>
        {
            await RunAsync();   // the legacy form also optimised on Shown
            if (_startup.Zoom is { } z) _canvas.Zoom = z;
            if (_startup.Tab is { } t && t >= 0 && t < _tabs.TabCount) _tabs.SelectedIndex = t;
            if (_startup.SnapshotPath is { } path)
            {
                await Task.Delay(300);
                using var bmp = new Bitmap(Width, Height);
                DrawToBitmap(bmp, new Rectangle(Point.Empty, Size));
                bmp.Save(path, ImageFormat.Png);
                Close();
            }
        };
    }

    // ------------------------------------------------------------------ layout

    private void BuildLayout()
    {
        var side = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(8, 6, 8, 6),
        };

        var actions = new Panel { Width = 270, Height = 70 };
        actions.Controls.Add(_btnStop);
        actions.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 6 });
        actions.Controls.Add(_btnRun);
        side.Controls.Add(actions);

        side.Controls.Add(Group("Cutting",
            Row("Kerf (cut width)", _kerf),
            Row("Trim left", _trimL),
            Row("Trim right", _trimR),
            Row("Trim top", _trimT),
            Row("Trim bottom", _trimB),
            Row("Min. leftover → stock", _minLeft)));

        side.Controls.Add(Group("Optimizer",
            _rTile, _rTrace,
            Row("Iterations", _iter),
            Row("TILE goal", _objective),
            _forbid,
            Row("  from (TRACE)", _forbidFrom),
            Row("  to (TRACE)", _forbidTo),
            _legacy));

        side.Controls.Add(Group("Random instance",
            Row("Pieces", _nPieces),
            Row("  length", _pLen, extra: _pLenR),
            Row("  width", _pWid, extra: _pWidR),
            Row("Stock sheets", _nStocks),
            Row("  length", _sLen, extra: _sLenR),
            Row("  width", _sWid, extra: _sWidR),
            Buttons(("Generate", GenerateRandom))));

        side.Controls.Add(Group("Files",
            Buttons(("Load pieces…", () => LoadCsv(_pieces, "pieces")), ("Load stock…", () => LoadCsv(_stocks, "stock"))),
            Buttons(("Save pieces…", () => SaveCsv(_pieces, "pieces")), ("Save stock…", () => SaveCsv(_stocks, "stock"))),
            Buttons(("Export plan CSV…", ExportPlan), ("Export PNG…", ExportPng))));

        // the "Cutting plan" tab: a zoom bar above the canvas
        var zoomBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 32, Padding = new Padding(4, 2, 4, 0) };
        var fit = new Button { Text = "Fit", Width = 50, Height = 26 };
        fit.Click += (_, _) => _canvas.FitHeight();
        zoomBar.Controls.AddRange([new Label { Text = "Zoom", AutoSize = true, Padding = new Padding(0, 6, 0, 0) }, _zoom, _zoomLabel, fit,
            new Label { Text = "   Ctrl + wheel zooms; hover for details.   Red = waste, orange = pieces, green = back to stock, dashed = strip cuts.",
                AutoSize = true, Padding = new Padding(0, 6, 0, 0), ForeColor = SystemColors.GrayText }]);

        var planPage = new TabPage("Cutting plan");
        planPage.Controls.Add(_canvas);
        planPage.Controls.Add(zoomBar);
        _tabs.TabPages.Add(planPage);
        _tabs.TabPages.Add(Page("Stock (input)", _gridStocks));
        _tabs.TabPages.Add(Page("Pieces (input)", _gridPieces));
        _tabs.TabPages.Add(Page("Solution", _gridSolution));
        _tabs.TabPages.Add(Page("Leftovers", _gridLeftovers));

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            FixedPanel = FixedPanel.Panel1,
            SplitterWidth = 5,
        };
        split.Panel1.Controls.Add(side);
        split.Panel2.Controls.Add(_tabs);

        var statusStrip = new StatusStrip();
        statusStrip.Items.Add(_progress);
        statusStrip.Items.Add(_status);

        Controls.Add(split);
        Controls.Add(statusStrip);
        Load += (_, _) => split.SplitterDistance = 310;
    }

    private static TabPage Page(string title, Control c)
    {
        var p = new TabPage(title);
        p.Controls.Add(c);
        return p;
    }

    private static GroupBox Group(string title, params Control[] rows)
    {
        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
        };
        flow.Controls.AddRange(rows);
        var g = new GroupBox { Text = title, Width = 270, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(6, 4, 6, 6) };
        g.Controls.Add(flow);
        return g;
    }

    private static Control Row(string label, Control input, int labelWidth = 120, Control? extra = null)
    {
        var p = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 1, 0, 1) };
        p.Controls.Add(new Label { Text = label, Width = extra is null ? labelWidth : 72, Padding = new Padding(0, 5, 0, 0) });
        p.Controls.Add(input);
        if (extra is not null)
        {
            p.Controls.Add(new Label { Text = "+rnd", AutoSize = true, Padding = new Padding(0, 5, 0, 0) });
            p.Controls.Add(extra);
            input.Width = extra.Width = 52;
        }
        return p;
    }

    private static Control Buttons(params (string text, Action action)[] buttons)
    {
        var p = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 3, 0, 0) };
        foreach (var (text, action) in buttons)
        {
            var b = new Button { Text = text, Width = 114, Height = 27 };
            b.Click += (_, _) => action();
            p.Controls.Add(b);
        }
        return p;
    }

    private static NumericUpDown Num(decimal min, decimal max, decimal value, int decimals, decimal inc) =>
        new() { Minimum = min, Maximum = max, Value = value, DecimalPlaces = decimals, Increment = inc, Width = 90, TextAlign = HorizontalAlignment.Right };

    private static DataGridView Grid(bool editable) => new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = !editable,
        AllowUserToAddRows = editable,
        AllowUserToDeleteRows = editable,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        BackgroundColor = SystemColors.Window,
        BorderStyle = BorderStyle.None,
        RowHeadersWidth = 30,
    };

    private void ApplyTooltips()
    {
        _tips.SetToolTip(_kerf, "Saw kerf. Legacy: 'Šírka rezu'.");
        _tips.SetToolTip(_minLeft, "A leftover strip at least this long goes back to stock and doesn't count as waste. Legacy: 'min.Y->skl'.");
        _tips.SetToolTip(_rTile, "Multi-start level (shelf) heuristic. Supports sheets of different sizes, each used once.");
        _tips.SetToolTip(_rTrace, "Backtracking strip filler that aims for zero leftover on each band.");
        _tips.SetToolTip(_iter, "TILE: number of tolerance values to try. TRACE: backtracks allowed without improvement.");
        _tips.SetToolTip(_objective, "How TILE picks the best of its runs. 'Fewest sheets' is the legacy rule.");
        _tips.SetToolTip(_forbid, "TRACE: avoid leftover lengths strictly between 'from' and 'to'. Legacy: 'Zak. dĺžka'.");
        _tips.SetToolTip(_legacy, "Reproduce the 2008 search exactly, including its quirks. TRACE then uses an unlimited supply of the shortest stock size.");
    }

    // ------------------------------------------------------------------ events

    private void WireEvents()
    {
        _btnRun.Click += async (_, _) => await RunAsync();
        _btnStop.Click += (_, _) => _cts?.Cancel();
        KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.F5 && _btnRun.Enabled) { e.Handled = true; await RunAsync(); }
            else if (e.KeyCode == Keys.Escape) _cts?.Cancel();
        };

        _zoom.Scroll += (_, _) => _canvas.Zoom = ZoomFromSlider(_zoom.Value);
        _canvas.ScaleChanged += (_, _) =>
        {
            _zoom.Value = Math.Clamp(SliderFromZoom(_canvas.Zoom), _zoom.Minimum, _zoom.Maximum);
            _zoomLabel.Text = $"{_canvas.Zoom:0.###} px/unit";
        };
        _zoomLabel.Text = $"{_canvas.Zoom:0.###} px/unit";

        void SyncOptions(object? s, EventArgs e)
        {
            _objective.Enabled = _rTile.Checked;
            _forbidFrom.Enabled = _forbidTo.Enabled = _forbid.Enabled = _rTrace.Checked;
        }
        _rTile.CheckedChanged += SyncOptions;
        _rTrace.CheckedChanged += SyncOptions;
        SyncOptions(null, EventArgs.Empty);

        _gridPieces.DataError += (_, e) => { e.ThrowException = false; };
        _gridStocks.DataError += (_, e) => { e.ThrowException = false; };
    }

    // a logarithmic slider: 1..400 maps to 0.02..40 px/unit
    private static float ZoomFromSlider(int v) => (float)(0.02 * Math.Pow(2000, (v - 1) / 399.0));
    private static int SliderFromZoom(float z) => (int)Math.Round(1 + 399 * Math.Log(z / 0.02) / Math.Log(2000));

    // ------------------------------------------------------------------ actions

    private OptimizerSettings ReadSettings() => new()
    {
        Algorithm = _rTrace.Checked ? Algorithm.Trace : Algorithm.Tile,
        Objective = _objective.SelectedIndex == 1 ? Objective.LeastWaste : Objective.FewestSheets,
        CutWidth = (double)_kerf.Value,
        TrimLeft = (double)_trimL.Value,
        TrimRight = (double)_trimR.Value,
        TrimTop = (double)_trimT.Value,
        TrimBottom = (double)_trimB.Value,
        MinLeftoverLength = (double)_minLeft.Value,
        Iterations = (int)_iter.Value,
        ForbiddenLeftoverEnabled = _forbid.Checked,
        ForbiddenLeftoverFrom = (double)_forbidFrom.Value,
        ForbiddenLeftoverTo = (double)_forbidTo.Value,
        LegacyCompatible = _legacy.Checked,
    };

    private async Task RunAsync()
    {
        if (_cts is not null) return;
        _gridPieces.EndEdit();
        _gridStocks.EndEdit();

        var pieces = _pieces.Where(r => r.Length > 0 && r.Width > 0).Select(r => new Piece(r.Id, r.Length, r.Width)).ToList();
        var stocks = _stocks.Where(r => r.Length > 0 && r.Width > 0).Select(r => new Stock(r.Id, r.Length, r.Width)).ToList();
        var settings = ReadSettings();

        _cts = new CancellationTokenSource();
        SetBusy(true);
        _status.Text = $"Optimizing {pieces.Count} pieces on {stocks.Count} stock sheets ({settings.Algorithm})…";
        var progress = new Progress<double>(f => _progress.Value = Math.Clamp((int)(f * 1000), 0, 1000));
        var sw = System.Diagnostics.Stopwatch.StartNew();

        try
        {
            var plan = await CutOptimizer.OptimizeAsync(pieces, stocks, settings, progress, _cts.Token);
            ShowPlan(plan, sw.Elapsed);
        }
        catch (OperationCanceledException)
        {
            _status.Text = "Stopped.";
        }
        catch (OptimizationException ex)
        {
            ShowPlan(null, sw.Elapsed);
            _canvas.ShowMessage(ex.Message);   // legacy: "Málo materiálu !"
            _status.Text = ex.Message;
        }
        catch (Exception ex)
        {
            _status.Text = "Error: " + ex.Message;
            MessageBox.Show(this, ex.ToString(), "Optimization failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            SetBusy(false);
        }
    }

    private void SetBusy(bool busy)
    {
        _btnRun.Enabled = !busy;
        _btnStop.Enabled = busy;
        _progress.Value = busy ? 0 : _progress.Maximum;
        UseWaitCursor = busy;
        _canvas.Cursor = busy ? Cursors.AppStarting : Cursors.Default;
    }

    private void ShowPlan(CutPlan? plan, TimeSpan elapsed)
    {
        _plan = plan;
        _canvas.Plan = plan;
        if (plan is null)
        {
            _gridSolution.DataSource = null;
            _gridLeftovers.DataSource = null;
            return;
        }

        _canvas.FitHeight();
        _gridSolution.DataSource = plan.Sheets.SelectMany(s => s.Pieces.Select(p =>
            new SolutionRow(s.Sequence, s.Stock.Id, s.Stock.Length, s.Stock.Width, p.Piece.Id, p.Piece.Length, p.Piece.Width, p.X, p.Y))).ToList();
        _gridLeftovers.DataSource = plan.Sheets.Where(s => s.Leftover is not null).Select(s =>
            new LeftoverRow(s.Sequence, s.Stock.Id, s.Leftover!.Y, s.Leftover.Length, s.Leftover.Width)).ToList();

        _status.Text = $"{plan.Sheets.Count} sheets   ·   waste {FormatArea(plan.Waste)} = {plan.WastePercent:0.###} %   ·   " +
                       $"back to stock {FormatArea(plan.ReturnedArea)}   ·   {elapsed.TotalSeconds:0.00} s";
    }

    /// <summary>Formats an area as the legacy status line did, assuming millimetres.</summary>
    private static string FormatArea(double a) =>
        a > 10_000_000 ? $"{a / 1_000_000:0.####} m²" :
        a > 10_000 ? $"{a / 100:0.##} cm²" :
        $"{a:0.##} mm²";

    private void GenerateRandom() => GenerateRandom(null);

    private void GenerateRandom(int? seed)
    {
        var spec = new DataIO.RandomSpec(
            (int)_nPieces.Value, (int)_pLen.Value, (int)_pLenR.Value, (int)_pWid.Value, (int)_pWidR.Value,
            (int)_nStocks.Value, (int)_sLen.Value, (int)_sLenR.Value, (int)_sWid.Value, (int)_sWidR.Value);
        var (pieces, stocks) = DataIO.Generate(spec, seed);
        Fill(_pieces, pieces.Select(p => (p.Id, p.Length, p.Width)));
        Fill(_stocks, stocks.Select(s => (s.Id, s.Length, s.Width)));
        _status.Text = $"Generated {pieces.Count} pieces and {stocks.Count} stock sheets.";
    }

    private static void Fill(BindingList<RectRow> list, IEnumerable<(int Id, double Length, double Width)> rows)
    {
        list.RaiseListChangedEvents = false;
        list.Clear();
        foreach (var r in rows) list.Add(new RectRow { Id = r.Id, Length = r.Length, Width = r.Width });
        list.RaiseListChangedEvents = true;
        list.ResetBindings();
    }

    private void LoadCsv(BindingList<RectRow> target, string what)
    {
        using var dlg = new OpenFileDialog { Filter = "CSV / text (*.csv;*.txt)|*.csv;*.txt|All files|*.*", Title = $"Load {what}" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var rows = DataIO.ReadRectangles(dlg.FileName);
            Fill(target, rows);
            _status.Text = $"Loaded {rows.Count} {what} rows from {Path.GetFileName(dlg.FileName)}.";
            _tabs.SelectedIndex = target == _pieces ? 2 : 1;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, $"Cannot load {what}", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void SaveCsv(BindingList<RectRow> source, string what)
    {
        using var dlg = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = $"{what}.csv" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        DataIO.WriteRectangles(dlg.FileName, source.Select(r => (r.Id, r.Length, r.Width)));
        _status.Text = $"Saved {source.Count} {what} rows.";
    }

    private void ExportPlan()
    {
        if (_plan is null) { _status.Text = "There is no plan to export yet."; return; }
        using var dlg = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "cutting-plan.csv" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        DataIO.WritePlan(dlg.FileName, _plan);
        _status.Text = $"Plan exported to {Path.GetFileName(dlg.FileName)}.";
    }

    private void ExportPng()
    {
        if (_plan is null) { _status.Text = "There is no plan to export yet."; return; }
        using var dlg = new SaveFileDialog { Filter = "PNG image (*.png)|*.png", FileName = "cutting-plan.png" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        using var bmp = _canvas.RenderToBitmap();
        bmp.Save(dlg.FileName, ImageFormat.Png);
        _status.Text = $"Image exported to {Path.GetFileName(dlg.FileName)} ({bmp.Width} x {bmp.Height}).";
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _cts?.Cancel();
        base.OnFormClosing(e);
    }
}
