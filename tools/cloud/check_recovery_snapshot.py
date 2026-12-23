"""Require a recent App Service backup of the current release before a manual fallback."""
from datetime import datetime, timedelta, timezone
import json
import os
import sys


def latest_snapshot(response, tagged_at, now):
    # Azure's automatic backup timestamps are UTC, sometimes without an offset.
    times = []
    for snapshot in response['value']:
        raw = snapshot['properties']['time']
        if not isinstance(raw, str) or 'T' not in raw:
            raise ValueError('Invalid App Service snapshot timestamp')
        stamp = datetime.fromisoformat(raw.replace('Z', '+00:00'))
        if stamp.tzinfo is None:
            stamp = stamp.replace(tzinfo=timezone.utc)
        if tagged_at < stamp <= now and now - stamp <= timedelta(hours=3):
            times.append(stamp)
    if not times:
        raise ValueError('No App Service snapshot after the healthy tag in the last three hours. Stop deployment.')
    return max(times).astimezone(timezone.utc).isoformat()


if __name__ == '__main__':
    tagged_at = datetime.fromtimestamp(int(os.environ['TAGGED_AT']), timezone.utc)
    print(latest_snapshot(json.load(sys.stdin), tagged_at, datetime.now(timezone.utc)))
