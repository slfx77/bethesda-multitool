# Daggerfall HMI music (HMI-MIDISONG061595), 2026-10-13

Read from FALL.EXE 1.07 by an investigator and independently verified the same day
(TestOutput/daggerfall-hmi-re-20261013 and -verify-20261013). The 1.0 CD build's player is instruction-identical (21
functions matched) and MIDI.BSA has the same md5 (29ae111b567ec82c55404c351f2a3ae0) in both builds. The HMI player is
linked into FALL.EXE; HMIMDRV.386 is only the output driver and never sees the song file. Implemented by `HmiFile`,
`HmiTrack`, `HmiEvent`, `HmiMidiConverter` and `StandardMidiWriter` (Core/Formats/Audio; package
`TestOutput/daggerfall-hmi-midi-20261013/`, landed `edb253a1`). The conversion became ENGINE-FAITHFUL the
next day (owner ruling 2026-10-13; `HmiPlayer`, package `TestOutput/daggerfall-hmi-engine-faithful-20261013/`,
landed `28d0e9a8`): it holds exactly the messages FALL.EXE's player hands the driver, emulated message for
message on all 131 songs (Playback below). On 2026-10-21 (slice S1, package
`TestOutput/music-s1-hmi-loop-20261021/`) the player gained the music start's driver reset and the loop choices, and
the .mid default became once through, as the game plays a looping song (Music start and loops, below).

## Song header (0x172 bytes)

| Offset | Field |
|---|---|
| 0 | "HMI-MIDISONG061595", NUL-terminated (strcmp at 0xA0237) |
| +0x26 | 128-byte controller to state-slot map, 0xFF untracked; entries 0x68..0x6B are the program, pitch-bend, poly-aftertouch and channel-pressure slots; 5..11 slots, numbered in controller order |
| +0xD2 | u16 declared PPQN, 480 |
| +0xD4 | u16 timer rate in Hz, 120 (one tick of every delta and duration) |
| +0xD6 | u32 tempo map offset: u8 n, a skipped u32 (0), BPM[0], then (length, BPM) pairs |
| +0xDA | u32 meter map offset: u8 m, then (u32 position, u32 beats per bar as 16.16) |
| +0xE2 | u16 note-off slots, 256 |
| +0xE4 | u16 track count (1..41) |
| +0xE8 | u32 track table offset, 0x172 |
| +0xF4 | u32 offset of a run-time table of one zero dword per track, right after the track table |

The header, the run-time table, the tempo map, the meter map and track 0 tile end to end (132/132 files). After the
last track's `FF 2F 00` comes a 16-byte NUL-padded source name ("*.mid" x129, "fmover_c.mid", "dungeon8.mid"); TEST.HMI
ends at the 00.

## Track header (0xA9 bytes) and what follows

| Offset | Field |
|---|---|
| 0 | "HMI-MIDITRACK" |
| +0x22 | 8 dwords: dword p >> 5 = 1 for each program p used; on a channel-9 track dword 4 + (note >> 5) = 1 per note (1,286/1,286; a one-bit-per-program reading fits 477) |
| +0x42 | initial running status (0 everywhere) |
| +0x47 / +0x49 | index / index + 1 |
| +0x4B | name block offset or 0 (TEST.HMI only: u8 count 1, u8 length, ASCII such as "[FGU]SYN BASS 1") |
| +0x57 / +0x5B | data offset, twice |
| +0x61 | u16 = event count (FE and FF 2F included) - 2, on 1,299/1,299; never read by the engine |
| +0x63 | branch table offset or 0: u8 count, then (i16 id, u32 offset of the FE 10) |
| +0x77 | priority 9 |
| +0x79 / +0x7B | logical / physical channel (equal in the files) |
| +0x7D | state array offset (0xA9), one byte per tracked slot (all 0xFF) |
| +0x99 | up to 8 u16 device ids, ending at 0: A000, A002, A00A on every MIDI.BSA track; TEST.HMI's bracket letters name them (F A002, G A000, U A00A) |

The data starts at the end of the last of the state array, the name block and the branch table (1,286/1,286 MIDI.BSA
tracks; 13/13 in TEST.HMI).

## Events (dispatcher sub_a77eb, tick sub_a07f7)

A VLQ delta (7-bit groups, most significant first), then an event, until `FF 2F`. Every byte >= 0x80 sets the running
status, F0, FE and FF included.

| Status | Bytes after it | Engine |
|---|---|---|
| 9n | note, velocity, VLQ duration | plays, schedules the release at T + D + 1 as 9n note 00 |
| 8n | 2 | freezes the track (0 in the files) |
| An / Bn / En | 2 | sent on the track's output channel (see Playback) |
| Cn / Dn | 1 | sent on the track's output channel (see Playback) |
| F0 | u32 LE length, payload | payload sent without the F0 (0 in the files) |
| FF 2F | (none) | ends the track; the 00 after it is never read |
| FE 10 | id, n, n restore bytes, u32 beat position | branch point, skipped when played through; length 9 + n |
| FE 11 | id, u32 | local branch; 8 |
| FE 12 / FE 14 | counter, reset value | (global) loop start; 4 |
| FE 13 | id, u32 target, u32 counter offset | loop end; 12 |
| FE 15 | id, u32 counter offset | global loop end; 8 |
| FE 16 | id | global branch; 4 |

Every retail loop counter is 0xFF, so loops repeat forever.

## Playback (FALL.EXE 1.07; HmiPlayer; emulated message for message on all 131 songs)

Driver init builds 16 channel entries (0x18BD48 counts, 0x18BD74 channels; MT-32 has 7): entry i plays channel i,
except entry 9 (channel -1, taken from the start); channel volume 127, scaled volume 0. Song init groups the tracks
sharing a logical channel (leaders in index order); members share the leader's state array. Every track starts
muted. CC 105 with a non-zero value: a channel-9 track plays on 9 through entry 9; any other muted track claims the
first free entry for its whole group, which sends Bc 79 00 and replays the group's state (controllers 0..126, slots
not 0xFF). CC 105 = 0 mutes a non-drum track and frees its entry with its last member. Muted tracks send nothing
(their events are only stored), except SysEx. CC 7: t = 127 x v / 127, x master / 127, x 127 / 127, truncating,
sent as Bc 07 t on every channel including 9 (the skip at 0xA7BF8 tests the entry's channel field, -1 for the
drums). A note on channel 9 plays at velocity x t9 / 127 (truncating), t9 the drum entry's last scaled volume.
Releases fire at the start of their tick in note-on order; tracks run in index order within a tick. When the last
track ends, unmuted tracks release their channels' pending notes. Consumed: CC 103/104 (restore masks), 119 (callback
never set); CC 108 releases the channel's notes but its handler does not advance past the event (0xA7B6A): a stream
CC 108 loses sync. CC 106/107 feed channel stealing. Device check (sub_b23c1): a listed A000 plays on A000, A001,
A008; A002 on A002, A009; else exact. Master volume: 127 from the music init (0x68A78) until a save is loaded; a
save's Options record (type 0x17, word +4) then applies; a new game writes 128 there (0x509B8), the options slider
0..127. HmiPlayer takes 0 to 128 (slice S2b, HmiPlayer.LoadedSaveMasterVolume) and at 128 sends what the engine sends:
a CC 7 of 127 and a drum note of velocity 127 under a drum volume of 128 each go out with a data byte of 128 (over
MIDI.BSA 2,236 messages once through, 1,952 CC 7 and 284 drum notes; 2,238 straight through), which a standard MIDI
file cannot hold (the .mid writer refuses 128) and a General MIDI device drops (the render's device stage, below).

## Music start and loops (HmiPlayer, 2026-10-21: slice S1 of TestOutput/quiet-music-investigation-20261020/DESIGN.md)

Music start (read and emulated, TestOutput/daggerfall-hmi-engine-faithful-20261013/NOTES.txt): when its music system
starts, FALL.EXE's MIDI driver init (sub_9ec82) sends a driver reset (sub_9f3b4), Bc 7B 00, Bc 07 00, Bc 79 00
channel by channel on the 15 entries that have a channel (45 messages), and on the FM drivers then loads MELODIC.BNK
and DRUM.BNK. A song change sends no reset: it sets the first song's start state only, and a later song inherits what
its predecessor left. Every HmiPlayer playback opens with it (the Init phase, tick 0), Assumed: the song is the first
after the music starts (HmiPlayer.InitAssumption, the label every render receipt carries). Over MIDI.BSA's
once spans, 97 non-drum channels in 51 songs strike a note before their first CC 7, all on the same tick (none on an
earlier one): a General MIDI device applies CC 7 to the notes already sounding, so on General MIDI at master 127 the
reset changes no note; on the FM driver whether a CC 7 reaches a sounding note is open (DESIGN.md S3), so those 97
channels belong to S3a's census. 129 channels in 54 songs send only CC 7 = 127 (OVERSNOW's 0, 3 and 5, 327 notes;
SUNNYDAY's 0, 1, 7 and 8, 203 notes), which master 128 turns into a data byte of 128 that a General MIDI device drops,
leaving them at the reset's CC 7 = 0.

Loops (read: TestOutput/daggerfall-hmi-re-20261013/REPORT.md:54-65, :102-104, :132; the jump, the restore and the tick
routine read again in FALL.EXE 1.07 and the 1.0 CD for the S1 review, TestOutput/music-s1-hmi-loop-20261021). An FE 14
sets its counter to 0xFF, its branch point (FE 10) follows on its tick, and the song's one FE 15 tests the counter:
while it is not 0 it decrements it unless it is 0xFF and jumps every track to its branch point with that id, forever
(0xA8503 to 0xA85B3; Daggerfall sets no loop callback). At a jump (sub_b1437) every track in index order (sub_b1521)
releases every pending note on its output channel (an internal CC 108 keyed by device slot and output channel, 0xA7AAD,
so a group member's notes too: in the verifier's LOOPGROUP one track's jump cuts the other's note; V-JUMP's verdict,
finding 8, TestOutput/re-batch-20261022/loop-jump) and replays its branch point's restore pairs (sub_abe82): each
value is first stored in the group's state array (0xABEF6 to 0xABF17), then sent, 0x68 as a program, 0x69 as a
pitch-bend MSB, 0x6B as channel pressure and anything else as a controller, as a claim's replay sends them, except CC 7:
it goes out scaled with the pair's INDEX in the list as its controller number (0xAC098 loads the pair counter where the
claim's replay sub_abc2c loads the controller, 0xABE2B; the 1.0 CD alike, 0xA95C8), so a CC 7 first in its list goes
out as CC 0 (no shipped jump restores CC 7). Then every track continues after its branch point. The tick routine
(sub_a07f7, 0xA0939 to 0xA09D6) runs the tracks in index order (its play list stays sorted by track index, a re-inserted
track included: sub_a7593, 0xA75C8 to 0xA75DC; verdict finding 13) and tests each track's delta before counting it down;
the FE 15 returns without reading a delta (0xA858B to 0xA85B3) and sub_b1521 reloads every track's (0xB1601 to
0xB1617), so the tracks below the FE 15's, which had already run that tick, resume one tick late (58 songs; in 72 the
FE 15 is in track 0) and the others on the jump's tick. That seam below the FE 15's track is also MEASURED on capture
E's DRO (TestOutput/daggerfall-music-dosbox-capture-20261016/runs/E-snow-fm/capture/fall_000.dro): FMOVER_S at
passes:5, whose FE 15 is in track 7 and whose looping notes all sound in tracks 0 to 6, pairs all 4,445 key-ons before
311 s by instrument and pitch, passes 1 to 4 within 0.5 ms of one fitted clock, where a plain loop puts pass 1 9 ms (a
tick) off passes 2 and 3 (the package's receipts/scripts/loop_fm_dro.py). That DRO cannot see whether the tracks
from the FE 15's up resume on time (FMOVER_S's track 7 plays no note in the loop), the restores (FMOVER_S's repeat the
state) or the cut (no note is pending at its FE 15); V-JUMP's emulation, below, sees all three.

HmiPlayer plays three loop choices. stream: the stored events straight through, every FE event sending nothing; for
the FE 13 and FE 15, which test a counter, that is the engine with every counter at 0 (the emulated play), while an FE
11 or FE 16 tests none and FALL.EXE takes it whatever the counters (0xA8315, 0xA8627), so a stream holding one is the
stored order, not the engine's (none ships). once: to the FE 15, then the stop, the game's own when the music changes
(sub_697e3 calls sub_a2857 at 0x6980A, which calls sub_ac0ed at 0xA2915), whose releases are the notes the jump's CC
108 would cut; a counter that resets to 1 to 254 also jumps at the first FE 15, so once plays it as a forever loop, and
one that resets to 0 falls through there (0xA8515), so once plays the song to its end of track. passes:K: K - 1 jumps,
then the stop at the K-th FE 15. The jump rules are EMULATED (V-JUMP, DESIGN.md section 4, 2026-10-22:
TestOutput/re-batch-20261022/loop-jump/REPORT-from-journal.md, reproduced with an independent harness and comparison
code in VERDICT-from-journal.json beside it). FALL.EXE 1.07's own player, run under unicorn with its loop counters as
stored (the 10-13 emulation zeroed them), hands the driver exactly the messages of S1's Python mirror of HmiPlayer
(TestOutput/music-s1-hmi-loop-20261021, receipts/scripts/hmi_s1_mirror.py, to which the C# tests pin HmiPlayer; the C#
itself was not run) on all 130 looping songs through three jumps (1,038,095 messages; device A001, whose channel table
is A000's, at master 127, from a freshly initialized driver as HmiPlayer.InitAssumption states); the mirror's once,
passes:2 and passes:3 plays and its once and passes:2 files (channel messages and end tick, the stop's releases against
the jump's note cut) equal it on 130 of 130, and FOLK3 to its end. Through ten jumps all 130 stay identical (3,447,075
messages) and the engine's passes 3 to 10 each repeat pass 2 shifted by the loop length, so a larger K follows.
Synthetic songs exercise what no shipped jump does (a CC 7 restore under its pair index, a restored value a later claim
replays, a drum entry's CC 7 restore, channel pressure and default controllers), besides a restore that changes the
state, a note pending across the jump and one track's CC 108 cutting a group member's note, and stay identical through
two or three jumps, and through 100 on four of them (LOOPVEC, LOOPCLAIM, LOOPRESTORE and the verifier's LOOPGROUP);
LOOPVEC also matches at master 100 (a restored CC 7 scaled by the master volume), and twelve songs match on A002 through
two jumps. The emulation ran no other device type and not master 128 (of a jump's messages only a restored CC 7 reads
the master volume, and no shipped jump restores one). Six rival readings are rejected wherever the data can show them:
no seam (on exactly the 58 songs whose FE 15 is outside track 0), no note cut (45 songs), no restore (103), and, on
synthetic songs only, a claim-shaped CC 7, a CC 7 always sent as CC 0 and a restore sent but not stored. The 1.0 CD
build's sound code is instruction-identical to 1.07 by masked comparison across 161 functions, the whole jump path
included, but was not emulated. passes output says "jump rules verified against FALL.EXE 1.07 by emulation". Summed over
the 130 songs at each jump, the restores are 518 programs and 160 center pitch bends and no controller (27 songs restore
nothing); four tracks restore a program other than the one in force at the jump (GMAGE_3 track 0 70 for 60, RAINING and
FM_RAIN track 6 45 for 48, FM_SWIM2 track 3 71 for 68), and every other restore repeats the state. Refused in once and
passes, none of them shipped: a loop whose counter no FE 14 or FE 12 ahead of the FE 15 sets, and an FE 11, FE 13, FE 16
or other FE 15 the play reaches (TAVERN's local loop end, in track 22 on its FE 15's tick 3,508, is never reached).
Refused in passes, each a jump the engine would take another way: a counted loop (a reset value other than 0xFF), a
branch point missing (the jump would leave the track where it is: sub_b1521 returns at 0xB1543 for a track with no
branch table, at 0xB158A for one whose table lacks the id) or off the loop start's tick, a loop of no length, CC 103/104
(the restore masks, with the bug the verifier's emulation confirms, verify/out/verify_masks.txt: sub_abe82 always tests
bit 0 of mask dword c >> 5, 0xABECE to 0xABEED, so CC 104 = 1 or CC 103 = 1 suppresses a CC 7 restore and CC 104 = 7 a
CC 10 one; no shipped song sends either), a restore of poly aftertouch (sub_abe82 reads a second byte for it and every
later pair one byte late, 0xABFBD), of CC 103, 108 or 119 (sent to the device as plain controllers, 0xAC0B5), of a
controller without a state slot or of a byte of 0x80 or more, a track muted at a jump (the jump would move it silently:
its CC 108 returns at once, 0xA7A7B, and the restore is skipped, 0xB15CE) and a track ended before one (the jump would
put it back in the play list and dispatch CC 105 = 1 to it, 0xB14C9 to 0xB14FE, which claims a channel for it again when
it released its own before its end, as every shipped track does; V-JUMP's out/synthetic.txt, section 4, emulates the
missing branch point and the ended track). Every play, in every mode, is bounded as XMIDI's: past 1,000,000 messages, 32
MiB of them or 1,000,000 events it is refused, naming the bound and, for passes:K, the most passes that fit (in practice
only passes:K of a long song gets there: DUNGEON.HMI fits about 90 passes).

## Conversion (`audio decode`, HmiFile.ToStandardMidi)

Format 0, division 60, one tempo of 500,000 us per quarter: one HMI tick is one SMF tick. The file holds the
player's messages for the chosen device at master volume 127 (`--master-volume` 0 to 127; 128 renders only, below), in
the engine's order: at each tick the releases, then
the track events in play order (track index order within a tick; a jump's messages at its FE 15), then the stop's
releases; header items first; consumed controllers and the FE events that play as text after their event's
messages; each track's text names its logical and output channels. The Init phase is not written (owner decision D3,
2026-10-21, C6's reset choice A: it is the driver's start-up, not the song). `--loop` (owner decision D2, the
vocabulary XMIDI's uses): once, the default (D2 and D3: C6's .mid choice B), ends at the FE 15 after the stop's
releases, with no markers and "; loop: once through" in the song text; passes:K (K from 1 to 1,000) writes K passes,
"; loop: K passes, jump rules verified against FALL.EXE 1.07 by emulation", and a quiet `--all` batch says it once after
its songs; stream writes the stored stream straight through with loopStart (before every track event of its tick) and
loopEnd (at the FE 15 itself), byte for byte the file written before S1; XMIDI's markers is refused for an HMI song
before anything is written. A song without a loop (FOLK3, TEST.HMI) plays to its end in every mode, and its file is the
stream's. Refused: CC 106/107/108 in a stream, an untracked controller, more than 15 channel groups, the A004 and A005
device types, and what the loop section lists. `audio decode --all` skips and names a song none of whose tracks plays
on the device and converts the rest (`cf6c292e`), and notes a song without a loop asked for passes:K. `audio info`
prints the loop end (track, branch, counter, seam) and the once-through span beside the stored length; its drum row
counts the stored stream ("Drums (stored stream)": OVERSNOW's stream strikes 1,082 drum notes, its once file 367).

## General MIDI renders (`audio decode --render gm`, the Assets pane, DMUS records; slice S2, 2026-10-21)

The playback HmiPlayer sends a General MIDI driver (A000, A001 or A008: the tracks it selects, the Init phase first)
rendered as the game's General MIDI device would play it (Core/Media/Music; owner decisions D1 and D3 of
TestOutput/quiet-music-investigation-20261020/DESIGN.md section 0b): the GmRenderer contract with MeltySynth 2.4.1
(MIT) as its first synthesizer, 44,100 Hz stereo, 64-frame blocks, 256 voices, reverb and chorus on, and one master
volume for every render, 0.29783106 (MeltySynth's 0.5 less 4.5 dB, matched once to capture D's whole 80 s clip: C3-B);
nothing is normalized or limited. The MeltySynth side of that match was Codex's 2026-10-17 render, MeltySynth 2.4.1 at
0.5 with 64 voices playing OVSN_127.MID through its own sequencer, not this renderer (256 voices, the playback's
messages in its own blocks): V-GM1 holds this renderer's 80 s level to capture D within 0.25 dB, and a larger offset
means the constant is derived once again from it. One stream: the messages play in the .mid writer's merge order.
Timing: a message at
tick t belongs at frame round(t x 367.5), half up, and takes effect at the first block starting at or after it (up to
63 frames late). Span: once through by default (passes:K takes K passes; a stream is the .mid's only), then a release
tail until 0.5 s in a row stays below -90 dBFS in both channels, or 10 s. Device stage: a channel message carrying a
data byte of 0x80 or more is dropped, as DOSBox-X's MIDI parser and an MPU-401 synth drop FALL.EXE's bytes of 128, and
counted by kind; SysEx passes (MeltySynth ignores it). MeltySynth ignores SoundFont modulators, NRPN (GDAY___D and
GDUNGN4 send 108 selects; no song selects an RPN), CC 70, poly aftertouch and channel pressure: what it ignores is
counted per render. A note-on of a key still held on its channel adds a voice and keeps the first, where FluidSynth
releases the first: 118 of MIDI.BSA's 102,608 note-ons once through, in 30 songs (SNEAKING 22, GCURSE 14, 20.HMI 11),
none in OVERSNOW; counted per render as restruck notes. The voices' peak is counted, and whether it reached the
256-voice limit (where MeltySynth takes a sounding voice for a new note). Its CC 121 keeps CC 7, so a channel the Init
phase left at CC 7 = 0 stays silent until its own CC 7 (V-RESET), and at master 128 OVERSNOW's strings and choir
(channels 0, 3 and 5) stay silent, as capture C shows.

Bank: GeneralUser GS 2.0.3 BETA (S. Christian Collins, License v2.0; the file's INAM says "GeneralUser GS 2.0.3 BETA",
its README "version 2.0.3" (2026-02-22); 32,319,396 bytes, SHA-256 9575028c...8cfe, the bank of the captures C, D and
H), committed with the author's LICENSE.txt and README.md at `data/GeneralUser-GS/`, byte for byte (`.gitattributes`
marks the folder -text), on the owner's decision of 2026-10-22 (committed, the license permitting it; the author's note
on where the samples came from is in THIRD_PARTY_LICENSES) and shipped as a separate folder beside the executable
(GeneralUser-GS/GeneralUser-GS.sf2 with both documents, never embedded in the single-file bundle), checked against the
SHA-256 when built and when loaded; it is never downloaded, no setting names another bank (C5-C was not chosen), and a
missing or different file is refused by name. Only an inner (single target framework) build copies it, a plain copy and
never a link to the tracked file, from `data/GeneralUser-GS/` (GeneralUserGsDirectory) beside that build's executable,
and a publish adds it; a publish that finds no bank there (a broken checkout) warns BMTGM001. `*.sf2` is git-ignored but
for the committed bank (a negation), and so is a stray GeneralUser-GS folder in the project.

Device classes (DaggerfallSongDevices; read out of FALL.EXE 1.07 and the 1.0 CD, identical but for addresses): table A
(1.07 0x1876AC, 1.0 CD 0x177570) holds 122 song pointers, slots 0 to 60 the General MIDI half and 61 to 121 the FM
half, slot i's FM song standing for slot i's (read: the music groups point at the FM half for A002 and A009); table B
(0x1878AC, 0x177770) holds D1 to D10 then D1FM to D10FM; eight code pairs (0x7803F to 0x7820E, 0x761A7 to 0x76376)
load a General MIDI name and, 9 bytes later, an FM name. Table B and the code pairs are inferred as the same halves.
71 songs are General MIDI (55 read, 16 inferred), 59 FM (45 read, 14 inferred); 21.HMI and TEST.HMI are named
nowhere and render on General MIDI, saying so. No song sits in both halves (a split at slot 60 or 62 would put 10.HMI
or FM_DNGN1 in both).

CLI: `audio decode <HMI|MIDI.BSA> --render gm` (loose, `-e`, `--all`) writes `<stem>.gm.wav` and `<stem>.render.json`
beside `<stem>.mid`; `--float` writes 32-bit float (format 3) instead of 16-bit PCM (rounded half to even, clipped
samples counted); `--master-volume 128` renders the loaded-save state and writes no .mid. An FM song renders on
General MIDI only when asked and says "not the game's device for this song". Each render line names the synthesizer at
its one fixed level ("MeltySynth 2.4.1 at -4.5 dB (one fixed level)") apart from the game's master volume. A song
without a loop point plays to its end and says a pass count does not apply (owner decision D2), on the render line, in
a quiet batch and in the receipt. Refused before anything is written: `--float` or 128 without a render; with one, when
the first HMI song is met (so no other input is refused for it), `--loop stream` or `markers` and a device that is not
General MIDI; a bank that cannot be loaded; and, the render planned before the song's .mid is written, whatever the
player or the WAV's size refuses. Ctrl+C stops a render, removes its `.partial` file and exits 130. An archive is hashed
as a stream. The receipt (schema bmt-music-render/1, source-generated JSON) states the input (the loose song's file
name, or the archive's file name, the entry and the archive's SHA-256, the same in the CLI and the GUI), the device
class with its sites and counterparts, the playback (master volume, loop, stop tick, jumps and their rule status, for a
song without a loop point that the count does not apply, the Init phase and its assumption), the renderer
(synthesizer, version, the runtime and platform, settings, the master gain and its provenance, its limitations, the
bank, not normalized, messages sent and ignored, restruck notes), the device stage's drops and the output (format,
frames, span, tail and what ended it, peak, RMS, clipped samples, polyphony peak and whether it reached the limit). It
is indented with line feeds and ends with one; nothing in it depends on the clock or the path, so one build on one
platform writes the same receipt twice (the platform's math library may round a sample differently on another).
`audio info` names the device class. GUI: the Assets pane previews a General MIDI or unnamed song as its render (A000,
master 127, once through) through the converted-PCM route, its status line naming the class, the synthesizer at its
fixed level, the bank, the game's master volume, span, peak, clipped samples, the player's volume (80 % when it starts;
restated when it moves) and "not normalized"; an FM song is refused by name ("FM render not available yet"); a
selection retires the previous one's audio first. The export row writes the .mid, or the WAV and its receipt, with a
whole-number loop count (1 by default, absent with its reason for a song without a loop; a count above the most an
export of the song can take, HmiMusicExport.MostPasses, is refused in the pane's words) and reports in the pane's
export status, which a new selection does not hide; Explore > Data > Records gives a DMUS record the same preview.

Validation (Bucket-B, GeneralMidiRenderRetailTests; gates, first run in BMT cycle 28 on 2026-10-22): V-GM1, OVERSNOW's
section levels within 1.3 dB of the lossless captures in song time, capture D (master 127) on all six sections (Codex's
MeltySynth render at 0.5 less 4.5 dB measured -0.54 to +0.36 dB from it per section and -0.005 dB over the 80 s) and
capture C (128) on intro, first20, choir and bassoon; capture C's strings80 and song80 are pinned to their first
measurement, -2.54 and -1.52 dB within 0.25 dB: the strings are silent in the game and here (62 to 125 Hz over strings80:
-60.5 dB captured, -60.1 dB rendered) and what they leave is quieter here at 250 to 1,000 Hz (3.4 and 5.3 dB; 0.6 and
2.9 dB against capture D, where the strings cover it), the two synthesizers' balance on the other instruments, not the
engine's (TestOutput/gm-triage-20261022/bands.txt); the 80 s within 0.25 dB of capture D, and capture C's near misses
(the bytes of 128 kept, no Init phase) outside the band on the four gated sections; V-LOOP-GM, OVERSNOW at passes:4 against
capture D's own passes 2 to 4 (which repeat at the 120 Hz loop length within 10 ms) within the same band, the stored
stream outside it, the jump without its note cut reported (one bell on OVERSNOW: a blind spot of this gate, which
V-JUMP's message comparison covers, rejecting the no-cut reading on OVERSNOW and 44 other songs); V-DET
(two renders, the same bytes); V-DEV (DaggerfallSongDevicesRetailTests, both FALL.EXE builds); a survey of the 72
General MIDI and unnamed songs, where exactly one reaches the 256-voice limit: GDNGN11, whose channel 6 holds the
sustain pedal from tick 4,029 to 6,176 over all 161 of its notes (on GeneralUser GS's stereo pairs; no more than 13
notes are ever held at once; the next song peaks at 154 voices, D7). Not gated: the per-2 s windows and the octave bands,
V-RESET's 62 to 125 Hz band among them (on the pair the band would be calibrated on, MeltySynth's 62.5 to 125 Hz
level sits 0.7 to 2.8 dB above the captured synth's after C3-B, so V-GM1's 1.3 dB cannot hold it). Not modeled: the FM
path (S3 to S5: an FM song has no render yet), MeltySynth's fidelity cost per instrument (V-GM1b, an owner-approved
capture run), the state a later song inherits, the loaded-save volume 128 in the GUI (the CLI's `--master-volume 128`
only).

## Figures

1,286 tracks, 104,827 note-ons (notes 24..108, durations 0..16,974), 122,058 controllers, 20,532 bends, 855
programs, FE 10 x1,290 / 12 x1 / 13 x1 / 14 x132 / 15 x130; running 221,268 / explicit 27,004. Loops from 29.08 s
(TAVERN) to 341.99 s (D5FM); FOLK3 has none. SUNNYDAY rests 1,192,560 ticks in track 5, as Arena's XMIDI version does
(and loops 29 to 5,789 ticks, the span SUNNYDAY.XMI's FOR/NEXT pair marks). Conversion straight through (stream):
131 files, 1,656,657 bytes, 3,196,707 ticks; 113 songs move channels; 901 claims; 15,279 drum notes, 7,777 velocities
changed (78 to 0); 264 drum CC 7; 0 replays, 0 muted events, 0 stop releases on retail data. Once (the default): 131
files, 1,611,210 bytes, 1,847,466 ticks, every looping song ending at its FE 15 tick (SUNNYDAY 5,789, not 1,199,310;
OVERSNOW 9,849, not 31,002); 102,621 note-ons played; 100 notes in 42 songs released at the stop; 6,991 drum
velocities changed; no markers. passes:2: 130 jumps, 100 notes cut at the jumps, 678 restore messages, 104 notes
released at the second stop; the jumps send 100 releases, 518 program changes and 160 pitch
bends; the seam drops 9 events in 9 songs from pass 2 (lower tracks' events on the FE 15's tick).

## OPL2 playback and export (source candidate, 2026-10-24)

The FM application path now connects the existing HMI player, source-bound A002 driver model and ymfm YM3812 port.
`audio decode <song-or-archive> --render auto` chooses the song's recorded device class; `fm` explicitly uses A002,
`gm` retains the existing General MIDI behavior and calibration, and `none` remains the default MIDI-only export.
An explicit `--device` is preserved and checked, including in archive batches. OPL3/A009 is not substituted with OPL2.
FM writes `<stem>.fm.wav` and `<stem>.render.json`; `--float`, `--master-volume` and `--loop passes:K` apply.
Master 128 writes no MIDI, and a song without a global loop still plays to its end without an invented repetition.

FM reads `HMIMDRV.386`, `MELODIC.BNK` and `DRUM.BNK` only from that input's own source-relative DAGGER directory.
The existing exact allowlists admit their captured bytes; nothing is downloaded, embedded, or borrowed from another
installation. Assets and DMUS records retain those captured data with the selected song and reuse the existing
leased native media session. Missing or unrecognized driver data gives a named FM refusal; MIDI remains available.
FM never silently falls back to General MIDI.

The default output is 44,100 Hz dual mono, using a bounded 64-tap Blackman-windowed sinc with the lower Nyquist
cutoff. Filter coefficients have unity DC gain; this is not loudness normalization. Input positions use the exact
3,579,545/72 clock ratio, not ymfm's truncated 49,715 label. `--rate native` bypasses resampling and labels the original
chip samples 49,716 Hz in RIFF; the receipt retains the exact modeled chip rate and this integer-label distinction.
The fixed scale is the chip's own 1.0, following the later recorded owner ruling in
`TestOutput/music-s3s4-fm-core-20261022/NOTES.md:4–7`; no DOSBox mixer gain or per-song level adjustment is applied.

Write pacing follows the already recorded capture-E PIT lattice and per-write cost (`OplWriteTiming`), with
nonpositive-time writes before the first chip sample and subsequent writes rounded upward to a chip sample, at
least one sample apart. Bursts longer than one timer period or overlapping the next burst are refused: the engine's
busy-driver behavior is unproved. The original driver log, burst/write counts, exact input hashes, rate, clipping and
level measurements are recorded. The render retains only bounded chip/filter history and streams exports through
the existing sibling-stage publication and retirement path. Preview RIFF materialization is limited to fifteen
minutes; it does not claim constant-memory playback.

The source candidate still requires compilation, the focused synthetic regressions, original-driver/audio V2/V3
comparison and listening/native-session acceptance. The older prototype's limited capture comparison is separate
evidence, not qualification of these new C# rendering and application paths. Real-hardware timing, OPL3, rhythm
output and the unsupported busy-driver cases remain outside this profile. The resolved FM-versus-GM arrangement
and volume explanation is unchanged.
