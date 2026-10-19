# BMT palette adapter source candidate

Eight staged files move indexed-image texture wrapping into a DDS-owned extension and call Shared's qualified indexed-to-RGBA kernel. Six using directives keep caller syntax unchanged. Row order, hidden RGB, empty dimensions, draw offsets and one base mip are retained. The original image test bodies remain, with six new literal cases for empty dimensions, overflow and a missing palette.

Three additional changes are explicit: checked width times height, checked RGBA byte count, and a null bitmap guard. The original unchecked constructor can admit 65536 by 65536 dimensions with an empty index buffer. These changes require independent behavior review along with the relocation.

Manifest `cbf1c6e96c629d3dec533f6f7ad337944cd16b8a5344d2546684cfc23ef7d042`; actual staging terminal d3b1d9/0. No live source/pin/index change, build or application test. The candidate requires deliberate adoption of qualified Shared23f38367 and consumer validation after the frozen Q4a work. Independent review was requested through the canonical mailbox. ArchiveReader inversion and the complete P89 gate remain open.

Archive `docs/validation/evidence/bmt-p89-palette-adapter-source-20261017.zip`, SHA256 `d94ed60b600bc0086f1d2ad90fb260b8e57578e294dc3b88803fe940a32bdbb2`, 81953 bytes, 25 files plus inventory, full readback. Two staging-helper line-ending failures are preserved and corrected in the archive history; neither was an application failure.
