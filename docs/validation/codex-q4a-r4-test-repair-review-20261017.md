# Q4a R4 test repair: independent source review

The two-test-file analyzer repair has independent source approval. Root consumption
`f54e05/0` verifies all six candidate-controlled files, both current preimages and
the peer review. Candidate `1e846fb34f75e788c624427ccecc1e29de4b145f7b8853bdda399d365aaf7238`;
peer manifest `47d1964a352aa53ce6942fc6c5a4eabdb6fd50bde34a3d8cf915ce77a659aa6b`; review `e8a1dde8b1308a21afb9f050aeacbc0f92253c012d90c0443ed4738603e6d4bf`.

The review confirms the same concurrent operations and cleanup-failure controls,
unchanged method identities and attributes, and all 133 ordered assertion calls
(105 source tests and 28 music tests). All 61 selected cases remain: 55 synthetic,
6 retail, zero skips allowed. Production code and global analyzer policy are unchanged.

The repair remains staged. No application tests or Windows/native work ran.
The completed R3 build and its three-diagnostic quality rejection remain as recorded
in [the preceding checkpoint](codex-q4a-r3-quality-ui-review-20261017.md).
Foundation is preparing the coherent R4 validation package; root must independently
review its helpers, bind the actual source, apply the repair and run the original
Full portable/Windows and 61-case gates.

The [review archive](evidence/bmt-q4a-r4-test-repair-review-20261017.zip) preserves 10 files plus inventory;
all bytes were read back. SHA-256 `38dd7ba164f6c2c4c08c2529bda73049c83ec62f481bd68eb3b2d36125628433`. BMT HEAD remains `a2ecd0701`,
exact Shared `8a72ce17`; no source application, pin adoption or commit occurred.
