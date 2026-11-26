# TSpack: guillotine cut optimizer

A cut optimizer originally written around 2008 as an add-on for SAP Business One: given a list of rectangles
and a list of stock bands (possibly of different sizes), it finds a low-waste plan using guillotine cuts, with saw
kerf, edge trims and leftovers returned to stock.

![Cutting plan from the TILE algorithm: 300 pieces on 350 × 60 bands](Modern/docs/screenshots/tile-plan.png)

*The .NET 10 app: each column is one stock band. Orange is pieces, red is waste, green is the leftover returned to stock, and dashed lines are the full-width cuts.*

![The same app with stock bands of different sizes](Modern/docs/screenshots/mixed-stock.png)

*Stock bands of different sizes (variable-size bin packing). Smaller bands are used where they fit.*

| Folder | Contents |
|---|---|
| `/` (root) | The original 2008 C# project (.NET 2.0/3.5 WinForms), kept as found. `Calculations.cs` holds the algorithms; `Form1.cs` is the test harness. |
| `Backup/` | Visual Studio's automatic backup from the 2008 project upgrade. |
| [`Modern/`](Modern/README.md) | The .NET 10 port: core library, WinForms app and a verification harness that runs the original code side by side. |

Start with [Modern/README.md](Modern/README.md).

```bash
dotnet run -c Release --project Modern/src/TSpack.App
```

```bash
dotnet run -c Release --project Modern/tests/TSpack.Verify
```
