"""Thin wrapper over the .NET `formulatest` CLI.

Every call shells out to the engine and exchanges JSON, so the two halves stay
loosely coupled and independently testable. Point the wrapper at a faster engine
(a built exe or `dotnet <dll>`) via the ``FORMULATEST_CMD`` environment variable
or the ``command`` argument; the default uses ``dotnet run`` on the CLI project.
"""

from __future__ import annotations

import json
import os
import shlex
import subprocess
from pathlib import Path
from typing import Optional, Sequence


class EngineError(RuntimeError):
    """Raised when the engine fails to run or returns output we can't parse."""


def _default_command() -> list[str]:
    """`dotnet run` on the CLI project, resolved relative to this file."""
    repo_root = Path(__file__).resolve().parents[2]
    proj = repo_root / "src" / "FormulaTester.Cli"
    return ["dotnet", "run", "--project", str(proj), "--"]


class FormulaEngine:
    def __init__(self, command: Optional[Sequence[str]] = None) -> None:
        if command is not None:
            self.command = list(command)
        elif os.environ.get("FORMULATEST_CMD"):
            self.command = shlex.split(os.environ["FORMULATEST_CMD"])
        else:
            self.command = _default_command()

    # -- public API ---------------------------------------------------------

    def run(
        self,
        config: str | os.PathLike,
        formula: Optional[str | os.PathLike] = None,
        manifest: Optional[str | os.PathLike] = None,
    ) -> dict:
        """Run one test config; returns the engine's JSON result dict.

        The result always parses regardless of pass/fail/compile/runtime status
        (``status`` is one of pass | fail | compileError | runtimeError).
        """
        args = ["run", "--config", str(config), "--json"]
        if formula is not None:
            args += ["--formula", str(formula)]
        if manifest is not None:
            args += ["--manifest", str(manifest)]
        return self._json(args)

    def analyze(
        self,
        formula: str | os.PathLike,
        manifest: str | os.PathLike,
    ) -> dict:
        """Static analysis: which inputs/functions/outputs/subs the formula uses."""
        args = ["analyze", "--formula", str(formula), "--manifest", str(manifest), "--json"]
        return self._json(args)

    def export_db(
        self,
        db: str | os.PathLike,
        table: Optional[str] = None,
        column: Optional[str] = None,
        id_column: Optional[str] = None,
        name_column: Optional[str] = None,
        meta_columns: Optional[Sequence[str]] = None,
    ) -> dict:
        """Read formula rows from the Access DB; returns the {"formulas": [...]} dict."""
        args = ["export", "--db", str(db)]
        if table:
            args += ["--table", table]
        if column:
            args += ["--column", column]
        if id_column:
            args += ["--id-column", id_column]
        if name_column:
            args += ["--name-column", name_column]
        if meta_columns:
            args += ["--meta-columns", ",".join(meta_columns)]
        return self._json(args)

    def commit_db(
        self,
        db: str | os.PathLike,
        record_id: str,
        formula_file: str | os.PathLike,
        table: Optional[str] = None,
        column: Optional[str] = None,
        id_column: Optional[str] = None,
        no_backup: bool = False,
    ) -> str:
        """Write one formula file back to the Access DB; returns the engine's status line."""
        args = ["commit", "--db", str(db), "--id", str(record_id), "--formula", str(formula_file)]
        if table:
            args += ["--table", table]
        if column:
            args += ["--column", column]
        if id_column:
            args += ["--id-column", id_column]
        if no_backup:
            args += ["--no-backup"]
        return self._text(args)

    # -- internals ----------------------------------------------------------

    def _json(self, args: Sequence[str]) -> dict:
        proc = self._invoke(args)
        text = proc.stdout.strip()
        if not text:
            raise EngineError(
                f"engine produced no output (exit {proc.returncode}).\n{proc.stderr.strip()}"
            )
        try:
            return json.loads(text)
        except json.JSONDecodeError as exc:
            raise EngineError(
                f"could not parse engine JSON (exit {proc.returncode}): {exc}\n"
                f"stdout:\n{text}\nstderr:\n{proc.stderr.strip()}"
            ) from exc

    def _text(self, args: Sequence[str]) -> str:
        proc = self._invoke(args)
        if proc.returncode != 0:
            raise EngineError(
                f"engine command failed (exit {proc.returncode}): "
                f"{proc.stderr.strip() or proc.stdout.strip()}"
            )
        return proc.stdout.strip()

    def _invoke(self, args: Sequence[str]) -> subprocess.CompletedProcess:
        try:
            return subprocess.run(
                [*self.command, *args],
                capture_output=True,
                text=True,
            )
        except FileNotFoundError as exc:
            raise EngineError(
                f"could not launch the engine: {exc}. "
                f"Set FORMULATEST_CMD or pass command=... (current: {self.command!r})."
            ) from exc
