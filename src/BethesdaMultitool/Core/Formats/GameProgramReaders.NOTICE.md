# Readers written from the games' own programs

Scope, at BethesdaMultitool `7f61fb08`: five folders under `Core/Formats`, 312 files, 71,419 lines.

| Folder | Files | Lines | Program read |
| --- | --- | --- | --- |
| `Smacker/` | 9 | 2,223 | RAD's Smacker decoder as linked into Redguard's `RG.EXE` and Battlespire's `GAME.EXE` |
| `Interplay/InterplayMve*.cs` | 4 | 1,734 | Fallout's movie player in `FALLOUTW.EXE` (Steam, 1,243,136 bytes) |
| `Tactics/` | 15 | 5,084 | Fallout Tactics' `BOS.exe`, including its built-in sprite and tile editors |
| `Travels/` | 221 | 43,579 | the J2ME games' Java classes, Shadowkey's `6R51.APP`, the Oblivion PSP prototypes' `EBOOT.BIN` |
| `BrotherhoodOfSteel/` | 63 | 18,799 | `SLUS_205.39` (PS2) and `default.xbe` (Xbox) |

`Interplay/InterplayAcmFile.cs` follows libacm and is listed in `THIRD_PARTY_LICENSES`; it is not covered here.

The method, as the files state it: each reader was written from the team's own reading of the game's program
(Ghidra decompilation, capstone disassembly, `javap` listings, emulation of the game's code) and of the retail
data, usually written up first as a specification, and no other implementation was ported:

- Smacker: "ORIGINAL CLEAN-ROOM IMPLEMENTATION. Written from our own reverse engineering of RAD Game Tools'
  Smacker decoder as statically linked into two shipped games", through Ghidra decompilations, capstone
  disassembly and a specification at "scratchpad .../gap2/smacker/SPEC.md"; "ffmpeg was used only as a sealed
  black box", its output compared with the decoder's.
- MVE: the same statement for `FALLOUTW.EXE` and "scratchpad .../gap2/fallout-mve/SPEC.md". The block
  decoder is hand-written assembly and was read through capstone. The tables of `InterplayMveTables.cs` are
  values copied from the executable: "Each table carries the virtual address it was transcribed from."
- Tactics: "Original RE 2026-09-06/07; every Tactics reference is GPL, so nothing is ported." Image, sprite
  and tile layouts are read off `BOS.exe`'s readers, writers and editor importers, cited by `FUN_` address;
  the save layout was measured on a save the user wrote.
- Travels: the J2ME readers were "Read from the games' classes with `javap` as a behavior oracle (clean room:
  nothing is transliterated)"; `JavaClass/` was "Written from the published class-file format". Shadowkey's
  rules were read and emulated from `6R51.APP`, each by an investigator and a separate binding verifier. Of the
  94 PSP files, 7 cite rules read from the prototypes' `EBOOT.BIN`, and most state layouts measured on the
  game files.
- Brotherhood of Steel: decoded from the retail discs and the team's decompilation of `SLUS_205.39` and
  `default.xbe` (25 files cite their addresses). The level readers follow `docs/formats/bos-level-worlds.md`
  (SHA-256 `65f14fd208437a74236e0686e83c01e4e1f6b1eac414b50071c91b888a904a85`), a prose specification whose
  line 7 says bgda-explorer was read only by a separate dirty-room team and that every settled fact was
  re-derived from the game's data and executables by verifiers who never opened it.

Evidence on this disk, outside git (`tools/*` is ignored by `.gitignore`, line 68), in
`tools/GhidraProject/ClassicRE/`: `RG.EXE.decompiled.txt` (5,447,769 bytes, SHA-256
`bd98867cd0f0134b9bdace6e44c9d020e1a9eae5e69751675468502c94d1b8e5`), `GAME.EXE.decompiled.txt` (3,312,345,
`9f0b95c110616e0f79e3c5d470205720bac7488f773ac8dd58d44248435f3045`), `FALLOUTW.EXE.decompiled.txt` (3,433,514,
`2de4efd7c4f940c01d0726d58bb068e7da5dbdbdd2716c5406aef1dde22cdb41`), `BOS.exe.decompiled.txt` (20,754,176,
`86e2c6cbaa50950cd5d0fbefb7da1bde39ab0bf8952b8e19bc30a5dc71aa4306`), `SLUS_205.39.decompiled.txt`
(4,021,401, `7f798e28cd9637b3fda21f438f662f59930b10dfa33c4f9791cf942450f3b35c`) and
`default.xbe.decompiled.txt` (3,970,121, `c5b6308e78a6f7c2a64b188fa544a68915f09d840a6378e6eb47028ab88ce785`).
The two `SPEC.md` files named above lie in session scratchpads and are not in the repository; the Shadowkey and
PSP investigations are written up in tracked documents such as
`docs/formats/shadowkey-6r51-zone-textures-20261026.md`, while their raw outputs under `TestOutput/` and the
`javap` listings are not tracked.

Not distributed: the games' programs, their decompiler output and disassembly, and the `javap` listings.
Ownership of RAD's Smacker decoder, Interplay's player or any game's code is not claimed.

Not established: no reading that sets these readers beside the decompiler output is recorded; "clean room",
"nothing is ported" and "nothing is transliterated" are the files' own statements. This notice adds no license
term and changes none.

Added after that scope: `Oodle/` (6 files, December 16, 2026) unpacks Oodle Kraken data. It was written from the
team's own reading of `OblivionRemastered-Win64-Shipping.exe`: Ghidra decompilation of its `oo2` functions, found
through the program's symbol file. No other decoder was opened. The streams in its tests were made by the team's own
writer from invented text. The program, its symbols and the decompiler output are not distributed. Ownership of Oodle
is not claimed.
