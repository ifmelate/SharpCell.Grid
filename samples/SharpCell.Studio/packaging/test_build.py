import plistlib
import tempfile
import unittest
from pathlib import Path

import build


class InstallerTests(unittest.TestCase):
    def test_requires_demo_and_runtime(self):
        with tempfile.TemporaryDirectory() as folder:
            payload = Path(folder)
            with self.assertRaises(FileNotFoundError):
                build.check_payload(payload, "win-x64")
            for name in ("SharpCell.Studio.exe", "SharpCell.Studio.dll", "budget.xlsx", "coreclr.dll"):
                (payload / name).write_bytes(b"fixture")
            build.check_payload(payload, "win-x64")

    def test_app_bundle(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            payload = root / "publish"
            payload.mkdir()
            (payload / "SharpCell.Studio").touch()
            bundle = build.app_bundle(payload, root, "1.2.3")
            info = plistlib.loads((bundle / "Contents/Info.plist").read_bytes())
            self.assertEqual(info["CFBundleShortVersionString"], "1.2.3")
            self.assertTrue((bundle / "Contents/MacOS" / info["CFBundleExecutable"]).is_file())

    def test_debian_layout(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            payload = root / "publish"
            payload.mkdir()
            (payload / "SharpCell.Studio").touch()
            build.debian_tree(payload, root, "1.2.3", "linux-arm64")
            self.assertIn("Architecture: arm64", (root / "DEBIAN/control").read_text())
            desktop = (root / "usr/share/applications/sharpcell-studio.desktop").read_text()
            self.assertIn("Exec=/opt/sharpcell-studio/SharpCell.Studio", desktop)
            self.assertTrue((root / "opt/sharpcell-studio/SharpCell.Studio").is_file())


if __name__ == "__main__":
    unittest.main()
