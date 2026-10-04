# SPDX-License-Identifier: 0BSD
"""Gate 2 (Starfield .mesh) oracle runner: hops A, B, C, E and S and their controls over the artifacts manifest that
``produce_gate2_mesh.ps1`` writes (schema ``gate1a-artifacts/1``, one sample per cover and edge file).

Usage:
    python run_gate2_mesh.py <OutRoot>/artifacts.json --out <OutRoot>/receipt [--validator <exe>] [--shared <dir>]
                             [--limit N] [--filter substring] [--cover-manifest <json>] [--expectations <jsonl>]
                             [--data <Starfield Data folder>]

Hop A (``starfield_hop_a``) reads each sample's entry again from the BA2 archive the exe read (by its directory index,
the path at that index checked, the bytes SHA-256 checked against the cover pin), decodes it with
``starfield_mesh_cover.py``'s decoder and compares the dump and the fidelity coverage with it and with the checked-in
expectations (``cut2-starfield-mesh-expectations.jsonl``). Hops B, C and E are gate 1a's, unchanged. Hop S holds every
Dropped row of both writers to the .mesh gate scope (plan section 7). The receipt directory receives ``receipt.json``
(schema ``gate2-receipt/1``), ``receipt.md`` and ``samples/NNNN_<id>/result.json``; controls no sample reached are
exercised on the hand-built sets under ``synthetic/``. The Khronos validator is located as gate 1a locates it; a
missing validator is a hard failure of the run. Exit 0 when the gate passes, 1 otherwise.
"""

import sys

import gate2_common
import starfield_hop_a

if __name__ == '__main__':
    sys.exit(gate2_common.main(starfield_hop_a))
