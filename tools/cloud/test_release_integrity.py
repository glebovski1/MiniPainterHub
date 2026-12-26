"""Offline regressions for the December OneDeploy incident and post-upload gates."""
import hashlib
import io
import json
import subprocess
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
import zipfile

import check_deployed_release as deployed
from rehearse_linux_package import EF, LEGACY, check_stamp, rehearse, transition

STAMP = (2026, 12, 24, 0, 3, 46)
SERVER = "MiniPainterHub.Server.dll"


def digest(data):
    return hashlib.sha256(data).hexdigest()


def seal(folder, payload, stamp):
    folder.mkdir()
    archive = folder / "minipainterhub-linux-x64.zip"
    with zipfile.ZipFile(archive, "w") as z:
        for name, body in payload.items():
            z.writestr(zipfile.ZipInfo(name, stamp), body)
    archive.with_suffix(".manifest.json").write_text(json.dumps({
        "files": {k: digest(v) for k, v in payload.items()},
        "archive": archive.name, "sha256": digest(archive.read_bytes())
    }))


class UpgradeTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.previous, self.release = Path(tmp.name)/"old", Path(tmp.name)/"new"
        self.payload = {SERVER: b"server", EF: b"10.0.16", "wwwroot/new.js": b"ok"}

    def test_equal_size_upgrade_and_rollback_with_additions_and_deletions(self):
        seal(self.previous, {SERVER: b"server", EF: b"10.0.14", "old.txt": b"remove"}, LEGACY)
        seal(self.release, self.payload, STAMP)
        launches = []
        rehearse(self.release, self.previous, lambda root: launches.append((root/EF).read_bytes()))
        self.assertEqual(launches, [b"10.0.16"])

    def test_expired_baseline_uses_fixture_and_checks_two_second_collision(self):
        seal(self.release, self.payload, STAMP)
        with patch("rehearse_linux_package.subprocess.check_output", return_value="1798070627"):
            with self.assertRaisesRegex(ValueError, "timestamp"):
                check_stamp(self.release, "a" * 40)
        rehearse(self.release)

    def test_legacy_candidate_and_same_timestamp_change_blocked(self):
        seal(self.previous, {SERVER: b"server", EF: b"10.0.14"}, STAMP)
        seal(self.release, self.payload, STAMP)
        with self.assertRaisesRegex(ValueError, "collision"):
            rehearse(self.release, self.previous)
        legacy = self.previous.parent / "legacy"
        seal(legacy, self.payload, LEGACY)
        with self.assertRaisesRegex(ValueError, "legacy"):
            rehearse(legacy)

    def test_corrupt_upload_never_starts(self):
        seal(self.release, self.payload, STAMP)
        next(self.release.glob("*.zip")).write_bytes(b"corrupt")
        with self.assertRaisesRegex(ValueError, "checksum"):
            rehearse(self.release, smoke=lambda _: self.fail("Corrupt package started"))

    @patch("rehearse_linux_package.USE_RSYNC", True)
    def test_successful_transfer_exit_with_stale_files_still_fails(self):
        self.previous.mkdir()
        self.release.mkdir()
        (self.release/EF).write_bytes(b"16")
        with patch("rehearse_linux_package.subprocess.run"):
            with self.assertRaisesRegex(ValueError, "inventory"):
                transition(self.release, self.previous, {EF: digest(b"16")})


class DeploymentTests(unittest.TestCase):
    def bundle(self, files):
        result = io.BytesIO()
        with zipfile.ZipFile(result, "w") as z:
            for name, body in files.items():
                z.writestr(name, body)
        return result

    def test_all_expected_files_required_even_when_server_matches(self):
        expected = {SERVER: digest(b"app"), EF: digest(b"16"), "wwwroot/app.js": digest(b"js")}
        for prefix in ("", "wwwroot/"):
            files = {prefix+SERVER: b"app", prefix+EF: b"16", prefix+"wwwroot/app.js": b"js"}
            deployed.check_zip(self.bundle(files), expected)
            files[prefix+EF] = b"14"
            with self.assertRaisesRegex(ValueError, "checksum"):
                deployed.check_zip(self.bundle(files), expected)
            del files[prefix+EF]
            with self.assertRaises(KeyError):
                deployed.check_zip(self.bundle(files), expected)

    def test_wrong_or_ambiguous_root_fails_preflight(self):
        for files in ({}, {SERVER: b""}, {SERVER: b"one", "wwwroot/"+SERVER: b"two"}):
            with self.assertRaises(ValueError):
                deployed.check_zip(self.bundle(files), {}, preflight=True)

    def test_stale_runtime_file_fails_even_with_correct_server(self):
        with self.assertRaisesRegex(ValueError, "Unexpected"):
            deployed.check_zip(self.bundle({SERVER: b"app", "stale.dll": b"extra"}), {SERVER: digest(b"app")})

    @patch("check_deployed_release.subprocess.run")
    def test_http_200_alone_is_insufficient(self, run):
        checks = {key: {"isHealthy": True} for key in ("sql", "migrations", "imageStorage", "configuration")}
        response = run.return_value
        response.returncode = 0
        def payload(status="Healthy"):
            return json.dumps({"status": status, "checks": checks}).encode()
        response.stdout = payload() + b"\n200"
        self.assertTrue(deployed.probe())
        args = run.call_args.args[0]
        self.assertEqual(args[:2], ["curl", "-q"])
        self.assertEqual(args[-1], "https://rollandpaint.com/healthz/ready")
        self.assertFalse(set(args) & {"-k", "--insecure", "-L", "--location", "--location-trusted"})
        self.assertEqual(args[args.index("--max-time") + 1], "20")
        for code in (b"301", b"403", b"503", b"000"):
            response.stdout = payload() + b"\n" + code
            self.assertFalse(deployed.probe())
        response.stdout = payload("Degraded") + b"\n200"
        self.assertFalse(deployed.probe())
        for check in checks.values():
            for value in (False, 1, "true", None):
                check["isHealthy"] = value
                response.stdout = payload() + b"\n200"
                self.assertFalse(deployed.probe())
            check["isHealthy"] = True
        response.stdout = payload() + b"\n200"
        for failure in (28, 60, 63):
            response.returncode = failure
            self.assertFalse(deployed.probe())

    @patch("check_deployed_release.time.sleep")
    @patch("check_deployed_release.subprocess.run")
    def test_invalid_responses_never_pass_or_leak(self, run, sleep):
        run.return_value.returncode = 0
        with patch("sys.stdout", new_callable=io.StringIO) as log:
            for body in (b"secret", b"[]", b'{"status":"Healthy","checks":{}}'):
                run.return_value.stdout = body + b"\n200"
                with self.assertRaises(RuntimeError):
                    deployed.stable_readiness()
            run.side_effect = subprocess.TimeoutExpired("secret", 25)
            with self.assertRaises(RuntimeError):
                deployed.stable_readiness()
            self.assertNotIn("secret", log.getvalue())

    @patch("check_deployed_release.time.sleep")
    def test_readiness_resets_after_failure(self, sleep):
        with patch.object(deployed, "probe", side_effect=[True, True, TimeoutError(), True, True, True]) as probe:
            deployed.stable_readiness()
            self.assertEqual(probe.call_count, 6)
        with patch.object(deployed, "probe", side_effect=[True, True, False] * 6):
            with self.assertRaises(RuntimeError):
                deployed.stable_readiness()

    def test_workflow_gates_apply_to_both_directions(self):
        workflows = Path(__file__).resolve().parents[2] / ".github/workflows"
        deploy = (workflows/"deploy.yml").read_text()
        self.assertIn("environment: production", deploy)
        self.assertIn("vars.LINUX_PRODUCTION_ENABLED == 'true'", deploy)
        self.assertLess(deploy.index("--preflight"), deploy.index("az webapp deploy"))
        self.assertEqual(deploy.count("npm --prefix e2e run test:hosted"), 2)
        self.assertIn("artifacts/rollback --preflight pinned", deploy)
        self.assertIn("artifacts/release --preflight access", deploy)
        for folder in ("release", "rollback"):
            self.assertIn("check_deployed_release.py artifacts/" + folder,
                          deploy.split("id: deploy\n")[1])
        self.assertIn("steps.deploy.outcome == 'success' && steps.healthy.outcome == 'success'", deploy)
        ci = (workflows/"ci.yml").read_text().split("  migration-artifacts:")[1]
        self.assertLess(ci.index("--startup"), ci.index("actions/upload-artifact"))


if __name__ == "__main__":
    unittest.main()
