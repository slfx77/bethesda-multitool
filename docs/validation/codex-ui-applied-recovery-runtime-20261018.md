# Applied UI/sprite source recovery

The admitted recovery completed successfully at actual root terminal `2d2396/0`.
Both child processes and the owner wrapper exited zero. The complete 11,630-input
inventory matches snapshot `35ef6208`, with all 46 reviewed UI/sprite files still
applied. BMT remains `a2ecd0701`, exact clean Shared `8a72ce17`.

No source was reapplied or restored. The original `d50265/1` application attempt
remains failed, with its absent success receipt and preserved preimages. Recovery
validates the already-applied state and the explicit historical resource transition.

| Observation | Actual result |
| --- | --- |
| Preflight | Exit 0; 184.75 seconds |
| Recovery | Exit 0; 16.67 seconds |
| Normal admission | 6 GiB physical / 4 GiB commit minimum |
| Sampled minimum headroom | 7.89 GiB physical / 44.76 GiB commit; 155 samples |
| Retirement | Child streams drained, owner process absent, lease released |
| Watchdog or cleanup intervention | None |
| Application tests in this recovery | 0 |

Independent owner review `5d9a24e3` and root review `a0fe24e2` bind the exact
launcher `66513939`; actual run binding is `9df8a0fe`. Runtime receipt
`7865b2e4`, recovery result `74972c30`, owner receipt `1de4beba` and root recovery
binding `4f1c1a1d` retain the observed process and source evidence.

The [24-file archive](evidence/bmt-ui-applied-recovery-runtime-20261018.zip) is
41,612 bytes, SHA256
`66b74265e6ec37bc20d6176fed02d93e2e2197f4bbe43f331522b659f725e1c2`.
Full byte readback passed at `e7a5cb/0`. The original source/review archive and
all failed attempts remain preserved separately.

The Full portable build began at `280b14`, execution session `47415`; actual
dotnet process `57864` and compiler `8300` were observed at `0848f8/0`.
The build and owner completed at `5e7d14/0`: 2,397 warnings, zero errors,
unchanged source, no watchdog or cleanup intervention, process absent and lease
released. Build receipt SHA256 is
`2dfd0a9c3b54d3a296eaeea55b1211902b5e14ecbaff896f64a64c7d0d84682e`.
Source-to-assembly verification ended at `d2d61c/1`, receipt `c0791922`.
All 66 source/PDB/deployment bindings passed, and blocking diagnostic count is zero.
Two S6966 findings in SpriteRenderPreservationTests.cs at lines 122 and 125
reject qualification: use the asynchronous ZIP archive and entry opens. No test
execution or Windows build ran. The root journal records the failed terminal.

The [failure archive](evidence/bmt-ui-portable-diagnostic-failure-20261018.zip)
preserves seven files / 234,225 bytes, SHA256
`c24ae60550bfdee3570cbdf12b346e9a8cd0b278dff1ad6b52d17375f02155d1`;
full readback passed `0298b8/0`. All observed build/verifier processes retired and
the heavy window was released in canonical update `42c47ba0`.

A one-file [source correction](evidence/bmt-ui-sprite-async-fix-source-20261018.zip),
manifest `28075247`, passed independent source review `f066146e` and root intake
`0d364c86` at `82e146/0`. Five seals, four references, the exact current preimage,
complete patch and local API hashes match. The [review archive](evidence/bmt-ui-sprite-async-review-20261018.zip)
preserves two files / 2,080 bytes, SHA256
`6f349e017f58a9a56a3a30f14adf872092fe9bdd66b8fe9669c3810d73c4b082`;
full readback passed and was rechecked `141fca/0`. Foundation is preparing the
separate validation successor. The original rejected verifier remains unchanged.
It uses OpenAsync with TestContext.Current.CancellationToken and async archive
disposal. The eight methods, ten cases, literals and assertions remain unchanged.
No correction has been applied or compiled. Fresh test discovery, exact synthetic/retail
executions and Windows remain subsequent gates.
There was no desktop or new media capture in this batch.
