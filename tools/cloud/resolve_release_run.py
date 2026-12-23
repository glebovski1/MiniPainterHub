"""Select a trusted CI push and determine whether its pinned predecessor is available."""
from datetime import datetime, timedelta, timezone
import json
import os
import re
import subprocess

TAG = 'refs/tags/production-last-good'
RETENTION = timedelta(days=30)  # migration-artifacts in ci.yml


def release_pin(record):
    """Return just the fields that identify one immutable ZIP and manifest."""
    if not isinstance(record, dict):
        raise ValueError('Invalid release pin')
    commit = record.get('commit')
    run_id = str(record.get('ciRunId'))
    digest = record.get('sha256')
    if not (isinstance(commit, str) and re.fullmatch(r'[0-9a-f]{40}', commit)
            and re.fullmatch(r'[0-9]+', run_id)
            and isinstance(digest, str) and re.fullmatch(r'[0-9a-f]{64}', digest)):
        raise ValueError('Invalid release pin')
    return {'commit': commit, 'ciRunId': run_id, 'sha256': digest}


def read_rollback_pin():
    ref = TAG
    rollback = json.loads(subprocess.check_output(
        ['git', 'for-each-ref', '--format=%(contents)', ref], text=True))
    pinned_commit = subprocess.check_output(
        ['git', 'rev-parse', ref + '^{commit}'], text=True).strip()
    if rollback['commit'] != pinned_commit:
        raise ValueError('Rollback record does not match the production-last-good tag target')
    current = release_pin(rollback)
    if 'previous' in rollback:
        previous = release_pin(rollback['previous'])
        if previous == current:
            raise ValueError('Previous release must be distinct from the current release')
        current['previous'] = previous
    return current


def rollback_mode(listing, pin, tagged_at, now, *, allow_manual):
    """Only a successful, complete artifact lookup can establish expiry."""
    artifacts = listing['artifacts']
    if (not isinstance(artifacts, list) or type(listing['total_count']) is not int
            or len(artifacts) != listing['total_count']):
        raise ValueError('Incomplete GitHub rollback artifact list')
    name = f"migration-{pin['commit']}-linux-x64"
    matches = []
    for artifact in artifacts:
        run_id = artifact['workflow_run']['id']
        if artifact['name'] != name or type(run_id) is not int or run_id <= 0:
            raise ValueError('Unexpected GitHub rollback metadata')
        if str(run_id) == pin['ciRunId']:
            matches.append(artifact)
    if len(matches) > 1 or (matches and not isinstance(matches[0]['expired'], bool)):
        raise ValueError('Ambiguous GitHub rollback artifact')
    if matches and not matches[0]['expired']:
        return 'artifact'
    # GitHub removes expired artifacts, and eventually the run itself. The healthy
    # tag postdates upload, so its age is a conservative lower bound on artifact age.
    if not matches and now - tagged_at < RETENTION:
        raise ValueError('Pinned rollback missing inside the retention window. Investigate before deploying.')
    if not allow_manual:
        raise ValueError('Rollback expired. Confirm the current app is healthy and has a recent Azure backup, '
                         'then dispatch Deploy on master with allow_manual_recovery enabled.')
    return 'snapshot'


def resolve(run, repository, rollback):
    if (run.get('name') != 'CI' or run.get('path') != '.github/workflows/ci.yml'
            or run.get('conclusion') != 'success' or run.get('status') != 'completed'
            or run.get('event') != 'push' or run.get('head_branch') != 'master'
            or run.get('repository', {}).get('full_name') != repository):
        raise ValueError('Only successful master-push CI releases may deploy')
    fields = {'run_id': str(run['id']), 'commit': run['head_sha'], 'rollback_run': str(rollback['ciRunId']),
              'rollback_commit': rollback['commit'], 'rollback_sha': rollback['sha256']}
    for key, value in fields.items():
        pattern = r'[0-9]+' if key in ('run_id','rollback_run') else r'[0-9a-f]{64}' if key == 'rollback_sha' else r'[0-9a-f]{40}'
        if not re.fullmatch(pattern, value):
            raise ValueError('Invalid release metadata')
    return fields


def main():
    selected = os.environ['SELECTED_RUN']
    if not re.fullmatch(r'[0-9]+', selected):
        raise ValueError('A numeric successful CI run is required')
    repo = os.environ['GITHUB_REPOSITORY']
    run = json.loads(subprocess.check_output(['gh', 'api', f'repos/{repo}/actions/runs/{selected}'], text=True))
    if str(run['id']) != selected:
        raise ValueError('CI returned a different run from the one selected')
    subprocess.run(['git', 'fetch', '--force', 'origin', f'{TAG}:{TAG}'], check=True)
    pin = read_rollback_pin()
    values = resolve(run, repo, pin)
    current_master = subprocess.check_output(
        ['gh', 'api', f'repos/{repo}/git/ref/heads/master', '--jq', '.object.sha'], text=True).strip()
    if values['commit'] != current_master:
        raise ValueError('Selected release has been superseded by a newer master revision')
    timestamp = int(subprocess.check_output(['git', 'for-each-ref', '--format=%(taggerdate:unix)', TAG], text=True))
    tagged_at = datetime.fromtimestamp(timestamp, timezone.utc)
    now = datetime.now(timezone.utc)
    if timestamp <= 0 or tagged_at > now:
        raise ValueError('Invalid production tag timestamp')
    name = f"migration-{pin['commit']}-linux-x64"
    listing = json.loads(subprocess.check_output(
        ['gh', 'api', f'repos/{repo}/actions/artifacts?name={name}&per_page=100'], text=True))
    values['rollback_mode'] = rollback_mode(
        listing, pin, tagged_at, now, allow_manual=os.environ['GITHUB_EVENT_NAME'] == 'workflow_dispatch'
        and os.environ.get('ALLOW_MANUAL_RECOVERY') == 'true')
    values['tagged_at'] = timestamp
    with open(os.environ['GITHUB_OUTPUT'], 'a', encoding='utf-8') as output:
        for key, value in values.items():
            output.write(f'{key}={value}\n')


if __name__ == '__main__':
    main()
