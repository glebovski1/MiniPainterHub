"""Build one annotated tag record for the two most recent distinct healthy releases."""
import json
import os

from resolve_release_run import read_rollback_pin, release_pin


def next_record(current, candidate):
    new = release_pin(candidate)
    old = release_pin(current)
    if new != old:
        new['previous'] = old
    elif 'previous' in current:
        # Repeating a successful run must not displace the previous rollback.
        new['previous'] = release_pin(current['previous'])
    return new


if __name__ == '__main__':
    candidate = {'commit': os.environ['RELEASE_COMMIT'], 'ciRunId': os.environ['RELEASE_RUN'],
                 'sha256': os.environ['RELEASE_SHA']}
    print(json.dumps(next_record(read_rollback_pin(), candidate)))
