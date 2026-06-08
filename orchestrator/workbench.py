#!/usr/bin/env python3
"""Formula workbench — orchestrates the .NET formula engine plus formula storage.

Subcommands:
  organize  --records <json> --manifest <csv> --out <dir>   lay out formulas by metadata
  analyze   --formula <vbfx> --manifest <csv>               which inputs/funcs a formula uses
  test      --config <json>                                 run one test via the engine
  export    --db <accdb> --out <dir>                        (stub) read formulas from Access
  commit    --db <accdb> --id <id> --formula <vbfx>         (stub) write a formula back

`organize`/`analyze`/`test` are fully wired. `export`/`commit` are stubs until the
Access schema is provided (see formula_workbench/db.py).
"""

from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path

from formula_workbench import (
    AccessStore,
    EngineError,
    FormulaEngine,
    JsonDirStore,
    materialize_workspace,
)


def cmd_organize(args: argparse.Namespace) -> int:
    store = JsonDirStore(args.records)
    records = store.export()
    written = materialize_workspace(records, args.out, args.manifest, layout=args.layout)
    print(f"Materialized {len(written)} formula(s) under {args.out}:")
    for path in written:
        print(f"  {path}")
    return 0


def cmd_analyze(args: argparse.Namespace) -> int:
    engine = FormulaEngine()
    report = engine.analyze(args.formula, args.manifest)
    for key in ("inputs", "outputs", "functions", "subs", "unknown"):
        values = report.get(key, [])
        print(f"{key:10}: {', '.join(values) if values else '(none)'}")
    return 0


def cmd_test(args: argparse.Namespace) -> int:
    engine = FormulaEngine()
    result = engine.run(args.config)
    status = result.get("status")
    print(f"{result.get('name')}: {status}")
    for exp in result.get("expectations", []):
        flag = "PASS" if exp["pass"] else "FAIL"
        print(f"  {flag} {exp['name']}: actual={exp['actual']} expected={exp['expected']}")
    for call in result.get("triggers", []):
        print(f"  [trigger] {call}")
    # Map engine status to a process exit code.
    return {"pass": 0, "fail": 2}.get(status, 1)


def cmd_export(args: argparse.Namespace) -> int:
    store = AccessStore(
        args.db,
        table=args.table,
        column=args.column,
        id_column=args.id_column,
        meta_columns=args.meta_columns.split(",") if args.meta_columns else None,
    )
    try:
        records = store.export()
    except EngineError as exc:
        print(f"export failed: {exc}", file=sys.stderr)
        return 1

    payload = {
        "formulas": [
            {"id": r.id, "name": r.name, "script": r.script,
             "inputs": r.inputs, "outputs": r.outputs, "metadata": r.metadata}
            for r in records
        ]
    }
    text = json.dumps(payload, indent=2)
    if args.out:
        Path(args.out).write_text(text, encoding="utf-8")
        print(f"Exported {len(records)} formula(s) to {args.out}")
    else:
        print(text)
    return 0


def cmd_commit(args: argparse.Namespace) -> int:
    store = AccessStore(args.db, table=args.table, column=args.column, id_column=args.id_column)
    try:
        script = Path(args.formula).read_text(encoding="utf-8")
        store.commit(args.id, script)
    except EngineError as exc:
        print(f"commit failed: {exc}", file=sys.stderr)
        return 1
    print(f"Committed formula id={args.id} to {args.db}")
    return 0


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(prog="workbench", description=__doc__,
                                     formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="command", required=True)

    p = sub.add_parser("organize", help="lay out formulas into directories by metadata")
    p.add_argument("--records", required=True, help="JSON file of formula records")
    p.add_argument("--manifest", required=True, help="api.csv manifest path")
    p.add_argument("--out", required=True, help="workspace output directory")
    p.add_argument("--layout", default="{category}/{name}", help="path template")
    p.set_defaults(func=cmd_organize)

    p = sub.add_parser("analyze", help="report which inputs/functions a formula references")
    p.add_argument("--formula", required=True)
    p.add_argument("--manifest", required=True)
    p.set_defaults(func=cmd_analyze)

    p = sub.add_parser("test", help="run one test config through the engine")
    p.add_argument("--config", required=True)
    p.set_defaults(func=cmd_test)

    p = sub.add_parser("export", help="export formulas from the Access DB (via the engine)")
    p.add_argument("--db", required=True)
    p.add_argument("--out", help="write records JSON here (otherwise stdout)")
    p.add_argument("--table", help="formulas table (engine default: TABLES)")
    p.add_argument("--column", help="script column (engine default: FORMULA)")
    p.add_argument("--id-column", dest="id_column", help="key column (default: primary key)")
    p.add_argument("--meta-columns", dest="meta_columns", help="comma-separated metadata columns")
    p.set_defaults(func=cmd_export)

    p = sub.add_parser("commit", help="commit a formula back to the Access DB (via the engine)")
    p.add_argument("--db", required=True)
    p.add_argument("--id", required=True)
    p.add_argument("--formula", required=True)
    p.add_argument("--table", help="formulas table (engine default: TABLES)")
    p.add_argument("--column", help="script column (engine default: FORMULA)")
    p.add_argument("--id-column", dest="id_column", help="key column (default: primary key)")
    p.set_defaults(func=cmd_commit)

    return parser


def main(argv: list[str] | None = None) -> int:
    args = build_parser().parse_args(argv)
    return args.func(args)


if __name__ == "__main__":
    raise SystemExit(main())
