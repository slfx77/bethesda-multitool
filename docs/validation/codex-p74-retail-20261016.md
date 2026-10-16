# P74 Morrowind retail parser gate — October 16, 2026

Both existing Morrowind retail integration tests pass: **2 executed, 2 succeeded, zero skipped/failed, process exit 0**, with no watchdog intervention. They exercise schema-decoded NPC rich blocks and dialogue surfaced through the parser. These two cases are separate from the 444 selected D-2/XMIDI/palette consumer cases.

The tests ran against the Full-analyzer portable build at BMT `6ccc8ea4` plus its exact frozen dirty-source snapshot, with clean working Shared `8a72ce17`. Four relevant parser/loader/test source documents bind to that executable's PDB. Admission used 7.53 GiB available physical memory and 53.12 GiB commit headroom. The [receipt](codex-p74-retail-20261016.json) pins the build verification, test identity, console/JUnit and process results.

The original 79,837,557-byte Steam `Morrowind.esm` fixture matched SHA-256 `5c3c8c2cbd20e25901b59b3ece33d36b7ef0e3d60ad8d11828bcc61a5ead1647` before and after execution. No fixture was changed or copied. No parser source was changed for this gate. This closes the named two-case retail follow-up; broader schema, GUI, publication and final platform requirements retain their separate limits.
