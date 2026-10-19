# P91 retained video comparison

The private video comparison entry point reuses the existing independent
streaming oracle and frozen baseline. It accepts one canonical retained attempt
identifier and checks the complete video-plus-INI output. Metadata snapshots
before and after hashing reject additions, removals and replacement, including
replacement with the same size, modification time and content.

Seventeen synthetic controls executed and passed at `cca0cf/0`: zero skips,
failures or errors. They used small disposable trees; the largest input was
about 2 MiB. The controls read the saved baseline and oracle source, with no
corpus, retained retail attempt, application runner or desktop work. Reparse
checks used synthetic metadata.

Packet `TestOutput/codex-p91-video-oracle-entry-20261018` has manifest SHA256
`9c705c3bebb61567229a8348091fc935f7301d7e07ff6c0c22c5fe5e31921910`.
The [preserved archive](evidence/bmt-p91-video-oracle-entry-20261018.zip) contains
seven files / 11,805 bytes, SHA256
`279f3d3adbd4e232a8fe7fd0e17246f2f5c8cced4350fa7fea69966a19ccb6d9`.
Full byte readback passed at `14e7f3/0`.

The frozen video expectation remains two files / 353,321,853 bytes. The proposed
512 MiB output ceiling is fixed in this entry point. It does not change the
donor's 16 MiB ceiling. The historical console total of 162 is separate from
the future structured service result, which must report one video and one INI.

Independent source review `97870c4a` accepted the comparator. Root read it at
`6da87c/0` and rechecked all six sealed members and four dependencies at
`c8a425/0`. Intake `db2fc3ce` and two-file review archive `d30a37d8` retain this
result; full byte readback passed. No controls or retail work were rerun.

The source-bound video capture adapter, admitted process controls, actual
qualified capture and comparison remain open. The caller must
establish producer termination and quiet owned paths before invoking this
reader. The comparator does not validate the producer's execution, Job or
resource receipts. Existing donor refusal, ESM/music and four uncaptured BSA
gates remain.

BMT stays at `a2ecd0701`, exact clean Shared `8a72ce17`; the index is empty.
The 46 applied UI/sprite files retain their pending recovery/build gates.
