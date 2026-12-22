import subprocess
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path[:0] = [str(ROOT / "Editor"), str(ROOT / "tools")]
import package
import sync


class ReleaseLayoutTests(unittest.TestCase):
    def test_zip_holds_only_the_two_library_folders(self):
        with tempfile.TemporaryDirectory() as directory:
            archive = package.build_zip(Path(directory))
            self.assertEqual(f"network-storage-{sync.LIBRARY_VERSION}.zip", archive.name)
            names = zipfile.ZipFile(archive).namelist()
        self.assertIn("Code/NetworkStorage/Core/NetworkStorageClient.cs", names)
        self.assertIn("Editor/NetworkStorage/sync.py", names)
        self.assertIn("Editor/NetworkStorage/LICENSE", names)
        strays = [n for n in names if not n.startswith(("Code/NetworkStorage/", "Editor/NetworkStorage/"))]
        self.assertEqual([], strays)
        # The engine generates project files; a shipped one would describe the wrong project.
        self.assertEqual([], [n for n in names if n.endswith((".csproj", "launchSettings.json"))])

    def test_install_replaces_an_older_copy_and_sync_runs_from_there(self):
        with tempfile.TemporaryDirectory() as directory:
            project = Path(directory)
            (project / "game.sbproj").write_text("{}", encoding="utf-8")
            stale = project / "Code/NetworkStorage/Removed.cs"
            stale.parent.mkdir(parents=True)
            stale.write_text("old", encoding="utf-8")
            package.install(project)
            self.assertFalse(stale.exists())
            script = project / "Editor/NetworkStorage/sync.py"
            self.assertEqual(package.library_version(), sync.read_library_version(script))
            subprocess.run([sys.executable, str(script), "--help"], check=True, capture_output=True)


if __name__ == "__main__":
    unittest.main()
