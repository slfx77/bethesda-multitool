# SPDX-License-Identifier: 0BSD
"""Gate 2 (Shadowkey) oracle runner: hops A, B, C, E and S and their controls over the artifacts manifest that
``shadowkey_produce_gate2.ps1`` writes (schema ``gate1a-artifacts/1``, one sample per cover and edge row: 22 slots, 9 zones).

Usage:
    python shadowkey_gate2.py <OutRoot>/artifacts.json --out <OutRoot>/receipt [--validator <exe>] [--shared <dir>]
                              [--limit N] [--filter substring] [--cover-manifest <json>] [--expectations <jsonl>]
                              [--root <Shadowkey application directory>]

Hop A (``shadowkey_hop_a``) decodes each sample's source again with ``shadowkey_cover.py``'s decoder: a slot from the
loose record the production driver extracted from ``models.huge`` (SHA-256 checked against the cover pin), a zone from
its ``.zmp`` and the companions beside it (every pinned file re-hashed), and compares the dump and the fidelity coverage
with it and with the checked-in expectations (``cut2-shadowkey-expectations.jsonl``). Hops B, C and E are gate 1a's,
unchanged. Hop S holds every Dropped row of both writers to the Shadowkey gate scope (plan section 8). The receipt
directory receives ``receipt.json`` (schema ``gate2-receipt/1``), ``receipt.md`` and ``samples/NNNN_<id>/result.json``;
controls no sample reached are exercised on the hand-built sets under ``synthetic/``. The Khronos validator is located
as gate 1a locates it; a missing validator is a hard failure of the run. Exit 0 when the gate passes, 1 otherwise.

The animation hops of gate 1b (B-anim, C-anim, E-anim) read the same manifest:
    python tools/scripts/gate1a/run_gate1b.py <OutRoot>/artifacts.json --out <OutRoot>/receipt-1b
"""

import sys

import gate2_common
import shadowkey_hop_a

if __name__ == '__main__':
    sys.exit(gate2_common.main(shadowkey_hop_a))
