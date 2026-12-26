#!/usr/bin/env python3
"""Release vorbereiten (wird vom Workflow "Release" aufgerufen).

Aufrufe:
  tools/release.py version [X.Y.Z] [--bump patch|minor|major]
      gibt die Version des neuen Releases aus und prueft das CHANGELOG
  tools/release.py package X.Y.Z <publish-ordner> <ziel-ordner>
      baut die ZIP samt meta.json
  tools/release.py record X.Y.Z <zip> <notizen-datei> [--prerelease]
      traegt die Version in CHANGELOG.md, .csproj und manifest.json ein
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import subprocess
import sys
import zipfile
from datetime import datetime, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
NAME = "Jellyfin.Plugin.JellySignup"
CSPROJ = ROOT / NAME / f"{NAME}.csproj"
CHANGELOG = ROOT / "CHANGELOG.md"
MANIFEST = ROOT / "manifest.json"
TARGET_ABI = "12.0.0.0"
FIRST_VERSION = "0.1.0"
DLLS = [f"{NAME}.dll", "MailKit.dll", "MimeKit.dll", "BouncyCastle.Cryptography.dll"]
OPTIONAL_DLLS = ["System.Security.Cryptography.Pkcs.dll"]
SEMVER = re.compile(r"^\d+\.\d+\.\d+$")


def now() -> str:
    return datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def tags() -> list[str]:
    out = subprocess.run(["git", "tag", "--list", "v*"], cwd=ROOT, check=True,
                         capture_output=True, text=True).stdout.split()
    return [t[1:] for t in out if SEMVER.match(t[1:])]


def bump(version: str, kind: str) -> str:
    major, minor, patch = (int(x) for x in version.split("."))
    if kind == "major":
        return f"{major + 1}.0.0"
    if kind == "minor":
        return f"{major}.{minor + 1}.0"
    return f"{major}.{minor}.{patch + 1}"


def unreleased() -> tuple[list[str], int, list[str]]:
    """Zeilen des CHANGELOG, Position der Ueberschrift und Inhalt von 'Unreleased'."""
    lines = CHANGELOG.read_text(encoding="utf-8").split("\n")
    idx = next((i for i, l in enumerate(lines) if l.strip().lower() == "## unreleased"), None)
    if idx is None:
        sys.exit("CHANGELOG.md: Abschnitt '## Unreleased' fehlt")
    end = next((i for i in range(idx + 1, len(lines)) if lines[i].startswith("## ")), len(lines))
    body = [l for l in lines[idx + 1:end] if l.strip()]
    if not body:
        sys.exit("CHANGELOG.md: Unter 'Unreleased' stehen keine Aenderungen")
    return lines, idx, body


def cmd_version(a: argparse.Namespace) -> None:
    existing = tags()
    if a.version:
        version = a.version.lstrip("v")
    elif existing:
        latest = max(existing, key=lambda v: tuple(int(x) for x in v.split(".")))
        version = bump(latest, a.bump)
    else:
        version = FIRST_VERSION
    if not SEMVER.match(version):
        sys.exit(f"Ungueltige Version: {version} (erwartet X.Y.Z)")
    if version in existing:
        sys.exit(f"Den Tag v{version} gibt es schon")
    unreleased()
    print(version)


def cmd_package(a: argparse.Namespace) -> None:
    source, target = Path(a.source), Path(a.target)
    target.mkdir(parents=True, exist_ok=True)
    manifest = json.loads(MANIFEST.read_text(encoding="utf-8"))[0]
    meta = {key: manifest[key] for key in ("category", "guid", "name", "description", "overview", "owner")}
    meta.update(targetAbi=TARGET_ABI, timestamp=now(), version=f"{a.version}.0",
                status="Active", autoUpdate=False)
    missing = [d for d in DLLS if not (source / d).is_file()]
    if missing:
        sys.exit("Im Build fehlen: " + ", ".join(missing))
    path = target / f"{NAME}_{a.version}.0.zip"
    with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED) as z:
        for dll in DLLS + [d for d in OPTIONAL_DLLS if (source / d).is_file()]:
            z.write(source / dll, dll)
        z.writestr("meta.json", json.dumps(meta, indent=2, ensure_ascii=False))
    print(path)


def cmd_record(a: argparse.Namespace) -> None:
    lines, idx, body = unreleased()
    Path(a.notes).write_text("\n".join(body) + "\n", encoding="utf-8")

    lines[idx] = f"## {a.version}"
    lines[idx:idx] = ["## Unreleased", ""]
    CHANGELOG.write_text("\n".join(lines), encoding="utf-8")

    text, n = re.subn(r"<Version>[^<]*</Version>", f"<Version>{a.version}.0</Version>",
                      CSPROJ.read_text(encoding="utf-8"), count=1)
    if n != 1:
        sys.exit(f"{CSPROJ.name}: Feld Version nicht gefunden")
    CSPROJ.write_text(text, encoding="utf-8")

    if a.prerelease:
        return
    zip_path = Path(a.zip)
    repo = os.environ["GITHUB_REPOSITORY"]
    manifest = json.loads(MANIFEST.read_text(encoding="utf-8"))
    manifest[0]["versions"].insert(0, {
        "version": f"{a.version}.0",
        "changelog": " ".join(l.lstrip("- ").replace("**", "") for l in body),
        "targetAbi": TARGET_ABI,
        "sourceUrl": f"https://github.com/{repo}/releases/download/v{a.version}/{zip_path.name}",
        "checksum": hashlib.md5(zip_path.read_bytes()).hexdigest(),
        "timestamp": now(),
    })
    MANIFEST.write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")


def main() -> None:
    p = argparse.ArgumentParser()
    sub = p.add_subparsers(required=True)

    v = sub.add_parser("version")
    v.add_argument("version", nargs="?")
    v.add_argument("--bump", choices=["patch", "minor", "major"], default="patch")
    v.set_defaults(func=cmd_version)

    k = sub.add_parser("package")
    k.add_argument("version")
    k.add_argument("source")
    k.add_argument("target")
    k.set_defaults(func=cmd_package)

    r = sub.add_parser("record")
    r.add_argument("version")
    r.add_argument("zip")
    r.add_argument("notes")
    r.add_argument("--prerelease", action="store_true")
    r.set_defaults(func=cmd_record)

    a = p.parse_args()
    a.func(a)


if __name__ == "__main__":
    main()
