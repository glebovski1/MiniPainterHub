"""Exercise the real package verifier with simulated Azure CLI downloads."""
import hashlib
import io
import json
import subprocess
import tempfile
import unittest
import zipfile
from pathlib import Path
from unittest.mock import patch

from download_rollback import download_rollback
from resolve_release_run import read_rollback_pin


class RollbackTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.target = Path(temp.name) / 'rollback'
        self.commit = 'a' * 40
        self.run_id = '123'
        self.zip_name = 'minipainterhub-linux-x64.zip'
        self.manifest_name = 'minipainterhub-linux-x64.manifest.json'
        data = io.BytesIO()
        with zipfile.ZipFile(data, 'w') as bundle:
            bundle.writestr('app.dll', b'fixture')
        self.archive = data.getvalue()
        self.digest = hashlib.sha256(self.archive).hexdigest()
        self.manifest = {
            'commit': self.commit, 'ciRunId': self.run_id, 'runtime': 'linux-x64',
            'archive': self.zip_name, 'sha256': self.digest, 'releaseEligible': True,
            'workingTreeDirty': False, 'files': {'app.dll': hashlib.sha256(b'fixture').hexdigest()},
        }
        self.pin = dict(account_name='testaccount', container_name='releases',
                        commit=self.commit, run_id=self.run_id, sha256=self.digest)
        self.requests = []
        self.unavailable = None
        executable = patch('release_storage.shutil.which', return_value='az')
        executable.start()
        self.addCleanup(executable.stop)
        cli = patch('release_storage.subprocess.run', side_effect=self.download)
        cli.start()
        self.addCleanup(cli.stop)

    def download(self, args, *, check):
        self.assertTrue(check)
        self.assertEqual(['az', 'storage', 'blob', 'download'], args[:4])
        self.assertEqual('login', args[args.index('--auth-mode') + 1])
        self.assertEqual('testaccount', args[args.index('--account-name') + 1])
        self.assertEqual('releases', args[args.index('--container-name') + 1])
        blob = args[args.index('--name') + 1]
        self.requests.append(blob)
        path = Path(args[args.index('--file') + 1])
        self.assertEqual(path.name, blob.split('/')[-1])
        if path.name == self.unavailable:
            path.write_bytes(b'partial transfer')
            raise subprocess.CalledProcessError(1, args)
        path.write_bytes(self.archive if path.name == self.zip_name else json.dumps(self.manifest).encode())

    def test_downloads_exact_pinned_pair_and_publishes_only_verified_files(self):
        download_rollback(self.target, **self.pin)
        prefix = f'linux-x64/{self.commit}/{self.run_id}/{self.digest}/'
        self.assertEqual([prefix + self.manifest_name, prefix + self.zip_name], self.requests)
        self.assertEqual(self.archive, (self.target / self.zip_name).read_bytes())
        self.assertEqual(self.manifest, json.loads((self.target / self.manifest_name).read_bytes()))

    def test_failed_download_does_not_leave_a_partial_package_or_use_a_fallback(self):
        for name, count in ((self.manifest_name, 1), (self.zip_name, 2)):
            with self.subTest(name=name):
                self.requests.clear()
                self.unavailable = name
                with self.assertRaises(subprocess.CalledProcessError):
                    download_rollback(self.target, **self.pin)
                self.assertEqual(count, len(self.requests))
                self.assertEqual([], list(self.target.parent.iterdir()))

    def test_refuses_stale_directory(self):
        self.target.mkdir()
        with self.assertRaises(FileExistsError):
            download_rollback(self.target, **self.pin)
        self.assertFalse(self.requests)

    def test_invalid_pin_fails_before_download(self):
        for key, value in [('commit', '../tag'), ('run_id', '12/3'), ('sha256', '')]:
            with self.subTest(key=key), self.assertRaises(ValueError):
                download_rollback(self.target, **{**self.pin, key: value})
        self.assertFalse(self.requests)

    def test_tag_target_must_match_annotated_commit(self):
        with patch('resolve_release_run.subprocess.check_output',
                   side_effect=[json.dumps({'commit': self.commit}), 'b' * 40]):
            with self.assertRaisesRegex(ValueError, 'tag target'):
                read_rollback_pin()

    def test_rejects_incorrect_provenance_or_file_inventory(self):
        for key, value in [('commit', 'b' * 40), ('ciRunId', '456'), ('runtime', 'win-x64'),
                           ('releaseEligible', False), ('workingTreeDirty', True),
                           ('files', {}), ('files', {'app.dll': '0' * 64})]:
            with self.subTest(key=key), patch.dict(self.manifest, {key: value}):
                with self.assertRaises(ValueError):
                    download_rollback(self.target, **self.pin)
                self.assertFalse(self.target.exists())

    def test_matching_blob_and_manifest_cannot_override_tag_digest(self):
        self.archive += b'changed'
        self.manifest['sha256'] = hashlib.sha256(self.archive).hexdigest()
        with self.assertRaisesRegex(ValueError, 'checksum mismatch'):
            download_rollback(self.target, **self.pin)
        self.assertFalse(self.target.exists())


if __name__ == '__main__':
    unittest.main()
