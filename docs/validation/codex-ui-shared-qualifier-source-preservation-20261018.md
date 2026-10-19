# Combined qualifier R1/R2 source preservation

[New source-evidence archive](evidence/bmt-ui-shared-adoption-qualifier-r1-r2-reviewed-source-20261018.zip) preserves **83 files and fixed prefixes**, 6,289,814 source bytes; **85 ZIP entries**, 1,570,240 compressed bytes. SHA-256: `303e775f1dc9809a5ca1dc04a1b74312c67af12523b2487b5615c0b8123f3fd0`.

All **85/85 entries** were decompressed and compared byte for byte and by SHA-256; zero CRC/hash/byte mismatches. The [preservation receipt](evidence/bmt-ui-shared-adoption-qualifier-r1-r2-reviewed-source-20261018.json) and internal archive manifest record every input and boundary.

| Preserved input | SHA-256 |
| --- | --- |
| Rejected R1 manifest, all 27 source members | `d0efc6b8e7bc570f04753181eba2f3cb5420abc61e4d193afde35e6c6d736833` |
| Independent R1 rejection | `a59b1ec9dc6ab9d65e080f4edb283981bf0be540be025548535b95953857c527` |
| Corrected R2 manifest, all 37 source members | `c407840fd9fd6b06edbbe93c47cdb473fc8c94de81ad9152312b2ef6a8baa7bd` |
| Final independent R2 source acceptance | `54560f35e83091a16eb4f7d1af83d6514ad7cd5b1bd18ca0208aa5f78d136b88` |
| Actual post-seal source snapshot, 11,690 inputs | `d650db5901a87bac3b5ac0ef66ee7b71be912f9fd55eebab61631f72457fe145` |
| Actual root-authored application binding | `555d8ca28b5b3d2dd575d414f668f55f98eee3cd94271444feeecce1f3db5f88` |

Both complete three-file independent review folders are retained. R1's three findings concern the stale 10/10 discovery count, the ordering of complete portable/Windows binding comparison, and executable `IGameFileSystem.cs` source requiring PDB evidence. R2's source review accepts their corrections. The selected 53 methods / 67 cases remain expected coverage, not results.

The actual binding and snapshot are explicitly later artifacts beside the unchanged sealed source packets. Every exact file referenced by the binding is retained. Its four root-journal prefixes are captured at exactly **273, 154, 210 and 421 bytes**, with the declared hashes verified. Prefixes have separate archive paths, so the two boundaries of the adoption journal remain distinct. Growth beyond those boundaries is excluded.

Only manifest-declared source members, review files, the two actual inputs and their exact application references were selected. Concurrent build directories, test results, run directories, outcome bindings, managed qualification, caches and mailbox drafts are excluded. No helper, SDK, build, test or native/UI execution occurred in preservation. Originals, live source, ledger, continuation and mailbox remain unchanged. **No runtime acceptance is recorded.**
