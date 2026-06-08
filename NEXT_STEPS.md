# Next steps — continuing the Access database integration

This captures exactly where things stand and what to do when you have the
database specifics, so you (or future-you) can pick up without re-deriving
context.

## Where things stand (done + verified)

Core engine (.NET, `src/FormulaTester.Cli`, targets `net10.0-windows`):
- `run` — wrap / mock / compile / run a formula; assert outputs. Single test,
  `--suite`, `--dir`, and `--json` modes. (18 unit tests green.)
- `analyze` — Roslyn static analysis: which inputs/functions/outputs/triggers a
  formula references, plus unknown identifiers.
- `scaffold` — stub a test config from a manifest.
- Trigger (`sub`) mocks that record + trace each call with arguments.
- `export` / `commit` — Access (.accdb) read/write via the ACE OLEDB provider.
  **Code complete and compiles, but NOT run against a real database here.**

Python orchestrator (`orchestrator/`):
- `organize` (metadata → directories), `analyze`, `test` — fully wired & tested
  (5 unit tests green).
- `AccessStore` shells out to the engine's `export`/`commit`. Wired, not yet run
  against a real DB.

What has NOT been exercised: the live Access round-trip — this environment has
no ACE driver and no `.accdb`.

## What I need from the database to finish

1. **Primary key / identifier column** of table `TABLES`.
   - If it has a real primary key, `export`/`commit` auto-detect it — you may not
     need to supply anything.
   - If not, you must pass `--id-column <name>`; `commit` refuses to run without a
     key (so it can't update the wrong/all rows).
   - If the row is identified by **multiple columns** (composite key), that's not
     supported yet — see "Deferred" below.
2. **Name column** (optional) — used to name exported `.vbfx` files. Defaults to
   the id value if omitted (`--name-column <name>`).
3. **Metadata columns** to organize by (optional) — e.g. `CATEGORY`. Pass
   `--meta-columns A,B`; they land in each record's `metadata` for `organize`.
4. Confirm the script column is **`FORMULA`** and table is **`TABLES`** (current
   defaults), or note the real names for `--column` / `--table`.

## Step-by-step continuation

Prereqs on the Windows machine:
- Install the **Microsoft Access Database Engine (ACE OLEDB)**, x64 to match the
  engine process. (If 32-bit Office is installed, there can be a bitness clash —
  see Risks.)
- **Close the app** that owns the `.accdb` (Access locks the file).
- Work on a **copy** of the database first.

1. **Smoke-test export (read-only, safe):**
   ```sh
   dotnet run --project src/FormulaTester.Cli -- export --db <copy.accdb> --meta-columns <CATEGORY> --out records.json
   ```
   Inspect `records.json`: confirm `id`, `name`, `script`, `metadata` look right.
   - If you hit "Column [FORMULA] not found" → fix `--column`.
   - If `id` is a sequential number rather than a real key → the table has no
     detectable PK; find the key column and use `--id-column`.
   - If it can't open the DB → ACE not installed / bitness mismatch (see Risks).

2. **Round-trip one formula through the workbench:**
   ```sh
   cd orchestrator && set PYTHONPATH=%CD%
   python workbench.py export   --db <copy.accdb> --meta-columns <CATEGORY> --out records.json
   python workbench.py organize --records records.json --manifest ..\samples\api.csv --out .\workspace
   # edit a formula under .\workspace, then test it:
   python workbench.py test --config .\workspace\<cat>\<name>\<name>.test.json
   ```

3. **Test commit on the COPY (writes!):**
   ```sh
   dotnet run --project src/FormulaTester.Cli -- commit --db <copy.accdb> --id <key-value> --formula <edited.vbfx>
   ```
   Confirm: a `.bak_*` file appears next to the DB, "Committed 1 row(s)" prints,
   and reopening the app shows the change. A timestamped backup is made unless
   `--no-backup`.

4. **Only then** point at the real database.

## Where the code lives (for edits)

- Access I/O: `src/FormulaTester.Cli/Database/AccessFormulaStore.vb`
  - `Export` / `Commit` / `GetPrimaryKey` / `OpenConnection` (provider list +
    connection string) / `CoerceId` (numeric vs text key binding).
- CLI commands: `ExportDbCommand` / `CommitDbCommand` in
  `src/FormulaTester.Cli/Program.vb` (defaults `DefaultTable` / `DefaultScriptColumn`).
- Python: `orchestrator/formula_workbench/db.py` (`AccessStore`),
  `orchestrator/formula_workbench/engine.py` (`export_db` / `commit_db`).

## Likely adjustments once you see real data

- **Default id column:** if `TABLES` has a fixed key name, set it as the default
  in `CommitDbCommand`/`ExportDbCommand` so you don't pass `--id-column` each time.
- **Key type:** `CoerceId` binds numeric-looking ids as `Long`, else text. If the
  key is text but numeric-looking (e.g. zero-padded codes), force text there.
- **Provider version:** `AccessFormulaStore.Providers` tries ACE 12 then 16. Add/
  reorder if your installed provider differs.
- **`.mdb` vs `.accdb`:** ACE handles both; no change expected.

## Deferred / not built (decide later)

- **Composite or non-column key** for `commit` (a `--where` clause option).
- **Reference detection feeding the manifest:** use `analyze` output to populate
  each exported record's `inputs`/`outputs` (currently emitted empty) so
  generated `test.json` stubs pre-fill the right inputs.
- **`expectCalls` assertions** on triggers (today triggers are trace-only).
- **Concurrency/locking** beyond "close the app first."

## Risks to keep in mind

- **ACE bitness:** the provider must match the process. Symptom: "provider not
  registered" / can't open DB. Fix: install x64 ACE, or run the engine x86.
- **File locks:** Access holds the file open; commit will fail or corrupt if the
  app is running. Always close it.
- **No cross-process transaction:** the tool's transaction protects its own
  write, not concurrent edits by the app. Back up; work offline.
