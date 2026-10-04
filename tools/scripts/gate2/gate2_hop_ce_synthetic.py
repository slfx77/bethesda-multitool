# SPDX-License-Identifier: 0BSD
"""Hop C's face flip and hop E's UV swap on gate 1a's synthetic sets, for a gate-2 corpus that reaches neither.

Gate 1a exercises these two controls on its corpus only: ``hop_c.synthetic_control_exercise`` returns None for the face
flip ("which every corpus package with a triangle reaches") and hop E offers no synthetic exercise. A gate-2 corpus
reaches both as soon as one package with a triangle and a UV stream is written; when the writers refuse every row (each
package memory-refused or partial), gate 1a's policy reads both NEVER EXERCISED. This module is their synthetic exercise:
it runs the hops' own ``run`` functions, so the pristine checks, the mutation, the probe check and the verdict are the
ones the corpus run uses, on two of ``gate1a_synthetic``'s sets:

  hop C  ``write_version_set(work_dir, 8)``: a dump and a version-8 package whose pristine hop C checks pass; the face
         flip exchanges corners 2 and 3 of triangle 0 in a copy of the package and ``compare_streams`` must report at
         the primitive's indices.
  hop E  ``write_pristine_set(work_dir)`` (the dump and the GLB) plus ``build_package`` (the package of the same two
         primitives): the pristine hop E checks pass; the UV swap exchanges u and v on one vertex in a copy of the
         package and ``compare_geometry`` must report at TEXCOORD_0.

``detected`` holds only when the control's verdict is a detection, its first mismatch is at the label the control
targets (a label ending in ``EXPECTED_SUFFIX``), AND every pristine check of the hop passed on the untouched set.
"""

import os
import tempfile

import gate2_paths  # noqa: F401  (sets the import paths: this directory, gate 1a, the repository's gate2)

import hop_c  # noqa: E402
import hop_e  # noqa: E402
from gate1a_common import sha256_file  # noqa: E402

CONTROL_FACE_FLIP = 'one face index flipped in a copy of the package'
CONTROL_UV_SWAP = 'one UV swapped in a copy of the package only'
FACE_FLIP_VERSION = 8
EXPECTED_SUFFIX = {CONTROL_FACE_FLIP: '/indices', CONTROL_UV_SWAP: '/TEXCOORD_0'}


def face_flip_set(work_dir):
    """The hop-C sample: ``gate1a_synthetic``'s version-8 dump and package."""
    import gate1a_synthetic
    artifacts = gate1a_synthetic.write_version_set(work_dir, FACE_FLIP_VERSION)
    sample = {'id': 'synthetic', 'dump': artifacts['dump'], 'package': artifacts['package']}
    return {'sample': sample, 'sha256': {key: sha256_file(sample[key]) for key in ('dump', 'package')}}


def uv_swap_set(work_dir):
    """The hop-E sample: ``gate1a_synthetic``'s pristine dump and GLB with the package of the same primitives."""
    import gate1a_synthetic
    artifacts = gate1a_synthetic.write_pristine_set(work_dir)
    package = gate1a_synthetic.build_package(os.path.join(work_dir, 'package.zip'))
    sample = {'id': 'synthetic', 'dump': artifacts['dump'], 'glb': artifacts['glb'], 'package': package, 'fidelity': artifacts['fidelity']}
    return {'sample': sample, 'sha256': {key: sha256_file(sample[key]) for key in ('dump', 'glb', 'package')}}


SPECS = {('C', CONTROL_FACE_FLIP): (hop_c, face_flip_set), ('E', CONTROL_UV_SWAP): (hop_e, uv_swap_set)}


def synthetic_control_exercise(hop, control_name, work_dir=None, builder=None):
    """One of the two controls through its hop's ``run`` on the synthetic sample; None for any other (hop, name).
    ``builder(work_dir)`` replaces the set builder (a self-check passes a drifted one)."""
    spec = SPECS.get((hop, control_name))
    if spec is None:
        return None
    module, default_builder = spec
    work_dir = work_dir or tempfile.mkdtemp(prefix='gate2-synthetic-%s-' % hop.lower())
    os.makedirs(work_dir, exist_ok=True)
    artifacts = (builder or default_builder)(os.path.join(work_dir, 'set'))
    result = module.run(artifacts['sample'], os.path.join(work_dir, 'hop-%s' % hop.lower()))
    control = next((c for c in result.controls if c.get('name') == control_name), None) or {}
    pristine = list(result.checks)
    pristine_passed = result.error is None and bool(pristine) and all(c.passed is True for c in pristine)
    verdict = control.get('detected')
    where = (control.get('firstMismatch') or {}).get('where')
    at_label = str(where or '').endswith(EXPECTED_SUFFIX[control_name])
    if pristine_passed:
        state = 'pristine hop %s checks passed' % hop
    elif result.error is not None:
        state = 'the hop raised on the untouched set (%s), so the exercise reads NOT detected' % result.error
    else:
        state = 'pristine %s; the set is out of step with gate 1a\'s rules, so the exercise reads NOT detected' % '; '.join(
            '%s %s at %s' % (c.name.split(':')[0], 'FAILED' if c.passed is False else 'not run', c.mismatches[0] if c.mismatches else c.detail)
            for c in pristine if c.passed is not True)
    if verdict is True and not at_label:
        state += '; the probe failed at %r, not at a label ending in %r' % (where, EXPECTED_SUFFIX[control_name])
    return {
        'control': control_name, 'detected': verdict is True and at_label and pristine_passed, 'verdict': verdict,
        'atExpectedLabel': at_label, 'pristinePassed': pristine_passed,
        'detail': '%s (gate 1a synthetic set; %s)' % (control.get('detail') or 'the control was not run', state),
        'expectedMismatchWhere': '*' + EXPECTED_SUFFIX[control_name],
        'artifactSha256': dict(artifacts['sha256']),
        'firstMismatch': control.get('firstMismatch'),
        'pristineChecks': [{'name': c.name, 'status': c.to_dict()['status'], 'detail': c.detail,
                            'firstMismatch': c.mismatches[0].to_dict() if c.mismatches else None} for c in pristine],
        'workDir': work_dir,
    }
