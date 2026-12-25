import hashlib
import importlib.util
import json
import tempfile
import unittest
from pathlib import Path


class ExportTests(unittest.TestCase):
    def setUp(self):
        project = Path(__file__).resolve().parents[1]
        spec = importlib.util.spec_from_file_location("exporter", project / "tools/export_bumbus_shooting.py")
        self.exporter = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(self.exporter)
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.exporter.ROOT = root = Path(self.temp.name)
        art = root / "Assets/Art"
        art.mkdir(parents=True)
        self.exporter.SOURCE = art / "Bumbus.aseprite"
        self.exporter.SOURCE.write_bytes((project / "Assets/Art/Bumbus.aseprite").read_bytes())
        (art / "BumbusBody.png.meta").write_bytes((project / "Assets/Art/BumbusBody.png.meta").read_bytes())
        self.exporter.OUTPUT = root / "Assets/Resources/BumbusShooting"

    def snapshot(self):
        return {path.name: (path.read_bytes(), path.stat().st_mtime_ns)
                for path in self.exporter.OUTPUT.iterdir()}

    def test_unchanged_export_preserves_files_and_references(self):
        self.exporter.export()
        before = self.snapshot()
        self.exporter.export()
        self.assertEqual(before, self.snapshot())
        metadata = json.loads((self.exporter.OUTPUT / "Frames.json").read_text())
        self.assertEqual(metadata["sourceSha256"], hashlib.sha256(self.exporter.SOURCE.read_bytes()).hexdigest())

    def test_bad_save_does_not_publish_partial_output(self):
        self.exporter.export()
        before = self.snapshot()
        broken = bytearray(self.exporter.SOURCE.read_bytes())
        broken[-1] ^= 0x40  # Corrupt the final compressed cel, after earlier poses have been processed.
        self.exporter.SOURCE.write_bytes(broken)
        with self.assertRaises(Exception):
            self.exporter.export()
        self.assertEqual(before, self.snapshot())


if __name__ == "__main__":
    unittest.main()
