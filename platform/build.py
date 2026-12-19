#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Build Linux and macOS packages into dist/."""
import os
import shutil
import sys
import tarfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
VERSION = "1.3.0"
DIST = ROOT / "dist"


def add_file(tar, path, arcname, mode=None):
    info = tar.gettarinfo(str(path), arcname)
    if mode is not None:
        info.mode = mode
    with open(path, "rb") as handle:
        tar.addfile(info, handle)


def build_platform(platform, folder_name, readme_name, scripts):
    stage = ROOT / "build" / f"YandexMusicMod-{platform}-v{VERSION}"
    if stage.exists():
        shutil.rmtree(stage)
    (stage / "backgrounds").mkdir(parents=True)
    shutil.copy2(ROOT / "platform" / "patcher.py", stage / "patcher.py")
    shutil.copy2(ROOT / "src" / "runtime.js", stage / "runtime.js")
    shutil.copy2(ROOT / "src" / "ui.js", stage / "ui.js")
    shutil.copy2(ROOT / "src" / "ui.css", stage / "ui.css")
    shutil.copy2(ROOT / "package" / "config.json", stage / "config.json")
    shutil.copy2(ROOT / "package" / "backgrounds" / "default.jpg", stage / "backgrounds" / "default.jpg")
    shutil.copy2(ROOT / "platform" / platform / readme_name, stage / "README.txt")
    for name in scripts:
        shutil.copy2(ROOT / "platform" / platform / name, stage / name)

    DIST.mkdir(exist_ok=True)
    archive = DIST / f"YandexMusicMod-{platform}-v{VERSION}.tar.gz"
    if archive.exists():
        archive.unlink()
    with tarfile.open(archive, "w:gz") as tar:
        for path in sorted(stage.rglob("*")):
            rel = path.relative_to(stage).as_posix()
            arcname = folder_name + "/" + rel
            if path.is_dir():
                info = tarfile.TarInfo(arcname)
                info.type = tarfile.DIRTYPE
                info.mode = 0o755
                tar.addfile(info)
            else:
                mode = 0o755 if (path.suffix in (".sh", ".py")) else 0o644
                add_file(tar, path, arcname, mode)
    print("Built:", archive, archive.stat().st_size)


def main():
    try:
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    except Exception:
        pass
    build_platform(
        "linux",
        f"YandexMusicMod-linux-v{VERSION}",
        "README.txt",
        ["install.sh", "uninstall.sh", "status.sh"],
    )
    build_platform(
        "macos",
        f"YandexMusicMod-macos-v{VERSION}",
        "README.txt",
        ["install.sh", "uninstall.sh", "status.sh"],
    )
    build_dir = ROOT / "build"
    if build_dir.exists():
        shutil.rmtree(build_dir, ignore_errors=True)
    return 0


if __name__ == "__main__":
    sys.exit(main())
