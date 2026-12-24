"""Rehearse only in temporary directories. Never invoke Azure or application reset endpoints."""
import argparse
import calendar
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import zipfile

from verify_release_package import verify, verify_contents

RUNTIME = "linux-x64"
EF = "Microsoft.EntityFrameworkCore.Abstractions.dll"
LEGACY = (1980, 1, 1, 0, 0, 0)
USE_RSYNC = os.name != "nt"


def manifest(folder):
    return json.loads((folder / "minipainterhub-linux-x64.manifest.json").read_text(encoding="utf-8"))


def unpack(folder, target):
    data = manifest(folder)
    verify_contents(folder, data, RUNTIME)
    with zipfile.ZipFile(folder / data["archive"]) as archive:
        for entry in archive.infolist():
            path = Path(archive.extract(entry, target))
            stamp = calendar.timegm(entry.date_time)
            os.utime(path, (stamp, stamp))
    compare(target, data["files"])
    return data["files"]


def compare(root, expected):
    actual = {p.relative_to(root).as_posix(): hashlib.sha256(p.read_bytes()).hexdigest()
              for p in root.rglob("*") if p.is_file()}
    if actual != expected:
        mismatches = sorted(k for k in actual.keys() | expected.keys() if actual.get(k) != expected.get(k))
        raise ValueError(f"Release inventory mismatch: {mismatches[:5]}")


def fixture(candidate, prior, hashes):
    # A full previous tree with one same-length binary change and one obsolete file.
    shutil.copytree(candidate, prior)
    file = prior / EF
    payload = file.read_bytes()
    file.write_bytes(bytes([payload[0] ^ 1]) + payload[1:])
    stamp = calendar.timegm(LEGACY)
    os.utime(file, (stamp, stamp))
    (prior / "obsolete.txt").write_bytes(b"old")
    return {**hashes, EF: hashlib.sha256(file.read_bytes()).hexdigest(),
            "obsolete.txt": hashlib.sha256(b"old").hexdigest()}


def transition(source, dest, hashes):
    # Fail explicitly on a timestamp collision even if a local rsync uses checksums.
    for name, digest in hashes.items():
        old, new = dest / name, source / name
        if (old.is_file() and old.stat().st_size == new.stat().st_size
                and int(old.stat().st_mtime) == int(new.stat().st_mtime)
                and hashlib.sha256(old.read_bytes()).hexdigest() != digest):
            raise ValueError(f"Unsafe equal-size timestamp collision: {name}")
    if not USE_RSYNC:
        # Windows-only model for local tests. Linux always exercises real rsync.
        for file in dest.rglob("*"):
            if file.is_file() and file.relative_to(dest).as_posix() not in hashes:
                file.unlink()
        for name in hashes:
            old, new = dest / name, source / name
            if (not old.is_file() or old.stat().st_size != new.stat().st_size
                    or int(old.stat().st_mtime) != int(new.stat().st_mtime)):
                old.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(new, old)
    else:
        subprocess.run(["rsync", "-a", "--delete", str(source) + "/", str(dest) + "/"], check=True)
    compare(dest, hashes)


def check_stamp(folder, prior_commit=None):
    data = manifest(folder)
    with zipfile.ZipFile(folder / data["archive"]) as archive:
        stamps = {entry.date_time for entry in archive.infolist()}
    if len(stamps) != 1 or LEGACY in stamps:
        raise ValueError("Candidate requires one non-legacy release timestamp")
    if prior_commit:
        if not re.fullmatch("[a-f0-9]{40}", prior_commit):
            raise ValueError("Invalid previous release commit")
        epoch = int(subprocess.check_output(["git", "show", "-s", "--format=%ct", prior_commit], text=True))
        if calendar.timegm(stamps.pop()) == epoch - epoch % 2:
            raise ValueError("Expired previous package may share the candidate timestamp")


def rehearse(folder, previous=None, smoke=None, prior_commit=None):
    with tempfile.TemporaryDirectory() as tmp:
        candidate, prior, site = (Path(tmp) / n for n in ("candidate", "prior", "site"))
        hashes = unpack(folder, candidate)
        check_stamp(folder, prior_commit)
        if not (candidate / EF).is_file():
            raise ValueError("Candidate lacks EF Abstractions")
        before = unpack(previous, prior) if previous else fixture(candidate, prior, hashes)
        shutil.copytree(prior, site)
        transition(candidate, site, hashes)
        if smoke:
            # Boot only after the installed bytes match the sealed payload.
            smoke(site)
        transition(prior, site, before)
        print(f"Verified {len(hashes)} files, incremental upgrade and rollback")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    baseline = parser.add_mutually_exclusive_group()
    baseline.add_argument("--previous", type=Path)
    baseline.add_argument("--prior-commit")
    parser.add_argument("--startup", action="store_true")
    args = parser.parse_args()
    startup = None
    if args.startup:
        from smoke_sealed_package import smoke
        startup = smoke
        if os.environ.get("GITHUB_ACTIONS") == "true":
            verify(args.folder, os.environ["GITHUB_SHA"], os.environ["GITHUB_RUN_ID"])
    rehearse(args.folder, args.previous, startup, args.prior_commit)
