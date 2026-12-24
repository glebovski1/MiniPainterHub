"""Start an already verified release on loopback with a fresh disposable SQL database."""
import json
import os
from pathlib import Path
import secrets
import socket
import subprocess
import time
import urllib.error
import urllib.request


def smoke(root):
    db = "MiniPainterHub_E2E_" + secrets.token_hex(12)
    if os.name == "nt":
        server = r"(localdb)\MiniPainterHubE2E"
        connection = f"Server={server};Trusted_Connection=True"
    else:
        # The CI service exists only for this job. No arbitrary connection overrides.
        password = os.environ["PACKAGE_SQL_PASSWORD"]
        if not password or any(c in password for c in ';\'"\n\r'):
            raise ValueError("Invalid disposable SQL password")
        connection = f"Server=tcp:127.0.0.1,1433;User ID=sa;Password={password}"
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        origin = f"http://127.0.0.1:{sock.getsockname()[1]}"
    env = {k: v for k, v in os.environ.items() if k.upper() in {
        "PATH", "SYSTEMROOT", "DOTNET_ROOT", "TEMP", "TMP", "USERPROFILE", "LOCALAPPDATA", "APPDATA"}}
    env.update(
        HOME=str(root.parent), ASPNETCORE_ENVIRONMENT="Lighthouse", DOTNET_ENVIRONMENT="Lighthouse",
        ASPNETCORE_URLS=origin, Jwt__Key=secrets.token_hex(48),
        ConnectionStrings__DefaultConnection=connection + f";Database={db};Encrypt=True;TrustServerCertificate=True",
        Database__RecreateOnSchemaConflict="false", Database__AllowSqlExpressFallbackInDevelopment="false",
        DevelopmentSeedCredentials__AdminPassword="Test!" + secrets.token_hex(10) + "3a",
        DevelopmentSeedCredentials__UserPassword="Test!" + secrets.token_hex(10) + "3a",
        TestSupport__ResetEnabled="true", TestSupport__ResetToken=secrets.token_hex(32),
        Logging__LogLevel__Default="Warning")
    app = subprocess.Popen(["dotnet", "MiniPainterHub.Server.dll"], cwd=root, env=env)
    try:
        opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
        for _ in range(90):
            if app.poll() is not None:
                raise RuntimeError(f"Published server exited with {app.returncode}")
            try:
                with opener.open(origin + "/healthz/ready", timeout=3) as response:
                    ready = json.load(response)
                break
            except (urllib.error.URLError, TimeoutError):
                time.sleep(1)
        else:
            raise RuntimeError("Published server never became ready")
        checks = ready["checks"]
        if (ready["status"] != "Healthy" or checks["migrations"]["detail"] != "No pending EF migrations."
                or not all(checks[key]["isHealthy"] is True for key in
                           ("sql", "migrations", "imageStorage", "configuration"))):
            raise RuntimeError("Expected healthy relational SQL, schema, storage and configuration")
        subprocess.run(["node", "scripts/smoke-package.js", origin],
                       cwd=Path(__file__).resolve().parents[2] / "e2e", check=True, timeout=100)
        if app.poll() is not None:
            raise RuntimeError("Published server exited during smoke checks")
    finally:
        if app.poll() is None:
            app.terminate()
            try:
                app.wait(timeout=10)
            except subprocess.TimeoutExpired:
                app.kill()
                app.wait()
        if os.name == "nt":
            # Only the random name generated above on the dedicated LocalDB test instance.
            subprocess.run(["sqlcmd", "-S", server, "-E", "-b", "-Q",
                            f"IF DB_ID('{db}') IS NOT NULL DROP DATABASE [{db}]"], check=True)
