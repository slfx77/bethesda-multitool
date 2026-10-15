# Daggerfall HMI music (HMI-MIDISONG061595), 2026-10-13

Read from FALL.EXE 1.07 by an investigator and independently verified the same day
(TestOutput/daggerfall-hmi-re-20261013 and -verify-20261013). The 1.0 CD build's player is instruction-identical (21
functions matched) and MIDI.BSA has the same md5 (29ae111b567ec82c55404c351f2a3ae0) in both builds. The HMI player is
linked into FALL.EXE; HMIMDRV.386 is only the output driver and never sees the song file. Implemented by `HmiFile`,
`HmiTrack`, `HmiEvent`, `HmiMidiConverter` and `StandardMidiWriter` (Core/Formats/Audio; package
`TestOutput/daggerfall-hmi-midi-20261013/`, landed `edb253a1`). The conversion became ENGINE-FAITHFUL the
next day (owner ruling 2026-10-13; `HmiPlayer`, package `TestOutput/daggerfall-hmi-engine-faithful-20261013/`,
landed `28d0e9a8`): it holds exactly the messages FALL.EXE's player hands the driver, emulated message for
message on all 131 songs (Playback below).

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
0..127.

## Conversion (`audio decode`, HmiFile.ToStandardMidi)

Format 0, division 60, one tempo of 500,000 us per quarter: one HMI tick is one SMF tick. The file holds the
player's messages for the chosen device at master volume 127, in the engine's order: at each tick the releases, then
the track events in track index order, then (at the end) the stop's releases; header items first; consumed
controllers and FE events as text after their event's messages; loopStart before every track event of its tick,
loopEnd at the FE 15 itself; each track's text names its logical and output channels. The song plays once straight
through, as the engine plays it with every loop counter at 0. Not represented: the loops themselves, the one-tick
seam (58 songs), the restores and the note cut at each jump. Refused: CC 106/107/108 in a stream, an untracked
controller, more than 15 channel groups, the A004 and A005 device types. `audio decode --all` skips and names a song
none of whose tracks plays on the device and converts the rest (`cf6c292e`).

## Figures

1,286 tracks, 104,827 note-ons (notes 24..108, durations 0..16,974), 122,058 controllers, 20,532 bends, 855
programs, FE 10 x1,290 / 12 x1 / 13 x1 / 14 x132 / 15 x130; running 221,268 / explicit 27,004. Loops from 29.08 s
(TAVERN) to 341.99 s (D5FM); FOLK3 has none. SUNNYDAY rests 1,192,560 ticks in track 5, as Arena's XMIDI version does
(and loops 29 to 5,789 ticks, the span SUNNYDAY.XMI's FOR/NEXT pair marks). Conversion: 131 files, 1,656,657
bytes; 113 songs move channels; 901 claims; 15,279 drum notes, 7,777 velocities changed (78 to 0); 264 drum CC 7;
0 replays, 0 muted events, 0 stop releases on retail data.
