"""Read-only operator check for the release hold and lifecycle deletion rules."""
import argparse
import json
import shutil
import subprocess
import time

HOLD_TAG = 'releaseprotection'


def check_hold(container):
    hold = container.get('legalHold') or {}
    if (container.get('hasLegalHold') is not True or hold.get('hasLegalHold') is not True
            or not any(entry.get('tag') == HOLD_TAG for entry in (hold.get('tags') or []))):
        raise ValueError(f'Cannot confirm the required {HOLD_TAG} container legal hold')


def check_rules(rules, container):
    """Reject even tag-filtered deletion if the rule could reach a release path."""
    if not isinstance(rules, list):
        raise ValueError('Unexpected Azure lifecycle policy')
    archive = f'{container}/linux-x64/'
    for rule in rules:
        if rule.get('enabled') is False:
            continue
        definition = rule['definition']
        filters = definition.get('filters') or {}
        prefixes = filters.get('prefixMatch') or ['']
        if not any(archive.startswith(p) or p.startswith(archive) for p in prefixes):
            continue
        for target, actions in definition['actions'].items():
            if actions and actions.get('delete') is not None:
                raise ValueError(f"Lifecycle rule {rule['name']} can delete {target} under {archive}")


def read_azure(command):
    # Retry each read independently. A failed request is never evidence of a missing policy.
    for attempt in range(4):
        result = subprocess.run(command, capture_output=True, text=True)
        if not result.returncode or 'ConnectionResetError' not in result.stderr or attempt == 3:
            return result
        time.sleep(2 ** attempt)


def read_rules(az, account, group):
    result = read_azure([
        az, 'storage', 'account', 'management-policy', 'show', '--account-name', account,
        '--resource-group', group, '--only-show-errors', '--output', 'json',
    ])
    if result.returncode:
        # An absent policy is safe. A denied or failed lookup proves nothing.
        if 'Code: ManagementPolicyNotFound' in result.stderr.splitlines():
            return []
        raise RuntimeError(f'Cannot check the storage lifecycle policy: {result.stderr.strip()}')
    return json.loads(result.stdout)['policy']['rules']


def check_retention(account_name, resource_group, container_name):
    az = shutil.which('az')
    if not az:
        raise FileNotFoundError('Azure CLI is required to check release retention')
    result = read_azure([
        az, 'storage', 'container-rm', 'show', '--storage-account', account_name,
        '--resource-group', resource_group, '--name', container_name,
        '--only-show-errors', '--output', 'json',
    ])
    if result.returncode:
        raise RuntimeError(f'Cannot check the release container: {result.stderr.strip()}')
    container = json.loads(result.stdout)
    if container['name'] != container_name or container['publicAccess'] not in (None, 'None'):
        raise ValueError('Expected the private release container')
    check_hold(container)
    check_rules(read_rules(az, account_name, resource_group), container_name)
    print(f'Verified active container legal hold: {HOLD_TAG}')
    print(f'No enabled lifecycle deletion rule targets {account_name}/{container_name}/linux-x64/')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--account-name', required=True)
    parser.add_argument('--resource-group', required=True)
    parser.add_argument('--container-name', required=True)
    check_retention(**vars(parser.parse_args()))
