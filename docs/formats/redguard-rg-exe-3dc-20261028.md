# Redguard .3DC animated meshes and actor rest frames, read from RG.EXE (2026-10-28)

Lane RG-3DC of the 2026-10-28 reverse-engineering wave. Evidence: the investigator's report
(`TestOutput/re-wave-20261028/RG-3DC/re/REPORT.txt`), the binding verifier's verdict (`verify/VERDICT.md`), the design
(`design/DESIGN.md`, measurements in `design/out/`) and the design review (`review/design/REVIEW.md`, findings
RG3DC-D1 to D19). RG.EXE is the 2026-8-31 Steam build's. Only the verifier's CONFIRMED claims are stated as facts; claim
C3c (the model rasterizer) is UNVERIFIED and is used only as a stated approximation.

Labels: **Read** (read in the executable), **Emulated** (the read code run on retail data), **Measured** (counted over
the retail files by our own scripts), **Inferred** (follows from Read facts, not read itself), **Assumed** (BMT's
choice), **Open**.

## 1. The gap

Before RG-3DC, BMT read a `.3DC` as an int32 keyframe plus int16 deltas, guessed the frame width from whichever reading
tiled, drew every `.3DC` untextured (its corner-1 and corner-2 UV slots do not hold UVs), called the one region the
tiling leaves "unaccounted", and drew no actor at all: no animated object's MPOB row names a mesh (656 of 656 rows), so the
scene reader skipped every one. The standalone palette (a mesh outside a map) was world 0's `sunset.col`.

## 2. Facts (CONFIRMED by the verifier)

| id | Fact | Label | Evidence | Near miss |
|---|---|---|---|---|
| C1 | A `.3DC` is RG.EXE's own compiled multi-frame `.3D` (written under option 0x10, read back verbatim through header +0x2C bit 0, 0x366A16, then 0x348262 and 0x36D121 -> 0x348CB0). The preamble at the frame block: +0 table offset, +4 plane-list length, +8 cell-index length, word +0xC flags (bit 0 narrow, bit 1 uncompressed, 0x10 written as .3dc, 0x1000..0x8000 range class), word +0xE key frame, +0x10 the largest per-component displacement from frame 0, byte +0x16 6 when compressed, byte +0x17 the delta shift (bsr - 14 when the maximum passes 0x7FFF). | Read | Header +44 = 1 on 147 of 147; flags 0x2011 on the 110 narrow files, 0x4012 on the 37 wide ones; the stored maximum equals the recomputed one on 147. | "Compressed iff max <= 0x7FFF" 147 of 147. |
| C2 | The expander 0x365D35: narrow iff word +0xC bit 0 (record stride 12, else 16); the narrow key frame K = word +0xE holds int32 points; every other narrow frame is P_K + (int16 << byte +0x17) per component; a narrow normal is one u32 of three 10-bit fields (x bits 20..29, y 10..19, z 0..9, each sign extended); narrow plane data is 6 int16, each << 16; a wide frame's three blocks are verbatim. The compressor 0x365B00 is its exact inverse. | Read + Emulated | Points equal on 6,972 of 6,972 narrow and 2,218 of 2,218 wide frames; normals and plane data likewise; 27 sampled frames reproduce bit for bit. | Accumulated deltas differ on 6,749 frames. Honoring the shift cannot be told from ignoring it on retail (K = 0 and S = 0 on all 110 narrow files). |
| C3a | 0x34817F shifts corner 0's UV dword left 4. 0x348CB0 then writes the corner-1 slot (+0x14) with P0.N and the corner-2 slot (+0x1C) with the plane-data pointer, so neither holds a UV. | Read | Corner-2 stride 24 on 52,525 of 52,525 pairs; corner-0 u low nibble 0 on every textured plane (51,267 of 51,267). | Static `.3D`: stride 24 on 0 of 2,485. |
| C3b | The builder 0x348363 (called per frame on planes with texture word >= 0x100): e1 = P1 - P0, L1 = bits 8..39 of \|e1\|^2, t = (e1.e2 << 8) / L1, e2' = e2 - bits 16..47 of (e1 t), e1n = (e1 << 25) / L1, e2n = (e2' << 25) / L2, G = a e1n + (b - bits 16..47(a t)) e2n in 32-bit wrap, a and b the corner-1 and corner-2 words; u at +4, v at +6. ONE word pair per plane serves every frame. | Read + Emulated | The replica equals the emulated function on 2,258 of 2,258 static planes. | The keyframe's points reproduce about 3% of plane-frames. |
| C4 | A wide frame record's fourth dword is stale: no reader (0x34830C, 0x365D35, 0x365B00, 0x36D2CA) reads it. | Read ("never read anywhere" Inferred) | 2,218 records, 1,512 distinct values. | As an in-file offset it holds on 0 of 37 files. |
| C5 | The one region the tiling leaves, at header +0x1C (before the first frame block on 109 files, after the frames on 37; Measured by the package review), is a cell index built by 0x351265, named by header +0x1C (offset) and +0x20 (record count): records of int32 x, y, z, size, u16 n, then n entries of (int32 plane-list offset, u16). The face query 0x34FF60 loops over +0x20 records. | Read | Tiles on 146 of 146 files with a region (BEAMA001 has none); 114,016 of 114,016 entries on plane starts; +0x20 equals the record count on 82 files and is 0 on 64. | The u16's meaning is Open. |
| C6 | An actor's first frame: 0x9225D converts each RAGR kind-0 entry's flat index through the 0x912C4 table (one item per RAAN frame, entry by entry in RAAN order), then 0x1A0D7(obj, 0, 0) queues group 0 with delay = 0 + the group's byte 0 and 0x1A434 consumes kind-3 entries (0x1AABC) until the first kind-0 entry writes the handle and the frame (0x1A8E3) that Man3dBuildFrame 0x1168F draws. | Read | Group 0's delay byte is non-zero on 212 of 212 actors. | Against (entry 0, frame 0): differs on 192 of 212. ISLAND: CYRUS cyrsa004 frame 1 (the second frame entry would give 2); GREMLIN grema001 frame 92 (50). |
| C7 | 0x1FCEB stores `[camera] target_offset_y` as eye set A; 0x20027 picks set B only when the player's attribute 0x69 is 1; the attribute camera 0x21C74 serves only the showObj*/lookObj script cameras. | Read (the RAAT copy Inferred) | CYRUS holds attribute 0x69 = 0 in all 27 maps. | Set B 37.0 above the feet, attribute camera 104.97. |
| C8 | SysStart passes "REDGUARD.COL" to 0xA810C; 0xAF4B3 loads it as the startup palette through 0x18B60. | Read (the 3dart path Inferred) | redguard.col is byte-identical to island.col. | Differs from sunset.col on 47 of 256 entries. |

Read by the design review (finding D13, in 0x9225D), not in the verifier's verdict: each RAGR record's group is stored at
the slot of its id, an id above 0xB1 is fatal (0x441) and a repeated id is fatal (0x442), and the group's byte 0 that
0x1A0D7 adds to the delay is RAGR word 2's low byte. BMT's rest-frame refusals of those cases (R8) rest on that reading.

Design measurements (Measured): D-1 the RAGR layout (per object from RAHD +49: u16 size, then size bytes; a u16 0 ends
the walk; the walks of every RAHD object tile the chunk on 27 of 27 maps; size = 8 + 3n on 8,353 of 8,353; RAHD +41 is
the running RAAN position on 213 of 213); D-2 the actor rows (656: 591 loose `.3DC` frames, 35 inline single-frame
segments, 30 CATACOMB rats with no group); D-4 the staged UV-word solver (section 3, R5); D-5 the n-gon corners 3 and up;
D-6 corner 0's arithmetic shift (845 corners have the top bit set); D-7 the human actors' extents match Cyrus's body.

## 3. The rules BMT implements

- **R1, width.** Narrow iff preamble word +0xC bit 0 (3-dword records), else wide (4). A file whose flag and record
  width disagree is refused (none in retail). Near miss: "the reading that tiles" accepted such a file.
- **R2, poses.** Wide: each frame's int32 points. Narrow: frame K = word +0xE holds int32 points (12 bytes a point, and
  the tiling sizes it so); every other frame is Pose(K) + (int16 << byte +0x17) per component, unchecked 32-bit. A key
  frame outside the file or a shift above 16 is refused (none in retail).
- **R3, normals and plane data.** As C2; plane data order Gu.x, Gu.y, Gu.z, Gv.x, Gv.y, Gv.z. The normals are NOT unit
  length (review D5): a still lights with them rescaled to 256, a zero normal replaced by the frame's Newell normal
  (`LightingNormals`, a stated approximation).
- **R4, corner 0.** u0, v0 = the low and high halves of (int32)dword >> 4 (arithmetic; the inverse is Inferred, D-6).
- **R5, corner-1 and corner-2 words** (`Redguard3DcUvWords`). For each textured plane (texture word >= 0x100, 3 or more
  corners) and component, over the frames whose builder basis exists: a candidate (a, b) reproduces a frame when its
  gradient equals the stored values (wide) or its arithmetic >> 16 does (narrow). Candidates come from the 2 x 2 least
  squares of the unwrapped target (stored, or stored x 65536 + 32768 narrow, plus k 2^32 for k in [-W, W]^3, last
  component fastest), rounded as Python's `round(n / d)` rounds (the correctly rounded double, then half to even:
  `RoundAsPython`, review D9), then a +-1 and w +-1. Stage 1: six sampled frames at window 1, best by frames reproduced,
  accepted when it reproduces every frame. Stage 2: every frame at window 8, the first that reproduces every frame. Stage
  3: the best so far, partial. Stage 4: (0, 0), unrecovered. A per-file budget of 2^24 widened estimates (above the
  retail worst case, 13,284,752 on DRAMA003) bounds stage 2; the recovery is cached per file instance and in a process
  cache of 512 files keyed by SHA-256; a canceled recovery is not cached. Stages 1 to 4 are BMT's search, not a game
  rule; a different pair reproducing every stored gradient draws the same affine map (Inferred).
- **R6, UVs.** Corners 0..2 take (u0, v0), (a_u, a_v), (b_u, b_v) as the `.3D` corners 0, 1 and 2 (corner 1 relative to
  0, corner 2 to 1) under the `.3D` reference rule without the unfold, on the drawn pose's points; images bind as for a
  `.3D`.
- **R7, palette.** Inside a map: unchanged. A mesh outside any map: `3dart\REDGUARD.COL` (C8 is Read; drawing a mesh
  outside a world through it is a stated choice, review D6), else `art_pal.col` (Assumed). The legacy standalone rule
  takes REDGUARD.COL first, then its former clauses as Assumed fallbacks.
- **R8, rest frame** (`RedguardRgmAnimations`). An actor is a RAHD object with RAAN entries. Group 0 is the record whose
  id is 0 (C6, review D13). Walk its entries from index 0: kind 3 is consumed and advances the index by one; the first
  kind 0 names the flat index. Refused with a reason (none in retail): no group 0, an id above 0xB1 or stored twice, a
  delay byte of 0, another kind before the first frame entry, no frame entry, a flat index past the table. An MPOB row
  is matched to its object by label, ordinal and exact (BMT's rule, Inferred; labels are unique on 27 of 27 maps); a table
  whose labels repeat, or whose RAAN or RAGR walk does not tile, is refused whole and the map draws without actors.
- **R9, actor placement.** A row naming no mesh whose object has a rest frame (k, j) draws RAAN entry k's stem at frame
  j as a STILL (frame j's points, lighting normals, R6's UVs, no morph targets, no clip) at the row's transform:
  through the map's ROB, an empty placeholder standing for the loose `<stem>.3DC`; an inline segment only at frame 0.
  One loose file is parsed and recovered once per scene, whatever frames its actors use (review D1, D3). Scripts are
  not run: every actor row is drawn.
- **R10, camera.** The walk eye stays set A (116.6875 above the feet); only the remarks change.
- **R11, descriptive.** The cell index is decoded into a native row and an accessor, never drawn; the fourth dword is
  stated as stale.

## 4. Retail census (the Bucket-B pins)

| Item | Narrow | Wide |
|---|---|---|
| Files | 110 (flags 0x2011) | 37 (flags 0x4012) |
| Textured planes | 38,384 | 12,883 |
| Components at stage 1 / 2 / 3 / 4 | 76,301 / 466 / 1 / 0 | 25,700 / 66 / 0 / 0 |
| Valid plane-frames reproduced | 2,750,904 of 2,750,945 | 1,014,381 of 1,014,381 |
| Plane-frames without a basis | 216 | 9 |
| Keyframe reading (near miss, review D2) | 84,136 | 18,314 |

The combined word digest over the 147 files (SHA-256 of "NAME:digest\n", ordinal name order, each digest the SHA-256 of
`[[plane,[U1,V1,U2,V2]],...]`) is `fb6edf1e86a82d42a00eaf7840241380ebabae4c8a9e8bc468af99204307331e`. Actors: 213
animated objects, 212 with group 0, 192 not resting on (entry 0, frame 0); 656 actor rows, 626 drawn. Scene placements:
ISLAND 2,950 (2,778 before), START 27 (20).

## 5. Stated approximations

- The rasterizer (C3c UNVERIFIED): BMT draws per-vertex UVs the GPU interpolates; RG.EXE's span arithmetic over corner 0
  and the gradient is not traced, the footing the static `.3D` path already stands on.
- The animated document (Assets, `mesh convert`) is frame 0 with the later frames as morph targets (owner call 7.3); an
  n-gon's corners 3 and up keep their frame-0 fit (D-5). Corners 0 to 2 are exact on every frame.
- No animation in the world: actors are stills (a world-scene clock is a Shared request).
- Scripts are not run: every resolvable actor row is drawn (owner call 7.1).
- One narrow component (CYRSA005 plane 0, u) is partial; frames without a basis say nothing about the words.
- A still's lighting normals are the stored ones rescaled to 256.
- Without REDGUARD.COL a loose mesh falls back to art_pal.col (Assumed).
- An actor's mesh origin at its MPOB position is Inferred (D-7).

## 6. Open

| id | Item |
|---|---|
| O-1 | The model rasterizer (C3c). |
| O-2 | What the game draws on a frame whose builder basis bails (225 retail plane-frames). |
| O-3 | A per-actor script starting another group before the first tick; the tick unit; whether anything sets attribute 0x69 before play. |
| O-4 | The frame RG.EXE draws for TS_WAGON's BWAGA001 placeholder (kept at frame 0, owner call 7.5). |
| O-5 | Whether a RAAN mesh loads from the map's ROB or `3dart\<stem>.3d` (differs only for CAVERNS CV_BOOM and CATACOMB RAT). |
| O-6 | The C# recovery's wall time over a map's actors (recorded by the retail test). |
| O-7 | What an object with RAAN entries and no RAGR group shows (CATACOMB RAT, 30 rows): not drawn. |
| O-8 | The cell index u16's meaning. |
