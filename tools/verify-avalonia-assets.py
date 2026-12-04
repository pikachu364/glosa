#!/usr/bin/env python3
"""Check that resolved Avalonia runtime/UI packages use the expected version."""
import json
import sys
from pathlib import Path

EXPECTED = "12.2.1"

# These are Avalonia build/native support packages, not part of the Avalonia
# UI/runtime package version line. Their independent versions are intentional.
INDEPENDENT_VERSION_PACKAGES = {
    "Avalonia.Angle.Windows.Natives",
    "Avalonia.BuildServices",
}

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
        if not package.startswith("Avalonia/") and not package.startswith("Avalonia."):
            continue

        name, version = package.rsplit("/", 1)
        if name in INDEPENDENT_VERSION_PACKAGES:
            continue

        found.add((name, version))
        if version != EXPECTED:
            errors.append(
                f"{assets}: {name} resolved to {version}, expected {EXPECTED}"
            )

if not found:
    errors.append("No Avalonia UI/runtime packages were found in restored project assets.")

if errors:
    print("\n".join(errors), file=sys.stderr)
    raise SystemExit(1)

print(f"Verified {len(found)} Avalonia UI/runtime package resolution(s); all resolve to {EXPECTED}.")
for name, version in sorted(found):
    print(f"  {name} {version}")
