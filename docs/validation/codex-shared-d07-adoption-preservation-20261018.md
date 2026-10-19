# Shared d07 inventories and checkpoints preserved

[New evidence archive](evidence/bmt-shared-d07-adoption-inventories-checkpoints-20261018.zip): **25 source/document entries**, 6,534,103 uncompressed bytes; **27 ZIP entries**, 2,167,942 compressed bytes. SHA-256: `b429250522a4dd5bbfec7c37aba2932e62148f5ec4e29cc927be677ebd77da41`.

Every entry was decompressed and compared byte for byte and by SHA-256: **27/27 verified**, zero CRC/hash/byte mismatches. The internal manifest records every path, size, hash and capture origin. [Preservation receipt](evidence/bmt-shared-d07-adoption-inventories-checkpoints-20261018.json).

| Existing actual inventory | Inputs | SHA-256 |
| --- | ---: | --- |
| Before Shared adoption | 11,630 | `a66872ba993fa941cf331881f479a2adc53661aa44904c53df7c793a8ffb94ad` |
| After Shared adoption | 11,689 | `104b004026750fa8b849b1872fe40075ae1e06265dde791443c90eb5b17898ca` |
| After severity application | 11,690 | `37248f338bbe6458323bb1076c94a65e77db1fe27de7c9cc0b733afa6780d0ea` |

The post-severity capture is the existing completed artifact; root reported terminal `febf74/0`. No new inventory was generated. Its 17 changed inputs exactly match the actual severity application paths, including one new test file.

The archive includes all seven adoption-root records, the complete six-file Shared range review, both four-file documentation checkpoints, and three final checkpoint images. The three documentation chains match both receipts from first before image through intermediate image to final after image. The exact 421-byte root journal is preserved. The range review's observed handoff excerpt is retained; mailbox drafts are excluded.

One final checkpoint image required historical recovery because root had appended archive links to the live validation note during preservation. With root's explicit confirmation, only the terminal append beginning `\n\nDurable preservation:` was removed in memory. The recovered bytes match the checkpoint's exact `44089badf479fa40136646b82c7e85152de20a05c2008dd471b1c141396a6772` hash. The archive distinctly preserves this historical reconstruction and the current complete note (`03bc5e9e59127c69d3c0e9bc4d2246d995f2c4fb49b88458dd37ecdaa191ba3d`); the live note was not changed.

This supplements [the earlier severity/D1 archives](codex-severity-d1-source-preservation-20261018.md). Earlier archives, originals, live product/docs, pin and index remain unchanged. No build, test, native/UI execution, helper import or consumer acceptance is claimed.
