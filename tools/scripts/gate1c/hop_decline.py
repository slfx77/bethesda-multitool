# SPDX-License-Identifier: 0BSD
"""Hop decline: a decline control of the cut-1c cover is declined by the exe exactly as the plan says.

``produce_gate1c.ps1`` runs only ``mesh info --json`` on a decline row. The 3dfx mesh (tags v4.0 and v5.0) must read
Unsupported with the manifest's reason (plan D8: "Redguard 3dfx mesh (10-byte plane header, point indices) not decoded:
later cut"); the MZ stray and the empty ROB segment must read NotAModel (no reader recognizes them). A decline row must
produce no dump. Control: a copy of the info JSON reading Completed must fail the check.
"""

import traceback

import gate1c_common as common
from gate1a_common import HopResult, OracleError

CONTROL_COMPLETED = 'a copy of the info JSON reading Completed'
CONTROL_ORDER = (CONTROL_COMPLETED,)
CHECK_DECLINED = 'the exe declines the row as the plan says'
FXART_TAGS = ('v4.0', 'v5.0')


def expected_status(sample):
    return 'Unsupported' if sample.get('tag') in FXART_TAGS else 'NotAModel'


def findings(sample, info):
    out = []
    if info is None:
        return ['no mesh info JSON']
    status = expected_status(sample)
    if info.get('status') != status:
        out.append('status %r, the plan says %s' % (info.get('status'), status))
    if status == 'Unsupported' and sample.get('declined') and sample['declined'] not in (info.get('reason') or ''):
        out.append('reason %r does not carry the plan reason %r' % (info.get('reason'), sample['declined']))
    if sample.get('dump'):
        out.append('a decline row produced a dump')
    return out


def run(sample, work_dir=None):
    result = HopResult('decline', sample['id'])
    try:
        info = common.load_json(sample['info']) if sample.get('info') else None
        found = findings(sample, info)
        common.verdict(result.check(CHECK_DECLINED), found, 'info', '%s (%s)' % (info.get('status'), info.get('reason')) if info else None)
        control = {'name': CONTROL_COMPLETED, 'detected': None, 'detail': None, 'firstMismatch': None}
        if info is None:
            control['detail'] = 'not applicable: no mesh info JSON'
        elif found:
            control['detected'] = False
            control['detail'] = 'the pristine decline check already fails, so the copy cannot be judged'
        else:
            doctored = findings(sample, dict(info, status='Completed', reason=None))
            control['detected'] = bool(doctored)
            control['detail'] = 'status rewritten Completed: %s' % (doctored[0] if doctored else 'NOT detected')
        result.controls.append(control)
    except OracleError as failure:
        result.error = str(failure)
    except Exception as failure:  # noqa: BLE001 - an oracle defect must reach the receipt, not abort the run
        result.error = 'oracle exception %s: %s' % (type(failure).__name__, failure)
        result.traceback = traceback.format_exc()
    return result
