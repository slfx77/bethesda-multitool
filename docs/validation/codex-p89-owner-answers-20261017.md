# Phase F D-5 owner decisions

The owner answered the two pending questions in the current conversation:

- Palette conversion: “DDS if no other tool need something like that.”
- Dispatch naming: “I like the name ArchiveReader over both of these alternatives?”

Retain `ArchiveReader` as the preferred dispatch name. The palette answer is conditional.
Read-only source inspection found the same index-to-RGBA operation in Neversoft's
`MascotCapsuleTexture.DecodeRgba`, including a separate index-zero alpha policy.
Oregon Trail's `PalettedImageRenderer.Render` also maps indices through a palette,
with its own row orientation, fallback, cancellation and image ownership policies.
The ClarisWorks search hit decodes direct x555 pixels and is not counted as an
equivalent consumer.

Next, coordinate the reusable conversion boundary with the Shared owner and retain
format-specific policies and BMT texture wrapping. Prepare archive dispatch inversion
with the requested name. These decisions do not apply source changes, remove layering
allowances or qualify runtime behavior. Exact-file ownership, independent review,
builds, affected tests and current inventory/layering/ratchet gates remain.

The verbatim answers and hashed source evidence are preserved in
`TestOutput/codex-p89-owner-answer-20261017/answers.json` and its manifest.
The earlier unanswered-decision records remain unchanged as historical observations.
