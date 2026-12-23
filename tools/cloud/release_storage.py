"""Shared Blob Storage addressing and verified staging for sealed Linux releases."""
import json
import re
import shutil
import subprocess
import tempfile
from contextlib import contextmanager
from pathlib import Path

from verify_release_package import verify

ZIP = 'minipainterhub-linux-x64.zip'
MANIFEST = 'minipainterhub-linux-x64.manifest.json'


def add_release_arguments(parser):
    parser.add_argument('destination', type=Path)
    parser.add_argument('--account-name', required=True)
    parser.add_argument('--container-name', required=True)
    parser.add_argument('--commit', required=True)
    parser.add_argument('--run-id', required=True)
    parser.add_argument('--sha256', required=True)


class ReleaseBlobs:
    def __init__(self, *, account_name, container_name, commit, run_id, sha256):
        if not (re.fullmatch(r'[0-9a-f]{40}', commit) and re.fullmatch(r'[0-9]+', run_id)
                and re.fullmatch(r'[0-9a-f]{64}', sha256)):
            raise ValueError('Invalid release pin')
        self.commit, self.run_id, self.sha256 = commit, run_id, sha256
        self.prefix = f'linux-x64/{commit}/{run_id}/{sha256}'
        self.az = shutil.which('az')  # The Windows CLI installs az.cmd.
        if self.az is None:
            raise FileNotFoundError('Azure CLI is required for release storage')
        self.options = ['--auth-mode', 'login', '--account-name', account_name,
                        '--container-name', container_name, '--only-show-errors']

    def _command(self, operation, filename):
        return [self.az, 'storage', 'blob', operation, *self.options,
                '--name', f'{self.prefix}/{filename}']

    def exists(self, filename):
        result = subprocess.run([*self._command('exists', filename), '--output', 'json'],
                                check=True, stdout=subprocess.PIPE, text=True)
        present = json.loads(result.stdout).get('exists')
        if not isinstance(present, bool):
            raise ValueError(f'Unexpected Azure existence result for {filename}')
        return present

    def upload(self, path):
        # A competing upload after the existence check must never be overwritten.
        subprocess.run([*self._command('upload', path.name), '--file', str(path),
                        '--overwrite', 'false', '--if-none-match', '*',
                        '--no-progress', '--output', 'none'], check=True)

    def download(self, path):
        subprocess.run([*self._command('download', path.name), '--file', str(path),
                        '--overwrite', 'false', '--no-progress', '--output', 'none'], check=True)

    def verify(self, folder):
        verify(folder, self.commit, self.run_id, expected_sha=self.sha256)

    @contextmanager
    def stage(self, destination):
        """Expose a deployable directory only after both downloads pass verification."""
        if destination.exists():
            raise FileExistsError(f'Refusing to reuse release directory: {destination}')
        destination.parent.mkdir(parents=True, exist_ok=True)
        with tempfile.TemporaryDirectory(dir=destination.parent) as tmp:
            staged = Path(tmp) / 'package'
            staged.mkdir()
            yield staged
            self.verify(staged)
            staged.rename(destination)
