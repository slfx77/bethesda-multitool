# SPDX-License-Identifier: 0BSD
"""Literal source/saved observations through the production Hop D harness; never launches Blender.

The fake process writes predeclared observations, not importer-derived expectations. The external
original is independently authored before the ZIP, including an unchanged-count numeric field,
an opaque native string and a source-reference identity. Carrier success is asserted separately
from the deliberately unsupported native-v13 result (hop D compares versions 2 to 12 natively since the version 9 to 12
admission; the first refused version keeps the carrier check apart from any native verdict).
"""

import copy
import hashlib
import json
import os
import struct
import tempfile
import unittest
import zipfile
import zlib
from types import SimpleNamespace
from unittest import mock

import run_blender_hops as run
import source_carrier


def raw_json(value):
    return json.dumps(value, separators=(',', ':'), ensure_ascii=False).encode('utf-8')


def hashed(raw):
    return hashlib.sha256(raw).hexdigest()


def raw_entry(name, data, **fields):
    """One stored member for raw_zip; fields override what the local and central records declare."""
    entry = {'name': name, 'data': data, 'flags': 0, 'method': 0, 'version': 20, 'local_name': None,
             'local_flags': None, 'local_crc': None, 'local_extra': b'', 'central_extra': b'', 'size_delta': 0,
             'offset': None, 'gap_after': b'', 'payload_prefix': b'', 'emit_local': True}
    entry.update(fields)
    return entry


def raw_zip(entries, comment=b'', prefix=b'', between=b'', after_central=b'', eocd=None):
    """Author a ZIP byte for byte from APPNOTE: local headers and data, central directory, end record.

    Returns (bytes, facts) where facts holds the central-directory size and the nonpayload metadata total computed
    here, independently of the code under test.
    """
    out = bytearray(prefix)
    locals_ = []
    for entry in entries:
        offset = len(out)
        if not entry['emit_local']:
            data = entry['payload_prefix'] + entry['data']
            locals_.append((entry['offset'], zlib.crc32(data), len(data) + entry['size_delta'], 0))
            continue
        local_name = entry['local_name'] if entry['local_name'] is not None else entry['name']
        data = entry['payload_prefix'] + entry['data']
        crc = zlib.crc32(data)
        size = len(data) + entry['size_delta']
        local_flags = entry['local_flags'] if entry['local_flags'] is not None else entry['flags']
        local_crc = entry['local_crc'] if entry['local_crc'] is not None else crc
        out += struct.pack('<IHHHHHIIIHH', 0x04034B50, entry['version'], local_flags, entry['method'], 0, 0x21,
                           local_crc, size, size, len(local_name), len(entry['local_extra']))
        out += local_name + entry['local_extra'] + data + entry['gap_after']
        locals_.append((offset if entry['offset'] is None else entry['offset'], crc, size,
                        len(local_name) + len(entry['local_extra'])))
    out += between
    central_offset = len(out)
    central = bytearray()
    for entry, (offset, crc, size, _) in zip(entries, locals_):
        central += struct.pack('<IHHHHHHIIIHHHHHII', 0x02014B50, 20, entry['version'], entry['flags'],
                               entry['method'], 0, 0x21, crc, size, size, len(entry['name']),
                               len(entry['central_extra']), 0, 0, 0, 0, offset)
        central += entry['name'] + entry['central_extra']
    out += central + after_central
    end = {'disk': 0, 'central_disk': 0, 'disk_entries': len(entries), 'entries': len(entries),
           'central_size': len(central), 'central_offset': central_offset}
    end.update(eocd or {})
    out += struct.pack('<IHHHHIIH', 0x06054B50, end['disk'], end['central_disk'], end['disk_entries'],
                       end['entries'], end['central_size'], end['central_offset'], len(comment)) + comment
    metadata = 22 + len(comment) + len(central) + sum(30 + variable for _, _, _, variable in locals_)
    return bytes(out), {'central': len(central), 'metadata': metadata}


class SourceCarrierTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.addCleanup(self.temporary.cleanup)
        self.root = self.temporary.name
        self.native_guard = mock.patch.object(run.bl.subprocess, 'Popen', side_effect=AssertionError('native process forbidden'))
        self.native_guard.start()
        self.addCleanup(self.native_guard.stop)
        self.package = os.path.join(self.root, 'model.zip')
        self.source = os.path.join(self.root, 'package-source.json')
        self.identity = 'source-A-00000000-0000-0000-0000-000000000001'
        self.original = raw_json({'schemaVersion': 1, 'document': {
            'sourceIdentity': self.identity, 'sourceFormat': 'literal-fixture',
            'vertices': [[1, 2, 3], [4, 5, 6]], 'native': 'opaque\\n-0',
            'assetReference': {'sourceId': '00000000-0000-0000-0000-000000000002', 'entry': 'a.dds'}}})
        self.write(self.source, self.original)
        self.manifest = {'packageVersion': 13, 'evaluationVersion': 4, 'sourceIdentity': self.identity,
                         'sourceFormat': 'literal-fixture', 'nodes': [], 'meshes': [],
                         'reflectedFaces': {'rule': 'AuthoredFront'},
                         'sourceSnapshotSchemaVersion': 1, 'sourceSnapshotPath': 'source/model-document.json'}
        self.members = [('manifest.json', raw_json(self.manifest)),
                        ('source/model-document.json', self.original), ('streams/source.bin', b'\x01\x00\x03\x04')]
        self.write_package()
        self.observation = {
            'schema': 'multitool.blender-readback/1', 'mode': 'blend', 'include_values': True,
            'expectations': {'checked': True, 'failures': []},
            'source_carrier': {'present': True, 'schema': 'multitool.blender-source-carrier/1', 'failures': [],
                               'sourceIdentity': self.identity, 'sourceFormat': 'literal-fixture',
                               'entries': [{'path': p, 'byteLength': len(b), 'sha256': hashed(b)} for p, b in self.members],
                               'sourceSnapshot': {'present': True, 'schemaVersion': 1,
                                                  'path': 'source/model-document.json', 'originalCompared': True,
                                                  'byteLength': len(self.original), 'sha256': hashed(self.original)}}}
        self.producer = {'id': 'literal', 'package': self.package, 'sourceSnapshot': self.source,
                         'dump': os.path.join(self.root, 'inspection.json'),
                         'sourceSnapshotPair': {'status': 'complete', 'command': 'package', 'purpose': 'Conversion',
                                                'nativeDetail': 'Metadata', 'packageFilePresent': True,
                                                'snapshotFilePresent': True, 'hardFailure': False,
                                                'incompleteAfterPublication': False},
                         'exitCodes': {'package': 0}, 'logs': {'package': {'arguments': [
                             'mesh', 'package', 'independent-input.nif', self.package, '--source-snapshot', self.source,
                             '--overwrite']}}}
        self.commands = []
        script = os.path.join(self.root, 'literal_readback.py')
        self.write(script, b'# literal fake process; never imported\n')
        limits = SimpleNamespace(to_dict=lambda: {'test': True})
        launcher = SimpleNamespace(limits=limits, admit=lambda _: {'availableBytes': 8 << 30, 'waitedSeconds': 0},
                                   run=self.fake_process)
        store = run.bl.LaunchStore(self.root, {'sha256': 'f' * 64})
        self.runner = run.Runner(SimpleNamespace(out=self.root, dry_run=False, retry_failed=False), limits, launcher,
                                 store, 'never-launched.exe', {'readback': script, 'importModel': script}, lambda _: None)

    @staticmethod
    def write(path, raw):
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, 'wb') as stream:
            stream.write(raw)

    def write_package(self, compression=zipfile.ZIP_STORED):
        with zipfile.ZipFile(self.package, 'w', compression=compression) as archive:
            for name, raw in self.members:
                archive.writestr(name, raw)

    def fake_process(self, command, stdout, stderr, **_kwargs):
        self.commands.append(list(command))
        arguments = command[command.index('--') + 1:]
        if '--package' in arguments:
            self.write(arguments[arguments.index('--output') + 1], b'literal saved blend: never opened')
        else:
            self.write(arguments[arguments.index('--out') + 1], raw_json(self.observation))
        self.write(stdout, b'')
        self.write(stderr, b'')
        return {'outcome': 'ok', 'exitCode': 0, 'seconds': 0, 'peakPrivateGiB': 0, 'minAvailableGiB': 8}

    def launch(self, source=True):
        return run.d_import_and_readback(self.runner, 'literal', self.package,
                                         source_snapshot=self.source if source else None)

    def judge(self, launched=None, required=True, source=True):
        imported, readback, blend, output = launched or self.launch(source)
        result = run.compare_d.compare('literal', self.package, None, output, imported, readback,
                                       source_snapshot_path=self.source if source else None,
                                       source_snapshot_required=required, producer_sample=self.producer,
                                       source_blend_path=blend, source_readback_script=self.runner.scripts['readback'])
        check = next(c for c in result['checks'] if c['name'] == source_carrier.CHECK)
        return result, check

    def rejected(self, fragment, launched=None, **kwargs):
        result, check = self.judge(launched, **kwargs)
        self.assertFalse(result['passed'])
        self.assertEqual('fail', check['status'])
        self.assertFalse(check['data']['sourceQualified'])
        self.assertIn(fragment, check['firstMismatch']['detail'])

    def refresh_saved(self, launched):
        """Produce a fresh literal observation receipt, so content controls cannot pass solely on stale hashes."""
        self.write(launched[3], raw_json(self.observation))
        launched[1]['outputs']['dump'].update(sha256=hashed(raw_json(self.observation)), bytes=len(raw_json(self.observation)))

    @staticmethod
    def refresh_fingerprint(receipt):
        receipt['fingerprint'] = hashlib.sha256(json.dumps(receipt['fingerprintDocument'], sort_keys=True).encode('utf-8')).hexdigest()

    def test_actual_harness_passes_both_external_files_and_hashes_but_native_v13_stays_refused(self):
        result, check = self.judge()
        self.assertEqual('pass', check['status'])
        self.assertTrue(check['data']['sourceQualified'])
        self.assertEqual(3, check['data']['packageMembers'])
        self.assertFalse(result['passed'])
        self.assertIn('package version 13', result['error'])
        args = self.commands[-1][self.commands[-1].index('--') + 1:]
        self.assertEqual(['--expect-source-package', self.package, '--expect-source-dump', self.source], args[-4:])

    def test_same_count_saved_member_corruption_and_identity_swaps(self):
        launched = self.launch()
        baseline = copy.deepcopy(self.observation)
        for mutation in ('bytes', 'path', 'duplicate', 'length'):
            with self.subTest(mutation=mutation):
                self.observation = copy.deepcopy(baseline)
                rows = self.observation['source_carrier']['entries']
                if mutation == 'bytes':
                    rows[2]['sha256'] = hashed(b'\x01\x00\x04\x03')
                elif mutation == 'path':
                    rows[1]['path'], rows[2]['path'] = rows[2]['path'], rows[1]['path']
                elif mutation == 'duplicate':
                    rows[2]['path'] = rows[1]['path']
                else:
                    rows[2]['byteLength'] -= 1
                self.refresh_saved(launched)
                self.rejected('member', launched)

    def test_same_length_external_numeric_native_string_and_guid_mutations(self):
        for before, after in ((b'[1,2,3]', b'[1,2,4]'), (b'opaque', b'opaquE'),
                              (b'000000000002', b'000000000003')):
            with self.subTest(before=before):
                changed = self.original.replace(before, after)
                self.assertEqual(len(self.original), len(changed))
                self.assertNotEqual(self.original, changed)
                self.write(self.source, changed)
                self.rejected('package source bytes differ')

    def test_external_truncation_and_trailing_bytes(self):
        for changed in (self.original[:-1], self.original + b' '):
            with self.subTest(length=len(changed)):
                self.write(self.source, changed)
                self.rejected('package source bytes differ')

    def test_saved_source_identity_and_format_changes(self):
        launched = self.launch()
        for name, changed in (('sourceIdentity', self.identity[:-1] + '2'), ('sourceFormat', 'literal-fixturE')):
            with self.subTest(name=name):
                original = self.observation['source_carrier'][name]
                self.observation['source_carrier'][name] = changed
                self.refresh_saved(launched)
                self.rejected('saved source ' + name, launched)
                self.observation['source_carrier'][name] = original

    def test_absent_false_and_failed_required_readback_observations(self):
        launched = self.launch()
        baseline = copy.deepcopy(self.observation)
        controls = [('expectations', 'checked', None), ('expectations', 'checked', False),
                    ('expectations', 'failures', ['actual comparison failed']),
                    ('source_carrier', 'present', False), ('source_carrier', 'failures', ['lost texture binding']),
                    ('source_carrier', 'schema', 'multitool.blender-source-carrier/2'),
                    ('snapshot', 'originalCompared', None), ('snapshot', 'originalCompared', False),
                    ('snapshot', 'schemaVersion', True), ('snapshot', 'path', 'source/other.json'),
                    ('snapshot', 'sha256', '0' * 64)]
        for owner, key, value in controls:
            with self.subTest(owner=owner, key=key, value=value):
                self.observation = copy.deepcopy(baseline)
                target = self.observation['source_carrier']['sourceSnapshot'] if owner == 'snapshot' else self.observation[owner]
                if value is None:
                    target.pop(key)
                else:
                    target[key] = value
                self.refresh_saved(launched)
                self.rejected('', launched)

    def test_wrong_actual_arguments_fail_even_after_fingerprint_is_recomputed(self):
        launched = self.launch()
        baseline = copy.deepcopy(launched[1])
        for option in ('--expect-source-package', '--expect-source-dump', '--out', '--blend', '--python'):
            with self.subTest(option=option):
                receipt = launched[1]
                receipt.clear()
                receipt.update(copy.deepcopy(baseline))
                args = receipt['command']
                args[args.index(option) + 1] += '.other'
                receipt['fingerprintDocument']['command'] = list(args)
                self.refresh_fingerprint(receipt)
                self.rejected('', launched)

    def test_stale_output_input_script_or_unsuccessful_launch_cannot_authorize_observations(self):
        launched = self.launch()
        baseline = copy.deepcopy(launched[1])
        for control in ('output', 'input', 'script', 'exit', 'complete'):
            with self.subTest(control=control):
                receipt = launched[1]
                receipt.clear()
                receipt.update(copy.deepcopy(baseline))
                if control == 'output':
                    receipt['outputs']['dump']['sha256'] = '0' * 64
                elif control == 'input':
                    receipt['fingerprintDocument']['inputs']['sourceDump'] = '0' * 64
                    self.refresh_fingerprint(receipt)
                elif control == 'script':
                    receipt['fingerprintDocument']['scripts']['readback'] = '0' * 64
                    self.refresh_fingerprint(receipt)
                elif control == 'exit':
                    receipt['run']['exitCode'] = 3
                else:
                    receipt['complete'] = False
                self.rejected('', launched)

    def test_old_package_is_readable_for_native_checks_but_cannot_qualify_carrier(self):
        self.manifest.pop('sourceSnapshotSchemaVersion')
        self.manifest.pop('sourceSnapshotPath')
        self.members = [('manifest.json', raw_json(self.manifest))]
        self.write_package()
        self.rejected('requires schema 1')
        result, check = self.judge(required=False, source=False)
        self.assertEqual('not-applicable', check['status'])
        self.assertFalse(check['data']['sourceQualified'])
        self.assertFalse(result['passed'])
        self.assertIn('package version 13', result['error'])

    def test_null_partial_unknown_schema_and_noncanonical_source_paths_fail(self):
        baseline = copy.deepcopy(self.manifest)
        for key, value in (('sourceSnapshotSchemaVersion', None), ('sourceSnapshotSchemaVersion', True),
                           ('sourceSnapshotSchemaVersion', 2), ('sourceSnapshotPath', None),
                           ('sourceSnapshotPath', 'source/../model-document.json'), ('sourceSnapshotPath', 'source/other.json')):
            with self.subTest(key=key, value=value):
                self.manifest = copy.deepcopy(baseline)
                self.manifest[key] = value
                self.members[0] = ('manifest.json', raw_json(self.manifest))
                self.write_package()
                self.rejected('requires schema 1')
        self.manifest = copy.deepcopy(baseline)
        self.manifest.pop('sourceSnapshotPath')
        self.members[0] = ('manifest.json', raw_json(self.manifest))
        self.write_package()
        self.rejected('requires schema 1')

    def test_missing_member_duplicate_path_and_compressed_package_are_not_accepted(self):
        baseline = list(self.members)
        for mutation in ('missing', 'duplicate', 'unsafe', 'compressed'):
            with self.subTest(mutation=mutation):
                self.members = list(baseline)
                if mutation == 'missing':
                    self.members.pop(1)
                elif mutation == 'duplicate':
                    self.members.append(self.members[2])
                elif mutation == 'unsafe':
                    self.members[2] = ('../source.bin', self.members[2][1])
                self.write_package(zipfile.ZIP_DEFLATED if mutation == 'compressed' else zipfile.ZIP_STORED)
                self.rejected('')

    def test_source_pair_status_or_wrong_producer_command_cannot_authorize_a_sidecar(self):
        launched = self.launch()
        baseline = copy.deepcopy(self.producer)
        for mutation in ('incomplete', 'hardFailure', 'exit', 'command', 'snapshotArgument', 'inspection'):
            with self.subTest(mutation=mutation):
                self.producer = copy.deepcopy(baseline)
                if mutation == 'incomplete':
                    self.producer['sourceSnapshotPair']['status'] = 'incomplete'
                elif mutation == 'hardFailure':
                    self.producer['sourceSnapshotPair']['hardFailure'] = True
                elif mutation == 'exit':
                    self.producer['exitCodes']['package'] = 1
                elif mutation == 'command':
                    self.producer['logs']['package']['arguments'][1] = 'dump'
                elif mutation == 'snapshotArgument':
                    self.producer['logs']['package']['arguments'][5] += '.wrong'
                else:
                    self.producer['dump'] = self.source
                self.rejected('', launched)

    def test_run_d_preserves_classic_row_and_requires_retention_for_retail_only(self):
        artifacts = os.path.join(self.root, 'artifacts.json')
        self.write(artifacts, raw_json({'schema': 'gate1c-artifacts/1', 'samples': [self.producer]}))
        _, samples = run.load_samples([artifacts])
        # Only legacy synthetic construction/native mutation scheduling is replaced: the actual run_d,
        # argument bridge, launch receipt, carrier oracle and native version refusal all execute.
        with mock.patch.object(run.builders, 'build_d_synthetic', side_effect=lambda p: self.write(p, open_bytes(self.package))), \
                mock.patch.object(run.builders, 'write_synthetic_dump', return_value=None), \
                mock.patch.object(run, 'd_shape_key_control', return_value={'detected': None}), \
                mock.patch.object(run, 'd_repack_control', return_value={'detected': None}), \
                mock.patch.object(run, 'd_animation_key_control', return_value={'detected': None}):
            report = run.run_d(self.runner, samples)
        retail, synthetic = report['samples']
        self.assertTrue(retail['sourceRetentionRequired'])
        self.assertEqual(self.source, retail['sourceSnapshot'])
        self.assertEqual('pass', retail['result']['checks'][0]['status'])
        self.assertFalse(retail['passed'])
        self.assertFalse(synthetic['sourceRetentionRequired'])
        self.assertEqual('not-applicable', synthetic['result']['checks'][0]['status'])
        self.assertEqual(self.producer, samples[0]['_manifestSample'])

    def test_large_original_remains_stream_compared_without_expanded_values(self):
        document = json.loads(self.original)
        document['document']['opaquePadding'] = 'A' * (4 * 1024 * 1024)
        self.original = raw_json(document)
        self.write(self.source, self.original)
        self.members[1] = ('source/model-document.json', self.original)
        self.write_package()
        original_hash = hashed(self.original)
        self.observation['source_carrier']['entries'][1].update(byteLength=len(self.original), sha256=original_hash)
        self.observation['source_carrier']['sourceSnapshot'].update(
            byteLength=len(self.original), sha256=original_hash,
            valuesOmitted='source JSON exceeds the 4 MiB inspection limit; streaming comparison remains available')
        result, check = self.judge()
        self.assertEqual('pass', check['status'])
        self.assertGreater(check['data']['original']['byteLength'], 4 * 1024 * 1024)
        self.assertFalse(result['passed'])

    def test_small_unknown_source_schema_or_source_identity_is_not_authorized_by_package_agreement(self):
        baseline = json.loads(self.original)
        for mutation in ('version', 'bool', 'identity'):
            with self.subTest(mutation=mutation):
                source = copy.deepcopy(baseline)
                if mutation == 'identity':
                    source['document']['sourceIdentity'] = self.identity[:-1] + '2'
                else:
                    source['schemaVersion'] = True if mutation == 'bool' else 2
                changed = raw_json(source)
                self.write(self.source, changed)
                self.members[1] = ('source/model-document.json', changed)
                self.write_package()
                self.rejected('sourceIdentity' if mutation == 'identity' else 'unknown external source JSON schema')

    def raw_package(self, flags=None):
        """Re-author self.members with the independent raw builder (optionally one member's flags)."""
        entries = [raw_entry(name.encode('ascii'), data) for name, data in self.members]
        if flags is not None:
            entries[2].update(flags=flags)
        self.write(self.package, raw_zip(entries)[0])

    def test_raw_authored_package_passes_the_whole_harness(self):
        self.raw_package()
        result, check = self.judge()
        self.assertEqual('pass', check['status'])
        self.assertTrue(check['data']['sourceQualified'])
        self.assertFalse(result['passed'])

    def test_unsupported_member_flags_fail_the_check_instead_of_escaping_the_harness(self):
        for flag in (0x0020, 0x0040):
            with self.subTest(flag=flag):
                self.raw_package(flags=flag)
                # The stdlib accepts this archive and only refuses when the member is opened.
                with zipfile.ZipFile(self.package) as archive:
                    with self.assertRaises(NotImplementedError):
                        archive.open('streams/source.bin').close()
                self.rejected('unsupported ZIP envelope')

    def test_oversized_member_count_is_refused_before_zipfile_is_constructed(self):
        entries = [raw_entry(name.encode('ascii'), data) for name, data in self.members]
        archive, _ = raw_zip(entries, eocd={'entries': 16385, 'disk_entries': 16385})
        self.write(self.package, archive)
        # zipfile is one module: patch it only around the carrier's own call, so the native path is unaffected.
        with mock.patch.object(source_carrier.zipfile, 'ZipFile', side_effect=AssertionError('ZipFile constructed')):
            with self.assertRaises(source_carrier.OracleError) as raised:
                source_carrier._package(self.package, self.source)
        self.assertIn('member count', str(raised.exception))
        self.rejected('member count')

    def test_mutated_import_and_reused_blend_keep_the_original_expectation_files(self):
        changed_package = os.path.join(self.root, 'changed.zip')
        self.write(changed_package, open_bytes(self.package))
        imported, readback, blend, output = run.d_import_and_readback(
            self.runner, 'mutated', changed_package, source_snapshot=self.source, expected_package=self.package)
        self.assertIn(changed_package, imported['command'])
        self.assertEqual(hashed(open_bytes(self.package)), readback['fingerprintDocument']['inputs']['sourcePackage'])
        self.assertIn(self.package, readback['command'])
        self.assertNotIn(changed_package, readback['command'])
        self.observation['source_carrier']['entries'][2]['sha256'] = hashed(b'\x01\x00\x04\x03')
        reused = run.d_import_and_readback(self.runner, 'reused', None, blend_input=blend,
                                           source_snapshot=self.source, expected_package=self.package)
        self.assertIsNone(reused[0])
        # A reused scene with a same-count changed retained stream must fail source comparison,
        # irrespective of the missing fresh import receipt or unsupported native version.
        self.rejected('saved member', (imported, reused[1], reused[2], reused[3]))


class RawZipPreflightTests(unittest.TestCase):
    """The bounded raw preflight against independently authored archives; one planted defect per control."""

    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.addCleanup(self.temporary.cleanup)
        self.path = os.path.join(self.temporary.name, 'package.zip')

    @staticmethod
    def entries():
        return [raw_entry(b'manifest.json', b'{"packageVersion":9}'),
                raw_entry(b'source/model-document.json', b'{"schemaVersion":1}'),
                raw_entry(b'streams/a.bin', b'\x01\x00\x03\x04')]

    def write(self, archive):
        with open(self.path, 'wb') as stream:
            stream.write(archive)

    def refused(self, archive, fragment):
        self.write(archive)
        with self.assertRaises(source_carrier.OracleError) as raised:
            source_carrier._preflight(self.path)
        self.assertIn(fragment, str(raised.exception))
        return str(raised.exception)

    def test_bounds_are_the_reviewed_envelope(self):
        self.assertEqual(4 * 1024 * 1024, source_carrier.MAX_CENTRAL_BYTES)
        self.assertEqual(8 * 1024 * 1024, source_carrier.MAX_METADATA_BYTES)
        self.assertEqual(136 * 1024 * 1024, source_carrier.MAX_PACKED_BYTES)
        self.assertEqual(16384, source_carrier.MAX_ENTRIES)
        self.assertEqual(128 * 1024 * 1024, source_carrier.MAX_BYTES)

    def test_valid_raw_archive_passes_and_matches_the_stdlib_parse(self):
        self.write(raw_zip(self.entries())[0])
        names = source_carrier._preflight(self.path)
        self.assertEqual(['manifest.json', 'source/model-document.json', 'streams/a.bin'], names)
        with zipfile.ZipFile(self.path) as archive:
            self.assertEqual(names, archive.namelist())
            self.assertEqual(b'\x01\x00\x03\x04', archive.read('streams/a.bin'))
        entries = self.entries()
        entries[2].update(flags=0x0800)
        self.write(raw_zip(entries)[0])
        self.assertEqual('streams/a.bin', source_carrier._preflight(self.path)[2])

    def test_python_writer_archive_passes(self):
        with zipfile.ZipFile(self.path, 'w') as archive:
            for entry in self.entries():
                archive.writestr(entry['name'].decode('ascii'), entry['data'])
        self.assertEqual(3, len(source_carrier._preflight(self.path)))

    def test_member_count_boundary_is_exact(self):
        archive, _ = raw_zip(self.entries())
        self.write(archive)
        with mock.patch.object(source_carrier, 'MAX_ENTRIES', 3):
            self.assertEqual(3, len(source_carrier._preflight(self.path)))
        with mock.patch.object(source_carrier, 'MAX_ENTRIES', 2):
            self.refused(archive, 'member count')
        huge, _ = raw_zip(self.entries(), eocd={'entries': 16385, 'disk_entries': 16385})
        self.refused(huge, 'member count')

    def test_central_directory_boundary_is_exact(self):
        archive, facts = raw_zip(self.entries())
        self.write(archive)
        with mock.patch.object(source_carrier, 'MAX_CENTRAL_BYTES', facts['central']):
            source_carrier._preflight(self.path)
        with mock.patch.object(source_carrier, 'MAX_CENTRAL_BYTES', facts['central'] - 1):
            self.refused(archive, 'central directory exceeds')
        declared, _ = raw_zip(self.entries(), eocd={'central_size': 4 * 1024 * 1024 + 1})
        self.refused(declared, 'central directory exceeds')

    def test_metadata_boundary_is_exact(self):
        entries = self.entries()
        entries[1].update(local_extra=b'\xfe\xca\x04\x00abcd')
        archive, facts = raw_zip(entries, comment=b'retained comment')
        self.write(archive)
        with mock.patch.object(source_carrier, 'MAX_METADATA_BYTES', facts['metadata']):
            source_carrier._preflight(self.path)
        with mock.patch.object(source_carrier, 'MAX_METADATA_BYTES', facts['metadata'] - 1):
            self.refused(archive, 'metadata exceeds')

    def test_packed_length_boundary_is_exact(self):
        archive, _ = raw_zip(self.entries())
        self.write(archive)
        with mock.patch.object(source_carrier, 'MAX_PACKED_BYTES', len(archive)):
            source_carrier._preflight(self.path)
        with mock.patch.object(source_carrier, 'MAX_PACKED_BYTES', len(archive) - 1):
            self.refused(archive, 'byte length is outside')

    def test_nul_names_are_refused_from_the_original_bytes(self):
        entries = self.entries()
        entries[2].update(name=b'streams/a\x00.bin')
        archive, _ = raw_zip(entries)
        self.write(archive)
        with zipfile.ZipFile(self.path) as stdlib:
            # The stdlib truncates at NUL, so a check of ZipInfo.filename sees an ordinary name.
            self.assertIn('streams/a', stdlib.namelist())
        self.refused(archive, 'invalid package member path')

    def test_every_unsupported_flag_is_refused(self):
        for flag in (0x0001, 0x0008, 0x0020, 0x0040, 0x2000):
            with self.subTest(flag=flag):
                entries = self.entries()
                entries[2].update(flags=flag)
                message = self.refused(raw_zip(entries)[0], 'unsupported ZIP envelope: flag bits')
                self.assertIn('0x%04x' % flag, message)

    def test_names_must_be_valid_for_their_declared_encoding(self):
        entries = self.entries()
        entries[2].update(name=b'streams/\xff.bin', flags=0x0800)
        self.refused(raw_zip(entries)[0], 'not valid UTF-8')
        entries = self.entries()
        entries[2].update(name=b'streams/\xc3\xa9.bin')
        self.refused(raw_zip(entries)[0], 'without the UTF-8 flag')

    def test_truncation_is_refused(self):
        archive, facts = raw_zip(self.entries())
        self.refused(archive[:-1], 'no end-of-central-directory record')
        self.refused(raw_zip(self.entries(), eocd={'central_size': facts['central'] + 1})[0], 'does not end exactly')

    def test_inconsistent_extents_are_refused(self):
        archive, _ = raw_zip(self.entries(), prefix=b'X')
        with zipfile.ZipFile(io_bytes(archive)) as stdlib:
            # The stdlib tolerates leading bytes by rebasing every offset.
            self.assertEqual(3, len(stdlib.namelist()))
        self.refused(archive, 'extents')
        entries = self.entries()
        entries[0].update(gap_after=b'\x00')
        self.refused(raw_zip(entries)[0], 'extents')
        self.refused(raw_zip(self.entries(), between=b'\x00')[0], 'do not end at the central directory')
        self.refused(raw_zip(self.entries(), after_central=b'\x00')[0], 'does not end exactly')
        entries = self.entries()
        entries[1].update(size_delta=1)
        self.refused(raw_zip(entries)[0], 'extents')
        # Overlap: member 3 has no local copy of its own; its central record points at a complete local header
        # nested inside member 2's payload. The stdlib reads all three members; only the extent check refuses.
        nested_name, nested_data = b'streams/a.bin', b'\x01\x00\x03\x04'
        nested = struct.pack('<IHHHHHIIIHH', 0x04034B50, 20, 0, 0, 0, 0x21, zlib.crc32(nested_data),
                             len(nested_data), len(nested_data), len(nested_name), 0) + nested_name + nested_data
        entries = self.entries()
        manifest, document = entries[0], entries[1]
        document.update(payload_prefix=nested)
        nested_offset = (30 + len(manifest['name']) + len(manifest['data'])) + 30 + len(document['name'])
        entries[2].update(emit_local=False, offset=nested_offset)
        archive, _ = raw_zip(entries)
        with zipfile.ZipFile(io_bytes(archive)) as stdlib:
            self.assertEqual(nested_data, stdlib.read('streams/a.bin'))
        self.refused(archive, 'extents')

    def test_local_and_central_records_must_agree(self):
        entries = self.entries()
        entries[2].update(local_name=b'streams/b.bin')
        self.refused(raw_zip(entries)[0], 'names differ')
        entries = self.entries()
        entries[2].update(local_flags=0x0800)
        self.refused(raw_zip(entries)[0], 'records differ')
        entries = self.entries()
        entries[2].update(local_crc=0)
        self.refused(raw_zip(entries)[0], 'records differ')

    def test_small_forced_zip64_is_an_unsupported_envelope_not_a_budget_refusal(self):
        entries = self.entries()
        entries[2].update(local_extra=struct.pack('<HHQQ', 0x0001, 16, 4, 4))
        message = self.refused(raw_zip(entries)[0], 'unsupported ZIP envelope: ZIP64 extra field')
        self.assertNotIn('exceed', message)
        self.assertNotIn('outside', message)
        with zipfile.ZipFile(self.path, 'w') as archive:
            archive.writestr('manifest.json', b'{}')
            with archive.open('streams/a.bin', 'w', force_zip64=True) as stream:
                stream.write(b'\x01\x00\x03\x04')
        with self.assertRaises(source_carrier.OracleError) as raised:
            source_carrier._preflight(self.path)
        self.assertIn('unsupported ZIP envelope', str(raised.exception))
        self.refused(raw_zip(self.entries(), eocd={'entries': 0xFFFF, 'disk_entries': 0xFFFF})[0],
                     'ZIP64 end-of-central-directory sentinel')

    def test_compressed_newer_duplicate_and_misordered_members_are_refused(self):
        entries = self.entries()
        entries[2].update(method=8)
        self.refused(raw_zip(entries)[0], 'must be unencrypted and stored')
        entries = self.entries()
        entries[2].update(version=45)
        self.refused(raw_zip(entries)[0], 'extract version 45')
        entries = self.entries()
        entries[2].update(name=b'source/model-document.json')
        self.refused(raw_zip(entries)[0], 'duplicate package member')
        entries = self.entries()
        entries[0], entries[1] = entries[1], entries[0]
        self.refused(raw_zip(entries)[0], 'first manifest')


def io_bytes(raw):
    import io
    return io.BytesIO(raw)


def open_bytes(path):
    with open(path, 'rb') as stream:
        return stream.read()


if __name__ == '__main__':
    unittest.main()
