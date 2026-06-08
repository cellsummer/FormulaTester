"""Formula storage abstraction.

The real source is the original app's Access (.accdb) database. That I/O is a
**stub seam** for now (``StubAccessStore``) — it will be implemented via the
.NET engine's ``export`` / ``commit`` subcommands once the Access schema (table
+ column names) is known, since the ACE driver is far less painful from .NET.

``JsonDirStore`` is a working, dependency-free implementation backed by a JSON
file, so the organizer and the whole orchestration flow are runnable and
testable today without Access.
"""

from __future__ import annotations

import json
import tempfile
from abc import ABC, abstractmethod
from dataclasses import dataclass, field
from pathlib import Path
from typing import Iterable, Optional, Sequence


@dataclass
class FormulaRecord:
    """One formula as stored in the source app."""

    id: str
    name: str
    script: str
    # Optional declared I/O (the app may export these alongside the script).
    inputs: list[str] = field(default_factory=list)
    outputs: list[str] = field(default_factory=list)
    # Arbitrary metadata used to organize formulas into directories (e.g. category).
    metadata: dict = field(default_factory=dict)


class FormulaStore(ABC):
    """Read formulas from, and commit edits back to, the source of truth."""

    @abstractmethod
    def export(self) -> Iterable[FormulaRecord]:
        ...

    @abstractmethod
    def commit(self, record_id: str, script: str) -> None:
        ...


class StubAccessStore(FormulaStore):
    """Placeholder for the Access (.accdb) store — not wired yet.

    Once the schema is known, back these methods with the .NET engine:
        formulatest export --db <db> --out <workspace>
        formulatest commit --db <db> --id <id> --formula <file> --backup
    """

    _GUIDANCE = (
        "Access export/commit is not implemented yet. Provide the schema "
        "(table name + columns for id, script, and metadata), then wire these "
        "to the .NET engine's `export`/`commit` subcommands. Back up the .accdb "
        "and close the app before committing."
    )

    def __init__(self, db_path: str | Path) -> None:
        self.db_path = Path(db_path)

    def export(self) -> Iterable[FormulaRecord]:
        raise NotImplementedError(f"{self._GUIDANCE} (db: {self.db_path})")

    def commit(self, record_id: str, script: str) -> None:
        raise NotImplementedError(f"{self._GUIDANCE} (db: {self.db_path})")


class AccessStore(FormulaStore):
    """Access (.accdb) store backed by the .NET engine's `export`/`commit` commands.

    The engine does the actual OleDb/ACE work; this just marshals to/from it. Schema
    defaults match the engine (table ``TABLES``, script column ``FORMULA``); override
    as needed. ``meta_columns`` are pulled into each record's metadata for organizing.
    """

    def __init__(
        self,
        db_path: str | Path,
        engine: "FormulaEngine | None" = None,
        table: Optional[str] = None,
        column: Optional[str] = None,
        id_column: Optional[str] = None,
        name_column: Optional[str] = None,
        meta_columns: Optional[Sequence[str]] = None,
    ) -> None:
        from .engine import FormulaEngine

        self.db_path = Path(db_path)
        self.engine = engine or FormulaEngine()
        self.table = table
        self.column = column
        self.id_column = id_column
        self.name_column = name_column
        self.meta_columns = list(meta_columns) if meta_columns else None

    def export(self) -> list[FormulaRecord]:
        data = self.engine.export_db(
            self.db_path,
            table=self.table,
            column=self.column,
            id_column=self.id_column,
            name_column=self.name_column,
            meta_columns=self.meta_columns,
        )
        return [
            FormulaRecord(
                id=str(r["id"]),
                name=r.get("name", str(r["id"])),
                script=r.get("script", ""),
                inputs=list(r.get("inputs", [])),
                outputs=list(r.get("outputs", [])),
                metadata=dict(r.get("metadata", {})),
            )
            for r in data.get("formulas", [])
        ]

    def commit(self, record_id: str, script: str) -> None:
        # The engine commit takes a file; stage the script to a temp .vbfx.
        with tempfile.NamedTemporaryFile("w", suffix=".vbfx", delete=False, encoding="utf-8") as fh:
            fh.write(script)
            temp_path = fh.name
        try:
            self.engine.commit_db(
                self.db_path,
                record_id,
                temp_path,
                table=self.table,
                column=self.column,
                id_column=self.id_column,
            )
        finally:
            Path(temp_path).unlink(missing_ok=True)


class JsonDirStore(FormulaStore):
    """A local store backed by a JSON file of records — for testing/demos."""

    def __init__(self, json_path: str | Path) -> None:
        self.json_path = Path(json_path)

    def export(self) -> list[FormulaRecord]:
        data = json.loads(self.json_path.read_text(encoding="utf-8"))
        records = data["formulas"] if isinstance(data, dict) else data
        return [
            FormulaRecord(
                id=str(r["id"]),
                name=r["name"],
                script=r.get("script", ""),
                inputs=list(r.get("inputs", [])),
                outputs=list(r.get("outputs", [])),
                metadata=dict(r.get("metadata", {})),
            )
            for r in records
        ]

    def commit(self, record_id: str, script: str) -> None:
        data = json.loads(self.json_path.read_text(encoding="utf-8"))
        records = data["formulas"] if isinstance(data, dict) else data
        for r in records:
            if str(r["id"]) == str(record_id):
                r["script"] = script
                break
        else:
            raise KeyError(f"no formula with id {record_id!r}")
        self.json_path.write_text(json.dumps(data, indent=2), encoding="utf-8")
