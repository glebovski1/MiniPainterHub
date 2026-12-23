"""Run from any directory. Use --no-build only after a fresh Release build."""

import argparse
import json
from pathlib import Path
import subprocess
import sys
import xml.etree.ElementTree as ET


ROOT = Path(__file__).resolve().parents[2]
SERVER = ROOT / "MiniPainterHub.Server"
MANIFEST = SERVER / ".config" / "dotnet-tools.json"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--no-build", action="store_true", help="Reuse the current Release build")
    args = parser.parse_args()

    packages = ET.parse(ROOT / "Directory.Packages.props")
    pins = packages.findall(".//PackageVersion[@Include='Microsoft.EntityFrameworkCore']")
    if len(pins) != 1 or not pins[0].get("Version"):
        sys.exit("Expected one Microsoft.EntityFrameworkCore version in Directory.Packages.props.")
    expected = pins[0].get("Version")
    tool = json.loads(MANIFEST.read_text(encoding="utf-8-sig"))["tools"]["dotnet-ef"]
    if tool["version"] != expected:
        sys.exit(f"dotnet-ef {tool['version']} differs from EF Core {expected}. "
                 f"Set dotnet-ef to {expected} in {MANIFEST.relative_to(ROOT)}.")

    # Explicit local invocation prevents a global dotnet-ef from masking a missing restore.
    subprocess.run(["dotnet", "tool", "restore"], cwd=SERVER, check=True)
    ef = ["dotnet", "tool", "run", "dotnet-ef", "--"]
    result = subprocess.run([*ef, "--version"], cwd=SERVER, check=True, stdout=subprocess.PIPE, text=True)
    print(result.stdout, end="", flush=True)
    if result.stdout.strip().splitlines()[-1:] != [expected]:
        sys.exit(f"Expected local dotnet-ef {expected}. Check the server tool restore above.")

    check = [*ef, "migrations", "has-pending-model-changes", "--configuration", "Release"]
    if args.no_build:
        check.append("--no-build")
    subprocess.run(check, cwd=SERVER, check=True)


if __name__ == "__main__":
    try:
        main()
    except subprocess.CalledProcessError as error:
        sys.exit(f"EF check failed in {SERVER.name}: {' '.join(error.cmd)} (exit {error.returncode})")
