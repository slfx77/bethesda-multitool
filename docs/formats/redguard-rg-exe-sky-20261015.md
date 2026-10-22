# Redguard sky, read and emulated from RG.EXE (2026-10-15, adaptive rule 2026-10-19)

**Sources.** RG.EXE (4,241,144 bytes, sha256 `43450fb0...255097`), the DOS/4GW LE executable, read with independent loaders that map its four objects and apply all 51,570 fixups, listed with capstone and emulated with unicorn. Two rounds, each an investigator and a binding verifier that shared no code with it:

- the sky itself: `TestOutput/rg-exe-sky-re-20261015/REPORT.md` ([RE]) and `TestOutput/rg-exe-sky-re-20261015-verify/VERDICT.txt` ([V], binding: corrections C1 to C6, additions A1 to A6);
- larger screens and the adaptive rule: `TestOutput/redguard-sky-adaptive-re-20261016/REPORT.txt` ([R]) and `TestOutput/redguard-sky-adaptive-re-20261016-verify/VERDICT.txt` ([V2], binding: corrections C1 to C4, additions AD1 to AD7, and "What BMT should implement").

Design: `TestOutput/redguard-sky-design-20261016/DESIGN.txt` (judged) and `CANDIDATE-A-cpu-image.txt`. TestOutput is not durable (it was wiped once, 2026-10-15), so this file and the test sources carry what the code depends on. RG.EXE's frame is +X right, +Y down, +Z forward; A is the pitch word [0x3B67B8], B the yaw word [0x3B67BC], 2,048 units a turn.

**Labels.** read-from-code (an address), emulated, measured, derived, inferred, assumed.

## 1. Inputs (settled)

- **SYSTEM.INI** [read-from-code]. Every key below goes through RG.EXE's integer reader 0x5D9FB (BMT: `RedguardSystemIni.ReadInteger`, equal to RG.EXE's code under emulation on 50 files), so the shipped `[3dfx] resolution=7` never wins and an absent key reads 0.
  - `[screen] resolution` (0x668CF): below 0 or above 4 reads 0; SetScreenRes 0xB0C96 then opens 0 = 320 x 200 (mode 0), 1 = 640 x 480 (0xC), 2 = 320 x 400 (0x1001), 3 = 640 x 480 (mapped to 1 at 0xB0CB4..0xB0CBA) and 4 = mode 0xD [emulated, [V2] A2]. Shipped: 2. MENU.INI `hi_res_menu=1` switches only the title menu and world loading to 640 x 480; MainLoop restores the INI's mode for play.
  - Mode 0xD opens nothing: 0xAC800 has no size for it, looks up a stale (0, 3,884,288) in its own mode table, finds nothing, and leaves BIOS text mode 3, while 0xACB50 keeps the previous mode's size ([V2] A3, AD1). BMT declines resolution 4 with "RG.EXE mode 0xD has no size; it leaves text mode and shows no picture in play". **The INI cannot open a larger screen**: 360 x 480 and 800 x 600 are labels of a perspective table that no code opens ([V2] A5, A7).
  - `[xngine] screen_scale` raised to 128 when below (0x669C1..0x669CD); above 256 RG.EXE's band writes outside its frame buffer ([V2] B9: from 257 at 640 x 480, 258 in the 320 modes), so BMT declines it. `sky_disable` closes the sky only when it is 1 (0xA2144); `sky_move` drifts it only when it is 1 (0xA2593, [V] C1); `sky_xrotate` and `sky_yrotate` are the defaults, a zero turned into 3 and 63 (0x66A4F..0x66A75).
- **WORLD.INI** [read-from-code]. Records at 0x3DCA2C + 0x157 x world ([V] C3): `world_sky` (+0x18, absent: no sky); `world_sky_xrotate` and `world_sky_yrotate` (+0x1C, +0x20; a zero takes the default, 0xAE626..0xAE666); `world_background` stored as a BYTE (+0x24, 0xAE69B; absent 0); `world_haze` (absent 0, 0xAE56A..0xAE571), the file `3dart\HAZE.%03d` (formatted at 0xADEA4, read whole with the row pointer at the table + 0x3F00); `world_palette`, loaded as the COL's 768 bytes shifted right 2 (0x18C64). The readers of these values (0x5D82C with 0x5DD54, and 0x5D884) were not read: BMT declines a value that is not a plain decimal integer, and takes an absent rotate as 0 [assumed].
- **Retail** [measured]: worlds 0, 1, 6, 14, 27, 28 and 30 open a sky (sunset/sky61/necrosky/sky61/nightsky/sunset/sunset, HAZE 28/1/6/1/10/28/28, backgrounds 2, 2, 171, 2, 189, 2, 2, rotates 3 and 40 from SYSTEM.INI but world 6's own 3 and 20); the other 22 have no sky, background 0, and palette entry 0 = (0, 0, 0). OpenSkySystem opens frame 0 of the GXA, one raw 512 x 512 frame in all four retail skies.

## 2. The load remap (settled)

- [read-from-code, emulated] When the image's stored 6-bit BPAL differs from the world palette in any of 768 bytes (memcmp 0xBAA50 at 0xA71B9..0xA71D1), 0xB5C90 builds a table over the world palette with 0x4C09FA and remaps every pixel. Retail: only necrosky.gxa (756 of 768 bytes differ); its 12 used entries map 82..87 to 173..168 and 242..247 to 13..8.
- The metric ([V] A4): target channels masked to 6 bits; entries 1 to 255 scanned; an exact match returns at once (the earliest wins); an entry whose byte sum is 0xBD (63, 63, 63) is skipped; candidates within the window (every channel difference t - c at most 8, a negative one counted as its ones' complement, so -9 to +8) are ranked by |luma(c) - luma(t)|, ties to the LATER entry; when the best exceeds 0x18 or none qualified, the fallback 0x4C080E ranks every non-white entry by the sum of the ones'-complement differences, ties to the later entry. Matched RG.EXE on 400 random and 400 near-duplicate palettes and all 256 necrosky entries; plain nearest-RGB matched 314 to 366 of 400, and misses necrosky's entry 255 (191 against RG.EXE's 207).
- The luma tables at 0x370679 + 0x100 t + 4 i [measured 2026-10-19 from RG.EXE's image, object 3, no fixup inside them]: all 192 entries are 19661 i, 38666 i and 7209 i (0.30, 0.59, 0.11 in 16.16). Within 9 of a target per channel only six offsets reach a luma difference of 0x18 or less (c - t = (1, -2, 8), (7, -3, -3), (8, -5, 5) and their negatives), all inside the window, so the window's -9/+9 edge cannot change an answer. Outside the window many more do (266 of the 272 offsets within 63 per channel that reach it, for example (5, 1, -19) at a difference of 0), so the window test itself decides answers and must stay [derived: every offset enumerated].

## 3. The pass (settled)

- [read-from-code] MainLoop: when no sky is open it clears the whole buffer to the background (section 6); Transfer draws border art only (and only when screen_scale is not 256); the sky dispatcher 0xA2237 runs when a sky is open; then the map lists and the scene, which never clears over the sky (all nine ProcessScene callers pass flag 2).
- 0xA2237 increments `sky_frame` (its only writer, starting at 0 and never reset, [V] A2) and calls band 0xA2571 for a 512-wide image or 0xA2293 for a 256-wide one; the height is never tested and rows are masked as if square.
- The band draws R = H / 2 rows (the top half of the 3D view) and 0x34399B fills the next R rows with the background byte; nothing outside the view is touched. Span 0x344537: u += du before the fetch, texel = row[(u >> 8) & m], pixel = HAZE row s [texel]; index 0 is not transparent. Per row: V += dv; dv += ddv; du += ddu; after the span the HAZE accumulator drops by 0x4000 / R, floored at 0.

## 4. One native frame (settled)

All 32-bit; "/" truncates toward zero, ">>" is arithmetic ([V2] item 3, equal to [RE] Q3 with [V] C1 and C2):

    W = 2 ((Ws/2 x scale) >> 8); H = 2 ((Hs/2 x scale) >> 8); R = H / 2
    p = (-A) & 2047; t = (Ws == 640) ? ((p << 9) >> 10) & m : (((-p) << 9) >> 10) & m
    c = (sky_move == 1) ? ((Ws == 640) ? n & m : ((int)n >> 1) & m) : 0; V0 = (t + c) << 8
    dv0 = 524288 / (8 scale); ddv = (yr << 12) / (16 scale); ddu = (xr << 9) / (2 scale)
    du0 = 256 + ((Hs - H) / 2) ddu; Uc = (B & 2047) << 8
    if Ws == 640: du0, dv0, ddv, Uc, ddu >>= 1; else if Hs == 400: dv0, ddv >>= 1
    step = 16384 / R; m = 511 (255 for a 256-wide sky, which also masks rows)

288 of 288 emulated retail frames exact, every byte of the screen ([V] 23); 256-wide 60 of 60. Shipped values at scale 256, rotates 3 and 40 (20 for world 6) [emulated]:

| Mode | W x R | du0 | ddu | dv0 | ddv | step | Uc per yaw unit | per pitch unit | drift per frame |
|---|---|---|---|---|---|---|---|---|---|
| 320 x 400 | 320 x 200 | 256 | 3 | 128 | 20 (10) | 81 | 1 texel | +1/2 row | 1/2 row |
| 640 x 480 | 640 x 240 | 128 | 1 | 128 | 20 (10) | 68 | 1/2 texel | -1/2 row | 1 row |
| 320 x 200 | 320 x 100 | 256 | 3 | 256 | 40 (20) | 163 | 1 texel | +1/2 row | 1/2 row |

HAZE row 0 equals the background on all 256 entries of HAZE.001, .006 and .010 and is the dominant entry (175 of 256) of HAZE.028 ([V] C6).

## 5. The adaptive rule (settled 2026-10-19)

RG.EXE's own sky code runs at any screen size but does not adapt its look ([V2] B8: 13 sizes up to 3840 x 2160, every write audited). The rule BMT draws is the chosen mode's band as a function of screen position, sampled at each image pixel's center. With fx = Nx/Dx and fy = Ny/Dy reduced, per image row k ([V2] item 5; floor divisions):

    band iff (2k+1) Dy < 2 Ny R, else the whole row is the background index
    Yn = (2k+1) Dy + Ny; Yd = 2 Ny
    V = V0 + floor((2 Yd Yn dv0 + ddv Yn (Yn - Yd)) / (2 Yd^2)); row = (V >> 8) & m
    acc = floor((2 Ny 16128 - ((2k+1) Dy - Ny) step) / (2 Ny)); s = acc < 0 ? 0 : min(63, acc >> 8)
    dn = du0 Yd + Yn ddu; D = 2 Nx Yd
    (q, r) = floor-divmod(((1 - Vw) Dx + Nx) dn, D); (iq, ir) = floor-divmod(2 Dx dn, D)
    each column: pixel = HAZE[s][T[row][((Uc + q) >> 8) & m]]; r += ir; q += iq; if r >= D: r -= D, q += 1

- **Presentation** (owner ruling 2026-10-16: adaptive at the viewport's resolution): fy = Vh / H, fx = fy x 4 Hs / (3 Ws) (the mode's 4:3 pixel shape), so a wider viewport widens the band past the game's frame. 320 x 400 at 1920 x 1080: fx 9/2, fy 27/10, the 4:3 frame the central 1,440 columns. The image is the viewport's size up to 4,096 a side (Shared's limit); a larger viewport gets a capped image (longer side 4,096, proportion kept, rounded down: BMT's choice) at its own fx and fy, which Shared stretches.
- **Domain** ([V2] item 6, C2): images up to 16,384 a side, rotates of magnitude 127 or less, scale 128 to 256: every intermediate stays below 2^57 (41 bits at 1001 x 777, 51 over a 16,384-a-side grid). BMT declines a band outside it (a rotate is tested as a range, so int.MinValue, which a WORLD.INI value or SYSTEM.INI's 32-bit atoi wrap can produce, is declined rather than overflowing a magnitude); its row setup runs checked. A world without a sky is never declined for its rotates: the clear reads none (section 6). Negative rotates are inside the domain: ddv and ddu divide with `idiv` (0xA26AE, 0xA26CE: truncating toward zero) and halve with `sar` (0xA2708..0xA2714, 0xA2760..0xA2763: toward minus infinity) [read-from-code; neither verifier emulated a negative rotate, so the tests pin them against the transcription].
- **Proofs** [emulated, [V2] C10]: at magnification 1 the rule is RG.EXE's frame (141 of 141, three modes, 29 scales, raw 32-bit words, n past 2^31, sky_move 0/1/2); at odd magnifications (3x3, 5x5, 3x5, 5x3) the native frame is the rule sampled at the block centers (192 of 192), and every near miss fails every comparison: every increment divided once, ddu divided by fx only, ddv divided by fy not fy^2, the HAZE step recomputed at the viewport, no half-pixel terms, RG.EXE's own band at the viewport size, edge sampling. The integer form equals the exact rational one (12 of 12, including 1001 x 777). Widening: the rule on a 426 x 400 image (320 x 400 constants, pixel grid) is RG.EXE's band at a 426 x 400 screen (21 of 21), whose central 320 columns are the native frame; at 854 x 480 RG.EXE takes the generic branch and differs (0 of 21).
- **What it keeps** [derived]: yaw, pitch and drift move the sky by the same amount per angle unit and per frame in screen fractions as the native mode; the HAZE ramp runs from row 63 at the first band row to row 0 at the last at scale 256 for every viewport height at or above the view's H (a 321 x 241 downscale starts on 62 in 320 x 400 and 640 x 480). Over every scale 128 to 256, all three modes and every height from H to 4,096, the first band row reads 63 throughout and the last reads 0 except in 320 x 200 at scales 128 to 130 (H 100, step 327) with a viewport 101 or 103 rows tall, which ends on row 1.
- The box-filter scores of [R] 4.7 are not a control for the phase ([V2] C3); the phase is settled by the two proofs above.

## 6. No sky: the clear (settled)

[emulated, [V] 35 and C5] MainLoop clears the whole buffer through 0x3433F9: background 0 writes every byte; a non-zero background reaches bytes 0 to 5, 8, 9, 12 and 13 of every 16-byte block and zeroes the other six (for 0xAB the bytes read `abababababab0000abab0000abab0000`). Every shipped screen is a multiple of 16 wide, so the stripes are columns. Retail: every world without a sky has background 0, black. At an adaptive size BMT samples each image column's screen column, floor((x + 1/2 - Vw/2) / fx + W/2) + (Ws - W) / 2 (a stated choice, [V2] open question 4; no retail world reaches it), as one image row keyed by the height it was sampled at, since fx follows that height. The clear reads no rotate, camera word or counter, so BMT builds it from the mode and the scale alone and draws it whatever the rotates are.

## 7. Camera (settled)

[emulated, [V] "A > 0 LOOKS DOWN"] The band reads only A and B (no position, roll, lean or shake). RG.EXE's forward is (sin B cos A, sin A, cos B cos A): A > 0 looks down, a growing B turns right. BMT's document frame is native under Q = diag(1, -1, -1), so a document forward f is d = (f.x, -f.y, -f.z), A = asin(d.y), B = atan2(d.x, d.z) in 2,048 units a turn, rounded half away from zero and masked to 11 bits (BMT's rule). The start pose (facing the map's top) is A = 0, B = 0. Camera glide ([V] A1: the sky can lag the scene by one frame while the camera moves) is not modeled.

## 8. Frame counter

n is `sky_frame` after its increment (the golden frames are n = 1). RG.EXE's play frame rate was not traced (its speed divisor is clamped to 6 to 300 frames a second, docs/formats/redguard-rg-exe-scape-shading-20261010.md section 6), so a live view advances n at 12 frames a second, **Assumed** (SYSTEM.INI's unread `normal_frame_rate=12`); a capture names its frame.

## 9. What BMT draws

- `Core/Formats/Redguard`: `RedguardScreenMode` (the SetScreenRes map), `RedguardSkySettings` (section 1), `RedguardNearestColor` (section 2), `RedguardSkyTables` (frame 0, the load remap, HAZE through `RedguardShadeTable`, colors), `RedguardSkyConstants` (section 4), `RedguardSkyPresentation` (fx, fy), `RedguardSkyBand` (section 5: one loop, an index sink and a color sink; `RedguardSkyClear`, section 6), `RedguardSkyClock`.
- `Core/Worlds/Redguard`: `RedguardSkyCamera` (section 7), `RedguardSkyRenderer` (the image at a viewport, the content key, the proof frame `NativeFrame`), `RedguardWorldSky` (loading through `RedguardWorldInstall.FindRegistryFile`, cached per source; the Inspection "Sky" line), and `RedguardSkyBackground`, Shared's `IScreenBackgroundSource` (canonical `64ec2106`, pinned in cycle 25), on every Redguard scene document's `ScreenBackground` (a map no world registers, or declined inputs, keep the view's clear color).
- `App/ClassicWorldNativeCapture` (the `render classic-world` capture) builds its appearance with the document's `ScreenBackground`, as `NativeWorldScenePresenter` does, and draws it at the source's first frame (Shared's capture takes `BackgroundFrame ?? FirstFrame`; a capture is a pure function of its request), so a headless capture of a world with a sky is the frame the first sky world a presenter shows opens on (every retail sky drifts, sky_move=1, and the presenter's counter is never reset, as RG.EXE's sky_frame is not: a later world in the same Maps pane presents at the running count). One exception: a pane that showed a Brotherhood of Steel level before any Redguard world opens its first sky at frame 0, one drift step before the capture's frame, because the presenter seeds its counter from the first scene that declares a background and that level's clear (`BosLevelClearBackground`, no clock) declares first frame 0 (docs/formats/bos-level-worlds.md 17.4). Added 2026-10-20: until then the capture ignored the screen background and cycle 25's capture gate matched a sky-less Redguard START baseline exactly. The receipt's `appearance.screenBackground` names the source, its frame, first frame and frames per second, and for a Redguard sky whether it is a band and animated with the renderer's summary (context for the comparer, never a refusal; a capture without a screen background writes no member).
- Tests: `RedguardSkyBandTests` ([V2] item 9 (a) to (e) on synthetic xorshift32 states and the data-free vectors of out/t_vectors.json; 9 (a) against RG.EXE digests in all three modes), `RedguardNearestColorTests`, `RedguardSkySettingsTests`, `RedguardSkyCameraTests`, `RedguardSkyRendererTests`, `RedguardWorldSkyTests`, `RedguardSkyBackgroundTests` (wiring group); Bucket-B `RedguardSkyRetailTests` (section 10).

## 10. Golden frames (RG.EXE emulated, pinned as digests)

SHA-256 of the RGB bytes (row major, three a pixel, through the world COL's stored bytes) of RG.EXE's emulated 3D view at scale 256, sky_move 1, n 1. A 0, B 0 by the verifier (`TestOutput/rg-exe-sky-re-20261015-verify/out/frames`) and the investigator (`TestOutput/rg-exe-sky-re-20261015/frames`, which agree on all eight); A 100, B 512 by the investigator (its 320 x 400 PNGs double every column; the digests take the even columns).

| World | Mode | A 0, B 0 | A 100, B 512 |
|---|---|---|---|
| 1 | 320 x 400 | `44ff8a653341f52e3ed5124efd241476742537f98211ffcac9ddda44be014e48` | `c4789076fa803610ef115154ba683bed1b476c70ab9f5ec3305f412e733685fb` |
| 1 | 640 x 480 | `399e9a69781d0df125fe69d48099a7da3d7b8e219a38d92db1ee34ce469d1ebe` | `b96a8f8fcb48c6abe08742290df98974a047aa3c9bff7af58c18d0c1d165420e` |
| 6 | 320 x 400 | `a919c9bf271848f6855cab7390912e970df8559f5538cd0ed4bb335ad555bcd2` | `cc0349de93e30ceca7557105d107b6b39d399017638f6fd8bd805ebb3264409c` |
| 6 | 640 x 480 | `8fb06a2b8c3ff233a7a638e2740f99f9b6e97263d153906b78cefd1efcb50c77` | `3a493bbdeb86dcfe264784e2d20cd4cc1f6e5cacb884cde01fcedc6dfd62c7f7` |
| 27 | 320 x 400 | `22748c9c6a2f6a3945dd105d2b4ef5169ec35c0aa82ec08b6de9f0edaa5f7c75` | `fe08278e474d7a18d5e76f4f9dbdf810b4ff30fee967735e16adac4415451f68` |
| 27 | 640 x 480 | `35f08a32490ed37989f9f81df176a1df8cd0e4cd155dc916a9bde851e93caa9a` | `c977cb6f9ce546466302788b4a92649e4fd906117b4309f935b933b7445fbea2` |
| 28 | 320 x 400 | `d60a5c097a4cc246b5a26867c8ac6cb649055275bf0f9d1059ecb4f8500ca51a` | `8dc8c2578d26bcd9af4cc7fceb31739dab2debf84177b5bdf0a4fb2d7132fcfb` |
| 28 | 640 x 480 | `220816001da89fd97cdf204a08054cd17878ec9ca7b24790d8ee6a0639f781fc` | `3f8cf1149a3639f4a16fa829b551d870afdec7de3ca1f73d5f57f2f5c3b839d1` |

A Python transcription of sections 2, 4 and 5 by the 2026-10-19 BMT package reproduces all 16 and the 256-entry necrosky table (`TestOutput/redguard-adaptive-sky-20261019/bmt/evidence/`); the C# is pinned to them by `RedguardSkyRetailTests`. The same 16 states re-emulated through the 2026-10-19 verifier's runner reproduce all 16; their index-frame SHA-256s are pinned beside them, and `Resources/Redguard/rg-sky-golden-v1.tsv` pins 360 more (the 2026-10-15 verifier's 288 retail, 12 sky_move 2 and 60 256-wide states, 320 x 200 included; `TestOutput/redguard-sky-digests-20261019`, every frame independently recomputed from the closed form, 436 of 436).

## 11. Open

- RG.EXE's play frame rate (the drift in seconds; 12 is assumed); camera glide ([V] A1); SYSTEM.INI `Palette_red/green/blue` (shipped 0, unread: they may tint the DAC and so every color); the readers of WORLD.INI's values (0x5D884, 0x5DD54); REDGUARD.EXE's use of the resolution keys ([V2] AD7, not traced).
- Not the sky, but needed to match it: the scene haze toward the fog color beyond view z 3,032 (docs/formats/redguard-rg-exe-scape-shading-20261010.md section 2), so distant terrain meets the band's foot as in RG.EXE.
