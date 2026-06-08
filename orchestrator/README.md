# Formula Workbench (Python orchestrator)

A thin Python layer around the .NET `formulatest` **engine**. The engine does the
things that need Roslyn (compile, run, statically analyse VB.NET formulas); this
layer does the orchestration: organizing formulas into directories from metadata,
batch-driving tests, and — once wired — exporting/committing formulas to the
original app's Access database.

```
Python orchestrator (this)            .NET engine (../src/FormulaTester.Cli)
  organize   ── metadata ─► workspace
  analyze ───────────────────────────►  formulatest analyze --json
  test ──────────────────────────────►  formulatest run --json
  export/commit ─────────────────────►  formulatest export/commit  (Access via ACE)
```

The split is deliberate: Access I/O will live in the **.NET** engine (the ACE
driver is far less painful there), and Python calls it. The two halves talk over
a subprocess boundary exchanging JSON, so each is independently testable.

## Layout

```
formula_workbench/
  engine.py      subprocess wrapper over the .NET CLI (run, analyze)
  db.py          FormulaStore interface; StubAccessStore (seam) + JsonDirStore (local)
  organize.py    metadata-driven directory layout (pure, fully tested)
workbench.py     CLI: organize | analyze | test | export(stub) | commit(stub)
sample/          formulas.json demo records for JsonDirStore
tests/           unittest suite for the organizer (no engine/DB needed)
```

## Requirements

- Python 3.10+
- The .NET engine reachable. By default the wrapper runs
  `dotnet run --project ../src/FormulaTester.Cli --`. For speed, build the tool
  and point at it:

  ```sh
  setx FORMULATEST_CMD "dotnet C:\path\to\formulatest.dll"   # Windows
  export FORMULATEST_CMD="formulatest"                        # if installed as a tool
  ```

## Usage

```sh
# Organize exported formulas into <category>/<name>/ with starter test configs:
python workbench.py organize --records sample/formulas.json \
    --manifest ../samples/api.csv --out ./workspace --layout "{category}/{name}"

# Which inputs/functions/triggers does a formula reference? (-> engine)
python workbench.py analyze --formula ./workspace/safety/overheat_check/overheat_check.vbfx \
    --manifest ../samples/api.csv

# Run a test config through the engine (exit 0 pass / 2 fail / 1 error):
python workbench.py test --config ../samples/sample.test.json

# Export formulas from the Access DB, then organize them by metadata:
python workbench.py export --db app.accdb --meta-columns CATEGORY --out records.json
python workbench.py organize --records records.json --manifest ../samples/api.csv --out ./workspace

# Commit an edited formula back to the DB (backup-first, transactional):
python workbench.py commit --db app.accdb --id 101 --formula ./workspace/safety/x/x.vbfx
```

## Run the tests

```sh
cd orchestrator
set PYTHONPATH=%CD%          # Windows;  export PYTHONPATH=$PWD on bash
python tests/test_organize.py -v
```

## The Access store (`export` / `commit`)

`db.py` defines `FormulaStore` with `export()` / `commit()`. **`AccessStore`** is
wired: it shells out to the engine's `export`/`commit` commands, which do the
OleDb/ACE work. (`StubAccessStore` is kept only as a reference; `JsonDirStore`
remains for local, DB-free testing.)

Schema defaults match the engine — table **`TABLES`**, script column
**`FORMULA`**. Override with `--table` / `--column`. The **id column** defaults
to the table's primary key (auto-detected); pass `--id-column` if there's no PK —
`commit` needs a key to target the row. Pull extra columns into each record's
metadata with `--meta-columns A,B` so `organize` can lay them out by, say,
`CATEGORY`.

Requirements for the DB commands to actually run:
- The **Microsoft Access Database Engine (ACE OLEDB provider)** installed, with
  bitness matching the engine process (x64).
- For `commit`: a key column, and the app **closed** (Access locks the file).
  A timestamped `.bak_*` copy is made automatically unless you pass `--no-backup`.
