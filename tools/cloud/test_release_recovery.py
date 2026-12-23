"""Exercise the deployment decision with no live GitHub, Azure, or Git operations."""
from datetime import datetime, timedelta, timezone
import hashlib
import json
import os
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import patch
import zipfile

from check_recovery_snapshot import latest_snapshot
from resolve_release_run import main, rollback_mode
from verify_release_package import verify


NOW = datetime(2026, 12, 22, 20, tzinfo=timezone.utc)
PIN = {'commit': 'a' * 40, 'ciRunId': '123', 'sha256': 'b' * 64}
ARTIFACT = {'name': f"migration-{PIN['commit']}-linux-x64",
            'workflow_run': {'id': 123}, 'expired': False}


def listing(*items):
    return {'artifacts': list(items), 'total_count': len(items)}


class RollbackSelectionTests(unittest.TestCase):
    def mode(self, response, age=31, allow=True):
        return rollback_mode(response, PIN, NOW - timedelta(days=age), NOW, allow_manual=allow)

    def test_live_artifact_always_wins_even_after_30_days_or_manual_opt_in(self):
        other = dict(ARTIFACT, workflow_run={'id': 456})
        for allow in (False, True):
            self.assertEqual('artifact', self.mode(listing(other, ARTIFACT), allow=allow))
        with self.assertRaisesRegex(ValueError, 'missing'):
            self.mode(listing(other), age=5)

    def test_expired_and_purged_artifacts_require_manual_consent(self):
        for result, age in [(listing(dict(ARTIFACT, expired=True)), 5), (listing(), 30)]:
            with self.assertRaisesRegex(ValueError, 'allow_manual_recovery'):
                self.mode(result, age=age, allow=False)
            self.assertEqual('snapshot', self.mode(result, age=age))

    def test_early_disappearance_and_ambiguous_results_fail_closed(self):
        with self.assertRaisesRegex(ValueError, 'missing'):
            self.mode(listing(), age=29)
        for result in (listing(ARTIFACT, ARTIFACT), listing(dict(ARTIFACT, expired='false')),
                       listing(dict(ARTIFACT, name='wrong')), listing(dict(ARTIFACT, workflow_run={'id': 0})),
                       {'total_count': 1, 'artifacts': []}, {'total_count': False, 'artifacts': []}):
            with self.subTest(result=result), self.assertRaises(ValueError):
                self.mode(result)


class ResolverTests(unittest.TestCase):
    def setUp(self):
        self.run = dict(id=456, name='CI', path='.github/workflows/ci.yml', event='push',
                        status='completed', conclusion='success', head_branch='master',
                        head_sha='c' * 40, repository={'full_name': 'example/repo'})
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.output = Path(tmp.name) / 'output'

    def resolve(self, response, event='workflow_dispatch', allow='true', master='c' * 40):
        env = dict(GITHUB_REPOSITORY='example/repo', GITHUB_EVENT_NAME=event, SELECTED_RUN='456',
                   GITHUB_OUTPUT=str(self.output), ALLOW_MANUAL_RECOVERY=allow)
        tag = str(int((datetime.now(timezone.utc) - timedelta(days=31)).timestamp()))
        calls = [json.dumps(self.run), json.dumps(PIN), PIN['commit'], master, tag, response]
        with patch.dict(os.environ, env), patch('subprocess.run'), patch('subprocess.check_output',
                                                                        side_effect=calls) as read:
            main()
            self.assertIn('actions/artifacts?name=' + ARTIFACT['name'], read.call_args.args[0][-1])
        return dict(line.split('=', 1) for line in self.output.read_text().splitlines())

    def test_automatic_run_cannot_opt_into_manual_restore(self):
        empty = json.dumps(listing())
        for event, allow in [('workflow_run', 'true'), ('workflow_dispatch', 'false')]:
            with self.assertRaisesRegex(ValueError, 'allow_manual_recovery'):
                self.resolve(empty, event, allow)
            self.assertFalse(self.output.exists())
        self.assertEqual('snapshot', self.resolve(empty)['rollback_mode'])

    def test_automatic_run_emits_exact_pinned_rollback(self):
        values = self.resolve(json.dumps(listing(ARTIFACT)), 'workflow_run', 'false')
        self.assertEqual('artifact', values['rollback_mode'])
        self.assertEqual(PIN['sha256'], values['rollback_sha'])
        self.assertEqual(PIN['ciRunId'], values['rollback_run'])
        self.assertEqual(PIN['commit'], values['rollback_commit'])

    def test_github_errors_do_not_authorize_fallback(self):
        for response in [subprocess.CalledProcessError(1, 'gh api'), 'invalid JSON', '{}']:
            with self.assertRaises((subprocess.CalledProcessError, ValueError, KeyError)):
                self.resolve(response)
            self.assertFalse(self.output.exists())

    def test_wrong_ci_run_or_superseded_master_never_deploys(self):
        original = self.run
        with self.assertRaisesRegex(ValueError, 'superseded'):
            self.resolve('[]', master='d' * 40)
        for key, value in [('id', 457), ('event', 'pull_request'), ('head_branch', 'other'),
                           ('repository', {'full_name': 'other/repo'}), ('conclusion', 'failure'),
                           ('status', 'in_progress'), ('path', '.github/workflows/other.yml')]:
            self.run = {**original, key: value}
            with self.subTest(key=key), self.assertRaises(ValueError):
                self.resolve('[]')
        self.assertFalse(self.output.exists())


class SnapshotTests(unittest.TestCase):
    def latest(self, *times):
        response = {'value': [{'properties': {'time': value}} for value in times]}
        return latest_snapshot(response, NOW - timedelta(hours=4), NOW)

    def test_selects_latest_utc_time_from_unsorted_app_service_response(self):
        self.assertEqual('2026-12-22T19:56:55.656103+00:00',
                         self.latest('2026-12-22T19:56:55.6561030', '2026-12-22T18:00:00Z'))
        self.assertEqual('2026-12-22T17:00:00+00:00', self.latest('2026-12-22T18:00:00+01:00'))

    def test_missing_stale_future_and_invalid_snapshots_block_deployment(self):
        for times in [(), ('2026-12-22T16:59:59Z',), ('2026-12-22T20:00:01Z',), ('invalid',)]:
            with self.subTest(times=times), self.assertRaises(ValueError):
                self.latest(*times)

    def test_backup_must_postdate_the_last_healthy_release(self):
        response = {'value': [{'properties': {'time': '2026-12-22T19:00:00Z'}}]}
        with self.assertRaises(ValueError):
            latest_snapshot(response, NOW - timedelta(minutes=30), NOW)


class PackageVerificationTests(unittest.TestCase):
    def test_different_zip_or_manifest_never_passes_the_production_pin(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = Path(tmp)
            archive = folder / 'minipainterhub-linux-x64.zip'
            with zipfile.ZipFile(archive, 'w') as package:
                package.writestr('app.dll', b'app')
            digest = hashlib.sha256(archive.read_bytes()).hexdigest()
            manifest = dict(PIN, sha256=digest, runtime='linux-x64', releaseEligible=True, workingTreeDirty=False,
                            archive=archive.name, files={'app.dll': hashlib.sha256(b'app').hexdigest()})
            path = archive.with_suffix('.manifest.json')
            path.write_text(json.dumps(manifest))
            args = (folder, PIN['commit'], PIN['ciRunId'])
            self.assertEqual(digest, verify(*args, expected_sha=digest))
            with self.assertRaisesRegex(ValueError, 'checksum'):
                verify(*args, expected_sha=PIN['sha256'])
            path.write_text(json.dumps(dict(manifest, ciRunId='999')))
            with self.assertRaisesRegex(ValueError, 'provenance'):
                verify(*args, expected_sha=digest)
            path.write_text(json.dumps(manifest))
            archive.write_bytes(b'corrupt')
            with self.assertRaisesRegex(ValueError, 'checksum'):
                verify(*args)


if __name__ == '__main__':
    unittest.main()
