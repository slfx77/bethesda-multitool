# SPDX-License-Identifier: 0BSD
"""Changed-channel controls for selected animation acceptance; no reader/writer binary is run."""

import copy
import json
import tempfile
import unittest
from pathlib import Path

import gate2_paths  # noqa: F401
import gate1b_synthetic
import hop_b
import target_animation as target
from dump_reader import Dump
from gate1a_common import HopResult
from glb_reader import Glb


class TargetAnimationTests(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory(prefix='target-animation-')
        self.addCleanup(self.directory.cleanup)
        self.files = gate1b_synthetic.write_pristine_set(self.directory.name)
        self.sample = dict(self.files, id='selected animation test', layerSelection='Default')
        self.data = Path(self.files['glb']).read_bytes()
        self.dump = Dump(self.files['dump'])

    def compare(self, document=None, dump=None, sample=None):
        glb = Glb(self.data)
        if document is not None:
            glb = Glb(hop_b.rebuild_glb(document, glb.bin))
        result = HopResult('target-animation', self.sample['id'])
        target.compare(result, glb, dump or self.dump, sample or self.sample)
        return result

    def test_source_and_specification_evaluators_agree_on_pristine_values(self):
        result = self.compare()
        self.assertTrue(result.passed, result.to_dict())

    def test_missing_all_channels_cannot_be_excused_by_an_output_row(self):
        document = copy.deepcopy(Glb(self.data).json)
        document.pop('animations')
        rows = document['extras']['multitoolFidelity']['rows']
        rows.append({'target': {'kind': 'Animation', 'index': 0}, 'featureId': 'animation/clip',
                     'reasonCode': 'anything', 'outcome': 'Dropped', 'description': 'writer authorizes omission'})
        self.assertFalse(self.compare(document, sample=dict(self.sample, fidelity=None)).passed)

    def test_missing_morph_channel_fails_with_other_channels_unchanged(self):
        document = copy.deepcopy(Glb(self.data).json)
        channels = document['animations'][0]['channels']
        document['animations'][0]['channels'] = [channel for channel in channels if channel['target'].get('path') != 'weights']
        self.assertFalse(self.compare(document).passed)

    def test_changed_sampler_values_are_detected(self):
        result = target.run(self.sample, str(Path(self.directory.name) / 'controls'))
        self.assertTrue(result.passed, result.to_dict())
        self.assertEqual(set(target.CONTROLS), {item['name'] for item in result.controls})
        self.assertTrue(all(item['detected'] for item in result.controls), result.to_dict())

    def test_duplicate_output_clip_cannot_alias_one_source_identity(self):
        document = copy.deepcopy(Glb(self.data).json)
        document['animations'].append(copy.deepcopy(document['animations'][0]))
        metadata = document['extras']['multitoolAnimationMetadata']['clips']
        metadata.append(dict(metadata[0], outputAnimation=1))
        self.assertFalse(self.compare(document).passed)

    def test_unsupported_source_track_is_open_verification(self):
        self.dump.animations[0]['matrixTracks'] = [{}]
        self.assertFalse(self.compare().passed)

    def test_unknown_helper_channel_cannot_pass_as_not_compared(self):
        document = copy.deepcopy(Glb(self.data).json)
        document['animations'][0]['channels'][0]['target']['node'] = 4
        self.assertFalse(self.compare(document).passed)

    def test_default_exclusive_morph_selection_does_not_limit_all_output(self):
        document = json.loads(Path(self.files['dump']).read_text())
        source = document['document']
        source['nodes'][0]['children'] = [1, 3]
        source['nodes'].append(dict(source['nodes'][2], name='Alternative'))
        source['scenes'][0]['rootNodeIndices'] = [0, 2, 4]
        source['layerSets'] = [{'id': 'off', 'members': [2], 'defaultOn': False, 'exclusiveGroup': 'variant'},
                               {'id': 'on', 'members': [4], 'defaultOn': True, 'exclusiveGroup': 'variant'}]
        path = Path(self.directory.name) / 'layered.json'
        path.write_text(json.dumps(document), encoding='utf-8')
        dump = Dump(str(path))
        default, omitted = target.selected_animation(dump, 'Default')
        all_layers, retained = target.selected_animation(dump, 'All')
        self.assertEqual(2, len(omitted))
        self.assertEqual([], retained)
        self.assertNotIn(('node', 2, 'weights'), default.clips[0].driven_keys())
        self.assertIn(('node', 2, 'weights'), all_layers.clips[0].driven_keys())
        self.assertEqual([0, 1], [driver.index for driver in all_layers.clips[0].drivers_of(('node', 2, 'weights'))])


if __name__ == '__main__':
    unittest.main()
