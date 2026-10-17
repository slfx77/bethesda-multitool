# P71 coefficient-basis reconciliation

The existing EGM production reader and evaluator remain integrated. The independently
reviewed source reconciliation confirms a separate gap: NPC/race coefficient arrays
reach rendering and export without a source-bound basis identity, while the EGM
retains its own basis key. The current production path does not compare the two.

Root check `3d66f2/0` matched **54 named current inputs**, including the 39 original
source/evidence inputs and five supplemental source files. It also read back all
ten P71 members of the existing settled-preparation archive against their recorded
hashes. The candidate is `c930653c`; independent review is `abd1a20c`, with review
JSON `e2f87ef0`. The accepted finding is a source reconciliation. Coefficient-basis
provenance, corpus/runtime acceptance, trimmed CLI smoke and GUI acceptance remain open.

The existing CTL generator reads geometry and texture version words separately,
but its generated reporting matrices omit those identities and their source hash.
That reporting projection is distinct from deformation. Its current parser is not
a qualified bounded whole-file reader. Existing NIF/TRI geometry hashes, topology
routing, compatibility rounding/cutoffs and common render/export composition remain
valuable independent evidence and should be preserved.

Metadata-only checks found no loose `Data/FaceGen/si.ctl` in the selected 2022 Steam
build; the selected 2010 Steam Disc build has no direct `Data` directory. The initial
directory lookup failure (`1487c7/1`) is retained. Neither observation establishes
absence inside an archive or another source. No CTL, EGM, ESM, dump or image contents
were opened, and no application test or build ran. All 29 dirty runtime/test hashes
and the exact Shared `8a72ce17` pin were preserved at main `d7e24dbcc`.

Next resolve the selected game's source through its production Data mount and
existing archive backend. Record bounded CTL header/source identity, original
NPC/race coefficient bits and sex/merge policy, and the selected EGM identity.
Then establish the engine's basis and mode ordering with a discriminating same-count,
wrong-basis case before adding provenance enforcement. Keep geometry and texture
identities separate. This reconciliation introduces no parser or admission change.

The original packages are preserved in
[the settled-preparation archive](evidence/bmt-settled-preparation-20261017.zip).
This check verified only its ten P71 members, not the entire archive again.
The [root-check archive](evidence/bmt-p71-root-reconciliation-20261017.zip)
preserves the new audit script and result. The historical 76-row inventory remains
unchanged; P71 and the full adopted completion plan remain open.
