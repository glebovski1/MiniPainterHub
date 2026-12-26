"""Check App Service files in memory, then require consecutive public readiness responses."""
import argparse
import hashlib
import io
import json
import os
from pathlib import Path
import subprocess
import time
import urllib.request
import zipfile

from rehearse_linux_package import manifest

SITE = "rollandpaint-prod-ca"
ORIGIN = "https://rollandpaint.com"
MAX_BYTES = 256 * 1024 * 1024


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


def check_zip(stream, files, preflight=False):
    # Kudu can include the directory name as an enclosing folder. Never extract
    # the response, print its contents or persist runtime files on the runner.
    with zipfile.ZipFile(stream) as live:
        names = live.namelist()
        if len(names) != len(set(names)):
            raise ValueError("Ambiguous App Service ZIP")
        server = "MiniPainterHub.Server.dll"
        prefixes = [p for p in ("", "wwwroot/") if p + server in names]
        if len(prefixes) != 1:
            raise ValueError("Cannot locate deployed server")
        prefix = prefixes[0]
        if preflight:
            if not live.getinfo(prefix + server).file_size:
                raise ValueError("Empty deployed server")
            return
        if server not in files:
            raise ValueError("Server missing from manifest")
        for name in names:
            relative = name.removeprefix(prefix)
            if relative not in files and (relative.endswith((".dll", ".deps.json", ".runtimeconfig.json"))
                                          or relative.startswith("wwwroot/_framework/")) and not name.endswith("/"):
                raise ValueError("Unexpected deployed runtime file")
        for name, expected in files.items():
            with live.open(prefix + name) as entry:
                if hashlib.file_digest(entry, "sha256").hexdigest() != expected:
                    raise ValueError(f"Deployed file checksum mismatch: {name}")


def deployed(folder, preflight):
    if os.environ["AZURE_WEBAPP_NAME"] != SITE:
        raise ValueError("Unexpected deployment target")
    token = subprocess.check_output(["az", "account", "get-access-token", "--resource",
                                     "https://management.azure.com/", "--query", "accessToken", "-o", "tsv"],
                                    text=True, timeout=30).strip()
    request = urllib.request.Request(f"https://{SITE}.scm.azurewebsites.net/api/zip/site/wwwroot/",
                                     headers={"Authorization": "Bearer " + token})
    with urllib.request.build_opener(NoRedirect()).open(request, timeout=90) as response:
        content = response.read(MAX_BYTES + 1)
    if len(content) > MAX_BYTES:
        raise ValueError("App Service ZIP exceeds the verification limit")
    check_zip(io.BytesIO(content), manifest(folder)["files"], preflight)


def probe():
    # Disable curlrc before any other option. Never follow redirects or log bodies.
    result = subprocess.run([
        "curl", "-q", "--silent", "--proto", "=https", "--max-time", "20",
        "--max-filesize", "65536", "--write-out", "\\n%{http_code}",
        ORIGIN + "/healthz/ready",
    ], capture_output=True, timeout=25)
    if result.returncode:
        print(f"Readiness curl exit {result.returncode}", flush=True)
        return False
    body, _, status = result.stdout.rpartition(b"\n")
    if status != b"200":
        code = int(status) if len(status) == 3 and status.isdigit() else "unknown"
        print(f"Readiness HTTP {code}", flush=True)
        return False
    data = json.loads(body)
    return (isinstance(data, dict) and data.get("status") == "Healthy"
            and all(data["checks"][name]["isHealthy"] is True
                    for name in ("sql", "migrations", "imageStorage", "configuration")))


def stable_readiness():
    consecutive = 0
    for attempt in range(18):
        try:
            consecutive = consecutive + 1 if probe() else 0
        except (OSError, subprocess.TimeoutExpired, ValueError, KeyError, TypeError) as exc:
            print(f"Readiness failed: {type(exc).__name__}", flush=True)
            consecutive = 0
        if consecutive == 3:
            return
        if attempt < 17:
            time.sleep(10)
    raise RuntimeError("Three consecutive healthy responses required")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--preflight", choices=("access", "pinned"))
    args = parser.parse_args()
    deployed(args.folder, args.preflight == "access")
    if not args.preflight:
        stable_readiness()
