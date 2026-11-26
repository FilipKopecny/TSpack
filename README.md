# TSpack: guillotine cut optimizer

A cut optimizer originally written around 2008 as an add-on for SAP Business One: given a list of rectangles
and a list of stock bands (possibly of different sizes), it finds a low-waste plan using guillotine cuts, with saw
kerf, edge trims and leftovers returned to stock.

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
