"""Prepare the plugin files for a Yak package on Windows or macOS."""

from __future__ import annotations

import re
import shutil
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PLUGIN = ROOT / "artifacts" / "plugin"
YAK_PACKAGE = ROOT / "artifacts" / "yak-package"
PLUGIN_ASSEMBLY = "BeingAliveLanguage.gha"
NATIVE_NAMES = {"BalNative.dll", "libBalNative.dylib"}
MANAGED_ASSEMBLIES = {
    "Clipper2Lib.dll",
    "KdTreeLib.dll",
    "MathNet.Numerics.dll",
    "MIConvexHull.dll",
}
SUPPORT_FILES = {
    "LICENSE.txt": ROOT / "LICENSE",
    "THIRD-PARTY-NOTICES.txt": ROOT / "THIRD-PARTY-NOTICES.txt",
    "icon_new.png": ROOT / "_release" / "icon_new.png",
}
VERSION = re.compile(r"\d+\.\d+\.\d+")
PLUGIN_ID = "43e47992-4a44-4951-9f57-30300cfe12a2"


def plugin_version() -> str:
    project_path = ROOT / "BeingAliveLanguage" / "BeingAliveLanguage.csproj"
    project = ET.fromstring(project_path.read_text(encoding="utf-8"))
    values = [
        (element.text or "").strip()
        for element in project.iter()
        if element.tag.rsplit("}", 1)[-1] == "Version"
    ]
    if len(values) != 1 or not VERSION.fullmatch(values[0]):
        raise ValueError(
            "BeingAliveLanguage/BeingAliveLanguage.csproj must have one numeric Version property"
        )
    return values[0]


def manifest_text(version: str) -> str:
    lines = [
        "name: BeingAliveLanguage",
        f"version: {version}",
        "authors:",
        "  - Dr. Zhao Ma @ BeingAlive",
        "description: >-",
        "  This is the plugin for automatically using the set of language developed by the Chair of Being Alive at ETH Zurich.",
        "",
        "  Keywords:",
        "",
        "  - drawing",
        "",
        "  - climate",
        "",
        "  - soil",
        "",
        "  - language",
        "url: https://beingalivelanguage.arch.ethz.ch",
        "keywords:",
        "  - drawing",
        "  - climate",
        "  - soil",
        "  - language",
        "  - visualization",
        f"  - guid:{PLUGIN_ID}",
        "icon: icon_new.png",
        "",
    ]
    return "\n".join(lines)


def require_inputs() -> list[Path]:
    if not PLUGIN.is_dir():
        raise FileNotFoundError(f"{PLUGIN} is missing. Build the plug-in first.")

    assembly = PLUGIN / PLUGIN_ASSEMBLY
    if not assembly.is_file():
        raise FileNotFoundError(f"{assembly} is missing. Build the plug-in first.")

    native = sorted(
        path
        for path in PLUGIN.iterdir()
        if path.is_file() and path.name.casefold() in {name.casefold() for name in NATIVE_NAMES}
    )
    if not native:
        raise FileNotFoundError(f"{PLUGIN} has no BalNative library")

    managed = sorted(
        path
        for path in PLUGIN.iterdir()
        if path.is_file()
        and path.name.casefold() in {name.casefold() for name in MANAGED_ASSEMBLIES}
    )
    if not managed:
        raise FileNotFoundError(f"{PLUGIN} has no allowed NuGet assemblies")

    allowed = {
        PLUGIN_ASSEMBLY.casefold(),
        *(name.casefold() for name in NATIVE_NAMES),
        *(name.casefold() for name in MANAGED_ASSEMBLIES),
    }
    unexpected = sorted(
        path.name
        for path in PLUGIN.iterdir()
        if path.is_file()
        and path.suffix.lower() in {".gha", ".dll", ".dylib"}
        and path.name.casefold() not in allowed
    )
    if unexpected:
        raise ValueError("unexpected plug-in binaries are present")

    missing = [str(path) for path in SUPPORT_FILES.values() if not path.is_file()]
    if missing:
        raise FileNotFoundError("required package files are missing: " + ", ".join(missing))

    return [assembly, *managed, *native]


def prepare() -> None:
    binaries = require_inputs()
    manifest = manifest_text(plugin_version())
    if YAK_PACKAGE.exists():
        shutil.rmtree(YAK_PACKAGE)
    YAK_PACKAGE.mkdir(parents=True)

    for name, source in SUPPORT_FILES.items():
        shutil.copy2(source, YAK_PACKAGE / name)
    with (YAK_PACKAGE / "manifest.yml").open(
        "w", encoding="utf-8", newline="\n"
    ) as manifest_file:
        manifest_file.write(manifest)
    for binary in binaries:
        shutil.copy2(binary, YAK_PACKAGE / binary.name)

    files = sorted(path.name for path in YAK_PACKAGE.iterdir() if path.is_file())
    print("Prepared artifacts/yak-package:")
    for name in files:
        print(f"  {name}")


def main() -> int:
    try:
        prepare()
    except (OSError, ValueError, ET.ParseError) as error:
        print(f"error: {error}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
