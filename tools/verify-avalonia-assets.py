#!/usr/bin/env python3
"""Check that restored projects resolve one consistent Avalonia package line."""
import json
import sys
from pathlib import Path

EXPECTED = "12.2.1"
PREFIXES = ("Avalonia/", "Avalonia.")
found = set()
errors = []

for assets in Path(".").rglob("project.assets.json"):
    if any(part in {".git", "node_modules"} for part in assets.parts):
        continue
    try:
        data = json.loads(assets.read_text(encoding="utf-8"))
    except (OSError, json.JSONDecodeError) as exc:
        errors.append(f"{assets}: cannot read assets file: {exc}")
        continue

    for package in data.get("libraries", {}):
        if package.startswith(PREFIXES):
            name, version = package.rsplit("/", 1)
            found.add((name, version, str(assets)))
            if version != EXPECTED:
                errors.append(f"{assets}: {name} resolved to {version}, expected {EXPECTED}")

if not found:
    errors.append("No Avalonia packages were found in restored project assets.")

if errors:
    print("\n".join(errors), file=sys.stderr)
    raise SystemExit(1)

packages = sorted({(name, version) for name, version, _ in found})
print(f"Verified {len(packages)} Avalonia package(s); all resolve to {EXPECTED}.")
for name, version in packages:
    print(f"  {name} {version}")
