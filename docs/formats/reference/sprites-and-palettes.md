# Sprite commands and palette resolution

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
A line starting with `#` was a comment in the command list there; each heading says where its
block sat. New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## Notes that followed `sprite info` in the command list

```text
#   -g/--game auto|arena|daggerfall|battlespire: Arena and Daggerfall SHARE .IMG/.CIF/.RCI with different
#     codecs. auto sniffs the palette beside the source (ART_PAL.COL = Daggerfall, else Arena).
#   Palette resolution: embedded > --palette <file> > the format's own routing (DF IMG names
#     FMAP_PAL/NIGHTSKY/DANKBMAP/MAP.PAL for special screens) > PAL.COL > ART_PAL.COL beside the source.

#   Today: Arena IMG/MNU/SET/CIF/DFA/CFA; Daggerfall TEXTURE.nnn, IMG (headered + 72 headerless
#     by SIZE table), CIF (plain + weapon animations), RCI. Multi-record output is labelled rNN[_fMM].

#   Raw 768-byte .PAL files are range-sniffed: all components <= 63 = 6-bit VGA (promote), else 8-bit.

#   PLAYBACK in Explore > Assets (since `fd09d435e`): a Play toggle beside the frame box loops the sequence the current
#     frame belongs to. Each game's decoder emits its sequences (SpriteRenderPipeline; DecodedFrames.Animation, a
#     SpriteAnimation): FRM one per distinct direction run; Tactics .spr one per (animation, direction), frames in
#     stored order; Daggerfall TEXTURE.nnn (and Redguard's 3dart sets, which take the same reader), CIF and RCI one per
#     record; Battlespire BSI and Redguard TEXBSI one per image; Arena CFA, DFA and the chasm RCIs (WATERANI.RCI,
#     LAVAANI.RCI), and Daggerfall's four .CFA, one whole run. A sequence of one frame does not play; IMG, SET, MNU,
#     Arena CIF, GXA, SKYnn.DAT, ZTX, Shadowkey's pack, CUS, TIL, ZAR, BoS clumps and standard images have none (no
#     toggle), nor has an Oblivion mobile .cml atlas (`70200ea3c`; its loop flag is never played: travels-mobile.md).
#     THE RATE BELONGS TO THE SEQUENCE (SpriteSequence.Rate, SpriteAnimation.RateOf), and the status line says
#     where it comes from: an FRM waits the game's 1000 / fps whole milliseconds, a stored 0 being the game's 10
#     (fallout-classic.md); a Battlespire BSI image plays its stored frame period in milliseconds on the game's clock,
#     read (battlespire.md); a TEXTURE.nnn record plays its stored period on FALL.EXE's game timer, 980.0836 units a
#     second (daggerfall.md); the riding view's MRED CFAs play two BIOS ticks a picture, and the weapon CIFs play ours,
#     saying the swing steps them; Redguard TEXBSI plays ours (RG.EXE divides a timer, measured at about 800 units a
#     second and not read, by a TEXTURE record's period, docs/formats/redguard-rg-exe-flats-and-scape-20261006.md:37 and
#     :101; which TEXBSI field holds one is not established); Tactics .spr plays ours, its own sequences and Anim Rates
#     not applied (fallout-tactics.md); Arena's sprites and Daggerfall's other CIF, RCI and CFA play ours, the game's
#     rate not read (since `9126463ba`). A rate is one frame's length in ticks (SpriteFrameRate.FrameTicks),
#     floored to the tick. The frame shown is the one whose time span holds the time since Play (SpritePlaybackClock): a
#     late tick
#     skips frames and never slows the rate, and the timer ticks no faster than every 16 ms. Frames of a playable
#     sequence are placed on one canvas (SpriteSequenceCanvas), at their stored offsets on the union of their
#     rectangles, or, for FRM, bottom-centered with their stored offsets not applied (ours); stepping by hand shows the
#     placed frame too, so a stepped FRM or Tactics frame now shows on its sequence's canvas, and its status line names
#     the canvas and the placement. A sequence over 16,777,216 canvas pixels or 64 MiB of placed frames is refused with
#     its reason, and stepping then shows the stored frame. Playback loops. An FRM whose frames the game picks one at a
#     time (talking-head mouth shapes, the world map dial: per the format's community documentation, not read from the
#     game) plays its stored order like any other run; the tool does not know which files those are. `sprite info`
#     prints the same facts after the frame table (a summary line and one line per distinct rate) through `sprite
#     render`'s decode, so a sprite whose palette does not resolve prints no playback lines. Default suite:
#     SpriteAnimationTests, SpriteStoredPeriodTests, SpriteSequenceCanvasTests, SpritePlaybackClockTests,
#     SpritePlaybackTextTests, SpritePlaybackPreviewTests, SpriteInfoPlaybackTests; opt-in SpriteAnimationRetailTests 6
#     of 6 (two Fallout 2 critters, TEXTURE.176, an Arena CFA and DFA, Battlespire's FIRE10.BSI). The commit was built
#     and tested by the Bethesda session in its own build clone (at `95be4c767` with the Shared pin `b9bdb6c4` and the
#     InstallShield reader and sprite playback applied together; build.ps1 -Full -AnalyzerProfile Development, both
#     targets, 0 errors, 0 warnings on changed lines; the default suite 42,377 tests, 32,643 passed, 0 failed, 9,734
#     skipped), not by the integrator; the Full analyzer profile was not run. Nobody has looked at playback in the app
#     window (the Play toggle, the timer, the frame box's focus rule and what the pane shows run under no test), no
#     `sprite info` run of the committed build is recorded, and no time or memory was measured in the app (the largest
#     sequence per format in PACKAGE.md is the reviewer's figure, read from the files).
```
