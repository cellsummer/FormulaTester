"""Python orchestrator for the VB.NET formula tester.

The .NET CLI (`formulatest`) is the *engine*: it compiles, runs, and statically
analyses VB.NET formula code (the things that need Roslyn). This package is the
*orchestrator* around it — it organizes formulas into directories from metadata,
drives batch testing, and (once wired) exports/commits formulas to the original
Access database.

Layers:
  engine    -> thin subprocess wrapper over the .NET CLI, exchanging JSON
  db        -> FormulaStore interface; Access I/O is a stub seam for now
  organize  -> metadata-driven directory layout (pure, fully testable)
"""

from .engine import FormulaEngine, EngineError
from .db import FormulaRecord, FormulaStore, AccessStore, StubAccessStore, JsonDirStore
from .organize import target_relpath, materialize_workspace

__all__ = [
    "FormulaEngine",
    "EngineError",
    "FormulaRecord",
    "FormulaStore",
    "AccessStore",
    "StubAccessStore",
    "JsonDirStore",
    "target_relpath",
    "materialize_workspace",
]
