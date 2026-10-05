# SPDX-License-Identifier: 0BSD
"""Pure manifest/selection controls. No Blender, subprocess, reader, writer or retail source is invoked."""

import copy
import hashlib
import json
import os
import tempfile
import unittest
from types import SimpleNamespace
from unittest import mock

import run_blender_hops as run


class ArtifactManifestTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.addCleanup(self.temporary.cleanup)
        self.root = self.temporary.name
        self.launch_guard = mock.patch.object(run.bl, 'launch', side_effect=AssertionError('native launch forbidden'))
        self.launch_guard.start()
        self.addCleanup(self.launch_guard.stop)

    def artifact(self, name):
        path = os.path.join(self.root, name)
        with open(path, 'wb') as stream:
            stream.write(b'path-presence fixture; never decoded')
        return path

    def manifest(self, name, schema, samples):
        document = {'schema': schema, 'samples': samples, 'unknownManifestField': {'kept': 'original bytes'}}
        raw = (json.dumps(document, ensure_ascii=False, indent=2) + '\n').encode('utf-8')
        path = os.path.join(self.root, name)
        with open(path, 'wb') as stream:
            stream.write(raw)
        return path, raw

    def load(self, samples, schema='gate1c-artifacts/1'):
        path, _ = self.manifest('artifacts.json', schema, samples)
        return run.load_samples([path])[1]

    @staticmethod
    def selection(samples, key='package', text_filter=None, limit=None):
        present, missing = run.select(samples, key, text_filter, limit)
        return present, missing, run.selection_report(samples, key, present, missing, text_filter, limit)

    def test_both_exact_schemas_preserve_original_bytes_fields_and_order(self):
        original = [
            {'id': 'same', 'entry': 'x/é.bin', 'partial': False, 'memoryRefused': [],
             'newSourceField': {'ordinal': 7, 'names': ['B', 'A']}},
            {'id': 'same', 'entry': 'other.bin', 'partial': True, 'partialReasons': ['package: refused'],
             'exitCodes': {'package': 1}, 'newSourceField': {'ordinal': 3}},
        ]
        before = copy.deepcopy(original)
        for schema in ('gate1a-artifacts/1', 'gate1c-artifacts/1'):
            with self.subTest(schema=schema):
                path, raw = self.manifest(schema[:6] + '.json', schema, original)
                manifests, samples = run.load_samples([path])
                self.assertEqual(schema, manifests[0]['schema'])
                self.assertEqual(hashlib.sha256(raw).hexdigest(), manifests[0]['sha256'])
                self.assertEqual(os.path.abspath(path), manifests[0]['path'])
                self.assertEqual(2, manifests[0]['samples'])
                self.assertEqual(original, [sample['_manifestSample'] for sample in samples])
                self.assertEqual(['x/é.bin', 'other.bin'], [sample['entry'] for sample in samples])
                self.assertNotEqual(samples[0]['_unit'], samples[1]['_unit'])
                with open(path, 'rb') as stream:
                    self.assertEqual(raw, stream.read())
        self.assertEqual(before, original)

    def test_mixed_manifests_preserve_same_count_distinct_source_membership(self):
        a = {'id': 'duplicate', 'source': 'one', 'sha256': 'a' * 64}
        b = {'id': 'duplicate', 'source': 'two', 'sha256': 'b' * 64}
        p0, _ = self.manifest('a.json', 'gate1a-artifacts/1', [a])
        p1, _ = self.manifest('c.json', 'gate1c-artifacts/1', [b])
        manifests, samples = run.load_samples([p0, p1])
        self.assertEqual(['gate1a-artifacts/1', 'gate1c-artifacts/1'], [m['schema'] for m in manifests])
        self.assertEqual([a, b], [s['_manifestSample'] for s in samples])
        self.assertNotEqual([b, a], [s['_manifestSample'] for s in samples])
        self.assertTrue(samples[0]['_unit'].startswith('m0-0000_'))
        self.assertTrue(samples[1]['_unit'].startswith('m1-0000_'))

    def test_private_bookkeeping_does_not_destroy_colliding_source_fields(self):
        original = {'id': 'source', '_unit': 'source-owned-unit', '_manifestSample': {'sourceOwned': True},
                    '_unknown': {'keep': None}}
        sample = self.load([original])[0]
        self.assertEqual(original, sample['_manifestSample'])
        self.assertNotEqual(original['_unit'], sample['_unit'])
        report = self.selection([sample])[2]
        self.assertEqual(original, report['rows'][0]['sample'])

    def test_unknown_or_nearby_schema_is_rejected(self):
        for schema in (None, 'gate1c-artifacts/2', 'gate1c-artifacts/1-extra', 'gate2-artifacts/1'):
            with self.subTest(schema=schema):
                path, _ = self.manifest('bad.json', schema, [])
                with self.assertRaisesRegex(SystemExit, 'not a supported'):
                    run.load_samples([path])

    def test_samples_must_be_an_explicit_array_of_objects(self):
        for samples in (None, {}, 'sample', [None], ['entry']):
            with self.subTest(samples=samples):
                path, _ = self.manifest('bad-rows.json', 'gate1c-artifacts/1', samples)
                with self.assertRaisesRegex(SystemExit, 'samples array of objects'):
                    run.load_samples([path])

    def test_present_artifact_selection_can_be_complete_without_export_acceptance(self):
        samples = self.load([{'id': 'a', 'package': self.artifact('a.zip')},
                             {'id': 'b', 'package': self.artifact('b.zip')}])
        present, missing, report = self.selection(samples)
        self.assertEqual(['a', 'b'], [sample['id'] for sample in present])
        self.assertEqual([], missing)
        self.assertTrue(report['complete'])
        self.assertEqual({'selected-present': 2}, report['counts'])
        summary = run.summarize({}, SimpleNamespace(launches=[]), '', {'d': report})
        self.assertTrue(summary['selectionComplete'])
        self.assertFalse(summary['finalExportAccepted'])

    def test_declared_missing_file_remains_failed_not_a_smaller_selection(self):
        missing_path = os.path.join(self.root, 'absent.zip')
        samples = self.load([{'id': 'missing', 'package': missing_path}])
        present, missing, report = self.selection(samples)
        self.assertEqual([], present)
        self.assertEqual(['missing'], [sample['id'] for sample in missing])
        self.assertFalse(report['complete'])
        self.assertEqual({'declared-file-missing': 1}, report['counts'])
        runner = SimpleNamespace(write_result=mock.Mock(), log=mock.Mock())
        documents = run.missing_samples(runner, 'd', 'package', missing)
        self.assertEqual(1, len(documents))
        self.assertFalse(documents[0]['passed'])
        self.assertEqual(missing_path, documents[0]['package'])

    def test_null_absent_empty_decline_and_memory_refusal_stay_explicit(self):
        original = [
            {'id': 'null', 'package': None, 'partial': True, 'partialReasons': ['package: unsupported']},
            {'id': 'decline', 'role': 'declined-control', 'exitCodes': {'info': 1}},
            {'id': 'memory', 'package': '', 'memoryRefused': ['package'], 'partial': False},
        ]
        samples = self.load(original)
        present, missing, report = self.selection(samples)
        self.assertEqual(([], []), (present, missing))
        self.assertEqual({'no-artifact-produced': 3}, report['counts'])
        self.assertFalse(report['complete'])
        self.assertEqual(original, [row['sample'] for row in report['rows']])
        self.assertIsNone(report['rows'][0]['sample']['package'])
        self.assertNotIn('package', report['rows'][1]['sample'])
        self.assertEqual('', report['rows'][2]['sample']['package'])

    def test_filter_and_limit_exclusions_retain_all_original_rows(self):
        original = [
            {'id': 'exclude', 'package': self.artifact('excluded.zip')},
            {'id': 'keep-first', 'package': self.artifact('first.zip')},
            {'id': 'keep-second', 'package': self.artifact('second.zip')},
            {'id': 'keep-unproduced', 'package': None, 'partial': True},
        ]
        samples = self.load(original)
        present, missing, report = self.selection(samples, text_filter='keep', limit=1)
        self.assertEqual(['keep-first'], [sample['id'] for sample in present])
        self.assertEqual([], missing)
        self.assertEqual(['excluded-by-filter', 'selected-present', 'excluded-by-limit', 'no-artifact-produced'],
                         [row['state'] for row in report['rows']])
        self.assertEqual(original, [row['sample'] for row in report['rows']])
        self.assertFalse(report['complete'])

    def test_limit_retains_existing_declared_artifact_selection_order(self):
        samples = self.load([{'id': 'unproduced', 'package': None},
                             {'id': 'first', 'package': self.artifact('first.zip')},
                             {'id': 'second', 'package': self.artifact('second.zip')}])
        present, _, report = self.selection(samples, limit=1)
        self.assertEqual(['first'], [sample['id'] for sample in present])
        self.assertEqual(['no-artifact-produced', 'selected-present', 'excluded-by-limit'],
                         [row['state'] for row in report['rows']])

    def test_artifact_presence_for_one_hop_cannot_complete_another(self):
        samples = self.load([{'id': 'glb-only', 'glb': self.artifact('model.glb'), 'package': None}])
        glb = self.selection(samples, key='glb')[2]
        package = self.selection(samples)[2]
        self.assertTrue(glb['complete'])
        self.assertFalse(package['complete'])
        summary = run.summarize({}, SimpleNamespace(launches=[]), '', {'bprime': glb, 'd': package})
        self.assertFalse(summary['selectionComplete'])
        self.assertFalse(summary['finalExportAccepted'])

    def test_synthetic_pass_does_not_complete_unproduced_corpus_rows(self):
        report = self.selection(self.load([{'id': 'no-output', 'package': None}]))[2]
        outputs = {'d': {'samples': [{'passed': True, 'synthetic': True}],
                         'controls': [{'name': 'synthetic control', 'detected': True}]}}
        summary = run.summarize(outputs, SimpleNamespace(launches=[]), '', {'d': report})
        self.assertTrue(summary['allPassed'])
        self.assertEqual('selected-artifact-and-synthetic-checks', summary['allPassedScope'])
        self.assertFalse(summary['selectionComplete'])
        self.assertFalse(summary['finalExportAccepted'])

    def test_empty_manifest_and_f_only_never_establish_corpus_completeness(self):
        report = self.selection(self.load([]))[2]
        self.assertEqual(0, report['manifestRows'])
        self.assertFalse(report['complete'])
        summary = run.summarize({}, SimpleNamespace(launches=[]), '', {})
        self.assertFalse(summary['selectionComplete'])
        self.assertFalse(summary['finalExportAccepted'])


if __name__ == '__main__':
    unittest.main()
