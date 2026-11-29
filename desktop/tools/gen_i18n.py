#!/usr/bin/env python3
"""Generate the desktop shell's i18n catalogs from scripts/i18n-pairs.json.

The single source of truth is scripts/i18n-pairs.json at the repository
root: a JSON array whose every entry is [key, 简体, English, 繁體].  This
tool turns that array into three flat {"key": "text"} objects that the
Avalonia shell embeds as resources:

    desktop/XMatrix.Desktop/Resources/i18n/zh.json
    desktop/XMatrix.Desktop/Resources/i18n/en.json
    desktop/XMatrix.Desktop/Resources/i18n/tw.json

Design notes:
  * Standard library only — no dependencies to install.
  * Deterministic bytes: keys sorted, two-space indent, UTF-8 without BOM,
    LF line endings, one trailing newline. Re-running the tool on unchanged
    input produces byte-identical files, which is what "可重复运行/输出
    字节稳定" asks for.
  * A duplicate key is a hard error instead of a silent last-wins: two
    translations for one key mean the source file is wrong and the shell
    would show whichever happened to come last.

Usage:
    python desktop/tools/gen_i18n.py            # write the three files
    python desktop/tools/gen_i18n.py --check    # exit 1 if files are stale
"""

from __future__ import annotations

import json
import sys
from pathlib import Path

# desktop/tools/gen_i18n.py -> repo root is two parents up.
REPO_ROOT = Path(__file__).resolve().parents[2]
SOURCE = REPO_ROOT / "scripts" / "i18n-pairs.json"
OUT_DIR = REPO_ROOT / "desktop" / "XMatrix.Desktop" / "Resources" / "i18n"

# Column index in each [key, 简体, English, 繁體] row.
LANGUAGES = (
    ("zh", 1),
    ("en", 2),
    ("tw", 3),
)


def load_pairs() -> list[list[str]]:
    text = SOURCE.read_text(encoding="utf-8")
    data = json.loads(text)
    if not isinstance(data, list):
        raise SystemExit(f"{SOURCE}: expected a JSON array, got {type(data).__name__}")
    for index, row in enumerate(data):
        if not isinstance(row, list) or len(row) != 4:
            raise SystemExit(f"{SOURCE}: row {index} is not a 4-element array: {row!r}")
        if not all(isinstance(cell, str) for cell in row):
            raise SystemExit(f"{SOURCE}: row {index} has a non-string cell: {row!r}")
    return data


def build_catalog(pairs: list[list[str]], column: int) -> dict[str, str]:
    catalog: dict[str, str] = {}
    for row in pairs:
        key = row[0]
        if key in catalog:
            raise SystemExit(f"{SOURCE}: duplicate key {key!r}")
        catalog[key] = row[column]
    return catalog


def serialize(catalog: dict[str, str]) -> str:
    # sort_keys + fixed separators + explicit "\n": identical bytes across runs.
    return json.dumps(
        catalog,
        ensure_ascii=False,
        indent=2,
        sort_keys=True,
    ) + "\n"


def main(argv: list[str]) -> int:
    check_only = "--check" in argv[1:]
    pairs = load_pairs()
    OUT_DIR.mkdir(parents=True, exist_ok=True)

    stale: list[str] = []
    for lang, column in LANGUAGES:
        catalog = build_catalog(pairs, column)
        payload = serialize(catalog)
        target = OUT_DIR / f"{lang}.json"
        encoded = payload.encode("utf-8")  # no BOM by construction
        if check_only:
            if not target.exists() or target.read_bytes() != encoded:
                stale.append(str(target))
            continue
        target.write_bytes(encoded)
        print(f"{target.name}: {len(catalog)} keys, {len(encoded)} bytes")

    if check_only:
        if stale:
            for path in stale:
                print(f"stale: {path}", file=sys.stderr)
            return 1
        print("all catalogs up to date")
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv))
