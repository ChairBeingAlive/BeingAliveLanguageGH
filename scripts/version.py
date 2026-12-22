"""Check or set the BeingAliveLanguage plug-in version."""

from __future__ import annotations

import argparse
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
VERSION = r"\d+\.\d+\.\d+"

ENTRIES = [
    (
        "BeingAliveLanguage/BeingAliveLanguage.csproj",
        rf"<Version>\s*({VERSION})\s*</Version>",
        "project version",
    ),
    (
        "BeingAliveLanguage/BALinfo.cs",
        rf'AssemblyVersion\s*=>\s*"({VERSION})"\s*;',
        "assembly version",
    ),
]


def read_text(path: pathlib.Path) -> str:
    with path.open(encoding="utf-8", newline="") as file:
        return file.read()


def find_entry(relative_path: str, pattern: str, kind: str) -> tuple[str, re.Match[str]]:
    text = read_text(ROOT / relative_path)
    matches = list(re.finditer(pattern, text))
    if len(matches) != 1:
        sys.exit(f"{relative_path}: expected one {kind}, found {len(matches)}")
    return text, matches[0]


def read_entries() -> list[tuple[str, str, str]]:
    values = []
    for relative_path, pattern, kind in ENTRIES:
        _, match = find_entry(relative_path, pattern, kind)
        values.append((relative_path, kind, match.group(1)))
    return values


def check(tag: str | None) -> None:
    values = read_entries()
    versions = {value for _, _, value in values}
    errors = []
    if len(versions) != 1:
        errors.append("the version entries differ")
    if tag is not None and versions != {tag.removeprefix("v")}:
        errors.append(f"the version entries do not match the tag {tag}")

    for relative_path, kind, value in values:
        print(f"{relative_path:48} {kind:16} {value}")
    if errors:
        for error in errors:
            print(f"error: {error}", file=sys.stderr)
        print("Run: python scripts/version.py set <version>", file=sys.stderr)
        sys.exit(1)
    print("All version entries match.")


def set_version(version: str) -> None:
    if not re.fullmatch(VERSION, version):
        sys.exit(f"not a version: {version}")

    replacements = []
    for relative_path, pattern, kind in ENTRIES:
        path = ROOT / relative_path
        text, match = find_entry(relative_path, pattern, kind)
        start, end = match.span(1)
        replacements.append((path, text[:start] + version + text[end:]))

    for path, text in replacements:
        with path.open("w", encoding="utf-8", newline="") as file:
            file.write(text)
    check(None)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="command", required=True)

    check_parser = sub.add_parser("check", help="compare the project and assembly versions")
    check_parser.add_argument("--tag", help="release tag, for example v1.0.6")

    set_parser = sub.add_parser("set", help="write one version to both version entries")
    set_parser.add_argument("version", help="new version, for example 1.0.6")

    args = parser.parse_args()
    if args.command == "check":
        check(args.tag)
    else:
        set_version(args.version)


if __name__ == "__main__":
    main()
