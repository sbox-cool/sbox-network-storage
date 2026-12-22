#!/usr/bin/env python3
"""Build the release zip: the library as source, laid out for a game project's root folder.

s&box 26.12 removed the library system, so a project compiles the library as part of its own code:

    Code/NetworkStorage/    runtime client     (this repository's Code/)
    Editor/NetworkStorage/  editor tools       (this repository's Editor/)

Usage: python tools/package.py --out dist            # network-storage-<version>.zip + SHA256SUMS
       python tools/package.py --install <project>   # copy this checkout into a project
"""

import argparse
import hashlib
import re
import shutil
import subprocess
import sys
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
FOLDERS = {"Code": "Code/NetworkStorage", "Editor": "Editor/NetworkStorage"}
VERSION_FILE = "Code/Core/NetworkStorageClient.cs"


def library_version(root=ROOT):
    source = (root / VERSION_FILE).read_text(encoding="utf-8")
    return re.search(r'public const string LibraryVersion = "([^"]+)";', source).group(1)


def installed_path(tracked):
    """Where a tracked file goes inside a project, or None when it is not part of an install."""
    if tracked == "LICENSE":
        return "Editor/NetworkStorage/LICENSE"
    top, _, rest = tracked.partition("/")
    if top not in FOLDERS or not rest or rest.endswith(".csproj") or rest.startswith("Properties/"):
        return None
    return f"{FOLDERS[top]}/{rest}"


def install_files(root=ROOT):
    """Sorted (path inside a project, source file) pairs of every tracked file that ships."""
    tracked = subprocess.run(["git", "ls-files", "-z"], cwd=root, check=True, capture_output=True).stdout.decode()
    pairs = ((installed_path(name), root / name) for name in tracked.split("\0") if name)
    return sorted((target, source) for target, source in pairs if target)


def build_zip(out, root=ROOT):
    out.mkdir(parents=True, exist_ok=True)
    archive = out / f"network-storage-{library_version(root)}.zip"
    with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED) as bundle:
        for target, source in install_files(root):
            # A fixed timestamp keeps the archive reproducible from the tagged commit.
            entry = zipfile.ZipInfo(target, date_time=(1980, 1, 1, 0, 0, 0))
            entry.compress_type = zipfile.ZIP_DEFLATED
            entry.external_attr = 0o644 << 16
            bundle.writestr(entry, source.read_bytes())
    digest = hashlib.sha256(archive.read_bytes()).hexdigest()
    (out / "SHA256SUMS").write_text(f"{digest}  {archive.name}\n", encoding="utf-8", newline="\n")
    return archive


def install(project, root=ROOT):
    if not any(project.glob("*.sbproj")):
        raise SystemExit(f"{project} has no .sbproj file; pass the game project's root folder")
    files = install_files(root)
    # Whole-folder replacement: a file left behind by an older version would define its types twice (CS0101).
    for folder in FOLDERS.values():
        shutil.rmtree(project / folder, ignore_errors=True)
    for target, source in files:
        destination = project / target
        destination.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(source, destination)


def main(argv):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    action = parser.add_mutually_exclusive_group(required=True)
    action.add_argument("--out", type=Path, help="write the release zip and SHA256SUMS to this folder")
    action.add_argument("--install", type=Path, metavar="PROJECT", help="install into this game project")
    args = parser.parse_args(argv)
    if args.out:
        print(build_zip(args.out))
    else:
        install(args.install)
        print(f"Installed Network Storage {library_version()} into {args.install}")


if __name__ == "__main__":
    main(sys.argv[1:])
