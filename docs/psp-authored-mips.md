# PSP authored mip preservation

`RwPspTexture` retains every level admitted by the existing encoded-length check.
Each level is unswizzled at its own row pitch when the raster is swizzled (every retail raster is; see
Swizzled storage below) and decoded from its padded rows into owned RGBA bytes;
`ToDecodedTexture` carries the same ordered levels without generating replacements.
The existing `Rgba`, `Width` and `Height` accessors continue to describe level zero.
Four-bit rows now round a final half-byte upward before aligning the pitch: a
33-pixel row needs 17 bytes and occupies 32 bytes, rather than overlapping its next row.

The six-format synthetic fixture gives every authored level a different color,
uses non-power-of-two dimensions and sentinel padding, and verifies all decoded
pixels. Separate checks cover the final four-bit nibble and a truncated last mip.
The eight synthetic cases and one bounded retail case pass on Windows and Ubuntu
WSL alongside all 19 existing decoder checks. The coordinated locked build passes
with ordinary analyzers. The [validation receipt](validation/travels-fidelity-20260920.md)
records exact binaries and the separate Linux runtime boundary. No native viewer,
normalized adapter or export dispatch
acceptance follows from this decoder change.

The retail fixture is `ob_Rock2` in the original January 11, 2007 PSP `GR.ARC`:
entry 87 (`Hub_1`), resource zero, native raster 21. Only the 1,989,324-byte entry
is read. Exact entry, dictionary and raster hashes bind its identity. The 11,484-byte
raster body has SHA256
`4D24000295AF419E4F10AB4DB42E2FD5B3BD5E690EC1947B4E29FC4A50E24C75`.
Independent raw palette lookup after the 16-byte by 8-row unswizzle establishes all eight RGBA hashes, from
128×128 through 1×1, pinned in `RwPspTextureMipRetailTests`. Levels 0 and 1 (row pitch 64 and 32) were
re-pinned on October 13, 2026 (`CA695994...`, `F46A8666...`): the September values were the linear,
scrambled reading. Levels 2 to 7 have a 16-byte pitch, where swizzled storage is row order, and did not
change. Both source nonmutation and
decoded ownership after overwriting the caller's input buffer are checked.

## Swizzled storage (October 13, 2026)

Bit 0 of the u32 at +0x60 marks a raster whose every level is stored in PSP GE swizzle order: blocks 16
bytes wide and 8 rows tall, left to right across the level's row pitch P, then the next band of 8 rows. The
byte at row y, byte column x is at `((y >> 3) * (P >> 4) + (x >> 4)) * 128 + (y & 7) * 16 + (x & 15)`.
`RwPspTexture` rearranges each level at its own pitch before the unchanged palette, 16-bit and 32-bit
decode; nibble order, palette byte order, the pitch rule, the length rule and the mip count are unchanged.
At P = 16 the layout is row order whatever the height (all 166 retail levels shorter than 8 rows have
P = 16). A swizzled level with P > 16 and a height that is not a multiple of 8 refuses the texture with a
reason naming the level; no retail raster has one. With the bit clear a level is read in row order (no
retail raster; pinned synthetically). The bit is set on all 19,801 retail rasters.

The texture loader of all six PSP executables copies +0x60 into the runtime texture's GE swizzle bit
(2007-1-31 EBOOT 0x00223268), and the engine's own swizzle routine (0x00231438), which runs only on textures
the loader did not mark, uses the same 16-byte columns and 8-row bands. The 2007-1-31 `LegalScreen` raster
reads as the copyright notice only unswizzled; `RwPspTextureSwizzleRetailTests` pins that image
(`F9DE6062...`) and checks that the same body with the bit cleared reproduces the striped linear reading
(`CCFE6B3B...`). Palette, alpha and pixel-count checks cannot see an arrangement fault, which is how the
linear decode passed from September 6 to October 13. Effect-stream (RWS) image dictionaries (chunk 0x0023,
images 0x0018) are linear and have no BMT reader yet. Evidence:
TestOutput/oblivion-psp-world-census-verify-20261013/REPORT.md section 1; landed `2380fdfe`.

The [source review](complexity/psp-authored-mips-20260920.json) covers the changed
callables and their decoding dependencies. Time and retained pixels grow with the
sum of authored level sizes. The existing dimension and twelve-level limits bound
owned RGBA at 89,478,480 bytes; this is an arithmetic bound, not a measured memory
benchmark. Mip count still comes from exact encoded length and the inherited
twelve-level search. No texture resolution, sampler policy, coordinate basis or
cross-entry precedence is inferred here; those remain in the
[PSP material prerequisites](oblivion-psp-material-admission.md).
