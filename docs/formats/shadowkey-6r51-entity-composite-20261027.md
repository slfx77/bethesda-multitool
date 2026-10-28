# Shadowkey 6R51.APP: placed meshes and the sky as the game composes them (2026-10-27)

Read and emulated from `6r51.app` (The Elder Scrolls Travels: Shadowkey, N-Gage, 2004-10-27 retail build) by two
investigators and a binding independent verifier (BMT lane `TestOutput/shadowkey-entity-composite-20261027`: `re-composite`,
`re-height`, `census`, and `verify/VERDICT.txt`). Clean room: the only references are the shipped executable and the
retail data. Labels: Read (instructions read, addresses given), Emulated (shipped code run under unicorn), Measured
(retail files), Inferred, Assumed, Open. Only claims the verifier CONFIRMED are stated as facts; its PARTIAL and
UNVERIFIED claims are marked so.

Frames: the game's (x, height, row) = entity (+0x94, +0xA4, +0x9C). BMT's zone document is (x, row, height), +Z up,
right-handed (`shadowkey-6r51-zone-textures-20261026.md`). "Record (x, y, z)" are a `models.huge` vertex's own words.

## 1. Loading a placement [Read, Measured]

- InitLevel's `.ent` loop reads 0x48-byte rows. For an entity id above 1 it calls vtable +0x18 = 0x100686B4 (every kind 1,
  2, 3, 7, 8, 10, 11 and 12) with ldm {x, y, z}: `str x -> +0x94`, `str y -> +0x9C`, `strh z -> +0xA4` (the LOW 16 BITS
  of z); +0xB2 = row+12 (Angle0), +0xA8 = row+16 (Angle1), +0xB6 = row+20 (Angle2), stored u16 and read back signed by
  the drawer; +0x5E = row+24 (the 8.8 scale) after the class Init (0x10025EC0..0x10025FCC). Retail: 0 of 8,258 rows have
  z or an angle outside int16, so BMT's int32 fields equal the game's on retail. Control: the script setter 0x100686C4
  (+128, +128, -256) is the next routine and the loader does not call it.
- An id-1 row is the camera start: 0x10025C64 compares row+28 with 1 (signed); id 1 writes only the camera entity
  world[0x618] (+0x94, +0x9C, +0xA4, +0x224 = z + the world's u16 at +0x1A, the angles, +0x54 0, +0x5E 0x100, +0x60 1) and
  branches to 0x100260E0 without the factory; an id below 1 creates nothing. Retail: 42 rows, two a zone, named
  `EMPTY_CHEST` / `!EMPTY_CHEST`. What gates the camera write ([sp+0xCC]) is Open.

## 2. The placed composite [Read, Emulated]

- 0x10073A70 builds E = Ry(C) Rx(B) Rz(-A) with A = s16 +0xA8 (Angle1), B = s16 +0xB2 (Angle0) and C = s16 +0xB6 + 0x8000
  (the half turn added at 0x100571F4); binary angles, 65,536 a turn, through the 2,048-entry table at 0x100F4954 =
  round(256 sin(2 pi i / 2048)), products truncated >> 8. Of the 1,296 three-rotation products only this one matches the
  46 emulated cases (46/46; Angle0 and Angle1 swapped 3/46, order reversed 2/46, no half turn 0/46, the sky's term 0/46).
- Each vertex is scaled (v x s16 +0x5E) >> 8 unless +0x5E == 0x100 (0x10057284..0x1005731C) and translated by
  (x - cam.x, (s16 +0xA4) - (s16 cam+0x224) - 0x40, y - cam.y) (`sub #0x40` at 0x10057190) for every entity that is not
  world[0x618] (the only branch, 0x100570B8); C = Cam3x3 [E | t] (0x100738C4 reads only the camera's 3 x 3). The terrain
  is drawn at H - eye with no constant (0x1005D8A4..0x1005D8C4). So every placed mesh's origin is drawn 64 below its z:
  no kind, model or `models.txt` term enters.
- Only the camera entity's own model takes C = +0xB6 - 0x4000 (0x10057144), t.h = h - eye + 0x30 (0x100570E0) and a
  64-unit pull along its turned z; no placement takes that branch (the camera's +0x54 is 0 at load).
- The entity flags +0x86 (2 drops Angle1, 4 drops Angle0, 8 drops Angle2 and the half turn) are read and emulated; that no
  placement sets them at load rests on an immediate-offset store scan (PARTIAL): BMT applies all three angles and the half
  turn to every placement (Inferred).

### 2.1 The x mirror [Read, Emulated, Measured]

At Angle0 = Angle1 = 0 the drawn map in BMT's frame equals BMT's former proper placement matrix with the record's x
negated on 36 of 36 yaws (the unmirrored matrix 0/36, mirror y 0/36, mirror z 0/36, the yaw flipped 0/36); its
determinant is -s^3. The zone camera 0x10073760 is proper (det +0.99..+1.01 over 30 emulated cases), so the mirror
belongs to the placement. The discriminating control (the verifier's): the 380 thin (record z extent at most 64) kind-11
door placements on the grid, five interior leaf points each (x at 10, 30, 50, 70 and 90% of the record's x extent, z at
its centre): all five in open cells on 375 under the game's composite, 19 under the unmirrored matrix, 212 with BMT's yaw
flipped, 182 with the game's yaw flipped. ⛔ An all-vertex blocked-cell score cannot tell them apart (door.bin 1,192
against 1,072): it is not a control. ⛔ "The x mirror is not measured (248 against 251)" is superseded.

### 2.2 Closed form in BMT's frame [Read]

Row vectors; ck = cos(2 pi Ak / 65536), sk likewise, s = RawScale / 256. With the record's x negated by the reader, the
placement matrix is proper (determinant +s^3):

    P = scale(s) x rotateZ(+2 pi A1 / 65536) x rotateX(+2 pi A0 / 65536) x MeshToZone x rotateZ(-2 pi A2 / 65536)
        x translate(x, y, (s16) z - 64)
    rows: mirrored record x -> s (  c1 c2 - s1 s0 s2,   -c1 s2 - s1 s0 c2,    s1 c0 )
          record y          -> s ( -s1 c2 - c1 s0 s2,   -c1 s0 c2 + s1 s2,    c1 c0 )
          record z          -> s ( -c0 s2,              -c0 c2,              -s0    )

MeshToZone maps (x, y, z) to (x, -z, y). At Angle0 = Angle1 = 0 it is BMT's former yaw-only matrix exactly; the
factorisation with the two record-space rotations in the other order is another matrix (it misses by up to 1.98).

### 2.3 Angle0 and Angle1 [Read, Emulated, Measured]

A roll about the record's z by -Angle1 first, then a pitch about its x by +Angle0. 384 placements carry one (kind 1 336,
kind 8 35, kind 11 13; 52 both, 180 Angle0 only, 152 Angle1 only). Control (vertices outside their cell's floor..ceiling
by more than 16, or in a blocked cell, over the 202 rows with |Angle0| or |Angle1| >= 0x3000): lothcav's 50 stalagmites
54 of 1,050 under the game's composite, 848 with the two angles dropped, 989 under BMT's former matrix. The data confirm
the angles apply; only the code separates the axis swap and the order (54 = 54 on the stalagmites).

## 3. Heights [Read, Emulated, Measured]

- The engine floor 0x1001BD50: cell flag 0x04 (byte 0 of the 6-byte `.zmp` cell) makes the floor an integer bilinear
  over the `.zcp` floor corners (+6 slot 0, +8 slot 1, +10 slot 2, +12 slot 3), fx = x & 0xFF, fy = y & 0xFF, every product
  arithmetic-shifted right 8: b = c3 + ((c2 - c3) fx >> 8), a = c0 + ((c1 - c0) fx >> 8), h = b + ((a - b) fy >> 8); else
  the flat s16 at prototype +2. Emulated 4,000 of 4,000; float bilinear 2,560, highest corner 2,383, triangle plane 2,405,
  flag ignored 2,442.
- With it, 1,467 of the 1,531 kind-2 rows on open cells and 9 of 9 kind-7 rows are stored exactly 128 above the floor
  (3 more within 8, 31 at exactly 0, 30 other); the floor reading discriminates (float bilinear 1,446, triangle planes
  1,384 / 1,383, highest corner 1,323). Kind 1 is not (2 of 5,488; the figures iterate `.ent` rows, the id-1 rows included).
- The mob move clamp z >= floor_at(z + 0x180) + 0x80 (the player + 0), z <= ceiling, is read (0x10001564..0x100016D0) and
  runs only while a velocity is non-zero (0x100068F8..0x1000692C), only for kinds 2 and 7 (vtables 0x100FE2B8 /
  0x100FFAF4): PARTIAL (gravity, the -2048 constant, the odd-frame caller and the factory switch are not verified, and its
  floor is the deck-aware 0x1001BEAC). SetMob stores statistics only, no script calls UseGravity, and no Init block calls
  SetPosition, GetPositionZ, UseGravity or FindPathNode (one SetPositionMirror, a menu teleport of the player): PARTIAL.
  So nothing settles a placement at load under the read rules; "+128 is the engine's actor height" holds as the clamp's
  own target, the authoring story is Inferred.
- `models.txt`'s flag, width and height reach no drawer and no vertical clamp (a collision footprint; PARTIAL).

The static picture under the read rules, frame 0, lowest used vertex minus the engine floor at the placement point,
classes |d| <= 16, up 16..64, float > 64, down -64..-16, sink < -64, open cells, composed placements (the id-1 rows out):

| kind | count | BMT before 2026-10-27 | the game's composite |
| --- | --- | --- | --- |
| 2 | 1,531 | 97 / 13 / 1,415 / 3 / 3 | 13 / 1,256 / 157 / 7 / 98 |
| 7 | 9 | 0 / 0 / 9 / 0 / 0 | 0 / 9 / 0 / 0 / 0 |
| 1 | 5,446 | 668 / 1,014 / 3,226 / 332 / 206 | 568 / 620 / 2,286 / 1,172 / 800 |

So under the read rules 1,256 of the 1,531 creatures stand 16 to 64 units above the floor at frame 0 (rats +42 at their
lowest frame-0 vertex); 157 float higher and 98 sink more than 64 below it (13 sit within 16 of it, 7 up to 64 below).
The drawn animation frame (below) and a device capture are Open. Props sink where they are stored low; a
weaponrack.bin under the read composite puts 846 of 2,940 vertices into walls (98 placements).

## 4. Faces and texels [Read, Measured]

- Face cull (0x100566D0..0x10056728): fewer than 3 clipped vertices, or D <= 0 with D = ((v0.y - v1.y) >> 3)((v2.x -
  v1.x) >> 3) - ((v0.x - v1.x) >> 3)((v2.y - v1.y) >> 3), skips to 0x10056A94; no branch reaches the ten rasterizer calls
  (0x10056810..0x10056A90) without passing it. Meshes are single-sided and the game draws the faces whose right-hand record
  normal faces the eye; a mirrored map without reversed winding would cull exactly the drawn faces. The four closed
  clockwise records (door_5units_right, door_7units_right, woodenbucket, ax; only woodenbucket is placed, 4 times) show
  their insides in the game too.
- Mesh texel fetch: the drawer maps the width to a shift (2..256 to 1..8, anything else 7, 0x10056F9C..0x10057034); every
  rasterizer masks BOTH coordinates with (1 << shift) - 1 and reads one u16, index u + (v << shift), no blend
  (0x1005116C..0x1005118C; 12 of 12 index computations share the one mask). So point sampling, u and v both wrap at the
  width. Retail: 222 of 226 skins square; startooth 32 x 64 (7 placements, 14 of 20 faces reach v > 32) and urn 32 x 64
  (44 placements, 10 of 35 faces) show rows v - 32 where a v & (h - 1) rule shows rows 32..63; glasscase (128 x 64) and
  charnelflame (64 x 32) never pass v = h. This corrects `shadowkey-6r51-texture-sampling-20261012.md` section 1
  ("v = (V >> 8) & (h - 1)"). ⚠ Read only: the earlier emulation used square skins.
- Sky texel fetch (0x10056288..0x100562B0): (V & 0xFF00) + ((U >> 8) & 0xFF), one u16, OR 0x7FFF0000, stored
  unconditionally: point sampling over the 256 x 256 window, no key, light or blend.
- The drawer draws frame +0x70 >> 8 (vertex block word 7 + frame x 3V, 0x1005703C..0x10057068); 307 Init blocks call
  PlayAnimation and 311 SetIdleAnimation; slots 22/23's lowest vertex runs -28..+84 over their frames (frame 0: -10).
  Every frame-0 figure above is a pose assumption.

## 5. The sky [Read, Measured]

The sky drawer builds E = 0x10073A70(+0xA8, +0xB2, +0xB6 - 0x4000) with the mesh flag gates, translates by (0, 270, 0)
(0x1005794C `mov #0x10C, add #2`; slot at 0x100579C4) with no camera position (0x100579C0..0x100579CC), and scales every
vertex (v x s16 +0x5E) >> 8 with no shortcut (0x10057AA8..); the sky entity's +0x5E is 0x200 and its angles 0 (InitLevel
0x10026858..0x10026880). In BMT's frame, eye-relative, on the mirrored record: rows [0 -2 0] [0 0 2] [-2 0 0], translation
(0, 0, 270), determinant +8: mirrored, turned -90 degrees about +Z, doubled and lifted. Measured (eye-centred): azra's dome
rings sit at -89.0 / -17.1 / +4.6 / +29.6 / +58.0 / +89.3 degrees under the game's map and -89.4 / -40.0 / -26.3 / -10.4 /
+12.2 / +87.1 under the former one, so the outdoor horizon band sits about 26 to 40 degrees higher. crypt1's interior cap
rings sit at -40.9 / -15.6 / +9.2 / +31.1 / +52.4. That the sky's own span loop (0x10055F38) culls is UNVERIFIED.

## 6. What BMT does (2026-10-27 package)

- **The mirror lives in the reader** (`ShadowkeyRecordHandedness`): every Shadowkey mesh document (Standalone, Placement
  and Sky) and the Assets preview (`ShadowkeyNeutralSceneAdapter`) show a record with x negated and each face's corners
  in the order (0, 2, 1). The stored record is unchanged in native state and the cover oracle; the closed-surface signed
  volume keeps its stored sign.
- **The placement matrix** (`ShadowkeyModelUnits.PlacementMatrix`, `RotationMatrix`) is the closed form of 2.2 with each
  angle and the scale read as s16, cosines and sines in binary64 (exact on quarter turns), every entry rounded once to
  float32, the translation (x, y, (s16) z - 64). `PlacementMatrix(entity, rawScale)` takes another 8.8 scale for a caller
  that knows one (a script's SetScale). Stated approximation: the 8.8 table and the truncated products are not reproduced
  (the game's own result also depends on per-frame camera truncation, which a static document cannot hold).
- **The sky** (`ShadowkeyModelUnits.SkyMatrix`) is the placement rule at Angle2 a quarter turn, scale 0x200, lifted 270,
  presented eye-relative through Shared's sky presentation (the node's own transform kept, the camera position added).
- **Rows**: an id-1 row and a row whose id read signed is below 1 are not composed (`ShadowkeyZonePlacement.IsComposed`);
  they stay in `bmt.shadowkey.zone.placements` (with `cameraStart`, `composed` and `drawnHeight`) and their 2D dots stay.
  Nothing is settled.
- **Texels**: every mesh, sky and Assets sampler is Repeat with Nearest filters; a pack skin's image holds min(w, h) rows
  and V divides by 256 min(w, h); the unshown rows stay in `bmt.shadowkey.mesh.unshown-rows` (census element
  `skin:<k>:unshown-rows`, NativeOnly). Diagnostics: `bmt.shadowkey.mesh.rows-never-shown` (Information),
  `bmt.shadowkey.mesh.rows-past-skin` (a skin wider than tall with V > 256 h: the game reads past the skin; none retail),
  `bmt.shadowkey.mesh.width-mask-unmodeled` (a width the drawer masks with 128; none retail).
- **Diagnostics**: `bmt.shadowkey.zone.placement-composite`, `camera-start-rows`, `uncreated-rows`,
  `placed-rows-never-shown`, `reversed-winding` and `placed-reversed-winding` are Information; `reflected-placements` (a
  scale with bit 15 set, none retail) a Warning. `chirality-assumed` and `pitch-roll-unapplied` are retired.
- **2D map**: each placement marker carries the heading of the record's +Z (the declared mesh forward, Assumed) as marker
  data; Shared draws no footprint or directional icon for a placement yet. The inspection lists the pitch and roll as
  applied, the drawn origin height and, for kinds 2 and 7, the move clamp's settle height (deck cells not modeled).
- **World view**: distant texture filtering is off by default for Shadowkey, as for Daggerfall (Explore > Maps). The walk
  collides with the placed meshes, so the doors (now in their doorways) block it.
- **Unchanged**: the legacy `ShadowkeySceneBuilder` / `ShadowkeyZoneSceneBuilder` (no production caller) keep the
  unmirrored yaw-only map; the records view shows the raw angles.

## 7. Open

- A device or emulator capture of the hovering creatures, the sunk seats and props, and weaponrack.bin.
- Shared's sky presentation at run time (the doubled dome's near plane and bounds at Shadowkey's unit scale).
- What sets [sp+0xCC], the gate that lets an id-1 row place the camera.
- The factory's kind-to-constructor switch, SetMob's name mapping, gravity's constant, the odd-frame caller, and whether a
  creature's AI moves it on the first ticks after load (which would run the clamp for the 64 rows not at the settle height).
- The interior sky caps' share of the directions under the read sky placement.
- An emulation of one mesh rasterizer on a non-square skin (the v mask is Read only).
- 35 of the 6,643 drawn faces of the counter-clockwise closed records face away from the eye; not examined.
- The deck floor rule 0x1001BEAC and the ceiling 0x1001BCAC are Read only.
