# Q4a quiet-build quality checkpoint and combined UI review

The Full portable build completed with both exits zero and no watchdog intervention
(`c3a9d9/0`). It ran from 2026-10-17T23:49:41.7004126Z to 2026-10-18T00:05:45.7247140Z.
Normal admission, isolated compilation and one build node were retained. The original
process is absent and its lease is released; both final sampled process identities
were separately confirmed absent (`93c3fa/0`).

Source remains `a2ecd0701cf6d197e664161d6b35e0cc1321d9af`, exact Shared `8a72ce177b087e3de5b90d95fc0e5a29fac032cf`,
snapshot `da42a5e986d2933925389fc26e820a2e9f01cd0f371caf2e4ae73f3e31bcf9b0`. The post-quality source check
`5255c8/0` matches all 11,629 inputs. All 29 dirty runtime/test paths and the empty
index are preserved. No source commit or pin adoption occurred in this batch.

The verifier (`7e8f55/1`) binds 24 PE/PDB source documents and checks current
obj/bin/deployed files, but rejects the quality gate: **2,401 warnings, zero errors,
three authored-line findings**. No analyzer crash or locked-copy warning appears.
The three findings are S5034 and S3877 in DaggerfallQuestPreviewSourceTests and
xUnit2031 in MusicProcessorTests. This completed build is not accepted qualification.

The two-test-file repair is staged, unapplied and awaiting independent review:
`1e846fb34f75e788c624427ccecc1e29de4b145f7b8853bdda399d365aaf7238`. It converts the two concurrent preview ValueTasks
to Tasks at creation, extends the existing deliberate failed-Dispose fixture pragma
to injected cancellation, and uses the Assert.Single predicate overload. Production
bytes, all 61 case identities and every assertion remain. The R4 successor request
preserves failed parent evidence and all original analyzer/source/build/result gates.
The peer heavy-work window is released.

Application tests: **0 executed, 0 succeeded, 0 skipped, 0 failed**. No Windows build,
native run or new screenshot/media evidence was produced. Original failed build
`63f479/1` and memory stops `9786bb/1`, `30440b/1`, `9c0f57/1` remain separate.
The first R3 memory-stop directory was relocated with exact hashes before this retry.

Root combined UI review `41df0c/0` accepts the exact 34-path source composition only
when paired with the independently reviewed partial-capture literal overlay. It
matches 76 combined controlled files, 116 referenced sealed files, all 34 current
preimages and 49 dependency occurrences. The four layout dependencies retain final
prose bytes. Patch hunks reconstruct the exact final text in memory; independently
computed changed lines fit the retained diagnostic union. Historical line alignments
and reviewer audit failures are preserved rather than rewriting candidate bytes.

The source inventory contains 31 selected Fact method identities plus separate
actor coverage (8 Fact methods, 4 Theory methods, 12 literal data rows); none is an
executed or runner-discovered case count. UI application, fresh Full builds and
affected tests remain pending. Native layout, keyboard, accessibility, language,
notes-reset, HUD warnings and owner media review remain separate acceptance gates.

The [evidence archive](evidence/bmt-q4a-r3-quality-ui-review-20261017.zip) preserves 247 files plus
inventory with complete byte readback. SHA-256 `b9552fe854351dec2bebbe2d0f09bb87b62f80e94e432dbe336917a056c8e598`. It includes the closed
build/verifier, actual root journal, staged test repair, combined UI source and
reviews, actor overlay and exact parent seals. Earlier archives remain unchanged.

Next: complete the independently reviewed R4 test repair and original 61-case
portable/Windows qualification; then bind and apply the reviewed UI composition.
Cut 1c, cut 2 and Phase F remain open.
