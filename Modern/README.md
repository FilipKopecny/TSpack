# TSpack: guillotine cut optimizer (.NET 10 port)

A port of the 2008 "TSpack / CutOptimizer" tool (the `Rez` form and `Calculations.cs` in the parent folder)
to .NET 10 WinForms on Windows. The legacy sources are untouched.

The problem: given a list of rectangles (pieces) and a list of stock bands or sheets, possibly of
different sizes (the variable-size bin packing problem), find a cutting plan with little waste. The
plan must use guillotine cuts, must leave a saw kerf between pieces, and must respect edge trims.
A leftover strip at the end of a band that is long enough goes back to stock and doesn't count as waste.

```
Modern/
  TSpack.sln
  src/TSpack.Core/     algorithms, models, CSV I/O (no UI dependency)
  src/TSpack.App/      WinForms app: editor, visualisation, export
  tests/TSpack.Verify/ verification harness, which compiles the ORIGINAL Calculations.cs for parity checks
```

## Screenshots

**TILE**, the default algorithm, on 300 random pieces and 350 × 60 bands. Each column is one band: orange is
pieces, red is waste, green is the leftover returned to stock, and dashed lines are the full-width strip cuts.
The status bar shows the band count, waste and run time.

![TILE cutting plan](docs/screenshots/tile-plan.png)

**TRACE** on the same pieces: the backtracking search fills each band strip by strip. Here it uses the same
12 bands as TILE, but wastes 4.5 % instead of 8.7 %.

![TRACE cutting plan](docs/screenshots/trace-plan.png)

**Stock of different sizes.** Each stock entry is used once, and smaller bands are used where they fit.

![TILE with stock bands of different sizes](docs/screenshots/mixed-stock.png)

**Zoomed in.** Piece ids, the kerf gaps between pieces and the strip cuts. Hovering over a piece shows its size
and position.

![Zoomed-in cutting plan](docs/screenshots/plan-detail.png)

**Solution table**: one row per piece with its band and position, ready for CSV export.

![Solution table](docs/screenshots/solution-table.png)

The screenshots are reproducible: the app can generate a seeded instance, optimize it, save a picture of its window and exit.

```bash
dotnet run -c Release --project src/TSpack.App -- --seed 7 --snapshot docs/screenshots/tile-plan.png
```

Other options: `--trace`, `--mixed-stock`, `--zoom 3.2` (pixels per unit) and `--tab 3` (which tab to show).

## Build and run

Requires the .NET 10 SDK.

```bash
dotnet run -c Release --project src/TSpack.App
```

```bash
dotnet run -c Release --project tests/TSpack.Verify
```

App command-line options: `--trace`, `--mixed-stock`, `--seed n`, `--zoom z`, `--tab i` and `--snapshot out.png` (see Screenshots).

## The two algorithms (both recovered from the legacy code)

| | **TILE** (default, legacy `que = 3`) | **TRACE** (legacy `que = 1`) |
|---|---|---|
| Idea | Multi-start level ("shelf") heuristic, a hybrid of next-fit and first-fit | Depth-first backtracking ("backtrace") strip filler |
| Cuts | 3-stage guillotine: full-width level cuts, then vertical cuts, then trims | Full-width strip cuts; each strip has one lead piece plus greedy fill to the right |
| Stock | Variable sizes; each sheet used once, smallest length first | Default: variable sizes from the stock list. Legacy mode: unlimited supply of the shortest size |
| "Iterations" | Number of tolerance values kk ∈ [1.0001, ≈9] tried. A piece can join a level if its length is in (L/kk, L] | Backtracks allowed without improvement; when exhausted, a second pass aims for the best leftover found |
| Selection | Fewest sheets, then least waste (legacy). Optionally least waste | Per band: zero leftover, otherwise the smallest leftover found |
| Forbidden leftover | – | Leftover lengths strictly between *from* and *to* are avoided (legacy "Zak. dĺžka") |

## Mapping of the legacy UI

| Legacy (Slovak) | Here |
|---|---|
| Šírka rezu | Kerf (cut width) |
| Orez L / P / H / D | Trim left / right / top / bottom |
| min.Y->skl | Min. leftover → stock |
| Iterácií | Iterations |
| TILE / TRACE | Algorithm radio buttons |
| Zak. dĺžka, Od, do | Forbidden leftover, from, to |
| Narezaných / Polotovarov (+ rnd) | Random instance: pieces / stock sheets |
| Rataj | Generate, then Optimize (the legacy button always generated new random data) |
| Rezy / Polotovary / Výrobky / Zvyšky | Cutting plan / Stock / Solution / Leftovers tabs |
| Display Scale | Zoom slider, Ctrl + mouse wheel, Fit |
| "Málo materiálu !" | "Not enough material…" message |

Coordinates are as in the legacy tool: **width = X, across the band; length = Y, along the band**. Units
are arbitrary, but the waste display assumes mm, as the legacy one did.

## Input and output

* **CSV input** for pieces and stock: `;`, tab or `,` delimited, with a decimal comma or dot. With a header,
  the columns are matched by name: `id`, `length`, `width`, and an optional `qty`. Without a header the layout is
  `length,width`, `id,length,width` or `id,length,width,qty`. Both tables can also be edited in the grids.
* **Export**: the plan as CSV (one row per piece, plus leftover rows and a summary line), and the drawing as PNG.

## Deliberate changes from the 2008 behaviour

All of these are switched off by **Legacy-compatible** (`OptimizerSettings.LegacyCompatible`), which reproduces the
original search exactly. `TSpack.Verify` checks this against the original source: 60 TILE and 40 TRACE
instances match piece by piece.

1. **TRACE uses the real stock list, with variable sizes and limited quantity.** The legacy code had a TODO for
   this (*"toto treba rozsirit, ak maju mat bins roznu velkost"*) and always used an unlimited supply of the
   shortest sheet.
2. **TRACE resets its search state for each band.** Legacy carried the previous band's target leftover
   (`lowest`) and its best-seen value (`templowest`) into the next band. As a result, a band could be left
   empty after a perfect band, or aim for a needlessly large leftover.
3. **TRACE fallback.** If the second pass runs out of budget, the best layout from the first pass is used,
   instead of leaving the band empty.
4. **TRACE sorts the pieces** by length, then width, both descending, as the legacy random generator always did.
   Without that, input in file order would cripple the search.
5. **TILE waste is counted over the sheets actually used.** Legacy assumed that sheets `0..ub-1` (in sorted
   order) were the used ones, which is wrong when a smaller sheet is skipped.
6. **TILE no longer crashes** when there are more stock sheets than pieces.
7. **Leftover rows**: TRACE now uses the same, correct, length and position formula as TILE.
   Leftovers exactly at the minimum length are listed consistently with the waste calculation.
8. **New option, TILE goal = "Least waste"**: with variable sheet sizes, fewest sheets and least
   waste can disagree.

## Verification (`tests/TSpack.Verify`)

* **Parity**: in legacy mode, the layouts are identical to the original `Calculations.cs` (compiled unmodified) on
  random instances with fixed and variable stock sizes, varied kerf, trims, cut-off and iteration counts,
  and with the forbidden range both on and off.
* **Validity** of default-mode plans: every piece is placed exactly once, inside the trimmed sheet, with no overlap
  including the kerf; the layout is guillotine-separable; each stock sheet is used at most once; the leftover lies
  below every piece; and the waste adds up.
* CSV parsing.
