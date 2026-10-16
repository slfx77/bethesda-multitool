# Arena XMIDI playback and export

2026-10-16. The independently reviewed implementation is applied. The Full portable build and all 110 selected
managed/retail cases pass against source-bound payloads, including 177 serialized schedule references and the
107-sequence CD census (`TestOutput/codex-bmt-consumer-r2-20261016`). Windows consumer qualification is separate.
The binding investigation is `TestOutput/arena-xmidi-loop-re-20261016-verify/VERDICT.txt`, especially sections
2, 4, 9 and 12. Synth behavior and end-to-end listening remain separate from sequencer/export acceptance.

## Clock and scheduling

Arena's AIL 2 driver serves a sequence at 120 Hz. A delay byte costs `max(value, 1)` calls; adjacent delay
bytes add. A note at source tick `t` is sent on serve call `t + 1`, so exports use the same zero-based time
origin without adding a tick to every message. FF 51 updates the driver's beat/bar counter; it never changes
the event clock. The older BMT claim that source tempo metas must pass through at division 60 was incorrect.

The SMF export uses format 0, division 60 and exactly one FF 51 value 500,000 us/quarter at tick zero. Source
tempo metas become text naming their values. Each driver tick is one MIDI tick, exactly 1/120 s. This preserves
event timing rather than a musical bar grid. For example WINGAME.XMI has 9,100 ticks and 22 tempo events;
its stored duration is 75.833333333 s, not the former 130.395880133 s.

Both 8n and 9n source events carry note, velocity and VLQ duration; the driver sends 9n and schedules 8n note 00
at onset plus `max(duration, 1)`. It allocates the first free of 32 queue slots. A full queue overwrites slot 0
without releasing its old note. Releases precede events due on the same tick, with tied releases in slot order.
The exporter preserves that behavior and records queue overflows (none in the measured Arena/CD populations).

## FOR/NEXT and export choices

FOR (CC 116) takes the first of four free loop slots. Its value is the total number of passes; zero means
forever. A fifth FOR is ignored. NEXT (CC 117) below 64 does nothing: it is not a BREAK. At 64 or above, NEXT
uses the highest occupied slot: decrement a positive count and jump while nonzero, otherwise free it; count zero
jumps forever. NEXT without an open FOR does nothing. A jump resumes at the event immediately after FOR in the
same call. Earlier events sharing the FOR tick play once. Counted loops are expanded before deciding the export
end. The structural loop list in `audio info` pairs stored FOR/NEXT events; it is not a timeline of every pass.

`audio decode <file-or-archive> [-e <entry> | --all] -o <directory> [--loop <choice>]`:

| Choice | Written playback |
| --- | --- |
| `once` (default) | Intro and one pass of the first forever loop; omit its NEXT and unreachable tail. |
| `passes:K` | Intro and K passes (1..1000); at seams, the previous pass's final events precede the next pass. |
| `markers` | Once-through with loopStart immediately after FOR and loopEnd where NEXT was. |
| `stream` | Stored stream once, retaining raw driver controllers; no FOR/NEXT execution. |

Without a forever loop, playback continues to EOT. Pending notes release at their own due ticks after the cut
or EOT, so output ends at the later of the cut and final release. This is an intentional export accommodation:
the driver itself does not age its remaining queue after EOT. None of Arena's jingles has notes pending then.
Consumed driver controllers become text in the first three modes. Stream mode is an archival view of stored
events, with corrected fixed-clock and note-queue scheduling; it does not reproduce an infinite driver loop.

Marker consumers must honor event order. Restarting at a tick rather than after loopStart replays events before
FOR on that tick. Neither markers nor a file's existence establishes consumer playback fidelity.

| File | Stored end | FOR..NEXT | Default export end |
| --- | ---: | ---: | ---: |
| SUNNYDAY.XMI | 1,199,309 | 29..5,789 | 5,789 (48.242 s) |
| OVERSNOW.XMI | 30,507 | 14..9,779 | 9,792 (pending release) |
| VILLAGE.XMI | 322 | none; NEXT precedes FOR at 37 | 322 (EOT) |

`audio info` reports stored length/duration, notes end, structural loops and the default once-through end
separately. Output names keep `_xmi` / `_xfm`; a multi-sequence file additionally uses `_00`, `_01`, etc.

## Evidence and acceptance boundary

The independent verifier read GENMIDI.ADV and wrote a separate predictor and instruction emulator. Existing
receipts show 67 Arena files, 1,500,918 serve calls, 337,245 messages and zero differences; 55 files loop and
12 end at EOT. Sixteen synthetic streams discriminate queue ordering, zero duration, zero delay, the NEXT
threshold, nested counted loops and dropped fifth FOR. All 12 CD XMIDI drivers have the same sequencing;
hardware initialization was incomplete for four of them and is not claimed here.

The original candidate's `scratch/survey.py` compared 177 once/two/three-pass schedules with that independently
verified predictor: zero differences. The replacement retail test pins those preserved channel digests and
counts, then reads serialized SMF output, so a missing or mistimed writer event fails the gate. Its source
pins are GLOBAL.BSA SHA-256 `345385c1565d9ca73e2d59d71a422498135485e2d01d4df66355ed804209042d` and loose
WINGAME.XFM SHA-256 `0f6eeff0c9f6808984b5a22e6dd739be5fe3d37bcc155cf0adf659e0fa176f35`.

The CD census covers 107 sequences (93 loops, 14 EOT), including Delta-V and NCAA demos. It proves their parsed
structure only; the Arena driver investigation does not establish those games' playback. Old full-file digests
from the pre-fix converter are historical framing checks and cannot validate the corrected schedule.

New tests cover hand-derived driver rules, malformed/truncated payloads, unsigned container lengths, expansion
limits, and CLI propagation across loose/entry/batch routes. The package's NOTES.md names the required focused
acceptance runs. No C# build or test was executed by the staging agent, and the old survey is not represented as
fresh validation of these files.

## Bounds and exclusions

Policy limits are 16 MiB per EVNT stream, 250,000 parsed events, 1,000,000 played events or output items and
32 MiB of output event bytes plus worst-case delta overhead. They are resource guards, not format facts.
Truncated payloads, more than four VLQ bytes, invalid channel data/status and overflowing container lengths
fail with InvalidDataException; limits fail with NotSupportedException before full SMF construction.

The export models sequencing, not synthesis or game state. It does not select arrangements from ACD.EXE's
device policy, synthesize OPL/FM, apply the game's initial volume or 800 ms scene-change fade, or model channel
lock/protection, indirect controllers, beat resets or callbacks (CC 110/111/115/118/119; no Arena file uses them).
Those controllers remain visible as text outside stream mode. The loose WINGAME.XFM overrides the archive's
EVIL.XFM copy in the game; export keeps both distinct sources. Game-specific automatic selection remains open.

The separate untracked local `AGENTS.md:522-534` still contains the historical instruction to pass through
source tempos. It is preserved unchanged at the root's direction; this task follows the verified driver evidence
and the standing fixed-1/120-s owner decision. The corrected maintained description is in CLAUDE.md and here.
