"""Metadata-driven directory layout for exported formulas.

Pure logic (plus filesystem writes) — no engine or database needed, so it is
fully unit-testable. Given exported records and a path template referencing their
metadata, it lays out a workspace of ``.vbfx`` formulas with starter test
configs ready for the engine.
"""

from __future__ import annotations

import json
import re
from pathlib import Path
from typing import Iterable

from .db import FormulaRecord

_UNSAFE = re.compile(r"[^A-Za-z0-9._-]+")


def _sanitize(part: str) -> str:
    """Make a single path segment filesystem-safe (no separators or odd chars)."""
    cleaned = _UNSAFE.sub("_", (part or "").strip()).strip("._")
    return cleaned or "_"


def target_relpath(record: FormulaRecord, layout: str = "{category}/{name}") -> str:
    """Resolve a record to a relative directory path using its metadata.

    ``layout`` is a ``str.format`` template; available keys are the record's
    metadata plus ``name`` and ``id``. Missing keys fall back to "uncategorized".
    Every segment is sanitized.
    """
    keys = {"name": record.name, "id": record.id, **record.metadata}

    class _Default(dict):
        def __missing__(self, key):  # noqa: D401 - format fallback
            return "uncategorized"

    formatted = layout.format_map(_Default(keys))
    segments = [_sanitize(s) for s in formatted.replace("\\", "/").split("/") if s]
    return "/".join(segments)


def _starter_config(record: FormulaRecord, formula_filename: str, manifest_rel: str) -> dict:
    """A minimal test config stub for one formula (inputs/functions left for the user)."""
    return {
        "formula": formula_filename,
        "manifest": manifest_rel,
        "inputs": {name: 0 for name in record.inputs},
        "functions": {},
        "expect": {name: 0 for name in record.outputs},
    }


def materialize_workspace(
    records: Iterable[FormulaRecord],
    root: str | Path,
    manifest_path: str | Path,
    layout: str = "{category}/{name}",
) -> list[Path]:
    """Write each record's formula + a starter test config under ``root``.

    Returns the list of written ``.vbfx`` paths. The manifest is referenced by a
    relative path from each formula's directory, so the engine can be pointed at
    the workspace directly.
    """
    root = Path(root)
    manifest_path = Path(manifest_path).resolve()
    written: list[Path] = []

    for record in records:
        rel = target_relpath(record, layout)
        target_dir = root / rel
        target_dir.mkdir(parents=True, exist_ok=True)

        formula_name = f"{_sanitize(record.name)}.vbfx"
        formula_file = target_dir / formula_name
        formula_file.write_text(record.script, encoding="utf-8")

        manifest_rel = _relpath(manifest_path, target_dir)
        config = _starter_config(record, formula_name, manifest_rel)
        (target_dir / f"{_sanitize(record.name)}.test.json").write_text(
            json.dumps(config, indent=2), encoding="utf-8"
        )
        written.append(formula_file)

    return written


def _relpath(target: Path, start: Path) -> str:
    """POSIX-style relative path from ``start`` to ``target`` (forward slashes)."""
    import os

    return Path(os.path.relpath(target, start)).as_posix()
