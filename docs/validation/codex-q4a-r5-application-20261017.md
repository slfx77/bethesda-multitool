# Q4a R5 source application

The reviewed Task/ValueTask correction is applied to `DaggerfallQuestPreviewSourceTests.cs`.
Eight other component files retain their bytes. Both operations and error observers
start before their awaits; all 90 assertions and 61 expected case identities remain.

HEAD: `a2ecd0701cf6d197e664161d6b35e0cc1321d9af`. Exact clean Shared: `8a72ce177b087e3de5b90d95fc0e5a29fac032cf`.
Source snapshot: `17b4720a8b22ffc84c2f0d3686f15cda6c7e513d77cb0ff25b61ed2281ed42da` (11,629 inputs).
All 29 dirty runtime/test paths and the empty index are preserved.

Actual root steps: independent-successor-review `bb8c6f/0`, current-review-binding `43a580/0`, read-only-preflight `8277c8/0`, synthetic-parser-controls `46c5d2/0`, guarded-source-application `5f2487/0`. All 45 parser controls matched their expected
outcomes. Application receipt: `bb6017173f8bbf732a8b8f4a438444d5e4f3cb68c5085d816b4424ebb70e2409`.
Full original authored diagnostic scope remains in force.

This checkpoint has zero application test executions: 0 succeeded, 0 skipped,
0 failed. No R5 portable/Windows build, native workload or new owner media has run.
The failed R4 build and all four compiler controls remain separate historical evidence.

Next: the Full portable build, source/PDB/deployment verification, 61 cases
(55 synthetic and 6 retail, zero skips), Windows build/verification and managed
qualification in the quiet window released after Foundation finished its NMT sequence. The reviewed
42-path UI composition remains unapplied; cut 1c, cut 2 and Phase F remain open.

The [application archive](evidence/bmt-q4a-r5-application-20261017.zip) contains 129 files
plus inventory, with every member read back. SHA-256 `b6c843c9fcbe52cdb1edbcc8c261118904afd6bf49e10bc514c9d121857e4391`.
