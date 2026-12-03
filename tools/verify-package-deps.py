#!/usr/bin/env python3
"""Verify that every packaged .deps.json localPath points to a file in the package."""

import json
import os
import posixpath
import sys
import tarfile
import zipfile
from pathlib import Path


def local_paths(value):
    if isinstance(value, dict):
        if isinstance(value.get("localPath"), str):
            yield value["localPath"]
        for child in value.values():
            yield from local_paths(child)
    elif isinstance(value, list):
        for child in value:
            yield from local_paths(child)


def clean_member(name):
    name = name.replace("\\", "/")
    while name.startswith("./"):
        name = name[2:]
    return posixpath.normpath(name)


def inspect_directory(root):
    root = Path(root)
    deps_files = list(root.rglob("*.deps.json"))
    if not deps_files:
        raise RuntimeError("No .deps.json file found in package directory")
    checks = []
    for deps_file in deps_files:
        data = json.loads(deps_file.read_text(encoding="utf-8-sig"))
        for local_path in local_paths(data.get("targets", {})):
            normalized = local_path.replace("\\", "/")
            if normalized.lower().endswith(".pdb"):
                continue  # Release builds intentionally omit debug symbols.
            candidate = (deps_file.parent / Path(*normalized.split("/"))).resolve()
            if not candidate.is_file():
                checks.append((str(deps_file), local_path))
    return deps_files, checks


def inspect_archive(path):
    path = Path(path)
    checks = []
    deps_members = []
    if zipfile.is_zipfile(path):
        with zipfile.ZipFile(path) as archive:
            names = {clean_member(name) for name in archive.namelist()}
            for name in sorted(names):
                if name.endswith(".deps.json"):
                    deps_members.append(name)
                    data = json.loads(archive.read(name).decode("utf-8-sig"))
                    for local_path in local_paths(data.get("targets", {})):
                        normalized = local_path.replace("\\", "/")
                        if normalized.lower().endswith(".pdb"):
                            continue
                        expected = clean_member(posixpath.join(posixpath.dirname(name), normalized))
                        if expected not in names:
                            checks.append((name, local_path))
    else:
        with tarfile.open(path, "r:*") as archive:
            members = {clean_member(member.name) for member in archive.getmembers() if member.isfile()}
            for name in sorted(members):
                if name.endswith(".deps.json"):
                    deps_members.append(name)
                    stream = archive.extractfile(name)
                    if stream is None:
                        raise RuntimeError("Could not read " + name)
                    data = json.loads(stream.read().decode("utf-8-sig"))
                    for local_path in local_paths(data.get("targets", {})):
                        normalized = local_path.replace("\\", "/")
                        if normalized.lower().endswith(".pdb"):
                            continue
                        expected = clean_member(posixpath.join(posixpath.dirname(name), normalized))
                        if expected not in members:
                            checks.append((name, local_path))
    if not deps_members:
        raise RuntimeError("No .deps.json file found in package archive")
    return deps_members, checks


def main():
    if len(sys.argv) != 2:
        print("Usage: verify-package-deps.py <package-directory-or-archive>", file=sys.stderr)
        return 2

    target = Path(sys.argv[1])
    if target.is_dir():
        deps_files, missing = inspect_directory(target)
    elif target.is_file():
        deps_files, missing = inspect_archive(target)
    else:
        print("Package path does not exist: " + str(target), file=sys.stderr)
        return 2

    if missing:
        for deps_file, local_path in missing:
            print("MISSING: {} -> {}".format(deps_file, local_path), file=sys.stderr)
        print("{} invalid localPath entr(y/ies)".format(len(missing)), file=sys.stderr)
        return 1

    print("Verified {} .deps.json file(s); all localPath entries resolve.".format(len(deps_files)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
