"""Unit tests for the metadata-driven organizer (no engine/DB required).

Run from the orchestrator/ directory:  python -m unittest discover tests
"""

import json
import tempfile
import unittest
from pathlib import Path

from formula_workbench import FormulaRecord, JsonDirStore
from formula_workbench.organize import target_relpath, materialize_workspace


class TargetRelpathTests(unittest.TestCase):
    def test_uses_metadata_in_layout(self):
        rec = FormulaRecord(id="1", name="overheat_check", script="",
                            metadata={"category": "safety"})
        self.assertEqual(target_relpath(rec), "safety/overheat_check")

    def test_missing_metadata_falls_back(self):
        rec = FormulaRecord(id="1", name="x", script="", metadata={})
        self.assertEqual(target_relpath(rec), "uncategorized/x")

    def test_sanitizes_unsafe_segments(self):
        rec = FormulaRecord(id="1", name="a/b c", script="",
                            metadata={"category": "we:ird"})
        rel = target_relpath(rec)
        self.assertNotIn(":", rel)
        # The space/slash in the name collapse to safe characters.
        self.assertTrue(rel.startswith("we_ird/"))


class MaterializeWorkspaceTests(unittest.TestCase):
    def setUp(self):
        self.records = [
            FormulaRecord(id="101", name="overheat_check",
                          script="Result = MyInput * 2\n",
                          inputs=["MyInput"], outputs=["Result"],
                          metadata={"category": "safety"}),
            FormulaRecord(id="102", name="apply_discount",
                          script="Result = MyInput\n",
                          inputs=["MyInput"], outputs=["Result"],
                          metadata={"category": "pricing"}),
        ]

    def test_writes_formula_and_config_in_layout(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            manifest = root / "api.csv"
            manifest.write_text("input,MyInput,Double,\noutput,Result,Double,\n")

            written = materialize_workspace(self.records, root / "ws", manifest)

            self.assertEqual(len(written), 2)
            f = root / "ws" / "safety" / "overheat_check" / "overheat_check.vbfx"
            cfg = root / "ws" / "safety" / "overheat_check" / "overheat_check.test.json"
            self.assertTrue(f.exists())
            self.assertTrue(cfg.exists())
            self.assertIn("Result = MyInput * 2", f.read_text())

            data = json.loads(cfg.read_text())
            self.assertEqual(data["formula"], "overheat_check.vbfx")
            self.assertIn("MyInput", data["inputs"])
            self.assertIn("Result", data["expect"])
            # Manifest referenced by a relative path that resolves back to the file.
            resolved = (f.parent / data["manifest"]).resolve()
            self.assertEqual(resolved, manifest.resolve())


class JsonDirStoreTests(unittest.TestCase):
    def test_export_then_commit_roundtrip(self):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "formulas.json"
            path.write_text(json.dumps({
                "formulas": [{"id": "1", "name": "f", "script": "old",
                              "metadata": {"category": "c"}}]
            }))
            store = JsonDirStore(path)

            records = store.export()
            self.assertEqual(records[0].script, "old")

            store.commit("1", "new script")
            self.assertEqual(store.export()[0].script, "new script")


if __name__ == "__main__":
    unittest.main()
