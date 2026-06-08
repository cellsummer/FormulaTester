# FormulaTester

A standalone CLI for testing the VB.NET **formula code** your users write to
customize the host application's calculations — **without launching the host
app**. It wraps a raw formula in a proper module, mocks the available inputs and
functions, compiles and runs it, then reports (and optionally asserts) the
outputs.

Requires the **.NET SDK** (built and tested against .NET 10). Targets
`net10.0-windows` because the Access export/commit uses the Windows-only ACE
OLEDB provider; the core test/analyze features are otherwise platform-neutral.

## How it works

```
api.csv (manifest) ─┐
                    ├─> generate VB harness ─> compile in-memory (Roslyn, +PDB)
formula.vbfx       ─┤        │
test.json (config) ─┘        ├─ compile error ──> mapped to your formula's line
                             ▼
                       run via reflection
                         set inputs · install sequenced function returns
                         invoke · catch runtime errors (mapped to formula line)
                         read outputs
                             ▼
                       report actual vs expected · exit code
```

The harness declares the **entire** API surface from the manifest (inputs and
outputs as module fields, functions as sequenced-return mocks), so any formula
compiles whether or not it uses a given member. Your formula references members
by their bare names, exactly as in the host app, e.g.:

```vb
Result = MyInput * Factor()
If Temperature > 100 Then Alarm = True
```

Compiler defaults are lenient (`Option Strict Off`, `Option Explicit On`,
`Imports System` + `System.Math`) and can be overridden per test.

## Build

```sh
dotnet build
dotnet test          # unit tests
```

## Usage

```sh
# Run a formula against a JSON test config (paths may live in the config):
dotnet run --project src/FormulaTester.Cli -- run --config samples/sample.test.json

# Or point at files directly (just run + print outputs, no assertions):
dotnet run --project src/FormulaTester.Cli -- run \
    --formula samples/sample.vbfx --manifest samples/api.csv

# Run a whole collection of formulas (see "Testing a collection" below):
dotnet run --project src/FormulaTester.Cli -- run --suite samples/suite.json
dotnet run --project src/FormulaTester.Cli -- run --dir  samples/batch

# Which inputs/functions/triggers does a formula reference? (static analysis)
dotnet run --project src/FormulaTester.Cli -- analyze --formula samples/trigger.vbfx --manifest samples/api.csv

# Machine-readable result for tooling (works on run and analyze):
dotnet run --project src/FormulaTester.Cli -- run --config samples/sample.test.json --json

# Export/commit formulas to the original app's Access database (Windows + ACE driver):
dotnet run --project src/FormulaTester.Cli -- export --db app.accdb --meta-columns CATEGORY --out records.json
dotnet run --project src/FormulaTester.Cli -- commit --db app.accdb --id 101 --formula edited.vbfx

# Generate a stub test config listing every input/function/output:
dotnet run --project src/FormulaTester.Cli -- scaffold --manifest samples/api.csv --out my.test.json

# See the exact generated harness (with the formula region marked):
dotnet run --project src/FormulaTester.Cli -- run --config samples/sample.test.json --show-source
```

CLI flags (`--formula`, `--manifest`) override the paths in the config. Paths
inside a config are resolved relative to the config file.

### Exit codes
| Code | Meaning |
|------|---------|
| `0`  | Ran successfully; all expectations passed (or none given) |
| `1`  | Error — bad arguments, compile error, or runtime error |
| `2`  | Ran successfully, but an expectation did not match |

## Testing process triggers (side effects)

Sometimes a formula's real "output" isn't a value — it **triggers another
process or script**. Declare that trigger as a `sub` in the manifest:

```csv
sub,RunProcess,,path:String
sub,SendAlert,,message:String|level:Integer
```

The tool mocks each `sub` so it **doesn't actually run anything** — instead it
**records every call with its arguments, in order**. After the run you get a
trace, so you can confirm the right trigger fired with the right inputs:

```vb
' formula
If Temperature > 100 Then
    SendAlert("Overheating: " & Label, 2)
    RunProcess("shutdown.bat")
End If
```
```
Trigger calls (2):
  1. SendAlert("Overheating: Widget", 2)
  2. RunProcess("shutdown.bat")
```

Triggers need nothing in the test config — just mock the inputs/functions that
drive the branch you want to exercise. The trace appears in single runs and,
indented per case, in `--suite` / `--dir` runs. Calls made *before* a later
runtime error are still captured.

## Testing a collection of formulas

Two ways to test many formulas at once. Both print a per-case summary and return
an aggregate exit code (`1` if any case errored, else `2` if any expectation
failed, else `0`).

### 1. Folder of standalone configs — `--dir`

Drop one `*.test.json` (same schema as a single test) per case into a folder and
run them all. Paths inside each config resolve relative to that file. Best when
you have a **library of distinct formulas**, one case each.

```sh
formulatest run --dir tests/
```
```
PASS   discount.test.json
PASS   overheat.test.json

2 passed, 0 failed, 0 errored  (of 2)
```

### 2. Suite file — `--suite`

A single JSON with a shared `manifest`, optional `defaults`, and a `tests` array.
Each test is **merged over `defaults`** (test values win per key), so you only
write what changes. Good for grouping related cases — including the **same
formula under several scenarios**.

```json
{
  "manifest": "api.csv",
  "defaults": {
    "inputs":    { "MyInput": 1.0, "Temperature": 20, "Label": "Widget" },
    "functions": { "Factor": [1.0], "Scale": 1.0 }
  },
  "tests": [
    { "name": "overheat path", "formula": "sample.vbfx",
      "inputs": { "Temperature": 120 }, "functions": { "Factor": [2.0] },
      "expect": { "Result": 2.0, "Alarm": true, "Status": "OVERHEAT: Widget" } },

    { "name": "normal path", "formula": "sample.vbfx",
      "inputs": { "Temperature": 20 },
      "expect": { "Alarm": false, "Status": "OK: Widget" } },

    { "name": "discount formula", "formula": "discount.vbfx",
      "inputs": { "MyInput": 50 }, "functions": { "Factor": [0.9] },
      "expect": { "Result": 45.0 } }
  ]
}
```
```
PASS   overheat path
PASS   normal path
PASS   discount formula

3 passed, 0 failed, 0 errored  (of 3)
```

Each test may set `name`, `formula`, `manifest` (overrides the suite-level one),
`inputs`, `functions`, `expect`, and `options`. Manifests are parsed once and
cached across the run. Paths resolve relative to the suite file; a `--manifest`
flag on the command line overrides them all.

## Install as a global tool (optional)

```sh
dotnet pack src/FormulaTester.Cli -o ./nupkg
dotnet tool install --global --add-source ./nupkg FormulaTester
formulatest run --config samples/sample.test.json
```

## Manifest format (CSV)

Columns: `kind,name,type,params`

- `kind` — `input` | `output` | `function` | `sub`
- `type` — VB type (`Double`, `Boolean`, `String`, `Integer`, …); for a
  function this is the **return type**; ignored for `sub`
- `params` — functions and subs: `pname:ptype` entries separated by `|` (empty
  otherwise)

A **`sub`** is a void trigger — something that, in production, *does* something
(launches a process, runs a script) rather than returning a value. See
[Testing process triggers](#testing-process-triggers-side-effects).

A header row (first cell `kind`) is optional. Example:

```csv
kind,name,type,params
input,MyInput,Double,
input,Temperature,Double,
output,Result,Double,
output,Alarm,Boolean,
function,Factor,Double,
function,Scale,Double,value:Double
```

## Test config (JSON)

```json
{
  "formula": "sample.vbfx",
  "manifest": "api.csv",
  "inputs":   { "MyInput": 3.0, "Temperature": 120, "Label": "Widget" },
  "functions":{ "Factor": [2.0, 2.5, 3.0], "Scale": 1.0 },
  "expect":   { "Result": 6.0, "Alarm": true, "Status": "OVERHEAT: Widget" },
  "options":  { "optionStrict": "Off", "imports": ["System", "System.Math"] }
}
```

- **inputs** — mock values for inputs; converted to each input's manifest type.
- **functions** — mocked return values. A list is a **sequence** (one value per
  successive call; clamps to the last value once exhausted); a scalar is a
  single-element sequence.
- **expect** — optional. When present, each output is asserted (numeric
  comparisons use a small tolerance). Omit it to just print outputs.
- **options** — optional compiler overrides; sensible lenient defaults apply.

## Access database export / commit

`export` reads formula rows from the original app's Access database and emits
them as JSON (the same shape the Python orchestrator's organizer consumes);
`commit` writes one edited formula back.

```sh
formulatest export --db app.accdb --meta-columns CATEGORY --out records.json
formulatest commit --db app.accdb --id 101 --formula edited.vbfx
```

- Schema defaults: table **`TABLES`**, script column **`FORMULA`** (override with
  `--table` / `--column`). The **id column** defaults to the table's primary key
  (auto-detected); pass `--id-column` when there's no PK — `commit` needs a key.
- `--meta-columns A,B` pulls extra columns into each record's `metadata` (for
  directory organization downstream).
- `commit` makes a timestamped `.bak_*` copy first (disable with `--no-backup`)
  and runs in a transaction. **Close the app first** — Access locks the file.
- Requires the **Microsoft Access Database Engine (ACE)** provider installed,
  bitness matching the process (x64). This is why the tool targets
  `net10.0-windows`.

## Two-layer architecture (engine + orchestrator)

This .NET tool is the **engine** — it does the work that needs the VB compiler:
compile, run, and statically analyse formulas. Surrounding workflow (organizing
formulas into directories from metadata, batch automation, and exporting /
committing formulas to the original app's Access database) lives in a separate
**Python orchestrator** under [`orchestrator/`](orchestrator/), which drives this
engine over a subprocess boundary using the `--json` output mode and the
`analyze` command. Access I/O is intentionally kept on the .NET side (the ACE
driver is far less painful there); see the orchestrator README for the seam.

## Project layout

```
src/FormulaTester.Cli/
  Manifest/      CSV manifest model + reader
  Config/        JSON test-config model + reader
  Common/        VB type resolution + JSON value conversion
  Codegen/       HarnessGenerator (wraps formula, records line map)
  Compilation/   VbCompiler (Roslyn) + FormulaRunner (reflection)
  Running/       TestPipeline (generate -> compile -> run -> evaluate one case)
  Reporting/     ResultReporter (single run) + SuiteReporter (collection summary)
  Program.vb     CLI entry point (run [--config|--suite|--dir] / scaffold)
tests/FormulaTester.Tests/   unit tests
samples/         api.csv, sample.vbfx, sample.test.json
```

## Limitations / future work

- Mocked functions ignore their arguments (a call still advances the sequence).
  Argument-aware or expression-based returns could be added to the config later.
- No capturing/asserting of function call counts or arguments yet.
- No file-watch mode for rapid re-runs.
