"""Check production release retention without contacting Azure or pushing tags."""
import json
import subprocess
import unittest
from unittest.mock import patch

from check_release_retention import check_hold, check_rules, read_rules
from record_release import next_record
from resolve_release_run import read_rollback_pin


class ReleaseRecordTests(unittest.TestCase):
    def setUp(self):
        self.a, self.b, self.c = [
            {'commit': c * 40, 'ciRunId': str(i), 'sha256': c * 64}
            for i, c in enumerate('abc', 1)
        ]

    def read_tag(self, record):
        with patch('resolve_release_run.subprocess.check_output',
                   side_effect=[json.dumps(record), record['commit']]):
            return read_rollback_pin()

    def test_first_promotion_keeps_the_original_single_pin_as_previous(self):
        current = self.read_tag(self.a)
        self.assertEqual(self.a, current)
        self.assertEqual({**self.b, 'previous': self.a}, next_record(current, self.b))

    def test_only_two_distinct_healthy_pairs_are_recorded(self):
        current = self.read_tag(next_record(self.a, self.b))
        self.assertEqual({**self.c, 'previous': self.b}, next_record(current, self.c))
        self.assertEqual({**self.a, 'previous': self.b}, next_record(current, self.a))

    def test_redeploy_preserves_the_prior_distinct_pin(self):
        self.assertEqual(self.a, next_record(self.a, self.a))
        current = next_record(self.a, self.b)
        self.assertEqual(current, next_record(current, {**self.b, 'ciRunId': 2}))

    def test_distinct_run_for_same_commit_and_digest_has_a_different_path(self):
        another = {**self.a, 'ciRunId': '42'}
        self.assertEqual({**another, 'previous': self.a}, next_record(self.a, another))

    def test_bad_previous_pin_is_rejected_before_deploy(self):
        for previous in [None, {}, self.a, {**self.b, 'sha256': ''}, {**self.b, 'ciRunId': '../'}]:
            with self.subTest(previous=previous), self.assertRaises(ValueError):
                self.read_tag({**self.a, 'previous': previous})


class ContainerHoldTests(unittest.TestCase):
    def test_named_hold_may_coexist_with_other_holds(self):
        check_hold({'hasLegalHold': True, 'legalHold': {
            'hasLegalHold': True, 'tags': [{'tag': 'other'}, {'tag': 'releaseprotection'}]}})

    def test_missing_inactive_or_unrelated_hold_fails_verification(self):
        active = {'hasLegalHold': True, 'tags': [{'tag': 'releaseprotection'}]}
        for outer, inner in [(False, active), (True, None), (True, {**active, 'hasLegalHold': False}),
                             (True, {**active, 'tags': []}), (True, {**active, 'tags': [{'tag': 'other'}]})]:
            with self.subTest(outer=outer, inner=inner), self.assertRaisesRegex(ValueError, 'releaseprotection'):
                check_hold({'hasLegalHold': outer, 'legalHold': inner})


class LifecycleTests(unittest.TestCase):
    def rule(self, prefixes, target='baseBlob', enabled=True):
        return {
            'name': 'cleanup', 'enabled': enabled,
            'definition': {
                'filters': {'prefixMatch': prefixes, 'blobTypes': ['blockBlob']},
                'actions': {target: {'delete': {'daysAfterCreationGreaterThan': 30}}},
            },
        }

    def test_rejects_broad_and_narrow_deletion_rules_including_versions(self):
        for prefixes in [None, [], ['releases'], ['releases/linux-x64/'],
                         ['other/', 'releases/linux-x64/abc/']]:
            for target in ['baseBlob', 'version', 'snapshot']:
                with self.subTest(prefixes=prefixes, target=target), self.assertRaisesRegex(
                        ValueError, 'cleanup'):
                    check_rules([self.rule(prefixes, target)], 'releases')

    def test_tag_filter_alone_does_not_exclude_releases(self):
        rule = self.rule([])
        rule['definition']['filters']['blobIndexMatch'] = [
            {'name': 'expired', 'op': '==', 'value': 'true'}]
        with self.assertRaises(ValueError):
            check_rules([rule], 'releases')

    def test_unrelated_disabled_and_non_delete_rules_are_safe(self):
        tier = self.rule([])
        tier['definition']['actions'] = {'baseBlob': {'tierToCool': {}, 'delete': None}}
        check_rules([self.rule(['other/', 'releases/other/']), self.rule([], enabled=False),
                     tier], 'releases')

    def test_only_explicit_policy_not_found_is_safe(self):
        with patch('subprocess.run') as cli:
            cli.return_value = subprocess.CompletedProcess([], 1, '', 'Code: ManagementPolicyNotFound\n')
            self.assertEqual([], read_rules('az', 'storage', 'rg'))
            for error in ('Code: AuthorizationFailed', 'Connection reset', 'ResourceGroupNotFound'):
                cli.return_value = subprocess.CompletedProcess([], 1, '', error)
                with self.assertRaises(RuntimeError):
                    read_rules('az', 'storage', 'rg')

    def test_transient_reset_retries_and_persistent_failure_stops_verification(self):
        reset = subprocess.CompletedProcess([], 1, '', 'ConnectionResetError')
        success = subprocess.CompletedProcess([], 0, '{"policy":{"rules":[]}}', '')
        with patch('check_release_retention.time.sleep'), patch('subprocess.run') as cli:
            cli.side_effect = [reset, success]
            self.assertEqual([], read_rules('az', 'storage', 'rg'))
            cli.side_effect = [reset] * 4
            with self.assertRaisesRegex(RuntimeError, 'ConnectionResetError'):
                read_rules('az', 'storage', 'rg')


if __name__ == '__main__':
    unittest.main()
