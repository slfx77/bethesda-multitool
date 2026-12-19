# Records, actor details, dialogue, speech and LIP

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
A line starting with `#` was a comment in the command list there; each heading says where its
block sat. New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## Notes that followed `esm actor-details` in the command list

```text
esm actor-details <source> <form-id> [--level N [--seed S]] [--output <new.json>] [--load-order <plugins...>]
                                  #   The GUI's Actor details as JSON (statistics, template groups, inventory) from an
                                  #   ESM/ESP or DMP; --seed (needs --level) adds a seeded inventory preview; --output
                                  #   refuses an existing file; --engine-profile/--scenario are New Vegas statistics.
                                  #   Skyrim NPC_ (since 2026-10-24) is read from the schema decode, never through
                                  #   Fallout's template rules: ACBS/DNAM statistics, CNTO and nested LVLI declarations
                                  #   with declaringRecordFormId/declaringRecordPlugin, raw COED ownership, a GLOB chance
                                  #   as its declared value; direct NPC templates resolve Use Stats and Use Inventory
                                  #   only (Original Skyrim actors, DO NOT RE-INVESTIGATE), an LVLN template is reported
                                  #   unsupported; --seed also rolls DOFT (sourcePolicy skyrim-authored-inventory-default-
                                  #   outfit-v1), refusing a list with LVLF bits above 2 or an entry-level COED.
                                  #   ⚑ The GUI's inventory list shows less than this JSON since `3842b1a7e`
                                  #   (ActorInventoryRow): three columns, Item (the name, indented by nesting depth, a
                                  #   link to the record; no FormID), Count and Plugin, the file name of the item
                                  #   record's WINNING plugin, else the unknown-provenance label, never the defining or
                                  #   declaring plugin. Status, level, chance, flags, global, owner, condition and the
                                  #   declaring record are no longer shown, nor the three standing Skyrim notices
                                  #   (SkyrimAuthoredOnly, SkyrimDirectNpcTemplates, SkyrimPreviewPolicy). A generated
                                  #   preview lists its output in place of the declarations: the generated stacks, then
                                  #   the default outfit's, each with its generated count and the name and plugin of the
                                  #   first declaration of that item (its hex FormID when none declares it); the
                                  #   generation's notices stay. Preview level, seed, Generate preview, Show authored
                                  #   and Inventory rules sit in a collapsed "Preview generation" expander. Qualified by
                                  #   the foundation (2026-11-10) on a source-lifetime review, 85 focused cases and the
                                  #   portable and Windows builds; GUI acceptance is pending.
                                  #   ⚠ The generated Skyrim schema reads NPC_ DNAM's two 18-entry skill arrays as Count
                                  #   -1 (to the end): EsmSchemas applies SkyrimNpcSchema (as SkyrimWaterSchema for WATR
                                  #   DNAM), each only while the generated framing matches exactly.
                                  #   A Morrowind (TES3) plugin (`6ce4d90c2`): the actor's body-part plan, the
                                  #   program's rules since `675e7c3d2`; section "Morrowind records and dialogue".
                                  #   --load-order takes Oblivion, Fallout 3, New Vegas or Skyrim full plugins
                                  #   (PluginLoadOrder.OpenForActorDetails), the winners resolved as the GUI's
                                  #   selected-record view resolves them (ActorSourceIdentity.FromSelectedRecords);
                                  #   every other --load-order stays Fallout 3 and New Vegas. The GUI view admits
                                  #   Fallout 3, New Vegas and Skyrim, plugins added in the load order dialog
                                  #   included; an Oblivion plugin's GUI inventory is open work.
```

## Notes that followed `export scripts` in the command list

```text
export scripts <esm|dmp> -o <dir>           # One file per SCPT: SCTX VERBATIM (Windows-1252 bytes, no BOM/header) as <EditorID>.gek (FNV/FO3; else .txt; --ext), SCDA reconstruction as <EditorID>.decompiled.gek only when no source (--decompiled missing|all|none), provenance+SHA-256 in scripts.manifest.json; --id 0xFormID|EditorID (repeatable), -f substring, --overwrite, --build-label; exit 1 on unmatched --id or existing target. ⚠ VS Code opens .gek as UTF-8: set files.encoding windows1252 for *.gek or saving corrupts 0x92 (retail 0x001746C1)
```

Morrowind (`d42285042`): a TES3 plugin's SCPT records are generic records (the parser fills no script list), so the
command takes them from Tes3ScriptSource, chosen by the load's TES3 framing (`RecordCollection.IsTes3`), never by its
game label. Each SCPT is read again from the plugin at its record offset (the loaded fields hold the text as ASCII, '?'
for 0x92) and checked: a SCPT must stand there whose SCHD name is the record's id, else the command exits 1 and writes
nothing. One `<name>.txt` per SCPT with a non-empty SCTX, the file's bytes the stored SCTX (decoded and re-encoded as
Windows-1252, an exact round trip for all 256 byte values; CR LF and 0x92, 0x93, 0x94 kept). The name is SCHD bytes 0 to
31 up to the first zero byte; the command's adjustments apply (sanitized, reserved-device-name, truncated, collision). A
SCPT without SCTX is skipped (`bytecode-not-decompiled` when it stores SCDT); nothing decompiles SCDT. The summary's
Source line reads "plugin, Morrowind, little-endian container"; the manifest gives HEDR's version and the MAST list,
each script's synthetic FormID (its position in the file, the TES3 header being 1), `variableCount` (SCHD shorts + longs
+ floats), `compiledSize`, and the SCDT as `bytecode`: its `endianness` "little" is the CONTAINER's byte order and its
`byteOrderEvidence` is "not-walked" (ScriptBytecodeByteOrderEvidence .NotWalked: SCDT's layout was not read, so no walk
decided its order). Null or empty for Morrowind, and why: `scriptType` is null (SCHD stores no type; the "Object" other
games fall back to would be a claim), `variables` is empty beside a non-zero `variableCount` (the SCVR names are not
listed), `referencedObjects` and `externalVariables` are empty. A SCPT that also stores a NAME (the loader then takes
NAME as its id) keeps that id and is not refused. A FormID `--id` is the record's position in the file: stable for one
file, not across an edited plugin. A Morrowind save (.ess) starts with "TES3" and takes this route, labeled "plugin,
Morrowind"; what its SCPT records give was not measured. The GUI's Extract path (EsmRecordExporter) still writes no
Morrowind script. The export re-reads the stored bytes, so it does not depend on Tes3Cursor's ASCII decode, which shows
'?' for bytes above 0x7F elsewhere in Morrowind text. A Data Files FOLDER is still refused ("is a directory"): run the
command once per master.
Written by `export scripts` on the masters in a recorded run: Morrowind.esm 632 files, Tribunal.esm 263, Bloodmoon.esm
336, the 2002-5-18 Xbox master 631 and the GOTY Xbox master 1,207 (the opt-in Tes3ScriptExportRetailTests compares every
file with the stored bytes).
Tests: ExportScriptsMorrowindTests (default suite).
Built and tested in the Bethesda session's commit build 39 (its clone at `392a94dad`, the Shared pin `decfa7f3`): 0
errors and no locked-file warning (00:16:25); the default suite 45,675 tests, 35,394 passed, 0 failed, 10,281 skipped;
the package's real-data groups (RUN_BUCKET_B): every script of the five Morrowind masters against its stored bytes, 5 of
5, 0 failed (build-39.log, touched-39.txt, tests-39-summary.txt).
Run with this build's program (TestOutput/evidence-20261116/27-mw-scripts-export-cli/out-b39): `export scripts` wrote
632 script files for the installed Morrowind.esm, 263 for Tribunal.esm, 336 for Bloodmoon.esm, 631 for the Xbox master
and 1,207 for the Game of the Year Xbox master, each run with its manifest, 0 skipped and exit 0 (the same command wrote
0 scripts for Morrowind.esm on build 32's program). The first file, AbebaalAttack.txt, begins "Begin AbebaalAttack" with
the script's own comments. The command has no window; nothing of it was looked at in the app.

## Notes that followed `dialogue views` in the command list

```text
                                #   (bounded; --json carries each document's raw `xml`). Explore > Data's Dialogue Views
                                #   tab (its own tab after Dialogue since `3842b1a7e`, AnalysisSubTab.DialogueViews:
                                #   offered before opening a source, for Skyrim plugins, and for sources with DLVW
                                #   records; the picker works without a record source and the diagram fills the tab;
                                #   before, an expander above the Dialogue tab's tree with a 340 px diagram; the tab is
                                #   not yet checked in the GUI) draws the authored layout (2026-10-24/25): colors ONLY
                                #   from explicit #AARRGGBB, ZIndex order; tables keep the authored font size, cell
                                #   alignment, caption and cell colors and styled runs (⚠ a table's font family is not
                                #   filtered); shape and link labels keep their text, bold, italic, underline, strikeout
                                #   and a family without : / \ # but no font size or alignment, and shapes and links no
                                #   pen width or dash.
                                #   A Dialogue Views reference opens only a record that exists in the opened set (the
                                #   dialogue index or the record browser's FormID index; names alone never admit one,
                                #   `5c7e40d83`); a reference to no record keeps the tab and the history
                                #   and shows the sidecar's notice.
```

## Notes that followed `dialogue audio` in the command list

```text
dialogue audio <source> --plugin P --info 0xID --response N [--voice V] [--json] [-o <dir> [--force]]
                                #   One voice file by ORIGINAL plugin/INFO/response; -o exports it as stored. Exit 0,
                                #   3 missing, 4 ambiguous, 1 failure, 130 canceled.
```

Oblivion's original voice paths are supported by the same index and the normal Dialogue tab's Play button.
Their identity includes both race and sex: `--voice "high elf/f"`, for example. Omitting the voice retains all
matching candidates for explicit selection; it never chooses a sex or a filename stem. The installed original
`Oblivion - Voices1.bsa` contains INFO `0001C1CD`, response 1, at
`sound/voice/oblivion.esm/high elf/f/ms14_ms14returnhome_0001c1cd_1.mp3`, with its same-stem LIP.
`dialogue audio <archive-or-install> --plugin Oblivion.esm --info 0001C1CD --response 1 --voice "high elf/f"`
resolves that original entry. Mod-plugin ownership uses Oblivion's 20-byte TES4 header as well as the later
games' 24-byte header. Oblivion uses the existing audio transport; its facial animation is not implemented.
The source/index checks are headless; this does not claim an observed Oblivion GUI playback run.

Oblivion Remastered keeps 43,463 voice files one folder below race and sex (OBR-ALTVOICE, 2026-12-17): `altvoice`
(35,151; 34,820 also in the race/sex folder) and `beggar` (8,312; 8,271 also there), none with a LIP. The folder is part
of the voice: `--voice "imperial/m/altvoice"`. A speaker's race and sex never pick it: the Dialogue tab chooses the
race/sex file and lists the speaker's altvoice and beggar copies after it, chosen by nobody, also when the line has no
race/sex file. Which NPC the remaster gives either folder is not read. Any other folder name at that depth is refused,
and 36 more altvoice files, named with an `_alt` suffix or with no INFO (`dremoraf93.mp3`), are not indexed.
OblivionRemasteredVoiceFoldersRetailTests checks the index against an independent Python read of the BSA directories
(TestOutput/matrix-plan-20261116/OBR-ALTVOICE/oracle/altvoice.py).

The Xbox 360 voices of Fallout 3, New Vegas and Oblivion are XMA (XMA-VOICES, 2026-12-17), in three layouts: Fallout 3's
25,815 lines store RIFF chunks data, XMA2, seek; New Vegas's 52,647 fmt (XMA2, tag 0x166), seek, data; Oblivion's
21,639 fmt (XMA, tag 0x165), data, seek. No native preview plays XMA, so the speaker box's payload
(`DialogueAudioPayload.PlayableAsync`) decodes an `.xma` line to 16-bit PCM through FFmpeg, as Explore > Assets
decodes an XMA sound; every other voice stays its own bytes. The box itself still refuses an `.xma` line until the
reworked Dialogue page adopts the decode (a GUI change, held). Xbox360XmaVoicesRetailTests checks that the index
lists every line of the three archives and that 27 sampled lines, found by plugin, INFO, response and voice, decode to
the rate, channels, frames and peak FFmpeg gives outside the app (TestOutput/matrix-plan-20261116/XMA-VOICES/oracle/
voices.py).

Starfield names a voice file by a media number, not by INFO and response: `--media 0x005F6E59` takes the place of
`--info` and `--response` and finds `sound/voice/starfield.esm/genericfemale02/005f6e59.wem`. The number is the WEM File
ID in the response's TRDA. Its low 24 bits are the file's eight hexadecimal digits, and its high byte is a master slot,
as a FormID's is: 0 is the first master, the next is the plugin itself, and 0xFD (medium) and 0xFE (small) are the plugin
too. ⚠ The slot picks the voice folder: the low 24 bits alone repeat between plugins. ⚠ Starfield's responses state no
response number, so it cannot help.

## Notes that followed `dialogue audio-catalog` in the command list

```text
                                #   Both take Skyrim .fuz since 2026-10-24 (DialogueAudioIndex.IsAudioExtension); a FUZ
                                #   never takes a same-stem .lip: its embedded LIP owns the line.
```

Fallout 3 stores its response data (TRDT) in three lengths: 24 bytes, 20 bytes and 16 bytes. A reader that takes only
24 leaves a response stored shorter at number 0, and the catalog then lists its voice file, which is named by the
stored number, as `unmatched-response`. Measured 2026-12-07 on the Steam Fallout3.esm with its voice archives, before
and after the 16 and 20 byte lengths were read (`d6f6519b4`): `unmatched-response` 5,180 then 38, `matched` 39,772
then 44,914, 59,177 rows both times. The New Vegas counts did not change (15 `unmatched-response` and 52,901 `matched`
of 61,330 rows).

The other catalog states in those runs: `unavailable-plugin` is a voice file of a plugin that was not supplied (the
five Fallout 3 add-ons, 14,106 files; the four New Vegas add-ons, 8,384), and `unmatched-info` is a file whose INFO
record the supplied plugin does not hold (116 for Fallout3.esm, 20 for FalloutNV.esm).

Starfield's rows are joined by the media number, and the JSON names it (`mediaId`; the CSV columns are unchanged). A file
of a supplied plugin that no response names is `unmatched-media`. Measured 2026-12-15 on the Steam install, 308,704
voice files, 1,252 of them named by words (`client_added_line_01.wem`) and so `unparsed-name`. With Starfield.esm alone:
229,551 `matched`, 14,735 `unmatched-media` and 63,166 `unavailable-plugin`. Counted outside the app with all six voiced
plugins, 292,248 files have one line and 17 have several. 109,382 of the master's 130,284 lines have a file. The Dialogue
tab does not play them yet.

## Notes that followed `dialogue speak` in the command list

```text
dialogue speak <lip> (--speech-delay S | --master P...) [--time T,...] [--interval S] [-o <dir>]  # Headless speech
                                #   probe (`12466062e`; at least one of --time and --interval): one LIP (a file, or a
                                #   virtual path in --source) on the FO3/FNV preview clock (--cadence 1..1000/s,
                                #   default 60) -> speech-frames.json (stdout without -o); with face parts (--part
                                #   kind=nif, --human-parts; resolved in --meshes or --source) one CPU PNG a sample
                                #   (--size 32..4096). Exit 0, 1, 2 usage, 130. ⚠ The CPU path puts EVERY grid on that
                                #   clock (LipSpeechSchedule.Create): a Skyrim 0x0D .lip decodes but gets no TESV timing.
                                #   --gpu --npc <hex> (`228780b2c`, Windows build): ONE complete New Vegas or (since
                                #   `9d4eef496`) Fallout 3 PC actor at
                                #   ONE --time, ordered --master, a FRESH -o (speech-native.png + speech-frames.json;
                                #   parts, --meshes and --speech-delay refused), portrait-framed (no bounds
                                #   = refused, no full-body fallback), the head moving as below.
                                #   Sequence (2026-12-14): several --time values or --interval S (step * S to the end
                                #   of the queue, the CPU rule, never accumulated) render the same prepared actor once
                                #   per time as speech-native-00000.png..., each a complete capture at its own audio
                                #   time; speech-frames.json then lists frames[] {png, audioSeconds, weights} instead
                                #   of the single audioSeconds/png/weights. One --time output is unchanged.
                                #   ⚑ Original Skyrim (`b4cbe9e20`): <lip> may instead be a .fuz path inside --source (a
                                #   FUZ needs --gpu and --source), exactly one cataloged sound\voice entry, read with
                                #   its own embedded LIP; every --master a Skyrim plugin, none missing; the FUZ's
                                #   plugin, INFO and response must be one winning INFO's
                                #   (ValidateOriginalSkyrimResponse), and --npc must have the FUZ's voice type and be
                                #   the INFO's speaker when it names one (ValidateOriginalSkyrimVoice); the whole grid
                                #   is checked as the dialogue pane checks it (Original Skyrim speech,
                                #   DO NOT RE-INVESTIGATE) and played on the original Skyrim clock, and no head bone
                                #   moves (the report's headTransforms applied: false). Accepted 2026-10-27 on Addvar
                                #   00013255, INFO 0003FF66 response 1 (exit 0;
                                #   TestOutput/skyrim-speech-head-tracks-20261027/parity-qualification.json).
#   ⚑ New Vegas and Fallout 3 speech HEAD MOTION (2026-10-26, `228780b2c`; Fallout 3 since `9d4eef496`; the dialogue
#   audio pane and speak --gpu): the target is BPTD 0x1D's HIGHEST slot of 0..14 with flags & 0x22 (HasIKData +
#   headtracking; the IK list is built AddHead, FNV 0x5E5320 + 0x5AE3D0, FO3 0x58ED20; an unusable winner refuses, never
#   a lower slot; until `9d4eef496` BMT took the lowest, the same part on vanilla, whose only such part is Head), its
#   BPNI IKStartNodeName found ONCE in the assembled skeleton; pitch/roll/yaw (tracks 30-32) are scaled x 2.0 before
#   interpolation (the witnessed fDialogueHead*Exaggeration:Audio DEFAULTS, profile
#   fnv-pc-1.4-witnessed-head-defaults-2.0, never an install's INI), the current values clamped to +-pi/2 (positive
#   FLT_MAX = 0), Euler-converted with half angles -yaw/2, roll/2, -pitch/2 and composed P x S on the posed model-space
#   head, never accumulated (FnvPcSpeechHeadMotion: the PC 1.4 witness traces 004D5570, 0064A100, 00A6E1F0 and 00C66320,
#   rounding not claimed bit-exact). New Vegas or Fallout 3 PC records with every master loaded and a flags-1 LIP only
#   (Fallout 3: ActorSpeechHeadTarget.ResolveFallout3Pc1704 and Fallout3.exe 1.7.0.4's witnessed defaults, Scatter
#   0x62D510, profile fo3-pc-1.7.0.4-witnessed-head-defaults-2.0, no INI override reproduced;
#   docs/formats/fallout3-identity-20261028.md); ⚠ the pane resolves the target uncaught, so a refusal fails the whole
#   speaking-actor preview (the voice still plays). Original Skyrim moves no head bone (its head tracks reach only TRI
#   morphs: Original Skyrim speech, DO NOT RE-INVESTIGATE). Bucket B: ActorSpeechHeadRetailTests (Boone 0x00092BD2).
#   Fallout 3 qualified by the foundation (2026-10-29) on two native 1920 px stills of Lucas Simms (INFO 00017659,
#   response 1) that verify the source and head binding and the requested pose; the mouth and beard, the GUI's audio
#   synchronization and out-of-range playback are open.
#   STOPPED speech in the dialogue audio pane (`4d91991b7`; the NativeSeekRequested it observes is new since the old
#   Shared pin 715bdc576, in Shared bfdccce3): after the stock transport's explicit Stop (NativeStopRequested,
#   SpeechStopped) the actor holds its authored rest pose, never the LIP sample at audio position zero
#   (BethesdaViewerSpeechPose12.TrySample calls ActorSpeechPlayback.Reset once on entering Stop: zero weights, the bound
#   shaped rest, the cursor reset; later stopped frames reuse it). ⚠ The delayed queue at zero is NOT rest: sampling it
#   for a stopped line can draw a nonneutral pose. The intent is ONE ActorSpeechTransportState per audio opening
#   (DialogueAudioControl.Match_Changed creates it, ClearEmbeddedSpeech retires it; a speaker change, a native player
#   replacement (SpeechPlayerReplaced) and a viewer reinitialization keep it), independent of the seek position: a
#   paused zero still samples, and an explicit seek (SpeechSeeked, Seek), even to the unchanged zero, resumes scheduled
#   sampling at once; a duplicate seek at the same position reuses the frame. An already queued Playing cannot undo
#   Stop: ObservePlayback counts playback as resumed only on Playing after THIS Stop has observed Paused (Stop(isPaused)
#   arms it when the native state is already Paused); Opening, Buffering and None neither arm nor resume, and Paused
#   alone never resumes. A native observation (the queued SpeechPlaybackStateChanged, or the audio position callback
#   that PrepareSpeechAsync attaches, on each render-clock read) changes the state only with the Revision captured
#   before the native state is read (Stop, Seek, a resume and Retire each advance it), and a queued Playing that the
#   current session no longer reports is dropped at delivery. Retire is for good: later Stop, Seek and observations are
#   refused, and TrySample detaches and samples nothing. Default-suite synthetic tests: ActorSpeechTransportStateTests
#   StopRejectsOldPlayingUntilThisStopHasObservedPause (a queued pre-Stop observation, Playing before Paused, Paused
#   alone), OpeningOrBufferingDoesNotAcknowledgeStopPause, OldResumeObservationCannotUndoASecondStop (the revision),
#   ExplicitSeekResumesWithoutAPlaybackStateTransition and
#   RetiredOpeningRefusesStopSeekAndQueuedPlaybackWhileReplacementIsIndependent; BethesdaViewerSpeechPose12Tests
#   ExplicitStopRestDiffersFromPausedZeroSeekAndResumeAtTheSamePosition (rest against the delayed zero sample, a seek at
#   zero, a duplicate seek, a resume) and StopBeforeNativeAttachmentSurvivesReinitializationAndRetirementCannotRevive.
#   Committed by the foundation (2026-11-13) with a scoped review
#   (docs/complexity/actor-speech-stop-callable-review-20261113.json) after 55 focused cases (one run that also held two
#   terrain classes) and the portable and Windows Full builds passed; the actual native transport transitions were not
#   exercised and no GUI run is claimed: GUI acceptance of Stop, pause, a same-zero pointer or key seek, Play and
#   resume, source replacement, native recovery and reinitialization and shutdown is open. Open too, by the record:
#   native callbacks report the current state, not the transition, so a rapid Stop then Play whose Paused is never
#   observed may keep the rest pose (no timing rule makes up a Play); the seek notification is gesture intent, not a
#   receipt that the native seek succeeded; a UI Automation same-value set with no ValueChanged and no pointer or key
#   gesture is not seen.
```

## A topic's own fields, and emotion names

- `dialogue topic` prints a topic of Oblivion, Skyrim, Fallout 4 and Fallout 76 as `show` does, from the game's own
  record view, without that view's INFO list (the command prints the INFO records in full below it). Until
  December 16, 2026 it printed New Vegas's rows for every game: an Oblivion topic got Flags, Speaker and Priority,
  which its DIAL does not store, one quest of the many it belongs to (GREETING stores 294), and Response Count 0.
  Fallout 3, New Vegas and Starfield keep the table.
- A response's emotion 7 is Pained in Fallout 3 and New Vegas and Puzzled in Skyrim; 0 to 6 are the same words
  (Neutral, Anger, Disgust, Fear, Sad, Happy, Surprise), and Oblivion has no 7. Read from the name tables of
  Oblivion.exe, Fallout3.exe, FalloutNV.exe, Geck.exe and Skyrim's CreationKit.exe. DialogueResponse.EmotionGame picks
  the words; before it 1,376 lines of Skyrim.esm read Pained in the Dialogue tab, the reports and the CSV.

## Bracketed text in the dialogue commands

The dialogue commands print through Spectre.Console, which reads every table cell and every MarkupLine text as markup
("[" opens a style tag) and does not escape MarkupLine's format arguments. Until `4411d82f9` (package
DIALOGUE-CLI-MARKUP) `dialogue topic` built its Flags cell as the stored byte followed by " [Rumors]" and " [TopLevel]",
so on New Vegas topics 0x000BE414 and 0x00129A25 it printed the topic's rule and then stopped with "Encountered
malformed markup tag at position 15", exit 1 (measured 2026-11-20); EditorIDs, display names, speaker, quest and sound
names, prompts and response text went out unescaped too, so FalloutNV.esm's "[Ask about services]", "[NCR Rep] I'm with
the NCR. ..." or "[SUCCEEDED] ..." could throw or lose their brackets, and a FormID, quest or path typed with a bracket
did the same in `dialogue topic`, `tree`, `player-lines` and `provenance`. Since then a record's text, a file name or a
value the user typed goes through one helper (CLI/Commands/Dialogue/DialogueCliMarkup.Literal: Spectre's Markup.Escape;
null gives an empty cell) and prints as itself: the Flags row reads, for example, "0x02 [TopLevel]", the words the
command always meant. Escaped: the topic table and an INFO's rows of `dialogue topic`, the "Multiple NPCs match" names
of `dialogue npc` and `dialogue player-lines`, the speaker names of `dialogue stats`, the paths and quests typed to
`dialogue tree`, `player-lines` and `provenance`, and the four signature bytes `dialogue provenance` reads from a dump;
the unregistered verify and debug classes take the same change for their paths. The code's own styling ([dim], [red] and
the rest) stays markup, and text without brackets prints byte for byte as before. ⚠ Not changed: every report and file
the commands write, and the other commands under CLI/. A heuristic census of those (a sink is AddRow, MarkupLine,
Markup, new Markup, new Rule or AddColumn; an argument counts as possibly unescaped unless it is a plain literal, an
escaped call, a number, a Format* helper, a hex join or an interpolation of such holes) finds 2,441 sinks in 104 files
outside Commands/Dialogue, 832 of them possibly unescaped, in 87 files: an UPPER BOUND, not read one by one (on the
dialogue folder it flagged 44 sinks where reading found 24, and missed none;
TestOutput/matrix-plan-20261116/DIALOGUE-CLI-MARKUP/measure/census-outside-dialogue.tsv). Not read: whether Spectre
replaces `:name:` emoji codes inside markup text, which Markup.Escape would not prevent. Tests: DialogueCliMarkupTests
(default suite: the helper on "[", "]", "[/]", "[[", "]]", an unknown tag, a lone "[" at the end and a bracketed prompt,
each rendered, with the raw text throwing or rendering differently as the near miss; bracket-free text unchanged; the
Flags cell for five stored bytes; New Vegas topic 0x00105CFE's topic and INFO tables; the shipped program's `dialogue
provenance` with a FormID and a path typed in brackets). The commands have no window, so there is nothing to look at in
the app.

## Notes that followed `lip inspect` in the command list

```text
lip inspect <file.lip> [--json] [--samples]  # One bare LIP's stored weights; never retargets, aligns audio or writes
                                #   a game file (--samples implies --json). Revision 1, compressed LE: a nonzero byte is
                                #   literal, 00 + u16 LE n = n zero bytes (a run may end inside a float). Flags 0x1 =
                                #   FO3/FNV; 0x0D = ORIGINAL Skyrim since 2026-10-24 (TESV Scatter 0x004BBB20): a u32
                                #   stored phoneme count, which must be 16, follows frameCount and startingFrame. A row
                                #   is 16 phonemes + 17 modifiers float32 (132 B) at 30 Hz, timed from the first sample;
                                #   body = 8 (FO3/FNV) or 12 (Skyrim) + 132 x frames == declared size - 16. Any other
                                #   revision or flags, a nonfinite weight or trailing bytes: exit 1. Bounds 5 MiB
                                #   encoded, 64 MiB expanded. ⚠ A Skyrim line is a .fuz ("FUZE", u32 version 1, u32 LIP
                                #   length L, 0 allowed, L LIP bytes, then a RIFF, XWMA in every retail member, whose
                                #   size ends exactly at EOF and which is never located by searching for "RIFF";
                                #   FuzReader, 150,830 LE + SE members, 16 MiB cap): no CLI splits one (the GUI's Inspect
                                #   LIP reads the embedded LIP). Gates: FuzReaderRetailTests (Bucket B; 0x0D witness
                                #   dgintimidatequest__0003ff66_1.fuz: 136 rows, start -4, declared 17,980) and
                                #   LipCorpusTests (Bucket B plus BMT_LIP_CORPUS_ROOT and BMT_LIP_CORPUS_MANIFESTS, else
                                #   skipped). Special Edition's LIP profile is not established.
```

## Quest stages and the Quest picker

Records view, QUST (`8ae410a03`): the Stages section lists each log entry of each stage as the record stores it (INDX,
QSDT, CNAM, the embedded SCHR/SCDA/SCTX), with its flags, log text and result script: the plugin's SCTX verbatim when
present, else the decompiled SCDA labeled Reconstruction (SCDA). Oblivion, Fallout 3 and New Vegas decode with their own
command tables (QuestStageEntryReader, QuestStageEntrySection; Oblivion's stage scripts do not take the INFO route,
which decodes Oblivion bytecode with New Vegas's table: opcode 0x107B is PayFine in Oblivion's table and
IsGreetingPlayer in New Vegas's; an Oblivion INFO's own result script does not take it either, see "Oblivion INFO
result scripts"); a stage with no log entry says "(this stage has no log entry)", an entry without a
script "Result Script: None". Skyrim, Fallout 4 and Fallout 76 keep the index-and-flags list (the flags are the log
entry's QSDT, never the INDX struct's own flags byte), each row followed by its Papyrus fragment (VMAD, since
`de98f8e60`). Since package QUEST-LOG-NESTED each stage row is followed by a row per log entry that has text, "[10] Log
Entry" (or "[10] Log Entry 2" when the stage has several), the CNAM lstring read from the plugin's own .DLSTRINGS: the
decoder now walks the nested log entry array in these three games (fallout4-fallout76.md, "Localized strings in record
views"). Before, the log text was a raw top-level node and the list showed none. A stage whose log entries store
different flags shows each in stored order ("Flags 0x01, 0x00": DBDestroy stage 200, whose first log entry completes the
quest, read "Flags 0x00" as the last one's); otherwise the flags are the last log entry's, as before. The log entry rows
count toward the eight rows up to which a list starts expanded (RecordDetailHelpers.ListSection), so 42 Skyrim.esm, 27
Fallout4.esm and 4 NW.esm Stages lists that opened expanded now start collapsed (MQ103's among them). Measured:
Skyrim.esm 771 log entry texts on 5,220 stages (9 with differing flags; the Special Edition and Xbox 360 masters give
the same rows, the console's ids big-endian), Fallout4.esm 921 on 8,680 (54), NW.esm 230 on 875; every text resolves.
The Quest view (QuestSummaryBuilder) is still Oblivion, Fallout 3 and New Vegas only. Tests: QuestLogEntriesTests
(default suite) and the opt-in QuestLogEntriesRetailTests (every quest's rows on four plugins, each pinned with its
string tables). The three games' INDX is the struct "Stage Index" { index u16, flags u8, 1 byte } and an objective's
text is NNAM "Display Text", an lstring read through the plugin's own string table. Skyrim read both as New Vegas stores
them until `5f52422d3`, so every Skyrim quest showed no Stages list, hence no fragment, and every objective "(no text)";
since then DA15Return shows stages 0, 10 and 200 with their Papyrus fragments and JailQuest's objective 10 reads
"Retrieve your posessions" (the game's spelling). Starfield's schema nests a quest's stages the same way; its quests are
left as they are (not measured). The Skyrim Xbox 360 master stores INDX big-endian (DA15Return's stage 10:
`00 0a 00 00`), read in the record's byte order; Fallout 3's and New Vegas's INDX is read little-endian on PC and
Xbox 360 alike. `show <plugin> <quest> --full` prints the same section. When a load-order view has the owning plugin's
mapping, stage reconstruction resolves SCRO operands against the selected records. An unknown slot keeps the file-local
hexadecimal operand. Stored SCTX is displayed verbatim.

A Skyrim quest's Identity rows read its DNAM "General" since `9e84eaec7`, as the generated schema declares it (Flags
u16, Priority u8, Form Version u8, 4 unknown bytes, Type u32), in the record's byte order: Priority as stored, Flags by
the schema's flag names (the hex under Advanced), Type by xEdit's quest type names (Cited, wbQuestTypeEnum; not read in
TESV.exe; a number past the list shown plain). The four bytes where Fallout 4 keeps its delay are xEdit's Unknown and 0
on every quest, so Skyrim has no Quest Delay row; the Form Version and unknown bytes are not shown, and a row whose
field is not stored is absent, never 0. Before, the rows read New Vegas's DATA, which no Skyrim quest stores, so every
quest showed Priority 0, Flags 0x00 and Quest Delay 0.00, and no Type. Measured on the original, Special Edition and
Xbox 360 masters: 1,811 quests each, every one with a 12-byte DNAM and none with a DATA; the Xbox 360 master's Flags,
Priority and Type equal the PC's on 1,810 of 1,811 quests (CWSharedCombatInfos differs in content). DA15Return reads
Priority 70 and Type None; MQ101 80, Run Once and Main Quest; MS05 60, Start Game Enabled, Starts Enabled, Run Once and
Side Quest. `show` prints the same rows. Fallout 3 and New Vegas keep DATA; Starfield's typed quests read DATA too,
which its schema does not store (not measured, not changed). Tests: SkyrimQuestGeneralTests (default suite: MS05's PC
and Xbox 360 bytes through the window's route, near misses the old DATA read's 0, 0x00 and 0.00 and the Xbox 360 bytes
read little-endian) and the opt-in SkyrimQuestGeneralRetailTests (DA15Return, MQ101 and MS05 on the installed Skyrim.esm
through the load-order selection view); SkyrimRecordViewsTests and the opt-in SkyrimRecordViewsRetailTests for the
stages and objective text. Neither change is looked at in the app window yet.

Skyrim's WEAP, ARMO, PACK and DIAL views and its NPC_ level, hair color and inventory rows (package SK-VIEWS-2; the
original, Special Edition and Xbox 360 masters, one game value) read Skyrim's own layout by the generated schema's
labels; before, they took New Vegas's reading, which looks for labels Skyrim does not use, so every weapon showed Damage
0 (DATA "Base Damage"; Skyrim's is "Damage") with New Vegas's speed, range, critical, clip and requirement rows, every
armor Damage Threshold 0.0 and Damage Resistance 0 (DNAM "DT" and "DR"; Skyrim's DNAM is the rating), every package the
type "Unknown (18)" (the 104 package templates "Unknown (19)") and every topic the type "Topic" with no quest. Weapon
(SkyrimItemProfileFields): DATA value, weight and damage; DNAM type (xEdit's wbWeaponAnimTypeEnum), speed, reach,
ranges, skill (wbSkillEnum), stagger and flags (+12, little-endian on the console); CRDT damage and multiplier, its
effect at +12 in the 16-byte CRDT of the original and console masters and at +16 in Special Edition's 24 bytes (⚠
Special Edition stores a nonzero word at +12 on all 2,484 weapons: an effect read there would be 0x00000001); EITM,
EAMT, template, equipment slot. Armor: the rating is DNAM's stored number over 100 (xEdit's wbDiv(100), not read in
TESV.exe; 2,762 of 2,762 are multiples of 100; the console's DNAM is a big-endian u16, esm-xbox360.md); BODT (12 bytes;
9 original PC armors 8, with no armor type) or Special Edition's BOD2 (8): slots by xEdit's wbBipedObjectFlags, armor
type Light Armor, Heavy Armor or Clothing; race, template, enchantment, armatures and world models. The raw subrecords
(EITM, EAMT, BODT/BOD2, the CRDT tail, CNTO) are read in the record's byte order (SkyrimRecordByteOrder). Actors: with
ACBS flag 0x80 (454 per master) the rows are Fallout 76's "Level (encoded)", "Minimum Level" and "Maximum Level",
unscaled (xEdit divides by 1000; not read), never "Level"; the hair color is the HCLF link (2,657 actors); actor and
template flags stay unshown. `esm actor-details` and the Actor details panel build their Skyrim schema rows from this
view: they gain Schema.Appearance.Hair Color, and leave out its three level rows, which would repeat the unevaluated
SkyrimStoredLevelMultEncoding, SkyrimCalcMin and SkyrimCalcMax they already show (ActorInspector.Schema.cs). Packages
(SkyrimTopicPackageFields, on Fallout 4's row helpers): PKDT by xEdit's Skyrim flag names (bits 4, 8 and 12, which
Fallout 4 names, unnamed), PSDT by xEdit's names (Month 255 "Any" in every package), the combat style only from a CNAM
before the first PKCU (113 packages). Topics: category, subtype, SNAM code, Do All Before Repeating, priority, info
count, quest and branch; ⚠ the subtype is shown as its stored number: xEdit's names do not fit the original master's
values from 20 on (20 is ATCK, xEdit's FlyingMountLand; 73 HELO, xEdit's RechargeExit), and Special Edition stores 18
subtype values under more than one SNAM code, so the SNAM code is the one to trust. A typed Skyrim topic (`show`, the
Dialogue view) takes the same view. GMST DATA takes xEdit's wbGMSTUnionDecider for Skyrim too (1,583 settings, all 4
bytes; the 929 string settings read Skyrim_English.STRINGS: 920 ids it holds, 9 id 0). Measured by the package's
read-only scripts over the three masters (5,961 packages, 15,037 topics, 2,484 weapons, 2,762 armors and 5,118 actors
each). Tests: SkyrimItemProfileTests, SkyrimActorPackageTopicProfileTests and SkyrimGameSettingDecodeTests (default
suite: retail bytes of all three masters, and synthetic variants marked so in the tests) and the opt-in
SkyrimRecordProfilesRetailTests (a digest per record type and pinned records on each master). Not looked at in the app
window yet.

Papyrus script data, VMAD (`de98f8e60`): Skyrim (PC, SE, Xbox 360), Fallout 4, Fallout 76 and Starfield records show
their Papyrus script data under Papyrus Scripts, Papyrus Fragments and Papyrus Alias Scripts on every route of the
records view since `5f52422d3`: a typed record opened from a World Objects list (the list the world viewer uses holds
the typed activators, doors, furniture and the rest) takes the Papyrus rows of the schema record of its FormID, the
lookup the Dialogue tab's INFO panel already uses, and a load-order view's copy finds its rebased twin; before, such a
record showed no Papyrus rows (TrapBladeSwinging01DustFX now shows BladeTrap and TrapHitBase from either route, once,
without the raw Virtual Machine Adapter row; 1,382 ACTI, 5 DOOR and 34 FURN records of Skyrim.esm hold a VMAD; Fallout
4, Fallout 76 and Starfield typed world objects take the same rows, not looked at). The rows are read on demand from the
stored subrecord by VmadReader under the game's own layout (VmadLayout: versions Skyrim 4 and 5, Fallout
4 5 and 6, Fallout 76 and Starfield 6; object format 1 Skyrim only), xEdit's layout (Cited) measured to read 16,133 of
16,133 Skyrim.esm, 13,697 Fallout4.esm, 17,290 SeventySix.esm and 9,044 Starfield.esm VMADs (and every DLC master) to
the last byte. Both object layouts are 8 bytes, so only the object FormIDs tell them apart (Skyrim: 39 of 44,832 outside
the master under the stored format, 36,369 of 44,338 with format 1 forced). Property types 6 and 16 occur in no retail
VMAD and are refused, as is any version or format a game's masters do not hold: the panel then keeps the raw row beside
a 'Not decoded' row with the reason. Fallout 76 PERK and TERM keep a trailing unknown (2 bytes, 37 of 51 PERK). Quest
stage fragments are listed by stage (OURS) and named on the Stages rows ('Papyrus Fragment_5'); a dialogue line's
fragments are rows of the INFO panel and of `dialogue topic`. Object values print as EditorID (FormID) (OURS); script
paths Scripts\<name with ':' as '\'>.pex, Fallout 76 under Scripts\Client\ (OURS, measured on the installs). `show`
prints a second panel 'Papyrus script data'. A record the FormID rebaser cloned (a Skyrim session's selection view, a
load-order entry) reads through the original's source, with every object FormID mapped as the rebase mapped the record;
where that file is closed (`show --load-order`, entries added in the load order dialog) the views state 'Papyrus script
data: not read here: ...' and keep the raw row. Placed references (REFR, ACHR, PGRE, PHZD, NAVM) show no VMAD in any
game: the schema parser does not list them, the records view builds them as placement nodes and `show` answers them
before its renderer chain; that is 6,176 of Skyrim.esm's 16,133 VMADs, 5,650 of Fallout4.esm's 13,697, 6,842 of
SeventySix.esm's 17,290 and 3,659 of Starfield.esm's 9,044. Seen in the app window on November 20, 2026 by scripted UI
Automation looks: DA15Return's scripts, object links and stage fragments and JailQuest's alias scripts on the original
Skyrim.esm, DA15Return read line for line as on the original on the Special Edition master, and on the Xbox 360 master
DA15Return in the console's property order, T03Intro's alias and fragments and WE31Scene; those looks found the two
faults `5f52422d3` fixes (no Stages list, and no Papyrus rows on the World Objects route), whose fix is not yet looked
at. The Fallout 4 and Fallout 76 parts of those looks were inconclusive.

Quest picker (DialogueQuestTopicIndex, `8ae410a03`): a topic is listed under every quest that owns one of its lines,
with only that quest's lines and their count; a line has one quest (DialogueQuestOwnership.EffectiveQuest, the same rule
the viewer filters with), so no line is counted twice. A line's quest is its own QSTI; Skyrim, Fallout 4 and Fallout 76
INFO records have no quest field, so a line attached to its topic takes the topic's DIAL QNAM: OUR rule, not read in an
executable (Skyrim since `b4cbe9e20`, Fallout 4 and Fallout 76 since `8ae410a03`), and the INFO panel says "(from its
topic, DIAL QNAM)" after the quest's name (DialogueRecordDetailBuilder.TopicQuestSuffix; Skyrim's panel shows that row
too since `8ae410a03`; a panel built for a line of another topic, a choice preview, shows none). Starfield is not in the
rule: its typed parse reads no DIAL QNAM, and its picker lists each line under the INFO's own quest, as the viewer opens
it. Quest nodes sort by the name they show; the search under a quest matches the topic name or the lines that quest
shows. `dialogue stats` prints the picker's reach in a "Quest picker (GUI)" table; `dialogue tree -q` prints one quest
as the picker lists it (its topics in the picker's order, each with that quest's lines only, also under Links to; a
linked topic the quest does not list prints in full).

Tests: QuestStageEntryReaderTests, QuestStageEntrySectionTests, DialogueQuestTopicIndexTests and
DialogueQuestOwnershipTests (default suite); opt-in QuestStageEntryRetailTests (New Vegas, Fallout 3, Oblivion) and
QuestPickerCoverageRetailTests (the same and Fallout 4), 7 of 7. The commit was built and tested by the Bethesda session
in its own build clone (at `15f240509` with the Shared pin `883b8248` and its eight packages applied together; build.ps1
-Full -AnalyzerProfile Development, both targets, 0 errors; the default suite 42,316 tests, 32,588 passed, 0 failed,
9,728 skipped), not by the integrator; the Full analyzer profile was not run. The App side (the Records tree, the
picker, the INFO panel) is compiled by no test.
On November 16 the Stages section was read in the app's window for the first time, for New Vegas only and one stage of
one quest: Hard Luck Blues, stage [10], opened through UI Automation on the build below, showed
"Log Entry: Player has quest to check out the East Pump Station." and
"Result Script: Source (SCTX), 1 line: SetObjectiveDisplayed VES34Vault 10 1" (look 02-quest-stages-rows-t11; no key was
sent and no mouse click tried). Nobody has looked at another stage, quest or game, the Quest picker or the INFO panel's
Quest row in the app, and no `show`, `dialogue stats` or `dialogue tree` run of `8ae410a03` is recorded.

Quest view (`806085d2b`): the Records tab shows a QUST record of Oblivion, Fallout 3 and New Vegas as a Quest
view, behind the Quest | Fields switch. Every other game keeps Fields only.

What the view shows:
- The facts: "Start game enabled" when DATA bit 0x01 is set (xEdit's label), the priority and the script.
- Every stage in index order. That is the record's own order (xEdit sorts Stages); it is never a play order.
- Each of a stage's log entries in stored order. An entry shows its log text, or "No log entry". It shows its own CTDA
  as When lines, which QuestStageEntryReader now reads per entry with their CIS1/CIS2. Its QSDT byte shows in xEdit's
  words: Oblivion value 1 "Complete Quest"; Fallout 3 and New Vegas bit 0x01 "Complete Quest" and 0x02 "Fail Quest"; any
  other value shows as its number.
- What the entry's script does.
- Fallout 3 and New Vegas, since `0d970cfa1`: first a "Conditions" section, its count the quest's own stored CTDA (the
  CTDA before its first INDX or QOBJ, as the typed parse scopes them), its row the When lines, one per OR group, in the
  Dialogue tab's phrases. These are the conditions the Dialogue tab showed as a response's quest gate after "<quest> is
  running"; the Records tab showed them nowhere. Fields and `show` (with or without --full) give them too, as the shared
  Conditions section right after Identity, named through the collection's condition context as PACK's are, for Fallout
  3, New Vegas and a memory dump only: Starfield's typed parse would give event and alias conditions as the quest's own,
  so no other game gets the section.
- The objectives; under each, one row per QSTA target in stored order ("Target 1"), the target's name (not a link), its
  own CTDA as When lines and its QSTA flag byte in xEdit's words (New Vegas bit 0x01 and Fallout 3's boolean 1: "Compass
  Marker Ignores Locks"; any other bit or value its number), banded with its objective. Targets and their conditions are
  rows of the Quest view only, not of Fields. Oblivion's view, read from the stored subrecords, shows neither (its
  targets stay in Fields' Targets list); Skyrim, Fallout 4, Fallout 76 and Starfield show no quest condition anywhere.
- Then the speakers of the quest's dialogue (gathered by the app), then the Quest picker's topic count.
- A target's condition whose phrase would name the Speaker or the Listener keeps its compact text, marked raw: nothing
  read from a program says what the Subject or the Target is on a QSTA target (FalloutNV.esm holds 2 such lines,
  Fallout3.esm 6). A target's FormID is a registered FormID property (EsmFormIdPropertyRegistry), so a load-order view
  maps it as it maps every other reference.
- Measured by QUEST-CONDITIONS-GUI's own reader (TestOutput/matrix-plan-20261116/QUEST-CONDITIONS-GUI/measure): the PC
  FalloutNV.esm (245,650,747 bytes) holds 436 quests, 246 own CTDA in 92 quests, 26 stage entry CTDA in 7, 1,469 targets
  and 1,229 target CTDA in 80; the Xbox 360 (2010-8-22) and PS3 (2010-9-5) masters 431 quests, 246 own CTDA, 1,442 and
  1,446 targets, 1,147 and 1,160 target CTDA; the installed Fallout3.esm 192 quests, 247 own CTDA in 79, 241 entry CTDA
  in 15, 355 targets and 272 target CTDA in 26. No master stores a CTDA between a QOBJ and its first QSTA. ⚠ A quest
  that stores no INDX gets no Quest view (87 New Vegas quests with own or target conditions), so its targets show
  nowhere; its own conditions show in Fields. ED-E My Love shows "Conditions, 3", its three GetIsID on one OR line, and
  11 target rows. Tests: QuestConditionsViewTests (default suite) and the opt-in QuestConditionsRetailTests (every quest
  of the PC, Xbox 360 and PS3 masters); the opt-in FNV parity gate strips the typed QUST conditions from its reference,
  as it does for PACK.

What it does is read from the script's SOURCE text, never run, by StageObjectiveCommands:
- It takes the five commands the game's own command table names at their opcodes: SetObjectiveDisplayed,
  SetObjectiveCompleted, CompleteAllObjectives, SetStage and CompleteQuest for Fallout 3 and New Vegas; SetStage and
  CompleteQuest for Oblivion.
- It reads them in any letter case, with literal arguments only, and only when they name this quest.
- A line inside an if block says so; a bare return outside every block ends the read.
- Any other line shows nothing.

Measured on the masters (`806085d2b`'s package logs):
- FalloutNV.esm: SetObjectiveDisplayed 488 (113 inside an if block), SetObjectiveCompleted 247, SetStage 57,
  CompleteAllObjectives 41, CompleteQuest 28.
- Fallout3.esm: 369 (106 inside an if block), 266 (57), 255 (53), 42 and no CompleteQuest.
- Oblivion.esm: SetStage 388, CompleteQuest 7.
- No master has FailQuest.

⛔ A stage's conditions belong to ONE log entry, never to the stage. Oblivion.esm MQ01 stage 10 has three entries holding
0, 1 and 1 conditions.

Not looked at by a person, and not with the display on. On build 35's program our scripted UI Automation looks read it
with the display off, readings only (TestOutput/evidence-20261116/looks/out/26-quest-view-newvegas-v9 and
26-quest-view-oblivion-v9): Hard Luck Blues in Quest mode with its facts (Start game enabled, Priority, Script),
"Stages, 9", stage 10's "What it does: shows objective 10", the Objectives, Speakers and Dialogue rows, Open in the
Dialogue tab selecting "Hard Luck Blues, 24 topics" and Back returning to the Quest view with Forward off, then Fields
with 9 stage rows; Oblivion's Tutorial (MQ01), "Stages, 43", stage 10's three entries, the second "Use the left stick to
move around. The right stick turns you." with "When: IsXBox == 1". `show` prints the stages as before
(QuestStageEntrySection reads no condition); since `0d970cfa1` it prints a Fallout 3 or New Vegas quest's own conditions
as its Conditions section. Nobody has looked at the Conditions section or the target rows in the app.

Every expandable row of the record panel is a PropertyRowExpander since `6d7958b39` (PropertyRowExpansion,
Core/Ui): a chrome-less Button across the row's header line, a tab stop that Enter and Space click, named for UI
Automation by the row's visible text, with ClassName PropertyRowExpander and the ExpandCollapse pattern and its
state-change event; a row's content is built on its first expansion, once, and a row that starts expanded (a quest with
eight stage entries or fewer) is built with the panel. A mouse click anywhere on the header line toggles it, on release,
and the name of an expandable row can no longer be selected or copied with the mouse. Read back on the same build and
quest: twelve PropertyRowExpander buttons; [10] reported Collapsed, Expand opened it, a second Expand changed nothing,
Collapse folded it, SetFocus gave it keyboard focus. Tests: PropertyRowExpansionTests and
PropertyPanelExpanderSourceContractTests (default suite). Built and tested by the Bethesda session in its own build
clone (at `f6c85d836` with the Shared pin `0a7c7b7d` and six packages applied together; build.ps1 -Full -AnalyzerProfile
Development, both targets, 0 errors); the Full analyzer profile was not run.

The Dialogue tab's "Record Details" toggle (under the Player prompt, at the end of every response card and under every
player choice button) is the same PropertyRowExpander since `f0f2efef0`: a tab stop that Enter and Space click,
named "Record Details" (its visible label), ClassName PropertyRowExpander, the ExpandCollapse pattern. Its detail rows
are still built with the conversation and only shown or hidden. A left click on the glyph, the gap or the label toggles
it, on release. One tab stop per panel: a topic shows at most 25 responses, so at most 25 response panels. A detail row
with a link and no value (a Morrowind response's Keywords and found Added Topics) draws its label as the link (OURS,
LinkedSubItemValueRule.LabelIsLink). Since `ffd8b963b` the conversation pane has no Record Details toggle
and no cap of 25 responses: a selected row's one Details expander holds its records ("The Dialogue tab: steps and the
conversation pane").

A record-panel list item whose name is a link draws its value beside the link since `f0f2efef0`, in the value
column as an unlinked item's value: a Morrowind inventory count, a body part id, a DIAL response's text, a faction rank,
a PACK condition line, a DIAL's INFO Records response text (OURS, LinkedSubItemValueRule.ShowsValue, Core/EsmView). A
value that is empty, equals the link text (ignoring case and surrounding white space), or is only the linked record's
own FormID ("0x" and eight uppercase hex digits: Head Parts, AI Packages, Related NPCs, Linked Cells, FACT Members) is
not drawn, and the row is the link alone as before. A value that is only a word of the link text is drawn
("Ring (ring_1)" keeps its count 1). No producer changed: `show` and the reports already printed every one of these
values. Tests: LinkedSubItemValueRuleTests and DialogueDetailsAndLinkedValueSourceContractTests (default suite). Nobody
has read the corrected views back in the app; the faults were seen on build 12 (section
"Morrowind records and dialogue").

A list whose name repeated its section's heading is the heading's list since `38ae81db7`: the heading
folds it and shows the count, named for UI Automation as 'Objectives, 4 items' (PropertySectionLayout; the fold state is
the list's own, folded at more than 8 items as before; 'Related NPCs, 1 item' for one item). A list of more than 100
rows is drawn 100 rows a page under a filter box, Previous and Next (PropertyListPaging, in place of the cap of 1,000
items and its footer row). The rows of a section are shaded alternately, inner rows of an open list
included, the first row under a heading unshaded, re-planned on each open or close (PropertyRowBanding, OURS). Section
titles are level 3 headings. The world map's cell panel keeps its own banding, without inner rows. Nobody has looked at
it in the app. Since `dff7278bb` every list of lines in the Records and Dialogue tabs is banded by one rule (Colors,
code blocks, bands and icons in the Records and Dialogue tabs, below).

The record panel since `8894fb7f9` (PanelRowRules, Core/EsmView; applied by RecordDetailPropertyAdapter.Convert,
EsmBrowserTreeBuilder.BuildProperties, the placement factory and a dump's gap rows; a second pass changes nothing):
under the title a kind line names the record's kind and its editor ID ("Projectile · MineFragProjectile"), and with
nothing selected the panel says "Pick a record in the list to see what it holds." The developer facts (Form ID, Record
Type, a Morrowind INFO's response ids, a placement's file-local FormID, file offset and byte order, Offset, Is Big
Endian), hex-only flags, the hex half of a flags value and the Identity rows that repeat the title or the editor ID move
into one Advanced section, last and collapsed, with Go to Offset. A coded value shows its meaning and keeps its code in
Advanced: a projectile's Projectile Type, an "X" beside an "X Name" when X is a whole number, a top-level schema enum or
flags subrecord (SchemaRecordDecoder.CodedParts, every set bit named) and Morrowind's actor Flags, Services and weapon
Flags (Tes3RecordLabels.FlagsParts); nested schema values stay "Label (n)" and "0x.. [names]", and a code without a read
name stays a number. A drawn link shows the target's name, with the stored text as its tooltip and HelpText; a link the
panel cannot follow keeps the stored text, and one that finds no record opens the InfoBar
"Record {0} is not available in Records." A list shows one count, at the right of its heading ("Used by" with 2 where it
read "Used By (2)"). Values are in Body, Consolas only in Advanced and code; links take the app's own link color since
`0ee12417a` (AppLinkBrush, below; before, the Windows accent's shade). The
kind line's game comes from RecordNamesGame (Core/Ui): a real Morrowind plugin loaded with its game Unknown and its TES3
framing set until `1bf0d2526` (EsmFileAnalyzer read the game from a TES4 header only; it now loads as Morrowind), and
RecordNamesGame answers Morrowind for a TES3 load, so ALCH and MGEF read "Potion" and "Magic Effect". No CLI or report
output changes: `show`, `list`, `esm reports`
and `dmp compare` print Label and Value as before. Tests: PanelRowRulesTests, CodedValueMarkTests, RecordNamesGameTests,
PropertySectionLayoutTests and Tes3RecordLabelsTests (default suite) and Tes3RecordsRetailTests (opt-in). Seen in the
app window on the committed build's program by our scripted UI Automation looks (12-record-panel-nv-v4,
12-record-panel-morrowind-v4 and 12-record-panel-fragmine-v4 under TestOutput/evidence-20261116/looks/out; the same
readings on trial build 29t, -u2 and -u3): with nothing selected "Pick a record in the list to see what it holds."; Frag
Mine's kind line "Projectile · MineFragProjectile", its Projectile Type "Lobber", Flags
"Explosion, Alt Trigger, Can Be Disabled, Can Be Picked Up", its references as links and "Used by, 2 items", above a
collapsed Advanced section holding "PROJ", "0x000043FA", "0x0066" and "2"; the topic "latest rumors" with
"Responses, 266 items" and "Open all 266 in the Dialogue tab". Not looked at by the owner.

The Records and Dialogue browser trees take BrowserTreeViewItemStyle (App/Styles/TabStyles.xaml,
`38ae81db7`): a copy of WinUI's MUX_TreeViewItemStyle from Microsoft.WindowsAppSDK.WinUI 2.3.6
(generic.xaml lines 18958-19137, SHA-256 697c9eb1426a33613982a5bbcc2d383a563206239c3efdd2aae8234377e29c30) whose
selection fill, outline (the selection High Contrast shows) and accent pill start at the row's indentation and stop 16
px short of the item's right end (the root's 4 and the SelectionVisuals grid's 12), clear of the scroll bar, while the
row's click area stays the original's; the count keeps 8 px inside the fill. The eleven edits: (1) the key and
TargetType; (2) the template's TargetType; (3) the root ContentPresenterGrid's Background is Transparent, its margin
the original;
(4) its Padding 0; (5) its BorderBrush and BorderThickness moved off it; (6) a SelectionVisuals grid with Margin
0,0,12,0 holding (7) the SelectionBackground Border at the indentation with the templated Background, BorderBrush,
BorderThickness and CornerRadius and (8) the SelectionIndicator at the indentation; (9) MultiSelectGrid's Margin
0,3,12,5; (10) the seven Background and seven BorderBrush setters of the visual states retargeted from
ContentPresenterGrid to SelectionBackground; (11) since `7b16558d3` the SelectionIndicator's Fill and its Selected
setter read App.xaml's AppSelectionIndicatorBrush, its PointerOver and PointerOverSelected setters
AppSelectionIndicatorPointerOverBrush and its Pressed and PressedSelected setters AppSelectionIndicatorPressedBrush,
instead of WinUI's three TreeViewItemSelectionIndicatorForeground keys: the selection color in Dark and Light and, in
High Contrast, WinUI's own values (Highlight, ButtonText and ButtonText; generic.xaml lines 5302 to 5304). One attribute
is added: the hidden multi-select CheckBox's AutomationProperties.Name. A Windows App SDK update must compare the new
generic.xaml's TreeViewItem template with this copy and carry the eleven edits over
(BrowserTreeItemStyleSourceContractTests pins the first ten, AppThemeBlockSourceContractTests the eleventh), and check
WinUI's High Contrast values of the three indicator keys. Nobody has looked at it in the app.

The record and dialogue trees (`b2ae0291c`): a row of the Records tab's record tree and of the Dialogue tab's picker
tree is a name, a detail and a count in a right-hand column of its own (digits grouped by the display culture; a save
file's rows too), never the count or the editor ID inside the name (before, "Quests & Dialogue (2,358)" and
"(VES34Vault) [Use 32]"). The name takes twice the detail's share of the row, the detail at most 288 px, and the full
name is a tooltip only while the name is trimmed. A record's detail is its identity (its editor ID, or its form ID where
the row shows one), then "Placed n" (the placed references the loaded file holds) and "Used n" (the records that name
it), joined by " · ". A row's accessible name is its name, detail and count in words joined as columns
("Quests & Dialogue, 2,358 records"); the count column itself is Raw to UI Automation, so the count is said once. Under
a speaker's kind row the Dialogue tree's topic rows no longer repeat the kind. Morrowind: Tes3RecordCategories (our
grouping, through ClassicRecordCategories, chosen from the loaded collection since `7f30537b1`: a TES3 load takes it
whatever its game says; a real plugin loaded with its game Unknown until `1bf0d2526`, Morrowind since) gives a plugin's
topics, responses, start scripts
and path grids type rows of their own (Quests & Dialogue > Topics, Responses, Start Scripts; World Objects > Path Grids)
and a response row's detail its topic's name. `b2ae0291c` chose the table by game, so on the real Morrowind.esm, opened
with build 28's program on November 17, it did not take effect ("Quests & Dialogue, 1,206 records" held Books 574 and
Scripts 632 only, World Objects had no Path Grids row, and "Other Records, 27,246 records" stayed;
TestOutput/evidence-20261116/looks/out/25-browser-trees-morrowind-t3). Seen in the window on the committed build's
program (TestOutput/evidence-20261116/looks/out/25-browser-trees-morrowind-v4; the same on trial build 30t, -v1):
"Quests & Dialogue, 27,257 records" with Books 574, Scripts 632, Topics 2,358 and Responses 23,693;
"World Objects, 5,853 records" with Path Grids 1,194; "Other Records, 1 record". Tes3RecordCategoriesLoadTests loads a
TES3 plugin the test writes through the Records tab's calls and Tes3RecordCategoriesRetailTests reads Morrowind.esm
(RUN_BUCKET_B). `stats`: commands-general.md. The Records search reads a row's name, editor ID, form ID and identity,
never the "Placed" and "Used" words and never a Morrowind response's topic name (so a topic's name finds the topic row;
BrowserSearchMatch); it says what it found under its box (for example: 2 records match "latest rumors") or, when nothing
matches, in the tree's place, and no longer on the window's status line; it shows at most 200 matches and then says that
the first 200 are shown; a search cleared while its index is still built is dropped. Both trees: a row menu
(right-click, Shift+F10 or the context key on the focused row) with Copy name, Copy editor ID and Copy form ID where the
row has one (no form ID for Morrowind), Ctrl+C for the selected row's name, and type-ahead (case ignored, the typed
prefix reset after 1 s without a key, a repeated letter cycling, the loading row skipped, the records of an open group
that are not loaded reached). Tested by TreeTypeAheadTests, RecordUseWordsTests, BrowserSearchStatusTests,
RecordKindNamesTests, ClassicRecordCategoriesTests, Tes3RecordCategoriesLoadTests, StatsCommandMorrowindTests,
AppRowAccessibleNameTests and BrowserTreeItemStyleSourceContractTests (default suite). Built and tested in the Bethesda
session's commit build 28 with the package, together with FO76-BATCH-REBUILD and three test files of the Foundation
session (neither committed from that build): 0 errors and no diagnostic on a touched line; the default suite 44,441
tests, 34,443 passed, 0 failed, 9,998 skipped, and the fifteen opt-in groups 0 failed (build-28.log, touched-28.txt,
tests-28-summary.txt). Looked at in the window on November 17 with build 28's program, one UI Automation look each
(TestOutput/evidence-20261116/looks/out/25-browser-trees-<game>-t3): the Records tree's rows in columns with their
counts on Daggerfall ("Quests & Dialogue, 1,733 records", its three type counts summing to it), New Vegas and Morrowind,
the Dialogue tab's picker rows on Oblivion ("A Better Mousetrap, 8 topics"), and on New Vegas the Records search's
status line 1 record matches "Hard Luck Blues". Not looked at: the row menu (UI Automation cannot open it). The search's
nothing-found state read an empty text in the New Vegas look; it is being examined.

## Colors, code blocks, bands and icons in the Records and Dialogue tabs

**The app's own link and selection colors** (`0ee12417a`). Links and selection marks were drawn in shades of the Windows
accent, which the app does not choose: with a dark blue Windows accent, link text measured 1.67 to 2.32 to 1 against the
panels (WCAG 2.2 asks 4.5 for text) and a tree or list row's selection bar 1.51 to 1.82 (3 is asked for such a part).
App.xaml holds the roles per theme, each `App*Color` before its brush: AppLink #99EBFF dark and #003E92 light,
AppLinkPointerOver #99EBFF and #001A68, AppLinkPressed #8AE0FF and #00529E, AppLinkDisabled #5DFFFFFF and #5C000000
(WinUI's disabled text, exempt from the bound), AppSelectionIndicator #60CDFF and #005FB8; in High Contrast the links
take Hotlight, a disabled link GrayText and the selection mark Highlight. AppLinkButtonStyle (BasedOn
DefaultHyperlinkButtonStyle, Foreground AppLinkBrush by ThemeResource) is the implicit style of every HyperlinkButton
without one of its own, and code-built link styles are BasedOn it; 14 WinUI keys are redirected to the roles in Dark and
Light (the HyperlinkButton's four foreground states, the inline Hyperlink's three, the TreeView's and the ListView's
three selection indicator keys each, SelectorBarItemPillFill). The dependency dialog's status icon and panel take
WinUI's caution and success colors through ThemeResource styles (AppCautionIconStyle, AppSuccessIconStyle,
AppCautionPanelStyle, AppSuccessPanelStyle), never a brush read once from the application's resources; the two literal
link colors in code are gone, and the World tab's cell text is a real link that Tab reaches.

⚠ **The theme block is merged LAST** (`7b16558d3`). A ResourceDictionary answers from its own keys, then from its merged
dictionaries, the last declared first, and only then from its ThemeDictionaries (Microsoft Learn, "ResourceDictionary
and XAML resource references": merged dictionaries "are checked in the inverse of the order in which they are
declared"). While the App* block sat in the root's own ThemeDictionaries, AwtTheme.xaml's XamlControlsResources answered
every key WinUI also defines, so no redirect drew: the inline Hyperlink, the HyperlinkButton under the pointer and
pressed, the selection bar of framework-template trees and of every selectable ListView and the SelectorBar pill kept
WinUI's accent shades (#3259A3 and #2A4A88 dark, #121F3A and #182A4D light, measured on pictures of the app); only the
keys the app alone defines reached. The block (Dark 37 keys, Light 37, HighContrast 18) is now the last merged
dictionary of the application's resources, after AwtTheme.xaml and TabStyles.xaml, and the root holds no
ThemeDictionaries. Keep XamlControlsResources (AwtTheme.xaml) declared BEFORE the block. The block holds no
AccentButtonForeground key: merged last it would set every accent button's text in one color whatever the accent fill
(1.80 to 1 on Windows' default dark accent #60CDFF). Not reached by the block: Shared's eight views that merge
AwtTheme.xaml into their own resources (ScanSummaryView, StructuredDetailsView, ImagePreviewControl, MapInspectionPanel,
MapPreviewControl, SettingsView, WorldViewerHost, NativeSceneOverlayStage), whose SelectorBar pill and selection bars
keep the Windows accent until Shared changes, and GridView items, whose keys are not redirected. A Windows App SDK
update must check that every key App.xaml redirects still exists under the same name (AppColorContrast.WinUiKeys).

⚠ **Text drawn in code takes its own element's theme** (`38ef20d29`). A brush read in code from
Application.Current.Resources is the APPLICATION's theme, which is the system's: the app's theme setting sets
RequestedTheme on the content root only. With the app set to Light on a Dark system the code drew WinUI's Dark text
brushes (TextFillColorSecondary #C5FFFFFF, and for the When lines TextFillColorPrimary) on light surfaces, measured at
1.03 to 1.26 to 1 on the look's pictures: the Quest view's stage numbers, "What it does" lines, "No log entry" rows,
facts labels, counts and objective numbers, the Fields panel's labels, and in the Dialogue tab the response numbers, the
short condition lines, the end line and in Details the condition lines, the legend and every row label. Such text now
sets one of five App.xaml styles, each a ThemeResource setter of WinUI's own text brush (AppSecondaryTextStyle,
AppSecondaryBodyTextStyle, AppSecondaryCaptionTextStyle, AppPrimaryCaptionTextStyle, AppSecondaryIconStyle), so it
resolves in its own element's theme and follows a live theme change and High Contrast; Dark is unchanged. A
ContentDialog's popup root does not take the content root's theme either: the load order dialog takes the content root's
ActualTheme after its XamlRoot, as the shortcuts dialog does; the other ContentDialogs still draw in the system's theme.
Kept on purpose (allow-listed): the band fills of the Fields panel and the World inspection still read
TextFillColorPrimaryBrush (invisible rather than unreadable when the themes differ).

The bound and its tests (default suite, strict): AppColorContrastTests holds every stated pair of a role and a surface
it is drawn on at WCAG 2.2 AA (4.5 to 1 for text, 3 for the selection mark), with WinUI's state fills and the bands
composited (140 pairs at `0ee12417a`: the lowest text pair 4.96 dark and 4.99 light, the lowest selection mark 4.70 and
4.05; WcagContrastTests checks the calculator against 21.00 for black on white), the roles and keys of the three theme
dictionaries, the redirects and the styles, and a scan of App.xaml and App/** against contrast-allow.txt (its rule R6,
since `38ef20d29`, a TextFillColor key named in C# under App/: 34 hits in 8 files before the fix);
SelectionRouteContrastTests, AppThemeBlockSourceContractTests, ReplyTextContrastTests, BandTextContrastTests and
CodeSurfaceContrastTests hold the pairs and pins of the parts below. Seen in the app window on November 21, 2026 by a
scripted UI Automation look of the committed program: in the light theme 17 of 17 secondary texts measured from its
pictures at their predicted colors, contrast 5.07 to 14.07 to 1; the dark theme unchanged; links in the theme's link
color. Not claimed: that the app follows WCAG AA as a whole (other screens are not measured); High Contrast was never
seen; the pointer-over and pressed colors are read from WinUI's templates, not seen.

**Scripts shown as code** (`76ed84969`). A script is marked as code where it is made: a quest stage's result script item
(RecordDetailListItem.IsCode), a code block entry (RecordDetailEntryKind.CodeBlock), a SCPT record's source, decompiled
text and compiled hex (ScriptTextEntries), a decoded tree's SCPT SCTX and Morrowind INFO BNAM leaf
(DecodedTreePropertyAdapter.CodeKindOf), and in the Dialogue tab a "Condition N" row (CodeRole.Phrase) and a result
script row with text (CodeRole.Block). A line break alone makes no code block. CodeBlockPlan holds ONE cap: 20 lines for
an inline script (and a SCPT's compiled hex), then it scrolls; a SCPT's source and decompiled text are shown whole. The
App draws a block with CodeBlockView: WinUI's SolidBackgroundFillColorSecondaryBrush with a 1 epx
ControlStrongStrokeColorDefaultBrush edge and corners of 4 (App.xaml's AppCodeBlockStyle), 16 epx right of its label, in
AppCodeFontFamily (Consolas, body size), unwrapped (long lines scroll sideways), selectable in Fields, with a Copy
button on its label row and a Copy menu. In the Dialogue tab's Details only code is monospace; every other value and
FormID link is in the body face. The edge's contrast floor is 2.90 to 1, not 3: in the light theme no WinUI stroke key
reaches 3 to 1 against both the parent and the surface (lowest 2.94; dark 3.75). An Oblivion SCPT's source shows as a
code block in its typed panel (ScriptRecord's "Source Text, 13 lines", seen in the app window on November 21, 2026);
a decoded tree's raw SCTX node (DecodedTreePropertyAdapter) reads "<n bytes>" and is not marked as code, a route
that panel does not draw. An INFO's raw SCTX is the exception: the Records panel reads an Oblivion INFO through its
tree, so that row shows the stored text as inline code under xEdit's name "Result script source" (OB-INFO-SCRIPTS; not
yet looked at in the app). Skyrim, Fallout 4, Fallout 76 and Starfield store fragment names, not source: nothing is
marked.

**Banding, one rule** (`dff7278bb`). Lines that run one under another are banded, the first of each list or section
unshaded; a navigation tree never (the Records and Dialogue picker trees are not banded). A line is a row with its own
parts (a response's speaker, text and short line; a stage's log entry, When and what it does); a heading, a code block
and the folded Details header are no line. The conversation bands by the shown response number (even numbers shaded), so
opening a row changes no other row's shade, and an opened row's replies, topic buttons and end line alternate inside it
from the row's own shade; every other list (Fields, Details' grids and When lines, the follow-ups, the footer's unlocked
topics and loop-back list, the Quest view's stages, objectives, speakers, dialogue rows and facts) goes by visible line
(RowBandPlan). The band is the primary text color at PropertyRowBanding.RowBandOpacity (0.05) in the theme of the
element it is drawn on (BandBrushes; dark #2E2E2E on #232323, light #EBEBEB on #F6F6F6), painted again when that theme
changes. A ListView's band is drawn by an element of the row (the conversation's Border at the row root's index 0, the
Quest view's Border in its item template under an item style of no padding), never by the ListViewItem's Background:
WinUI's default item template binds no Background to its ListViewItemPresenter, and a band set there did not show.
BandTextContrastTests holds text and links on a band and on band and hover at 4.5 to 1 or more (90 pairs, lowest dark
4.61, light 5.18). Code blocks and bands were seen in the app window on November 21, 2026 by scripted UI Automation
looks: the Records tab's Quest view and the Dialogue tab, dark and light theme. Not claimed: real recycling while
scrolling, the scroll at 21 lines, the clipboard and High Contrast.

**Icons, one rule** (`cfb69622c`, ours): an icon appears only where it names a category the row's text does not name, or
a state; never one icon repeated on peers; every icon has words beside it, or a tooltip and a name. The Records tree of
a plugin draws a glyph on its 13 top-level categories only, each its own (RecordTreeGlyphs; Placed References takes the
map pin U+E707, no longer World Objects' globe), none on a type or a record. A save file's tree keeps the glyphs of its
categories and its two top rows and draws none on a changed form or under Global Data (the change type is the first word
of a changed form's detail); two pairs of its category glyphs still repeat. The Dialogue picker draws no glyph; a
topic's type is a word beside its name (PickerTopicKind). A collapsed conversation row and the header's shared line
carry no new-game mark in any game, nor does a row's accessible name; the mark, its words and the legend are in the
opened row's When, in Copy response and in the header's Info note. A reply has no arrow: its text is underlined and in
the app's link color (App.xaml's AppReplyTextStyle, AppLinkBrush by ThemeResource), so color alone does not mark it
(ReplyTextContrastTests: 36 dark and 24 light pairs, lowest 4.92 and 6.15; Windows' accent #0078D4 fails all 60); the
speech check is words only. The Quest view has one Info button on its Stages header, "About Stages", carrying the script
note and xEdit's flag note (QuestSectionNotes); a fact's Info button is named "About <the fact's label>", its note the
help text; Morrowind's choice rule joins the Dialogue header's Info note (DialogueInfoNote). Each Info button is at
least 24 by 24 epx (WCAG 2.2, 2.5.8); the glyph stays 12. The Fields panel expands with the trees' chevrons (Segoe
Fluent U+E76C and U+E70D). Not yet looked at in the app window.

## Accessible names of list and tree rows

Explore and the other tabs (`6a0430820`): a ListView, GridView or TreeView row whose item template has a panel
at its root is named for UI Automation by its data object's ToString. Measured 2026-11-16 (a UI Automation look): every
record tree row read "BethesdaMultitool.EsmBrowserNode", while a node-mode TreeView row whose template root is a
CheckBox with bound Content is named by that text ("DAGGER"); that other lists name their rows the same way is Inferred
from those two. So 21 row types override ToString with RowAccessibleName (Core/Ui), which joins what a sighted user
reads on the row (display name, then detail, joined by one space; columns in display order joined by ", ", empty ones
left out; a status shown only as a glyph by the type's existing description text), built from existing strings only, and
the actor statistics list gets a row record of its own; 22 lists and trees are named this way, 5 already named are
pinned, and RowAccessibleNameRatchetTests fails for a list added without a named row type. The gallery's tile names come
from AutomationProperties.Name, which the Shared ThumbnailGallery sets. Read back in the app on November 16 through UI
Automation on the build below: the first twelve rows of a New Vegas record tree read "Characters (6,285)", "AI (4,247)"
and so on, none a class name; the other 21 lists and trees were not read back, and whether a screen reader speaks the
names as intended is not checked. Built and tested by the Bethesda session in its own build clone (at `f6c85d836` with
the Shared pin `0a7c7b7d` and six packages applied together; build.ps1 -Full -AnalyzerProfile Development, both targets,
0 errors); the Full analyzer profile was not run.

## Reference fields in the Records view

Records view, a typed record shown by reflection (`cfd05cad9`; PROJ, EXPL, MGEF, WTHR and every other type no
presenter, profile or decoded tree covers): a `uint` or `uint?` field is a reference when its name ends in `FormId`, is
one of the panel's 13 legacy names, or is in EsmFormIdPropertyRegistry (the FormID rebaser's list), never the record's
own FormId and never `HairColor`, `FormIdOrType` or `Reference` (ReflectedReferenceFieldRule). It is shown as a name and
a link in References, as every other reference is, and a zero reference is omitted. Before, such a field printed as a
decimal number (Frag Mine: "Countdown Sound 265551"). Sixteen fields of PROJ, EXPL, MGEF and WTHR and a terminal menu
item's SubTerminal change; `show` is untouched. Read back in the app on November 16 on the Fallout 3 Xbox 360 master:
Frag Mine shows Explosion (MineFragExplosion), Countdown Sound (WPNMineTick), Deactivate Sound (WPNMineDisarm) and
Default Weapon Source (WeapMineFrag) as links under References, no row for a zero reference; no other record type was
opened. Tests: ReflectedReferenceFieldRuleTests and PropertyPanelReferenceFieldSourceContractTests (default suite).
Built and tested by the Bethesda session in its own build clone (at `f6c85d836` with the Shared pin `0a7c7b7d` and six
packages applied together; build.ps1 -Full -AnalyzerProfile Development, both targets, 0 errors); the Full analyzer
profile was not run.

A weather's struct fields on the same route show their stored members since `1860a3309` (WeatherStructRows, Core): each
weather struct field (time bands of FormIDs, colors, floats or ambient cubes; a color; cloud alpha; Data; Oblivion's
HDR) is an expandable row with one sub-row per stored member, a FormID linked by its name, and an item of Colors, Cloud
Colors, Cloud Layers or Cloud Layer Alphas shows its stored bands on one line ("Sunrise: R 157, G 172, B 164, A 0; Day:
..."). A member the record does not store has no row, nor has a base band whose FormID is 0 (the reader fills an absent
\0IAD..\3IAD with 0). Before, the route printed the model's record text, in which every absent member was empty: Fallout
3's MegatonFalloutDecay showed "WeatherTimeBands { Sunrise = 434306, ..., HighNoon = , Midnight = , ... }" and
"CloudSpeedLower = , CloudSpeedUpper = ," (Data bytes Oblivion alone reads), and its color items added High Noon and
Midnight values no Fallout 3 record stores; it now shows four linked bands (MegatonFalloutDecaySunriseISFX 0x0006A082
and the others) and eleven Data rows. Data's lightning color shows R, G and B (Data stores no alpha); Data's Flags shows
the stored byte, not the schema's bit names. Every game's typed weather takes the rows (World Objects > Weather); a
schema game's WTHR under Other Records keeps its decoded tree, the CLI `show` is unchanged, and Morrowind has no WTHR.
The band FormIDs rebase in a load-order view (EsmFormIdPropertyRegistry names ImageSpaceModifiers), so a later plugin's
weather links its own bands. Not distinguished: a cloud layer's Speed V (Fallout 3, New Vegas) and Speed U (Oblivion)
show 0.00 where the record stores no axis, and Directional Ambient is the DALC cube's computed mean. Measured
(TestOutput/matrix-plan-20261116/FO3-WEATHER-STRUCTS/measure): Fallout 3 PC and Xbox 360, byte for byte the same, 27
weathers each, 17 storing \0IAD..\3IAD, UrbanOvercast01Intro01 \1IAD alone, 9 none, none a fifth band; New Vegas PC 63
weathers, \4IAD High Noon on 27 and \5IAD Midnight on 3. Tests: WeatherStructRowsTests,
WeatherStructRowsSourceContractTests and WeatherImageSpaceRebaseTests (default suite), WeatherStructRowsRetailTests
(opt-in: MegatonFalloutDecay and the band census of the installed Fallout3.esm). Not yet looked at in the app window.

A projectile field its stored DATA does not hold is absent, never 0 (`a15c6671a`): Rotation X/Y/Z and
Bouncy Mult are null in the model when the PROJ DATA is the 68-byte block (every Fallout 3 projectile; 19 New Vegas 2010
PC and 17 2022 PC records), decided by the stored length, never the game. The Records view lists no row for them, `show`
prints them only when stored (an 84-byte DATA storing 0.0 still shows 0.00), the reports never had such a column, and
ProjEncoder writes a 68-byte DATA for a record without them (before: 84 bytes, 16 zero bytes the source never held).
`esm semdiff` follows one generic rule: when the shorter side's registered layout is a prefix of the longer side's, the
longer side's extra fields are listed with `-` on the shorter side, whichever side comes first (before, with the shorter
side first, they were missing); 26 pairs have such layouts: PROJ DATA 68/84, three CTDA and three XCLL pairs, XCLC,
XLOC, LGTM DATA, CAMS DATA, IDLE DATA, seven EFSH DATA pairs, NAVM DATA, QUST DATA, ARMO DNAM and BMDT, PACK PKDT and
PKPT, WEAP VATS (counted by the package's script over the 408 registrations). Tests: ProjectileAbsentFieldsTests,
PropertyPanelAbsentValueSourceContractTests, NewTopLevelEncoderTests (default suite); ConsoleListOrderRetailTests
(opt-in: the Fallout 3 Xbox 360 and Steam masters' 52 projectiles hold none of the four, New Vegas Xbox 360's 94 all
four, asserted and passed on the Bethesda session's build 20, the opt-in group 8 of 8). Measured there with the command
line (TestOutput/evidence-20261116/19-evening-cli/out-b20, proj-*): `show` of a New Vegas projectile prints
"Rotation X:  0.00" to "Bouncy Mult: 1.00", of a Fallout 3 one none of them, and `esm semdiff` with the Fallout 3 side
first lists BouncyMult and RotationX/Y/Z with - against New Vegas's 1, 0, 0 and 0. Nobody has looked at it in the app.

## The Dialogue tab: steps and the conversation pane

**A step in the Dialogue tab** (`ffd8b963b`): every place the tab shows is a `DialogueStep`
(Core/EsmView/Dialogue/DialogueStep.cs): the topic, the prompt its entry point computed, the INFO it came from, the
selected response, the filters and the entry (picker, record link, reply, topic button). The navigation history holds
the step, so Back and Forward restore the player's line and the selection. The player's line follows
`DialogueStepRules.Draw`: Skyrim keeps its authored-wording rule; Morrowind draws a line for a Regular Topic and for
every Choice step, whatever its parent's type (DIAL type, not the folded TopicType); Oblivion, Fallout 3 and New Vegas
draw none for DATA kinds 2, 4, 5, 6, 7 and a GREETING, and keep the line for kind 0 and for kinds 1 and 3 (not read:
kind 1 holds INFOGENERAL and GOODBYE), except that a step entered through a reply from a player-side topic (kind 0 or a
greeting) is the player's line whatever the target's kind (replies into Combat, Detection and Radio topics come only
from topics of the same kind in the masters); which kinds the player picks is measured from the masters' topic names and
reply links, not read from a program; Fallout 4, Fallout 76 and Starfield keep the line (kind not read). A step whose
topic no longer resolves says "This step is no longer in the loaded file." and never draws the old topic. A record link
into the tab pushes one history entry (the link's origin). Selecting a response keeps the step's line. On a real
Morrowind plugin the step's Morrowind arm (a greeting has no player's line) is reached since `1bf0d2526`: the load
carries Morrowind (before, DialogueGame, the records' Game, was Unknown, so a Morrowind greeting showed its topic's name
as the player's line, "Player: Greeting 5"). On Morrowind.esm the opt-in Tes3GameIdentityRetailTests finds no player's
line for "Greeting 5" (Greeting), "Hello" (Voice), "Intimidate Success" (Persuasion) and "A1_6_AddhiranirrInformant"
(Journal), and keeps it for "latest rumors" and "little advice" (Regular Topic) and for every Choice step (passed in
build 39); nobody has looked at it in the app window.

**The conversation pane** (`ffd8b963b`): the Dialogue tab is picker | conversation | speech. The
conversation draws a topic's responses as rows of a virtualized list with no cap (ResponseRowPlan, planned in the
background; every row of Hello's 3,260 and New Vegas GREETING's 5,300 is reachable). A collapsed row shows its number,
speaker, at most three lines of what is said, and ONE short condition line (ConditionShortForm, OUR mechanical rule,
said once in the count's Info tooltip: the condition the fewest shown rows hold, ties to the first stored; an OR group
by its first member and "or n others"; a Morrowind journal line without its entry; then "and n more"; no line when no
condition is named in words). Selecting a row opens it, lightly: its text whole, one Play button where the tab plays
voice, its replies and topics, and one collapsed Details expander with everything else (emotion and flag words, the full
When list with its states and the legend, follow-ups, the stored rows; no More flyouts). The count reads "N responses";
the order is named in its Info tooltip where it is ours (merged, the dump's, the file's chain, and since `3750972a5`
story order or the file's order in the story-order games: When a response is said, below), otherwise never for one
plugin. A When line every row shares is said once in the header ("Every response: ..."), with no new-game mark: since
`cfb69622c` neither the header's shared line nor a collapsed row carries one (nor a row's accessible name); the mark,
its words and the legend are in the opened row's When, in Copy response and in the header's Info note. The speech column
(Morrowind, Fallout 3, New Vegas, Skyrim with a voice source; under the conversation below a tab width of 1,116, and
from 1,236 down to 1,116 the topic list and the speech column narrow first, so the first window keeps it beside) holds
the speaker head and lip sync player. A Morrowind row offers Play only when its INFO names a voice file (SNAM; DIAL type
Voice alone in the masters) and plays that file as audio only, with no speaker head, lip sync or actor, naming both
places looked when the file is missing (`f1b734913`, MorrowindVoiceLine, DialogueAudioControl.ShowVoiceLineAsync: the
PC's Data Files\Sound\<SNAM> MP3, else the Xbox discs' .wav above Data Files, console-builds.md). Morrowind rows say
when they are said from what the INFO stores (Tes3ResponseWhen): the filters as xEdit's
labeled pairs, journal conditions with the entry's text, Dead and Item counts, `Choice n: "..."` (every text stored for
the number: OUR reading of R2), xEdit's function names; the operator characters follow the measured table (R1 not read)
and every such line's tooltip says so; Not ID to Not Local stay in script terms. The CLI (`dialogue topic`) passes no
Morrowind context and prints what it printed. A Skyrim INFO's DNAM is read as its Shared INFO
(DialogueRecord.SharedInfoFormId); its row says its lines are stored in another response. Rows hold no selectable text:
a row menu copies the line (exactly as stored) or the response (with the full When lines), and Ctrl+C copies the
selected line. The picker's search says under its box how many topic rows match ("N topics match "rumor""), counting a
topic once under each quest, or each speaker when browsing by NPC, as the tree shows it; when none matches it says so
where the rows would be ("No topics match "zzz". Check the spelling or try fewer letters."), and an empty box shows
neither. F1 lists a "Record and dialogue trees" group: Ctrl+C copies the selected row's name, letters go to the next row
whose name starts with them, Shift+F10 opens the row's menu.

**The actors offered for a Fallout 3 or New Vegas line** (`81bb29d26`; FalloutDialogueSpeakers, DialogueVoiceTypes).
The speech column chooses an actor for a line only among the actors the INFO itself declares, and only when the line's
voice file leaves exactly one of them: the subject of its mandatory GetIsID (a group of that one member, read
positively, not in an OR group) and, when its local ANAM names another actor, that actor too. A shared voice alone
never chooses: without a declaration the box offers every actor of the voice. A declared spawn point whose traits,
inventory and model all come from one leveled NPC list (nested lists followed, every hop a physical winner) stands for
that list's actors; one that keeps its own inventory or model stands for itself. The voice search adds the ANAM actor's
voice beside the INFO's own speaker test (DialogueVoiceTypes.Anam): the game's line chooser never tests ANAM, but files
the line under the ANAM actor's voice. Measured on FalloutNV.esm and Fallout - Voices1.bsa (December 14, 2026): of the
lines whose one required GetIsID character and differing ANAM actor have different voices, 192 hold their files in the
ANAM actor's voice only, none in the GetIsID actor's only, and 2 have none; 167 of the 192 are ending slides the
narrator reads (GetIsID Narrator), filed under the slide subject's voice, so the ANAM actor is not always the voice
heard. The box chooses the named speaker on 171 of them (146 ending slides) and offers no actor on the 21 ending slides
that name a creature. 67 New Vegas lines require one spawn point drawn from a leveled list, directly or through a
template actor (vGOMCashier 00160802 reaches LVLN vGOMEncMuscle 0011D9D7 through vGOMVarMuscleGen 0011E52D); before,
60 of them offered no actor and the other 7 every actor of the line's voice. Examples: the Tops Promoter (INFO
0x001258B7, GetIsID spawn point 0x0012512A drawn from LVLN 0x00125131; the file is in maleadult08 only, so
VStreetTopsPromoter03 0x00125127 is chosen, though its ANAM VStreetTopsPromoter02 is MaleAdult01Default) and the Tops
goon (INFO 0x00129838, GetIsID VTopsBodyguardGoon2 MaleAdult08, ANAM VTopsAmbushGoon1 MaleAdult03, the file in
maleadult03 only). Near misses: ANAM against GetIsID read as ambiguous chose no actor; GetIsID overruling ANAM searched
MaleAdult08 alone and found no file. Tests: FalloutDialogueSpeakersTests and DialogueVoiceTypesTests (default suite,
synthetic), FalloutDialogueSpeakersRetailTests (opt-in, the Steam New Vegas master).

**Fallout 4's shared lines and button texts** (`74d14a717`). Since then the Fallout 4 extractor reads DNAM and RNAM
(fallout4-fallout76.md, "Fallout 4 scenes as data"), so the Fallout 4 topic view changes in three ways without any
window code changing. An INFO with DNAM and no NAM1 reads the shared note ("Its lines are stored in another response
(shared info)") instead of the missing-text note, and its Details' lead rows gain "Lines stored in {id}" (6,113 INFOs;
Fallout4SceneWindowChangeTests test 13); when the transcriber's subtitles CSV holds a line for such an INFO, the
subtitle is shown as before (ResponseRowPlan tries it first for a Fallout 4 INFO; Skyrim keeps the shared note first).
The 845 Fallout 4 INFOs that store both their own NAM1 text and DNAM keep their words, and their Details gain "Lines
stored in {id}" too (00056895 and the four phase 2 player INFOs of scene 000A183C; whether that row should show beside a
row's own lines is for a later Fallout 4 package, F4-2, to decide). A step that takes its prompt from an INFO takes the
RNAM button text (DialogueStepRules.SpeakerGreeting; DialogueViewerHelper.ResolvePlayerPromptText and
ResolveTopicDisplayText), so a Fallout 4 topic's player line and picker labels can show the button text where they
showed a response text (test 14). The same PromptText now fills the conversation's player-choice buttons
(DialogueViewerHelper.ResolvePromptText through ResolveTopicOwnText, SingleFileTab's ChoiceLabel and
DialogueConversationBuilder.CreatePlayerChoiceButton), the Details "Prompt" row of the 12,513 RNAM INFOs where the
prompt differs from the step's player line, `dialogue player-lines` (a Fallout 4 topic with RNAM counts as having a
player line and prints without --include-promptless), version tracking's TrackedDialogue.PromptText
(SnapshotCache.SchemaVersion 5), `dialogue topic`'s Prompt row, dialogue.csv's PromptText column, the GECK dialogue
report's Prompt and Player lines and the Dialogue tab's search over prompts. Fallout 76's DNAM and RNAM reach the same
places since December 15, 2026 (fallout4-fallout76.md, "Fallout 76 dialogue"; not looked at). Seen in the app window on
November 20, 2026 by a UI Automation look
(TestOutput/evidence-20261116/looks/out/35-record-views-f4-scene-b40r): a Fallout 4 row reading "Its lines are stored in
another response (shared info)" and "Lines stored in" in its Details; the RNAM button texts were not looked at.

Since the fix pass after look 27, selecting a row refills two rows, the one closed and the one opened
(DialogueSelectionPlan.RowsToRefill), and the footer under the list is redrawn only when its state changes (the pick
row, the end); what does not depend on the selection (the chain's replies, the parent topic's replies, the loop-back
topic list with its buttons) is read once per step. Before it every selection rebuilt the footer, for a Morrowind
greeting row the whole loop-back topic list, and on Morrowind's Greeting 5 (1,409 responses) opening a row took 17 ms at
steps 4 and 5 and 6,701 ms at step 40 (look 27, chain v5, on trial build 31t's program;
TestOutput/evidence-20261116/looks/out/27-conversation-morrowind-v5). The app's log says "[Dialogue] Footer <end> (pick
row <bool>) drawn in <ms> ms" each time the footer is drawn. The picker is 340 px wide (280 at least), the conversation
at least 520 px. Details says each stored fact once: "This response" shows its lead rows only when its stored rows do
not say them, "This step" only the rows the response's do not hold, and no Offset row when the load carries no offset.
"This step" holds the step's own record since `93b3fa885` (DialogueStepRules.StepRecord): a reply's prompting INFO (an
INFO of another topic), or the step's source when it is one of the responses the step shows under its filters; else the
topic's DIAL rows. Before, a step opened from the quest picker took its topic's first INFO before any filter, so under
one quest of a shared topic "This step", and the footer of a topic with no shown response, named another quest's line:
New Vegas's Hard Luck Blues > GREETING showed INFO 0x000A471E of Chris Haversam's Dialog with its VMS01 condition (seen
in the app window on November 20, 2026); it now shows the DIAL's FormID 0x000000C8, Priority 90 and Expected Responses
5300 (the whole topic's INFO count). Measured on the installed masters: New Vegas's GREETING holds 209 quests and 5,300
INFOs, the first stored of Chris Haversam's Dialog; Fallout 3's 107 and 2,542, the first of MS06Fin; Oblivion's 294 and
3,743, the first of SE36. Fallout 3 and Oblivion take the same rule; Skyrim and Fallout 4 lines take their topic's
quest, so by quest a topic keeps its first line. In every game a topic opened under Browse by NPC whose first INFO is
another speaker's now shows the DIAL rows. The DIAL's Quest row names the step's quest when the topic's quests hold it
(Fallout 3 and New Vegas: QuestOrder; a DIAL with no QuestOrder: its one stored quest), else there is none; with no
quest filter only a topic of one quest has the row; under the step's quest it equals the response's Quest row, so
Details says it once, under "This response". Oblivion's reader keeps a topic's first quest only, so a shared Oblivion
topic has a Quest row only under that quest. The step itself (history, Back, Forward) is unchanged. Tests:
DialogueStepPickerSourceTests and DialogueStepRecordSourceContractTests (default suite). Not yet looked at in the app
window.

⛔ The GUI passes Morrowind's dialogue to DialogueResponseWhen.CreateContext; the CLI must not, or `dialogue topic`
output changes. ⛔ The short line's rule counts EQUAL lines (ResponseListLayout.LineKey), never ranks by meaning. ⛔ A
Morrowind topic's kind is its DIAL type (`Tes3DialogType`): TopicType folds Greeting, Voice and Journal onto 0.

Not looked at by a person, and not with the display on. On build 35's program, the committed one, our scripted UI
Automation looks read it with the display off, readings only, no picture as evidence
(TestOutput/evidence-20261116/looks/out/27-conversation-{morrowind,newvegas,oblivion,widths,keyboard}-v9): Morrowind's
Greeting 5, "1409 responses", 40 steps down opened in 11 to 17 ms from the eleventh step on but once 37 ms (step 19),
the footer drawn four times, and the app closed in 1.4 s; New Vegas's GREETING with the header line "Every response:
Hard Luck Blues is running" and row 6 opened with its replies and its Details (the When lines and the legend);
Oblivion's Heirloom, "3 responses", no speech column, its first row's Details holding "Anger 100"; the speech column
beside the conversation in windows of 1,920 and 1,366 px and none at 1,150; the keyboard: the "Play this response"
button, the list's three F1 rows, Details Collapsed, then Expanded.

Since `aa1b37a4c` the tab logs its own time for each selection, step reset and teardown (Debug;
DialogueTimingLines): "[Dialogue] Selection <closed> to <opened> handled in <ms> ms, idle after <ms> ms; rows realized
<n>; opened rows realized <n>" (the handler's own work, the two refills and the footer, then the time from the same
start until the window's thread was idle again, written when it is). A step reset writes "[Dialogue] Step reset:
released <n> footer elements, <n> loop-back buttons; <n> selections, <n> footer draws since the last reset". The tab's
teardown writes "[Dialogue] Tab torn down: <n> rows, <n> loop-back buttons held; <n> selections handled in all".
Read from the app's own debug log on build 36's program with the display on (November 17, look 27 morrowind-long, chain
x4): 402 selection lines over 400 selections down Greeting 5, the handler's median between 1.9 and 3.1 ms throughout, 53
selections of 50 ms or more (the first 499 ms, the later ones at most 119 ms), the lines written late (the last of them
22 s after the walk, when the window had gone idle), 2,354 loop-back buttons released at the step reset, the window
closed in 2.5 s and the dispatcher's shutdown 1.9 s.

Since `789f54fd7` the footer's two topic lists, the topics the responses unlock and the loop-back list, go through one
rule (DialogueFooterList, Core): a list of at most ten topics (DialogueFooterList.InlineLimit) is drawn as before, its
heading and one choice button per topic; a longer one is ONE collapsed Expander whose header and accessible name are the
heading with the count ("Topics you can pick next (our reading of the topic list): 2,355 topics"; AutomationId
Dialogue.LoopbackList, and Dialogue.UnlockedList for the unlocked topics), whose rows are made the first time it opens,
into a ListView of at most 400 epx with no selection, so only the rows near its viewport are realized. Ten is ours: ten
rows of a list row's 40 epx minimum fill the 400, so a shorter list would not scroll. Each row holds the same choice
button as before (its words, link style, "Visited", "No INFO", its id and Click), out of the Tab order: Tab reaches the
Expander, Enter or Space opens it, Tab enters the list, the arrows move, Enter or Space opens the topic; a row's
accessible name is its words in display order (DialogueFooterChoice). The opened row's own unlocked topics and
Morrowind's named topics are unchanged; the Expander closes again at a step reset, a theme change or Show Editor ID. The
step reset's "<n> loop-back buttons" now counts the inline buttons or the rows the opened list holds realized (0 while
it was never opened); two lines give the topics: "[Dialogue] Footer list <Loopback|Unlocked>: <n>
topics, <collapsed|inline>" when it is drawn and "[Dialogue] Footer list <kind> opened: <n> topics, list made in <ms>
ms" when it first opens. Before, Morrowind's loop-back list put 2,355 buttons in the window after any selection, every
one a Tab stop and every one visited by a UI Automation walk. Not measured when committed: how many rows are realized
and the time to open; not known: whether an arrow key at the inner list's last row moves to the outer list. Tests:
DialogueFooterListTests, DialogueTimingLinesTests and DialogueFooterListSourceContractTests (default suite). Not yet
looked at in the app window.

Open: what keeps the window's thread busy. On a 400-step run down Morrowind's Greeting 5 on trial build 36t's program
with these lines (display off; TestOutput/evidence-20261116/looks/out/27-conversation-morrowind-long-v10), the handler
stays near 2 ms (the median of its 402 lines 2.1 ms, of each later hundred 1.8 to 2.3 ms), and the 51 selections of 50
ms or more are the footer's redraws (102 in the run); but the window's thread stays busy: the lines, written when it is
idle, came in two bursts, the first two at once and the other 400 at 13:52:56, 18 s after Close was asked; at the close
the step reset released a loop-back list of 2,355 topic buttons, and the UI dispatcher's shutdown took 20.3 s. So the
rise the earlier runs on trial build 34t measured through UI Automation (-v8b: from 18 ms at step 50 to 70 ms at step
300; -v8c: an exit 28.8 s after the close) is not the handler. Candidate, not measured: the loop-back list, every topic
of the orphan group as a button (2,355), added to the footer again at each change of its state and laid out. Since
`789f54fd7` that list is one collapsed control (above); whether it was what kept the thread busy is for the next long
run to say.

## When a response is said (Oblivion, Fallout 3, New Vegas)

Each response card of the Dialogue tab shows WHEN it is said (`f4d95153f`): its conditions as plain lines,
one line per condition group, the record names as links that open the record ("Stage of Den of Thieves is 24 or more").
The phrases are OURS, keyed by the function's name in the game's own condition table (ConditionPhrases); a function the
table does not name, a parameter the game's table does not class as a FormID, or a Run On other than Subject or Target
keeps the compact text the record details show, set in Consolas. "Speaker" is Run On Subject and "Listener" Run On
Target, our reading of Run On in dialogue; an implicit Run On is the Subject, as ConditionDescriber reads it (Oblivion's
CTDA has no Run On word: its Target is type bit 0x02). The count above the cards reads "N responses"; the
"Alternative response N:" labels are gone, except in Morrowind, whose list and cards stay as before
(ResponseListLayout).

For Oblivion, Fallout 3 and New Vegas the first lines are the response's QUEST GATE: "<quest> is running" (the INFO's
own QSTI: Oblivion as OblivionDialogueExtractor reads it, Fallout 3 and New Vegas the record-local quest, never the
quest the parser links by EditorID), then the quest's own conditions (the QUST's top-level CTDAs). Each line starts with
its state (holds, does not hold, play decides), and a new-game mark reads "Said at a new game", "Not said at a new game"
or "Depends on play": since `cfb69622c` in the opened row's When with its words and the legend (and in Copy response and
the header's Info note), never beside the speaker of a collapsed row or on the header's shared line. The mark judges the
response's quest gate and its own conditions, each an
AND group; it does not say which response the game picks. Each condition is three-valued against NewGameState
(Core/EsmView/Dialogue), per game: True, False, or Unknown when the plugins do not decide it. Conditions combine as
ConditionDescriber groups them (a condition with the OR flag joins the next; the groups are ANDed): the GECK's
documented convention, not read in a game's program. A NEW GAME here is OURS: the plugins as stored, before any script
runs (so a quest another quest's script starts at once is not running): every quest at stage 0 with no stage done and
not completed, no objective completed or shown, the quests whose QUST DATA flags carry bit 0x01 (xEdit's
"Start game enabled") running, every global at its stored GLOB FLTV value. A quest variable is Unknown (no plugin stores
a start value), and so is every quest function on a quest not in the load order.

The gate's source: New Vegas READ in its Xbox 360 MemDebug program of 2010-8-22 (TESTopic::GetMatchingInfo tests each
quest group before any of its responses; that the flag it tests means "running" is INFERRED there); Oblivion and Fallout
3 OURS, taken from that read and the editors' documentation, their programs not read for this.

The rules judge only a speaker the DATA establishes: Fallout 3 and New Vegas the INFO's ANAM; every game of the three a
condition group whose one member is GetIsID on the Subject, read positively, not in an OR group; otherwise no speaker,
and every speaker function is Unknown. The card header's speaker, which the parsers fill by heuristics, is never judged;
the GetIsID line that names it is hidden only when the established speaker is the header's. The speaker's facts come
from its base record (SNAM factions and ranks, RNAM race, CNAM class, VTCK voice type, NPC_ ACBS flags bit 0x01 female,
CNTO inventory), each only for a condition run on the Subject (ActorStartFacts); OURS: a non-member's faction rank -1
(the editor's documented value), a creature's GetIsRace and GetIsClass 0 (a CREA stores neither), a creature's GetIsSex
Unknown, and any leveled list in the inventory that answers makes every GetItemCount Unknown. A Fallout 3 or New Vegas
speaker that names a template (TPLT) answers each function from the record that supplies its template group (since
`73440c1f2`, package ACTOR-TEMPLATE-FLAGS; before, every template-dependent fact was Unknown). Skyrim, Fallout 4,
Fallout 76 and Starfield show the plain lines, no gate and no mark. `dialogue topic` prints the same lines (+ holds, -
does not hold, ? play decides) and an "At a new game" row from the same Core result.

**Template groups (Fallout 3, New Vegas).** New Vegas's program copies a group of data from an actor's template only
when the record's ACBS template flag for that group is set, and copies nothing when the record names no template:
TESNPC::CopyFromTemplateForm (Xbox 360 MemDebug 0x824461A0) tests template bit n before group n's copy. The new-game
marks answer each actor function from the record that supplies ITS group (ActorStartFacts.Template, filled by
LoadOrderStartFactsReader through Core/Actors/ActorTemplateResolver, the chain the Actor details show, called, not
copied; the rules classes' GroupOf):

- GetInFaction, GetFactionRank: Use Factions 0x004 (TESActorBaseData::CopyFactionList 0x822CDAC0, clear, then add each
  template entry). Read by one reader.
- GetIsRace, GetIsClass: Use Traits 0x001 (pFormRace at TESNPC+0x120 and pCl at +0x140). Read by two readers.
- GetIsSex: Use Traits 0x001 (ACBS flag 0x01 set to the template's flags AND 1). Read by two readers.
- GetIsVoiceType: Use Traits 0x001 (TESActorBaseData::SetVoiceType 0x822CCFA0). Read by one reader.
- GetItemCount: Use Inventory 0x100 (TESContainer::CopyComponent 0x822D23F0, free, then duplicate); the leveled-list
  rule applies to that inventory. Read by two readers.

Every block is guarded by TESActorBaseData::GetTemplateUseFlag (0x822CCA38, bit n of the u16 at +0x1A);
GetLeveledTemplateInHierarchy (0x822CCB20) ANDs the flags down the TPLT chain to the first non-actor form, the per-group
walk; TESCreature's copy (0x82436C78) makes the same calls under bits 0, 2 and 8 (each read by one reader). The two
readers are the package's decompile and its review's, with the PDB's names. Fallout 3 is OURS, taken from New Vegas's
program (Fallout 3's program was not read; xEdit's wbDefinitionsFO3 labels agree). A group whose flag is clear, or a
record without a TPLT whatever its flags, answers from the record itself; a set flag follows the TPLT until a record
clears it, and that record answers. The group stays Unknown when the chain reaches a leveled list (LVLN, LVLC: the game
picks an actor when one is placed), a missing record (a template in a plugin that is not loaded), a cycle, a record
without ACBS or flags, a template of the wrong type, or more than 16 records; so a templated creature whose traits end
in a leveled list stays open for GetIsRace and GetIsClass, though every creature answers 0. GetIsID and GetIsCreature
never depended on a template. Two of those Unknowns are where the program decides: a cycle (it warns, clears the
template and keeps the record's own data) and an intermediate template with its flag set and no TPLT (it returns at once
and that record's data stands); neither occurs in either master. The facts are read once per Dialogue tab load and per
`dialogue topic`, not cached.

Measured 2026-11-20 on the installed masters (TestOutput/matrix-plan-20261116/ACTOR-TEMPLATE-FLAGS/tools/measure.py,
whose "today" mode reproduces the earlier counts 8,603 / 4,431 / 10,213 exactly): New Vegas 2,573 of 3,816 NPC_ and
1,150 of 1,578 CREA name a template; 60 NPC_ and 43 CREA with flags 0x0000; 529 NPC_ without Use Factions; NPC_ chains
end in an LVLN 459 times for Use Factions, 649 for Use Traits, 555 for Use Inventory; the longest walk 10 records; no
TPLT names a missing record. Fallout 3: 986 of 1,647 NPC_ and 446 of 533 CREA, 8 and 2 with flags 0x0000, NPC_ chains in
an LVLN 212 (Factions), 267 (Traits), 227 (Inventory). Of the conditions on a templated speaker, all Unknown before,
1,264 of 1,287 are decided now in New Vegas (1,138 of them GetIsVoiceType in quest conditions) and 808 of 812 in
Fallout 3. The marks move for 147 New Vegas INFOs (139 to said, 8 to not said) and 36 Fallout 3 INFOs (32 to said, 4 to
not said), pinned by NewGameMarksRetailTests (the counts are given below, with the stored order). More lines move than
marks: 247 New Vegas responses (264 lines) and 283 Fallout 3 responses (343 lines) have a When line whose truth changes,
and 86 and 210 keep their mark with a reason that now names another line. Examples: 0x12954A "Get you a drink?" is said
at a new game for its Bartender, and Fallout 3's Sawbones line 0x0198D5 the same; Doc Mitchell (NPC_ 0x104C0C, TPLT
0x0A060F DocAATEMPLATE, flags 0x0000) keeps his own factions, so New Vegas's chooser (Which response New Vegas says,
below) no longer offers "Get you a drink?" for him. Tests: ActorTemplateGroupRulesTests (default suite, both games: each
function against its own group with a near miss, Use Traits alone through a leveled template, two-hop chains, a leveled,
missing, cyclic and wrong-type template, a creature chain, GetItemCount's leveled rule on the supplying record, GetIsID
and GetIsCreature unchanged). Not yet looked at in the app window.

When two or more shown responses have the same quest block, line for line and state for state, it is shown once above
the cards under "For every response here:" and each card shows only its own lines; each card's mark still counts the
block (`dialogue topic` prints the shared block once under the count). The owner's example, Oblivion.esm, Heirloom
(0x00035680): its responses' quest, Newheim's Flagon, stores QUST DATA flags 0, so `dialogue topic` on the Bethesda
session's build 20 prints the shared block once under "For every response here:" ("- Newheim's Flagon is running" and
two lines play decides) and each of the three responses
"Not said at a new game. Not true at a new game: Newheim's Flagon is running." (the reason line
Dialogue_NewGame_ReasonFalse, "Not true at a new game: {0}.";
TestOutput/evidence-20261116/19-evening-cli/out-b20/dlg-oblivion.out.txt; the retail test asserts the three marks and
reasons). Since `ffd8b963b` the Dialogue tab says a block every shown response shares in the header's one
short line "Every response: ..." and lists it whole in a selected row's Details, with the row's own lines;
`dialogue topic` prints as before.

For New Vegas no order among responses is claimed. Its rows, as every game's before story order (below), stand in stored
order: since `f4d95153f` a stable sort on InfoIndex alone (DialogueInfoOrder), equal keys in the parse order; before it,
Fallout 3 and New Vegas topics with more than 16 responses could show in an unstable order (every Fallout 3 and New
Vegas INFO of a plugin carries InfoIndex 0). The owner's ruling of November 17, 2026: the rows are read in story order,
by quest stage, earliest first, never in the order the game TESTS them; for New Vegas that is not built yet. The order
the game tests them in is read for New Vegas and, since `3a947814d`, carried as data (the next section); no screen shows
it. Which response the game then says is READ in the same program (TESTopic::GetMatchingInfo) and, since `0e79d94ef`,
decided in Core as data that no screen or command shows (Which response New Vegas says, below): the first passing
response wins; a passing response with the Random flag (0x02) joins a pool instead, and the run ends at the first
passing non-Random response or a Random End response (0x20), after which one of the pool is picked. Nothing of this is
read for Oblivion or Fallout 3. Measured on the Steam masters by the opt-in NewGameMarksRetailTests, which asserts the
exact counts: Oblivion 19,278 INFOs, 219 said, 10,368 not said, 8,691 depending on play; New Vegas 23,247 INFOs, 8,742
said, 4,439 not said, 10,066 depending on play (8,603, 4,431 and 10,213 before `73440c1f2`: Template groups, above);
Fallout 3 22,327 INFOs, 3,626 said, 5,169 not said, 13,532 depending on play (4 of 4 passed when `73440c1f2` was built).
Nobody has looked at it in the app.

**Oblivion's story order** (`3750972a5`; DIALOGUE-STORY-ORDER, package STORY-OB). Oblivion's Dialogue tab lists a
topic's responses in STORY ORDER. Story order is OURS: no part of Oblivion.exe was read for it, and the order the game
tries its responses in is not read. A response's key is the earliest stage of its own quest (the INFO's QSTI) at which
its stage tests can hold, on the quest's stored INDX stages plus 0 (QuestStageScales; Oblivion's read from the stored
QUST records, since the schema parser fills no typed quest): the conditions grouped as the app groups them
(ConditionGroups.Split), a group counted only when every member is a stage test on that quest (GetStage or GetStageDone
by name from Oblivion's table, never against a global), its stages the union of its members', the counted groups
intersected. GetStage `==` is exact, `>` and `>=` lower bounds, `<`, `<=` and `!=` upper bounds; GetStageDone(q, n)
bounds nothing when it can hold with n not done (`== 0`), and gives the stages from n on when it holds only with n done
(`== 1`). A line whose counted groups are all upper bounds keeps key 0; a group set that leaves no stage gives no key
(StageKey). Nothing is regrouped: a SLICE is one quest's lines of one speaker (the speaker the row shows; the lines
whose speaker is not named form one slice per quest), and each slice's lines are reordered only among the places they
already hold, so quests and speakers keep their places (StoryOrder). In a named slice: the lines without a key stored
after every keyed line first (in reverse stored order), then the keyed lines by key (equal keys in stored order), each
keyless line stored between keyed ones right after the keyed one stored before it, then the keyless lines stored before
every keyed line. In a slice whose speaker is not named, only the keyed lines are ordered, among their own places; a
line without a key keeps its place. A topic of one row, a topic where no shown line has a key, a memory dump and every
other game keep the source's order; so does a big-endian master, whose QUST records are not read
(QuestStageScales.BigEndianQuests): it keeps the earlier order and note. Oblivion's Xbox 360 master is little-endian, so
that gate does not hold it back; story order on it is not measured. The owner's example, Heirloom (0x00035680):
0x00002E56 (no stage test), 0x00002E5A (GetStage == 33), 0x00002E91 (GetStage == 0) read 0x2E91, 0x2E5A, 0x2E56. The
count's Info tooltip begins "In story order (ours): each person's lines by the quest stage they need, earliest first. A
line that needs no stage of its own quest goes first if the file has it after the staged lines, last if before them, and
otherwise stays after the line before it." (the first sentence alone where a slice whose speaker is not named holds a
key, since its keyless lines keep their places); a list where no shown line has a key keeps the file's order and says
"In the order the file stores them: no line here can be ordered by its own quest's stages.". Where the order was
arranged, the opened row's Details opens with its place in the file ("1st of 3 in the file.", tooltip "The order the
file stores them in. How Oblivion orders them is not read."), and Copy response ends with it; the place is in the
topic's WHOLE chain, with that chain's count, counted before any filter (a speaker, a strict quest) and before a
Morrowind Choice step's split (DialogueStoredChain.WholePlaceOf): under SE12, GREETING's row 1 (0x00078975) reads "679th
of 3743 in the file.". Where nothing was arranged, or the whole chain is not known, no such line is drawn (the row
number says it). New Vegas and every other game keep their notes. The header (quest, player's line, speech challenge),
the footer's unlocked topics and which response a step opens read the stored order (DialogueStoredChain,
DialogueHeaderFacts, DialogueFooterFacts). `dialogue topic`, `dialogue tree`, `dialogue npc`, the GECK and CSV reports,
`esm reports`, `export scripts`, `dmp to-esm` and every JSON output keep the stored order. Measured on Oblivion.esm by
the design's script (TestOutput/matrix-plan-20261116/DIALOGUE-STORY-ORDER): 1,915 (topic, quest) units of two or more
responses, 919 with a key, 624 changed (3,519 rows moved, 150 exact reversals); the app reads the 72 CTDT subrecords of
Oblivion.esm as no condition, and the package's own reader with the app's reading counts 918 keyed and 622 changed
(3,515 rows moved); of the 918, 785 take the tooltip's two sentences and 133 the first alone, and every one of the 624
lines without a key in a named keyed slice (506 stored after, 87 before, 31 between the staged lines) stands where the
second sentence says (TestOutput/matrix-plan-20261116/STORY-OB/tools/ob_story_print.py checks each on the output order).
The stage scales of a FormID listed twice are the record listed last (after a merge the only one). Of the 35 Oblivion
units the design re-scored by hand, the rule gives the order met in play in 18, keeps a stored order that was right in
7, is wrong in 4 and cannot tell in 6; the known misses are GREETING under SE12 (Haskill's "At this time, you have
enough to go on", 0x00078975, comes first though it is met mid-quest) and TG08Blind (the Gray Fox's "Don't you have
something to do?", an upper bound only, before "I see you got my message"). Default-suite tests: StageKeyTests,
StoryOrderTests, DialogueStoryChainTests, DialogueStoredChainTests, DialogueHeaderFactsTests, DialogueFooterFactsTests,
QuestStageScalesTests, OrdinalsTests, ResponseRowPlanTests and DialogueStepRulesTests (the story-order facts),
DialogueTopicStoredOrderCliTests and GeckDialogueTreeStoredOrderTests (the stored order kept); opt-in
OblivionStoryOrderRetailTests (RUN_BUCKET_B=1). Seen in the app window on November 20, 2026 by a UI Automation look
(TestOutput/evidence-20261116/looks/out/33-story-order-t1-oblivion-b40r3): Heirloom in the order above, its count's
tooltip with both sentences, row 1's Details line "3rd of 3 in the file." and row 3's "1st of 3 in the file." with the
tooltip above; GREETING under SE12 opening with Haskill's line at "679th of 3743 in the file."; Jensine's row 1 at "10th
of 10 in the file.".

**Morrowind's story order** (`e27751012`; package STORY-MW). Morrowind's Dialogue tab lists a topic's responses in STORY
ORDER. Story order is OURS: no part of Morrowind.exe was read for it; the order the game tests the responses in is read
(Morrowind rules 1, 3 and 4: the walk takes the first that passes, in the merged order of MW-MERGE-ORDER) and is shown
in each response's Details ("The game tests this response 3rd of 9."). A Morrowind INFO has no quest, so a SLICE is one
speaker's lines: the actor the ONAM names, else the stored ONAM id the row shows (case ignored), else "Speaker not
named". A line's key is the earliest entry of the journal its slice tests most (ties: the first stored line that tests
it, then the name) at which its Journal filters can hold (Tes3JournalKey): SCVR type '4' with an INTV, operators '0' to
'5' as =, !=, >, >=, <, <= (Morrowind rule 9), each filter a hard AND, the scale the merged journal's entry indexes plus
0 (QuestStageScales.ForJournal, read from the tree the tab shows); a line whose filters are all upper bounds keeps
key 0. A named slice's lines are reversed, then the keyed lines go by key (equal keys in that reversed order) and each
line without a key stays right after the keyed line before it in the reversed order (at the front when none is); a named
slice with no key is reversed too when the topic holds a key elsewhere; a slice whose speaker is not named orders only
its keyed lines among their places. Nothing is regrouped: each slice keeps the places it holds. A topic where no line
tests a journal keeps its order and the earlier note. Measured on Morrowind.esm alone: 1,373 topics of two or more
responses (journals aside), 822 keyed, 727 change, 8,104 rows move; "Speaker not named" lines without a key keep their
stored places (6,268 such lines in 229 keyed units, 0 moved). Example: "filthy lizard" reads, for each of Ethys Savil,
Favel Gobor and Urven Davor, the insult (no key), the telling-off (journal 1), the agreement (15). The count's Info
tooltip begins "In story order (ours): each person's lines by the journal entry they need, earliest first. A line that
needs no entry follows their next line in the list, or comes first if it is their last." The Details line names the
response's place in its topic's whole chain (a Choice step's rows: their places in the topic), and says "The game tests
..." only when every master the opened file names is loaded (StoryOrderRules.OrderIsRead over Tes3PluginMasters, the
TES3 header's MAST list, read when the tab is filled): Tribunal.esm alone, a partial list the game never walks, gets
"3rd of 3 in the file.". The merged-order note says the placement is Morrowind.exe's (read), the copy a later file is
compared with inferred, and deleted responses left out ours. The CLI, the reports and every export keep the merged
order. Tests: Tes3JournalKeyTests and MorrowindStoryOrderTests (default suite), the opt-in
MorrowindStoryOrderRetailTests. Not yet looked at in the app window.

**The original Skyrim's story order** (`21eb52a51`; package STORY-SK). The original Skyrim's Dialogue tab lists a
topic's responses in STORY ORDER. Story order is OURS: no part of Skyrim's program was read for it. A Skyrim INFO stores
no quest: its quest is its topic's QNAM (DialogueQuestOwnership.TopicQuestFor), its stages the QUST's INDX (an unsigned
16-bit index, read from the stored records since the schema parse fills no typed quest), its key as Oblivion's
(StageKey). A slice is one speaker's lines (the speaker the row shows: the first of a positive GetIsID and ANAM in the
record's order); in a named slice the keyed lines go by key (equal keys in stored order) and each line without a key
stays right after the keyed line stored before it (at the front when none is); a slice whose speaker is not named orders
only its keyed lines. Nothing is regrouped. Measured on Skyrim.esm: 2,757 topics of two or more responses, 837 keyed,
164 change, moving 920 rows (the package's reader, which takes the speaker from ANAM too; the design counted 922).
Example: MQ204PaarDragonrend3Topic (0x000556CD) reads Paarthurnax's stage 140, 180, 190 lines in that order. The count's
Info tooltip's second sentence is "Their other lines each stay right after the line of theirs the file has before it, or
first.". The Details line names the place in the topic's whole chain: "The game tests this response 1st of 3." for
Skyrim.esm alone (TG03Hellos under Maven Black-Briar: "The game tests this response 13th of 16."), on Skyrim rule 2:
with Skyrim.esm alone, Skyrim walks a topic's responses in the file's order (read in TESV.exe: one array per topic in
load order; Skyrim.esm stores no PNAM; DIALOGUE-SYSTEM-RE L3-SK, read by both readers); with Update.esm or a DLC loaded
the line is the file's, "1st of 3 in the file." (how the app's merge compares with the game's PNAM placement is not
read). Skyrim Special Edition, which the app reads as the same game, is told apart by its QUST records' form version
(44; the original's are 43 or less, measured) and keeps the stored order: story order is not measured there. A
big-endian master keeps the earlier order too. The CLI, the reports and every export keep the stored order. Tests:
SkyrimStoryOrderTests (default suite), the opt-in SkyrimStoryOrderRetailTests. Looked at in the app window on November
20, 2026, before `a37848f25`, by a UI Automation look
(TestOutput/evidence-20261116/looks/out/33-story-order-t1-skyrim-b40r3,
TestOutput/evidence-20261116/looks/TRIAGE-b40r.md, cause C1): story order did not reach the window, which showed
MQ204PaarDragonrend3Topic in FormID order with the note that no line could be ordered (the next paragraph).

**The window's route for Skyrim: the load-order selection view** (`a37848f25`; package STORY-SK-WINDOW). The Dialogue
tab reads a Skyrim plugin opened WITHOUT load-order entries, Skyrim.esm alone included, through the load-order selection
view (LoadOrder.GetSelectedViewAsync, LoadOrderSelectionView.FromParsedSources; with a Skyrim entry the view throws,
since only Fallout 3 and New Vegas entries carry SelectionEvidence; Fallout 3 and New Vegas take the view only with a
load-order entry, Oblivion and the other games never). Its records are copies the FormID rebaser made: a copy's own
TreeSource and Descriptor are null and its stored bytes are its RebasedOrigin's. Until `a37848f25` QuestStageScales read
only the copy's own, so in the window no Skyrim line had a key (every topic kept its order with the note that no line
could be ordered) and Special Edition could not be told apart; since then it reads the origin's stored subrecords and
form version (`ReadSubrecords() ?? RebasedOrigin?.ReadSubrecords()`, as RecordScriptData and OblivionWorldObjectFields
read a copy; a QUST INDX is a stage index, not a FormID, and is not mapped), so Skyrim.esm opened alone shows
MQ204PaarDragonrend3Topic's lines for stages 140, 180 and 190 in that order, row 1 reading "The game tests this response
3rd of 3.", and a Special Edition master keeps the stored rows. The view also rebuilds each topic's order from PNAM
(SelectedDialogueViewBuilder): responses PNAM leaves unordered now keep the stored order (DialogueInfoOrder) instead of
FormID order; PNAM links still order. Skyrim.esm, Fallout3.esm and FalloutNV.esm store NO PNAM (0 of 31,465, 22,327 and
23,247 INFOs), so before the fix the view showed every topic of those masters in FormID order while its note called it
the file's order (CWMission04PrisonerTopic put "Thanks again.", 0x00015C73, first); the stored order changes in 671 of
Skyrim.esm's 2,757 topics of two or more responses and, where Fallout 3 or New Vegas take the view, in 497 of
Fallout3.esm's 1,942 and 337 of FalloutNV.esm's 1,748 (each master counted alone, by the package's reader and again by
its review's). Update.esm stores PNAM on all 102 of its INFOs (56 nonzero). Across plugins an overriding response with
no PNAM in its topic goes after the earlier plugin's responses (RecordCollection.MergeList appends a later plugin's
winners, and every Fallout 3 and New Vegas INFO has InfoIndex 0): 11 topics with Fallout3.esm and BrokenSteel.esm, 2
with DeadMoney.esm and 1 with HonestHearts.esm differ from the master's own place (0x0001EDC2 among them); where the
game keeps an override is not read. The same order reaches the CLI's load-order views: `dialogue tree` with a load
order, `esm reports --load-order` with its GECK dialogue tree report (in dialogue_links.csv the rows of one inferred
link can change order), `show`, `esm actor-details`, `esm terminal-graph` and `dialogue speak` capture. Not changed:
Oblivion, Morrowind, Fallout 4, Fallout 76 and Starfield (no selection view in the Dialogue tab), Fallout 3 and New
Vegas opened alone, the CLI without a load order, and the ordering issues and dialogue_ordering.csv, which still list
FormIDs. Tests: SkyrimStoryOrderWindowRouteTests (default suite: the view built as the window builds it, from a quest
record served from stored bytes and topics whose FormIDs run against their stored order) and SkyrimStoryOrderRetailTests
(opt-in, Skyrim.esm's view built the same way; 6 of 6 passed when `a37848f25` was built). The window since this fix is
not yet looked at.

**Fallout 3's story order** (`dabf68cba`; package STORY-FO3). Fallout 3's Dialogue tab lists the KEYED responses of each
quest-and-speaker slice in story order. Story order is OURS: no part of Fallout3.exe was read for it, and the order the
game tests its responses in is not read. The key is Oblivion's (StageKey) on the INFO's QSTI quest and its typed stages;
in every slice, named or not, the keyed lines go by key (equal keys in stored order) into the places the keyed lines
hold, and a line without a key keeps its own place (the design's evidence for moving one is thin). Measured on
Fallout3.esm: 2,590 (topic, quest) units of two or more responses, 281 keyed, 64 change (580 rows). Example:
MQ04BettyTLReminder (0x000C8027) reads Betty's stage 15, 25, 35, 45 lines in that order. Of 22 re-scored units, 2 are
right, 1 stored right, 3 neither and 16 cannot tell. The count's Info tooltip reads "In story order (ours): each
person's lines that need a stage of their own quest are put earliest first; the others stay where the file has them.".
The Details line is "1st of 4 in the file." with the tooltip "The order the file stores them in. How Fallout 3 orders
them is not read.", the place in the topic's whole chain (GREETING under MQ03: "1332nd of 2542 in the file."). A
big-endian master keeps the earlier order. The CLI, the reports and every export keep the stored order. Tests:
Fallout3StoryOrderTests (default suite), the opt-in Fallout3StoryOrderRetailTests. Looked at in the app window on
November 20, 2026 by a UI Automation look (TestOutput/evidence-20261116/looks/out/33-story-order-fallout3-b40r2):
MQ04BettyTLReminder in story order with its row 1 Details line "4th of 4 in the file.", as the package predicts (the
look's own comparison was faulty and failed: TestOutput/evidence-20261116/looks/TRIAGE-b40r.md, cause C2), and Amata's
three rows as stored, "1st of 3 in the file." to "3rd of 3 in the file.".

## The order New Vegas walks a topic's responses (New Vegas rules 1 to 3)

Read in the game's Xbox 360 MemDebug program of August 22, 2010 (DIALOGUE-SYSTEM-RE L1-NV/A/READ.md, checked in
L1-NV/A-verify/VERIFY.md, "RULES for the app (New Vegas)"), word for word:

- New Vegas rule 1. **Group order.** "A topic's responses are tried quest group by quest group, highest quest priority
  first (QUST DATA byte 1, unsigned; a group without quest counts as -1); ties keep the DIAL's QSTI order, then quests
  met only on INFOs in load order. Read by both readers (the sort); the fact that it runs at load: Read by one (this
  reader). STATE: each quest's priority (static unless a script changes it, not read)."
- New Vegas rule 2. **Order inside a group.** "PC master: file order (no PNAM); console: after the PNAM-named previous
  response (0 = front). Read by both. STATE: none at play."
- New Vegas rule 3. **Linked responses.** "Each INFC (with its INFX) in the DIAL under a QSTI adds a response from
  another topic into that group's walk at index INFX (negative, missing or past the end = the end); INFCs that name no
  INFO, or an INFO already in the group, are dropped. Read by both (writer, drop, insert); INFX = index Read by one.
  STATE: none at play."

Evidence as the app states it (DialogueRuleRef, the weakest part): rule 1 read by one reader (the sort confirmed by a
second; that CompileFilesTask::ThreadProc runs SortQuestsOnAllTopics at load read by the second reader alone, VERIFY
"Q2-3 REFUTED"), rule 2 confirmed by a second reader, rule 3 read by one reader (INFX = index; VERIFY "New readings": a
repeated INFC id moves the later index onto the earlier entry and drops the duplicate).

Since `3a947814d` BMT lays the walk out as Core.EsmView.Dialogue.Rules.NewVegasWalkOrder, from DialogTopicRecord's
QuestOrder (every QSTI, in order, each once) and InfoLinks (each INFC with the QSTI before it and its INFX), which the
plugin DIAL parser now keeps (before, only the last QSTI was kept and INFC and INFX were not read). Inside a group a
response is placed by its PNAM as TESTopic::InsertInfo places it (none: the end; 0: the front; a response of the group:
after it; one not in the group: the front; that the lookup is within the group is inferred). "No PNAM" is the PC
master's case (0 of 23,247); the PC story DLCs carry PNAM on every INFO: DeadMoney.esm 2,151 of 2,151 (1,022 PNAM 0,
1,128 naming an earlier response of the same group, 1 naming an INFO not in the file; measured again November 17,
TestOutput/matrix-plan-20261116/NV-ORDER/measure/dlc_pnam.py, out/dlc_pnam_deadmoney.txt), HonestHearts.esm 1,238 of
1,238 (701, 536 and 1), OldWorldBlues.esm 1,620 of 1,620 (822, 798 and 0), LonesomeRoad.esm 667 of 667 (491, 176 and 0)
(the package's review, review/dlc_pnam_check.py); no PNAM there names a response of another group or a later one, so the
inferred within-group lookup never decides, and the INFO not in the file is the read "not found: to the front" case.
OURS: an INFC before any QSTI belongs to no group and is dropped (all 18 of the master's name no INFO); a repeated INFC
without INFX keeps the earlier index (none in the master); a topic one of whose quests is not loaded (a DLC opened
without its master) is not laid out and keeps its stored order. Not modeled: deleted INFOs, which the game skips (the
master has none). NOT READ: the walk across plugins (an override DIAL's QSTI and INFC, a later plugin's INFOs): the
merged records are walked as BMT loads them (for the master file only).

Where it shows: nowhere. The Dialogue tab, `dialogue topic` and `dialogue tree` keep the stored order and do not list
the linked entries; the GECK and CSV reports and `dmp to-esm`'s DIAL writer write what they wrote before. Seen in the
app window on November 20, 2026 (TestOutput/evidence-20261116/looks/out/33-story-order-newvegas-b40r): New Vegas's
GREETING under Hard Luck Blues in stored order, with no story-order note and no file-place line in a row's Details.
Since `0e79d94ef` the chooser walks the entries (WalkOrder.Entries, each entry's Index its "tested nth" place) to decide
which response is said (the next section); the reading order by quest stage is not built for New Vegas.

Measured on November 17, 2026 on the installed FalloutNV.esm (245,650,747 bytes, SHA-256 50991d36...;
TestOutput/matrix-plan-20261116/NV-ORDER/measure/nv_order_census.py, out/census.txt): 18,215 DIAL, 9,493 with INFO
children, 23,247 INFO (none deleted), 436 QUST (none with a priority above 127); 138 DIAL with two or more QSTI quests;
67 topics whose INFOs hold more than one quest; 2,625 INFC (2,433 with an INFX; 175 name an INFO already in the group;
18 come before any QSTI); 2,432 linked entries walked in 1,791 topics (2,206 of them in 1,789 topics of DIAL type 0
without the Rumors flag), no INFO walked twice in one topic; the walk differs from the stored order in 1,841 topics, in
53 without counting the linked entries (the verifier's 53); the priority sort changes the order of the groups that hold
responses (in creation order: the QSTI list, then quests met only on an INFO) in 14 topics (on the QSTI list alone, in
13: DoctorAddiction 0x000963C4 in, 188ClayThoughtsHow and VDialogueTheStreetSS1Fem01Wooo out; the package's review):
GOODBYE 0x000000D4, DoctorMedical 0x0001DCEE, DoctorMedical33YES 0x0002284E, DoctorMedical66YES 0x0002284F,
DoctorMedicalNO 0x00022852, DoctorMedical99YES 0x00022853, DoctorAddictionNO 0x000963C1, DoctorAddictionYES 0x000963C2,
DoctorSupplies 0x000B7615, DoctorRadiationNO 0x000BE412, DoctorRadiationYES 0x000BE413, DoctorRadiation 0x000BE414,
188ClayThoughtsHow 0x000EC2B4, VDialogueTheStreetSS1Fem01Wooo 0x00151817 (in 6 of them the walk also differs from the
stored INFO order: TestOutput/matrix-plan-20261116/NV-ORDER/measure/out/the_53_and_14.txt). The opt-in
NewVegasWalkOrderRetailTests asserts these counts and pins GOODBYE: 277 entries, 3 linked, VDialogueCrimsonCaravan's
(priority 56) response 0x0014B274 walked at index 39 (stored index 63; the QSTI order without the sort, index 212).
Default suite: NewVegasWalkOrderTests, DialogueRuleRefTests, NewVegasRowOrderTests and DialogTopicWalkFieldsTests.

## Which response New Vegas says (New Vegas rules 4 to 9 and 13)

Read in the game's Xbox 360 MemDebug program of August 22, 2010 (DIALOGUE-SYSTEM-RE L1-NV/A/READ.md, checked in
L1-NV/A-verify/VERIFY.md, "RULES for the app (New Vegas)"), word for word:

- New Vegas rule 4. **Quest gate.** "A group is tried only while quest flag 0x01 is set (Start Game Enabled at load; set
  by StartQuest, SetStage unless 0x02 without 0x08; cleared by StopQuest) and the quest's own conditions pass for
  (speaker, player). Read by both. STATE: per quest the running bit, stage, variables, objectives."
- New Vegas rule 5. **Per-response tests, in order.** "Deleted forms skipped; Say Once a Day: skip if this speaker has
  it in its dated list; CheckCondition: Say Once (0x04) with the said byte set fails; flags-2 0x10 needs player
  Intelligence at or below the threshold, 0x20 fails when at or below it; then the conditions. Read by both. STATE: said
  bytes, per-NPC dated list, player Intelligence, threshold (GMST 3 in the master: Inferred override)."
- New Vegas rule 6. **Conditions.** "OR binds an item to the next one; groups ANDed; short-circuit; empty list true;
  operators 0..5 on the value rounded to single; a missing handler, a needed reference that is absent, or a handler that
  returns false makes the item false; Run On 0 Subject, 1 Target, 2 the item's reference, 3 Subject's combat target, 4
  Subject's linked ref; the Target is first replaced by its GetXTarget when non-null. Read by both. STATE: every
  condition function's inputs."
- New Vegas rule 7. **Context and history filters.** "Menu (non-strict) callers: only when a previous topic of type 0 is
  given, a response with a non-empty link-from list (TCLF) must list that topic or ANY (0xD3). Strict callers: with a
  previous topic, a response that has conversation data must list it or ANY (an empty list fails); without one, a
  non-empty list passes only when the Target is the player. A history (NPC conversations) rejects the same INFO again
  and, unless quest flag 0x04, a second INFO of the same quest and topic. Read by one (this reader for the link-from
  details; both for the history). STATE: the previous topic, the conversation history."
- New Vegas rule 8. **Random.** "Passing Random (0x02) responses join one pool across groups; the first passing
  non-Random response is returned when the pool is empty, otherwise it ends the walk and is discarded; a passing Random
  End (0x20) ends the walk (even when the history then refuses it); the pick is uniform over the pool (MT19937 word
  without tempering, mod n). Read by both. STATE: the RNG (a simulation lists the pool)."
- New Vegas rule 9. **No passing response.** "Non-strict callers get the LAST response whose condition list failed only
  on disposition (GetDisposition with > or >=, or HasFriendDisposition), with the refused flag; the topic is still
  listed with that response and marked refused; no refusal topic is substituted (GetTopic(6,12) is empty). Strict
  callers get nothing; NPC conversations then try GOODBYE. Read by one for the no-substitution (this reader); the rest
  by both. STATE: disposition inputs."
- New Vegas rule 13. **Said once.** "The said byte is set when a response's result step runs (greeting at open, a picked
  topic unless 0x40, the end of a response unless 0x08 or goodbye state 2), for every response except Info Refusal
  (0x10) and only with a speaker; it is global per response and saved; TESQuest::ResetQuest clears the Say Once ones of
  that quest. Say Once a Day comes back fSayOncePerDayInfoTimer (12.0) game hours later, checked only for high-process
  actors. Read by both (ResetQuest link by one). STATE: said bytes, per-NPC lists, game clock."

Evidence as the app states it (DialogueRuleRef, the weakest part): rules 4, 5, 6 and 8 confirmed by a second reader;
rule 7 read by one reader (the link-from details); rule 9 read by one reader (no substitution); rule 13 read by one
reader (the ResetQuest link).

Since `0e79d94ef` (package NV-CHOOSE-CORE) BMT walks a New Vegas topic with these rules as data in Core
(Core/EsmView/Dialogue/Rules/NewVegasDialogueRules, through DialogueRuleSet.For); until `8455e9e38` nothing called it
from the window or the CLI, and since then the Dialogue tab's answer line does (the next section); the CLI still does
not. It applies only to a New Vegas load order of plugins with every
master present (never a memory dump; Fallout 3 and every other game have no rule set and keep their marks), only to
topics of DIAL type 0 that are not Rumors (flag 0x01, New Vegas rule 14) nor SpeechChallengeFailure (0xFD) nor
InfoRefusal (0x118), in two walk kinds: the greeting and a topic picked from the list (the menu, which alone applies
rule 7's link-from filter). Each response is True, False or decided by play: the gate is the quest of the GROUP the
response is walked in (a response linked in by INFC is gated by that group's quest, never its own QSTI); conditions are
judged for the speaker talked to, never for the INFO's ANAM, which the game does not read (VERIFY Q4, confirmed). A walk
that meets an undecided response before the deciding one says which responses may be said (Undetermined), never one; a
Random response joins the pool only when nothing before it may have ended the walk; once a passing Random response may
have been reached, a later non-Random response is never said (the design's first rule for a random pool, corrected); a
response that fails only on disposition beside an undecided test is kept as refused on some outcomes only. The
Intelligence threshold is the master's GMST iDialogueDummySpeakThisIntOrBelow (3; the program's own value is 4, the
override inferred), so a line it decides is no stronger than inferred, and one decided by a stated disposition is ours.
OURS: a new game starts with nothing said and no disposition or Intelligence stated; the six clock globals (GameYear
0x35, GameMonth 0x36, GameDay 0x37, GameHour 0x38, GameDaysPassed 0x39, TimeScale 0x3A) are Unknown on this path only,
since the new-game marks keep their stored values (14 INFOs of FalloutNV.esm would otherwise move from Not said to
Depends on play); GetDisposition reads a stated disposition only for a Subject test naming no actor or the player;
HasFriendDisposition stays Unknown; the dated Say Once a Day list never expires (no time passes between steps).
NewGameConditionRules.Evaluate gains a form that takes the conversation; the three-argument form the new-game marks use
is unchanged. Not read: what the menu shows for a refused response, the strict callers (NPC conversations, combat, types
1 to 7) and the walk across DLC plugins. The master's 14 GetDisposition tests sit in HELLO and GOODBYE, which are never
walked, so rule 9 cannot fire on the master alone.

Measured on the installed FalloutNV.esm (245,650,747 bytes) by a Python re-run of this walk on November 19 and 20, 2026
(TestOutput/matrix-plan-20261116/NV-CHOOSE-CORE/tools/sim.py) and pinned by the opt-in NewVegasDialogueRulesRetailTests
(3 of 3 passed when `0e79d94ef` and `73440c1f2` were built together): GREETING walks 5,305 entries (5 linked, 197
groups). Doc Mitchell (0x104C0C) at a new game: Undetermined between 0x107222, 0x107223 and 0x10558F; with VCG01's
variable 13 at 0, 0x107222; at 1, 0x10558F (the stored order's first match 0x107220 and its last 0x1057E8 are neither).
Until `73440c1f2` 0x12954A ("Get you a drink?", GetInFaction 0x1672B1 on the Subject) was among the candidates in all
three states, because BMT read any template as hiding an actor's facts; Doc's template flags are 0x0000 and his own
factions do not hold 0x1672B1, so it is False for him, as in the game (Template groups, above). The VMS18 White Glove
bartender (0x11A10B) asked 0x1584C4 ("Let me see what you have for sale.") with GREETING as the previous topic picks
0x1584C6 or 0x1584C7 at random (VMS18 0x10D2C6 is start-enabled, flags 0x11, with no quest conditions). Tests:
NewVegasDialogueRulesTests (default suite: 24 synthetic facts, each with its near miss: the first match, the group's
gate, one pool across groups, Random End, Say Once, Say Once a Day per speaker, ANAM ignored, the corrected pool rule,
refusals beside undecided tests, the clock and the disposition on the chooser's path only, Fallout 3 unchanged). Since
`8455e9e38` the Dialogue tab's answer line shows it (the next section).

## What a New Vegas character says at a new game: the answer line

Since `8455e9e38` (package NV-ANSWER), for a topic or greeting opened under Browse by NPC in New Vegas (plugins with
every master), ONE sentence closes the conversation pane's header (AutomationId Dialogue.Answer, plain text, a polite
live region): "At a new game, Doc Mitchell says response 1 or 22. Play decides which." It composes as "{state}, {who}
says {what}." with the tail " Play decides which." when play decides, or ", picked at random." for a certain random
pool. {what} is NAMED when at most three responses may be said and each is a row of the list ("response 1 or 22", in the
order the game tries them), else COUNTED ("1 of 23 responses"; one that is no row: "a response this list does not
hold"); ", or nothing" joins it when the walk may end with nothing passing. A menu topic opened from the picker states
its premise ("Asked this at a new game"): no response the person walked offered it. The first named row is brought into
view, never selected. The opened row's Details begin with a folded "How the game picks": the row's verdict from the
joined result ("The game says this response here.", "Said unless response 1 is said first.", "Not reached: the game
stops at response 22 or earlier."; a pool member "In the random pool the game picks from here.", one whose joining play
decides "May join the random pool. Play decides: <test>."), the walk's numbered lines (a run of responses that are no
rows is one counted line; at most 20 lines, AnswerPlanner.MaxLines, line 1, the named rows' lines, the split lines and
the stop line always kept), each line's tooltip its rule's evidence. Inside the conversation the When block is judged in
the same state (the speaker talked to, the clock not known, the gate of the response's walk group): "Holds here", "Does
not hold here", "Play decides", and no new-game mark; so the header's shared line and a collapsed row's short line can
change. Copy response copies the verdict.

Nothing is shown, the pane as before, for every other game, a memory dump, a load order missing a master any plugin
names, a topic kind the rules do not walk (DIAL type other than 0, Rumors, 0xFD, 0x118), a topic browsed without a
speaker (by quest, a record link: the count's Info then says "Browse by NPC to see which response a character says."),
and every reply or topic-button step (no state is given to steps yet).

OURS over read rules: the new-game state, the fact rule and the case split. A fact is a statement about one QUANTITY
(function, both parameters, Run On, reference; the Subject is this conversation's speaker), kept as its (operator,
value) statements; every test of that quantity is decided when the statements decide it (`{x == 2}` decides `x < 2` as
not holding; `{x != 0}` leaves `x == 1` open; `{x >= 5}` leaves `x == 5` open). No fact for GetRandomPercent or a
comparand that is not known (a clock global, a global not loaded); a test OF a clock global has a fact and is split. ONE
place reads statements (FactStatements): NewGameConditionRules.Evaluate with a conversation; the new-game marks pass
none. The case split (CaseSplit): while the walk is Undetermined its first open test that is a stored condition with a
fact is supposed to hold, then not; each rerun splits again; the leaves are JOINED (a response may be said when a leaf
says it; Determined, or a pool, only when every leaf agrees). The bound: CaseSplit.Levels 2, at most CaseSplit.MaxWalks
7 walks a sentence; measured on 120 greetings and 4,000 menu walks (CaseSplit's comment), two levels take 54 of the 59
candidates and 109 of the 125 a third level would remove. Beyond the bound a named row is "may be said" by the chooser's
own over-approximation, which Details says wherever a leaf stays open: a named row can then be one no state says (one of
545 greetings, 0x134B24; Chris Haversam's topic 0x0CCFDA, rows 2 and 3; three more menu pairs).

Measured on the installed FalloutNV.esm (245,650,747 bytes, November 20, 2026): Doc Mitchell's (0x104C0C) GREETING has
23 rows, his own 7 and 16 VDialogueGoodspringsGeneric responses that store no speaker and that the parser gives him
(DialogueTopicMerger.PropagateQuestSpeakers: his GOODBYE is that quest's only attributed response); the game never says
those for him (the quest's GetInFaction 0x16311A fails), so his answer is 0x107222 or 0x10558F, rows 1 and 22, with 143
hidden responses that do not pass. Whether the parser should give a faction-gated generic quest's lines a speaker is not
settled. Two independent walks agree on his own rows and his two responses, on King Groupie 0x113645's pool of three and
on Boone's (0x092BD2) topic 0x0964DB ("response 1 or 2"); King Groupie 0x113646 ("response 1, 2 or 3, picked at random")
and Boone's GREETING ("1 of 23 responses, or nothing" over 31 rows) rest on one independent walk. Pinned by the opt-in
NewVegasAnswerRetailTests (the sentence for Doc Mitchell, both King Groupies and Boone, and the census of every
greeting: 4 of 4 passed when `8455e9e38` was built). Default suite: AnswerPlannerTests, CaseSplitTests,
FactStatementsTests, ConversationWhenTests, ResponseRowPlanTests and ResponseRowRegionsTests. The CLI is unchanged. Not
yet looked at in the app window.

## A response's stored flags (all games; read in New Vegas only)

Every surface that reads a response's (INFO's) flags reads them through ONE accessor, `StoredInfoFlags.For(info, game)`
(Core/EsmView/Dialogue, since `b2f859e7c`): the Dialogue tab (the row's words, the Goodbye end line, the
reply lists' and the footer's Goodbye tests, the speech challenge banner, a reply button's goodbye mark), the Details
Flags and Extended Flags rows, the CLI (`dialogue npc`'s line suffix and, new, `dialogue topic`'s Flags row),
dialogue.csv (InfoFlags and FlagsDescription), dialogue_report.txt, dialogue_tree.txt, the structured dialogue report
(`dmp compare`, `report validate`) and version tracking's snapshot (SnapshotMapper; SnapshotCache.SchemaVersion 3,
since raised to 4 by `1aba20c38`, Morrowind's text, and to 5 by `74d14a717`, Fallout 4's prompts).

ONE word list (`StoredInfoFlags.Words(game)`): every set bit of Flags 1, then of Flags 2, in bit order, by the Fallout 3
or New Vegas generated schema's name, read in ONE place (DialogueInfoDetailBuilder.FlagNames, which `show`'s FormatFlags
uses too for Fallout 3 and New Vegas DATA). Fallout 3 takes Fallout3Schema's names, New Vegas FalloutNvSchema's, every
other game New Vegas's, which name the bits its extractor sets in the model (Oblivion 0x01 to 0x40; Skyrim 0x01, 0x02,
0x04, 0x20; Fallout 4 and Fallout 76 0x02, 0x04, 0x20; Morrowind 0x01; none sets the second byte). For those games
`show` prints the model's flags as hex only (it has no table for them), while the tab's Details, the CLI and the reports
print the names. A bit the table does not name prints as its hex value ("0x10"; `show` printed "bit 4" before). Every
surface prints that list in its own slot and separator; a speech challenge's difficulty, when one is stored (Difficulty
above 0), is printed beside it where the surface has no other slot for it (`dialogue npc` "; Difficulty: <name>", the
text report's `Difficulty:` line, the tree's `[Difficulty: <name>]`, the structured report's `Difficulty` field). The
structured report also keeps both stored bytes as hex under the old key `InfoFlags` ("0x23 0x01"). ⚠ dialogue.csv's
InfoFlags column holds Flags 1 ONLY while its FlagsDescription names both bytes: INFO 0x0015FB61 reads
`0x00,Say Once a Day` (the 32 columns are kept). ⚠ THE ONE EXCEPTION: the conversation row up front shows only "Goodbye"
and "Say once" (its localized words; the owner's word of November 17: minimal up front, the details expandable); the
Details rows hold the whole list. dialogue_report.txt names the flags twice, in the same words (its `Data:` line and its
`Flags:` line).

Where the flags are read, per game and per source:

| Game | Plugin | Memory dump |
| --- | --- | --- |
| Fallout 3, New Vegas | INFO DATA as stored (SerializedInfoData): Flags 1 is DATA byte 2, Flags 2 byte 3 | the runtime INFO's flags (InfoFlags, InfoFlagsExt), where no DATA was carved |
| Oblivion, Skyrim, Fallout 4, Fallout 76, Morrowind | the model's InfoFlags, which each extractor sets (Skyrim remapped onto this layout; Morrowind only Goodbye) | the same |

A DATA byte that is missing (a Fallout 3 DATA of three bytes has no Flags 2) is taken from the model's flags, byte by
byte. ⚠ The plugin parser still never sets InfoFlags (InfoSerializedData's comment: those drive `dmp to-esm`), and the
converter's readers stay on InfoFlags ON PURPOSE: DialogGrupBuilder.IsGoodbyeInfo (the `dmp to-esm` output's goodbye
test), DialogueCombinePlanner and InfoEncoder. Before NV-INFO-FLAGS every Fallout 3 and New Vegas plugin response read
flags 0 on every surface but `show` and the report's `Data:` line (DialogueInfoDetailBuilder, which read DATA already),
and `version-track` stored 0 for every plugin INFO (a flag change against every dump build). A record that carries both
a carved DATA and runtime flags (a dump merged with ESM bytes) reads DATA: read right, they are the same bytes of the
same record (the runtime TESTopicInfo's +0x35 and +0x36).

Open: `ResponseRowPlan.Build` and `Row` take the game as an OPTIONAL last parameter (Unknown: the model's flags); it
becomes required when NV-CHOOSE-CORE changes those signatures. A Fallout 3 / New Vegas-format source whose game is
detected as Unknown shows no plugin flags (the accessor reads the model for Unknown); rare, not changed. On the
default-game routes (RecordTextFormatter.cs:71 calls BuildDialogueReport with no game; a dump is labeled New Vegas at
MinidumpAnalyzer.cs:123) a FALLOUT 3 response's second-byte bits 0x10 and 0x20 would read as New Vegas's Intelligence
names; no retail Fallout 3 INFO carries them (measured: only 0x01 and 0x02); the fix is to pass the records' game there,
outside this package.

The bits. New Vegas: READ in the game's Xbox 360 program of August 22, 2010 and checked by a second reader
(DIALOGUE-SYSTEM-RE L1-NV VERIFY.md, X-1 and rules 5, 8, 12, 13). Every NAME is the editor's (xEdit, the generated
FalloutNvSchema); "Read" says the program was read testing the bit, with what it does:

| Byte | Bit | Name | New Vegas |
| --- | --- | --- | --- |
| Flags 1 | 0x01 | Goodbye | Read: a Goodbye greeting ends the menu (rule 12) |
| Flags 1 | 0x02 | Random | Read: a passing response joins the random pool (rule 8) |
| Flags 1 | 0x04 | Say Once | Read: refused once said (CheckCondition; X-1) |
| Flags 1 | 0x08 | Run Immediately | Read: not marked said again at the response's end (rule 13) |
| Flags 1 | 0x10 | Info Refusal | Read: never marked said (SetSaidOnce; X-1) |
| Flags 1 | 0x20 | Random End | Read: ends the walk (GetMatchingInfo; X-1) |
| Flags 1 | 0x40 | Run for Rumors | Read: not marked said when picked (rule 13); the name's "Rumors" not read |
| Flags 1 | 0x80 | Speech Challenge | not read |
| Flags 2 | 0x01 | Say Once a Day | Read: skipped while on the speaker's dated list (rules 5, 13) |
| Flags 2 | 0x02 | Always Darken | not read |
| Flags 2 | 0x10, 0x20 | Low, High Intelligence | Read: tested against the player's Intelligence (rule 5) |

⚠ PDB_Runtime_Structures.md's old note "RandomEnd 0x04, SayOnce 0x10" was wrong for this byte (corrected by 0ecbb6bb8).
Fallout 3: NOTHING was read in its program; its bits are the generated Fallout3Schema's labels, the same layout (it
names Flags 2 0x01 and 0x02 only); never state a New Vegas reading for Fallout 3.

Measured Tuesday November 17, 2026 (NV-INFO-FLAGS scripts/measure_info_flags.py, a flat read of the file):

| Master | INFO | DATA lengths | Flags 1 | Flags 2 |
| --- | --- | --- | --- | --- |
| installed FalloutNV.esm, 245,650,747 bytes | 23,247 | 4 bytes: all | 0x01 8,275; 0x02 6,656; 0x04 3,498; 0x08 554; 0x10 48; 0x20 860; 0x80 3 | 0x01 105; 0x02 6; 0x10 28; 0x20 20 |
| installed Fallout3.esm (GOTY), 288,771,262 bytes | 22,327 | 3 bytes: 634; 4 bytes: 21,693 | 0x01 4,716; 0x02 9,163; 0x04 1,640; 0x08 1,436; 0x10 406; 0x20 1,473; 0x80 263 | 0x01 1,033; 0x02 46 |

The New Vegas counts equal the dialogue readers' (L1-NV A/out/flag_counts.txt, A-verify/out/measure.txt); the opt-in
StoredInfoFlagsRetailTests pins them through the accessor (Goodbye 8,275, Random 6,656, Say Once 3,498, Info Refusal 48,
Random End 860, Say Once a Day 105; InfoFlags 0 on every response). Fallout 3 pins no count. Default suite:
StoredInfoFlagsTests (each bit against the old mapping, a dump, a three-byte DATA, the other games),
StoredInfoFlagsTabTests (the row's two words and the Details rows), DialogueFlagsCliTests, DialogueFlagsReportTests (the
dialogue.csv row) and SnapshotMapperFlagsTests.
Seen in the app's window on build 36's program with the display on (November 17, look 27 newvegas-flags, chain x4): in
Chris Haversam's GREETING the third response ends with "Ends the conversation (Goodbye flag)" and shows "Goodbye" at the
top of its Details, the fourth shows "Say once" there, and neither word stands in the row's own line; Fallout 3 was not
looked at, and the owner has not seen it.

## Typed record lists in the Records tree (2026-12-14, TREE-TYPED-LISTS)

Fallout 3 and New Vegas read some record types only as typed records (a memory dump reads them from its runtime
structures), and the Records tree's type table named none of them, so their records showed nowhere (reported by
dialogue-claude: no CMNY rows). Measured with `esm records` against `stats`: New Vegas (FalloutNV.esm, 2022 Steam) 23
types, 2,954 records: IDLE 1,597, CPTH 418, CCRD 270, IPCT 125, VTYP 100, SCOL 98, ALOC 89, HAIR 67, HDPT 61, CLMT 31,
ECZN 17, CDCK 13, EYES 12, MICN 12, RCCT 10, CMNY 6, DEBR 6, RADS, DEHY, HUNG and SLPD 5 each, NAVI 1, LSCT 1; Fallout 3
(Fallout3.esm, 2026 Steam) 14 types, 2,082 records; the dump Fallout_Release_Beta.xex26.dmp gains Static Collections,
139 records. EsmBrowserTreeBuilder's `Unlisted` gives each typed list its group:
Eyes, Hair, Head Parts and Voice Types under Characters; Idle Animations under AI; Static Collections, Grass, Encounter
Zones, Climates and Nav Mesh Info Maps under World Objects; Recipe Categories, Constructible Objects and the Radiation,
Dehydration, Hunger and Sleep Deprivation Stages under Game Data; Image Spaces, Camera Paths and Menu Icons under
Graphics; Audio Location Controllers under Audio; Impacts, Debris, Load Screen Types and Caravan Cards, Decks and Money
(after Casinos) under Misc Data. ⚠ A load holding schema rows of the signature keeps them under Other Records, by
signature, and takes no typed group, so no record is listed twice: Oblivion, both Skyrims, Fallout 4, Fallout 76 and
Starfield read every one of these types they hold that way, and New Vegas and Fallout 3 their GRAS and IMGS; the trees
of those six masters are unchanged (type rows and counts diffed before and after). The kind line takes each new
type's singular (RecordKindNames) in every game, so a Skyrim HDPT under Other Records now reads "Head Part", not
"HDPT".
SurvivalStageRecord stands for four signatures: its list carries the signature (the type row's tooltip) and its rows
have no kind line. A survival stage's DATA is the trigger threshold and the actor effect, a SPEL FormID (xEdit's
wbDefinitions; Rad1 stores 200 and 0x00032DEE): the typed record called it Modifier and showed a number; it is now
ActorEffectFormId, a link, and the report column is ActorEffect. Left out on purpose: CELL (World Objects lists base
definitions; the World tab owns cells), New Vegas and Fallout 3 DIAL and INFO (the Dialogue tab), and the Starfield and
Fallout 76 typed lists (always schema rows). Open: PGRE (New Vegas 174, Fallout 3 350) is in no group, since Placed
References lists REFR, ACHR and ACRE only; a CMNY row shows what the parser reads (editor ID and value, no FULL name).
Tests: RecordTreeTypedListsTests (default suite: one record in every typed list, each shown or left out with its reason;
Caravan Money's place and kind; the four stage signatures; schema rows never doubled; the actor effect's link).

## Record navigation

Record navigation (`5c7e40d83`): links, Back and Forward, the quest page's way back and Dialogue Views
references run under one authority per record document (RecordNavigationAuthority, Core/Ui). A newer link, Back or
Forward, a click in the record tree or a source change retires an older navigation, which then publishes nothing; a
load-order apply retires a waiting navigation and renews the source only when it succeeds, so a failed or cancelled
apply leaves the history valid. History entries carry their source, and an entry of an older source is dropped. A link
is pushed to the history when it commits; while it waits, Back returns to where the click was made and Forward is off,
as before. A navigation whose stage fails is logged as a warning and stops (before, the app closed). The world map
views, cell links, View NPC and the record search are not under it. Tests: RecordNavigationAuthorityTests,
RecordNavigationHistoryTests, RecordLinkNavigationTests, RecordTreeRevealTests and
RecordNavigationAuthorityWiringSourceContractTests (default suite). Nobody has looked at it in the app.

## Animated actor previews (Oblivion, Fallout 3, New Vegas)

Open the original **Oblivion** game folder, go to **Data > Actors**, and select an armed NPC such as Baurus. In the
native preview, choose **Browse…**, search for `onehandequip.kf`, and select **Load**. The list uses the actor's
skeleton folder and shows the relative path when filenames repeat. It reads the winning loose or archived copy.
Play or scrub the clip to see the sword move to the hand at its `Attach` key. In `onehandunequip.kf`, the sword
returns at `Detach`. The scabbard stays on the hip. For a standing pose, choose `idle.kf` for a sheathed sword or
`onehandidle.kf` for a drawn sword. The **Browse…** menu also offers **Load KF…** for a local file.

The same **Browse…** control works on full-body NPC and creature previews in original Oblivion, Fallout 3 and
New Vegas. For a Fallout NPC, search for `mtforward.kf` and choose the male or female walk under `locomotion`.
A creature lists clips beside its own skeleton, such as the radroach's `mtidle.kf`. Opening **Browse…** starts
the search. Selecting an actor or generating a thumbnail skips the catalog scan.

Data > Actors (`1c054b670`) plays the KF the actor's static pose is sampled from (BethesdaViewerActorIdleAnimation; the
pose is that KF's first key, so time zero is the old still): NPCs `_Male\locomotion\mtidle.kf` (Fallout; female
skeletons take the male file, no build ships a female KF) or `_Male\idle.kf` (Oblivion, every actor: the weapon stands
sheathed on its Prn node and follows that node; oblivion-engine.md); creatures the KFFZ idle, the folder
idle, the skeleton's embedded sequence, then the Fallout fallback idles. OURS, not the game's: the accum root is held
(no root motion) and its NonAccum node plays relative to its first key from its static value (since 2026-12-17; holding
it as well slid the feet 1.77 sideways in mtidle, whose legs are keyed against the NonAccum weight shift; the game plays
NonAccum as an ordinary target, `NiControllerSequence::StoreTargets` 0x82D80928 in the X360 MemDebug build), automatic playback starts with the base idle (the game chooses special idles by IDLE conditions,
not read), bones a holster layer posed keep their pose, and rigid parts are re-hung under the bone they were placed on
(head parts `Bip01 Head`, Prn and wrist equipment their node, weapons the holster `prn:` bone or the attachment node); a
rigid shape inside a skinned NIF and a weapon addon stay still and are counted. The automatic idle excludes movement
clips (`mtforward.kf`) and skeleton node controllers. The console archives' idle KFs are the PC files (little-endian, the same
sizes; measured 2026-11-16 by the package). Tiles, `render npc` without `--idle-time`, GLB export and the speaking head
keep the static pose. The idle attaches only to an ordinary load (selecting an actor, or the one reload of a tab's first
actor when the native viewer reports ready) and only while the native viewer is ready, so the WebView compatibility
fallback shows the static scene; it is published with the scene. An explicit Havok animation choice keeps the
foundation's scene replacement (`2ca709e39`, the foundation's commit), which the idle sits beside and does not use, and
Skyrim runs that code untouched. A cancelled or stale load returns before publication and leaves the previous actor,
camera and playback; a refused idle (no idle file, skeleton node controllers, `mtforward.kf`, an unreadable file, no
playable track) publishes the static scene and the status line says why (read from the package's code as rebased onto
`2ca709e39`). Not read: the games' accumulation interpolators (R1; New Vegas's BSRotAccumTransfInterpolator::Update is
in `tools/GhidraProject/animation_pipeline_decompiled_xenon.txt` from line 7138, not applied) and whether a standing NPC
with no package plays only its base idle (R2). Open: whether time zero with the idle equals the static still to the
pixel (the retail test records the maximum); whether the Oblivion SKIN2000 head and the eyes draw from the animated
vertex buffer, and creature bodies with rigid shapes under named bones (robots) stand still (not counted across the
games). Closed 2026-12-18: one bone of Baurus, 'Bip01 L UpperArmTwist', stood 0.00053 apart in local rotation at time
zero because the static reader took an NiTransformInterpolator's inline rotation where the clip plays its keys; since
`86510720c` each keyed channel gives its key ("Fallout 3 and New Vegas hand-to-hand weapons on actors" below), and
OblivionBaurusAndBearPlayTheirFolderIdles measures every Baurus bone within 2.4e-7 in local rotation, the largest world
difference 2.3e-5 at 'Bip01 Head'. The static pose's
rotations are normalized since then, as the game does (fallout3-newvegas-engine.md,
"Fallout 3 / New Vegas actor pose rotations are normalized"). The commit message records the build and the tests. Nobody
has looked at an idle playing in the app.

## Fallout 3 and New Vegas hand-to-hand weapons on actors

Read from the New Vegas Xbox 360 build of 2010-08-22 (`Fallout_Release_MemDebug`, with its PDB) and the game's files.
A fist weapon is two models. Every entry of the weapon's biped model list (`BIPL`, a FLST of ARMA) is worn like armor,
skinned to the skeleton (TESNPC::InitWornObject 0x8243EE28 through TESBipedModelForm::AddToBiped 0x822D0CC8; a female
takes the ARMA's `MOD3` unless it is empty). The Power Fist's and the Ballistic Fist's ARMA covers the right hand
(BMDT 0x10), so the race's right hand is removed (BipedAnim::SetBipedPart 0x822FB710). The weapon's own model is rigid
and hangs on the skeleton's `Weapon` node with its root rotation and translation reset (BipedAnim::LoadAndAttachAddOn
0x822FA918; a skinned weapon model is refused there). MiddleHighProcess::ReparentWeapon 0x827337C8 plays the Holster
group (Equip when drawn) and moves `Weapon` under the bone named by that animation's `prn:` text key
(TESAnimGroup::LoadAnimGroup 0x82430808). Every `_male` hand-to-hand KF names `Bip01 R ForeTwist` (h2hidle.kf names
`Bip01 R Hand` but is not used for this), and its Weapon track is (29.29, 0, -6.499) with no turn; PowerFistRigid's
shapes are authored for that frame (PowerFistRigid:0 at (-29.293, 0, 6.499)). The `##` nodes have no runtime meaning:
h2hholster.kf's last key equals the Power Fist file's pistons and pivots, and no `_male` KF names a Ballistic Fist
node, so both show their file pose. Actor::GetAnimGroup 0x826AE7A8 adds the weapon's `h2h` prefix only while the weapon
is drawn or wanted drawn, so an NPC out of combat stands in the plain mtidle with no fist stance.

BMT since 2026-12-18 (owner: the arms showed through the fists): the scene path (viewer, GLB export, GPU pictures) draws
the glove beside the rigid model, as the CPU path already did (NpcExportBodyAssembler.AddWeapon); the rigid model sits at
h2hholster.kf's `prn:` bone and Weapon pose (NpcWeaponAttachmentResolver.TryResolveHandToHandHolsterAttachmentTransform)
and follows that bone during the idle; the right arm keeps the idle pose. Removed: the h2hequip.kf arm stance laid over
the idle, the Power Fist idle-record and model-path hints, and the hand-first mount order. OURS, not the game's: the
glove is still found by matching model paths (NpcWeaponResolver), not through the weapon's `BIPL`, and a female takes the
male model (the section below). ActorIdleAnimationRetailTests pins Veronica and FortBennyGuard. The holster pose
needed a reader fix: a KF track with a fixed rotation and keyed translation (h2hholster.kf's Weapon) lost its keys in
the still-pose reader, which took every channel from the fixed value whenever the rotation had one. Each keyed channel
now gives its key and the fixed value stands only for a channel without keys, as the game samples them
(NiTransformInterpolator::Update 0x82D9D9A8 tests the translation, rotation and scale key counts one by one;
NifInterpolatorPoseReader); idle playback already sampled that way.

## Fallout 3 and New Vegas armor alternate textures on actors

A worn armor model takes the alternate-texture list authored with it (`cb7c95e9c`): `MODS` with the male biped model
(`MODL`), `MO3S` with the female one (`MOD3`); a female actor whose armor has no `MOD3` wears the male model with its
`MODS`. An ARMA reached through `BIPL` takes its own lists the same way, and its female model is `MOD3` (`MOD2` is the
male world model, the "GO" ground object; the actor ARMA scanner read `MOD2` before `cb7c95e9c`). World-model lists
(`MO2S`, `MO4S`) never reach a worn model. The lists are read with `AlternateTextureParser` (esm-xbox360.md: only the
count follows the record), so the Xbox 360 and PS3 masters go through the same code. No other game reaches this rule;
original Skyrim keeps its own ARMA MO2S / MO3S rule (skyrim-original.md). The hand-to-hand weapon route still reads only
an ARMA's male model for Fallout 3 and New Vegas (NpcWeaponResolver), so weapons draw as before. The swap is made where
a worn armor model is loaded (the CPU body and head, the export body and head), so `render npc`, `export npc`, the GUI's
actor viewer and the actor tiles all take it (Read; none of them was run on `cb7c95e9c`).

OUR matching rule, not the game's: the game's own routine (TESModelTextureSwap::SwapTexturesRecurse, New Vegas MemDebug
0x822DAD80) has not been read. An entry re-textures the geometry its 3D index names, counting every NiGeometry in
child-array depth-first order from the root, hidden included, when that geometry carries its 3D name (ignoring case);
else the one geometry carrying the name; else nothing, logged with its reason
(FalloutArmorAlternateTexturePolicy.Classify). A shape name that differs only by a trailing `:0` is not matched.
Measured 2026-11-16 on the installed PC masters and pinned by FalloutArmorAlternateTextureRetailTests: New Vegas 318 of
393 entries agree on index and name, 18 apply by the unique name, 13 are ambiguous, 41 differ only by a trailing `:0` on
the model's shape names and are not applied, 3 name no shape; Fallout 3: 249, 45, 16, 6, 5 of 321. The TXST replaces the
diffuse and normal paths only (as the world view does), keeping the model's where a slot is empty.

Actors whose OWN CNTO holds such an armor (pinned): New Vegas 171 (PC) and 177 (Xbox 360, PS3), Fallout 3 145; the list
for the NPC's own sex is non-empty for 143, 149 and 142. 49, 56 and 32 of them carry the Use Inventory template flag
(measured by the design's scripts). The static preview follows Use Inventory through each Fallout NPC template and
uses the container of the first actor that supplies its own inventory, even when empty. The flag replaces the
container in TESNPC::CopyFromTemplateForm (New Vegas MemDebug 0x824461A0, see ActorTemplateResolver).
For an LVLN template the static preview visits candidates in authored order, skipping missing records and cycles.

The Actors view binds its inventory inspector when the semantic parse completes after the browser was published from the
structural index (`d20295072`, ActorInspectorBinding.NeedsBinding,
SingleFileTab.ActorDetails.BindActorInspectorToParsedRecords). Before, a Fallout 3 or New Vegas file opened on the
Actors view listed no inventory for any actor (seen by UI Automation on November 16 on Bright Follower and Dr. Zimmer)
and, read from the code, no statistics. Every other classified game but Skyrim takes the same route (Oblivion,
Morrowind, Fallout 4, Fallout 76 and Starfield: read from the code, not looked at). Nobody has looked at the bound list
in the app. The commit message records the build and the tests.

Tests: FalloutArmorAlternateTexturePolicyTests, FalloutHandToHandWeaponAddonTests and the changed scanner, resolver and
selection tests (default suite); opt-in FalloutArmorAlternateTextureRetailTests with NpcEquipmentResolverTests, 29 of
29. The commit was built and tested by the Bethesda session in its own build clone (at `15f240509` with the Shared pin
`883b8248` and its eight packages applied together; build.ps1 -Full -AnalyzerProfile Development, both targets, 0
errors; the default suite 42,316 tests, 32,588 passed, 0 failed, 9,728 skipped), not by the integrator; the Full
analyzer profile was not run. Nobody has looked at a swapped armor in the app, and no `render npc` or `export npc`
capture of `cb7c95e9c` was made.

Armor choice and list order (`95be4c767`, tests only): until `70854ecbe` the actor preview gave each biped slot to the
first listed armor (BMT's rule, not the game's). Because the consoles store inventories in another order
(esm-xbox360.md), 28 Fallout 3 and 90 New Vegas NPCs then drew other armor there than on PC (PaladinKodiak 0x000156E6:
merc outfit on Xbox 360, Lyons' Pride power armor on PC; measured 2026-11-16 by the package's scripts, not by a test).
Since `70854ecbe` (2026-12-08) an actor drawn from its record wears what TESNPC::InitDefaultWorn picks, read from the
New Vegas Xbox 360 executable: per slot the highest GetBestArmor score (stored rating times 0.01 truncated, halved at
health 0, plus the damage threshold), the earlier item keeping a tie, so list order now decides only ties. Fallout 3 is
given the same rule on the assumption that its engine matches; its executable was not read. Red Lucy (0x001347D9) lists
the negligee before the Bounty Hunter Duster (DT 6) and wears the duster, as in the game. A memory dump's worn list is
still drawn as read.

## Oblivion weapons and armor in the record views

Oblivion's records are schema-decoded GenericEsmRecords: `records.Weapons` and `records.Armor` stay empty (the
RecordParser bridge keeps only world, atmosphere and object types typed), so `show` (ProfileShowRenderer) and the
Records panel (EsmBrowserTreeBuilder.BuildProperties) build a WEAP or ARMO through its presentation profile. Until
`b1278398e` the profiles' only game gate was Fallout 4's, and Oblivion took New Vegas's reading of the tree:
every weapon read "Type: Hand-to-Hand" (from a DNAM Oblivion does not have) and "Damage: 0" (from a "Base Damage" label
its DATA does not carry; 1,156 of the master's 1,319 weapons store a nonzero damage), with Equipment, Skill "AV#0",
critical rows, Shots / Sec, Clip Size, DPS, ranges and Strength / Skill requirements printed for fields Oblivion does
not store, and no speed, reach, enchantment, model or icon; armor read Damage Threshold 0.0, Resistance 0 and Equipment
None, and no armor rating. Value, Health and Weight were right only because the labels coincide.

Since `b1278398e` Oblivion takes its own branch (OblivionItemProfileFields): WEAP DATA (30 bytes: Type u8
+0, Speed f32 +4, Reach f32 +8, Ignores Normal Weapon Resistance u32 +12, Value u32 +16, Health u32 +20, Weight f32 +24,
Damage u16 +28), the type by the schema's names (0 Blade One Hand, 1 Blade Two Hand, 2 Blunt One Hand, 3 Blunt Two Hand,
4 Staff, 5 Bow); ARMO DATA (14 bytes: Armor u16 +0, Value u32 +2, Health u32 +6, Weight f32 +10) and BMDT (Biped Flags
u16, General Flags u8: Hide Rings, Hide Amulets, Non-Playable, Heavy armor); for both the script, the enchantment (ENAM,
an ENCH FormID) and its points (ANAM, u16; xEdit's "Capacity"), and the model and icon paths. ⚠ The armor rating is the
stored number divided by 100 as the editor shows it (xEdit's wbDiv(100)); not read from Oblivion.exe. The Records panel
keeps the stored number under Advanced. ⚠ The 16 biped slot names (Head, Hair, Upper Body, Lower Body, Hand, Foot, Right
Ring, Left Ring, Amulet, Weapon, Back Weapon, Side Weapon, Quiver, Shield, Torch, Tail) are xEdit's wbBipedFlags from
the schema generator's input (Sample/Reference_Code/TES5Edit/Core/ wbDefinitionsTES4.pas lines 1328 to 1346; the
generated schema keeps only the reference); not read from Oblivion.exe. `show` prints the coded rows as "0x0003 (Head,
Hair)", "0x80 (Heavy armor)", "Blade One Hand" and "5.75"; the panel shows the meaning and keeps the code under Advanced
(CodeMeaning / CodeText). A weight keeps a stored second decimal (15.75, never "15.8": 19 Steam armors). ⚠ The schema
leaves ENAM / ANAM to an opaque member (wbEnchantment): they arrive as top-level RAW nodes, read little-endian. Seven
Steam weapons store ANAM without ENAM: they show "Enchantment Points" and no Enchantment row, as stored. ⚠ ARMO's
MODL..MOD4 are top-level raw nodes too (the nested Male / Female groups), while WEAP's MODL decodes inside its Model
group: the paths are found by signature anywhere in the tree. Both Oblivion masters are little-endian, the Xbox 360 one
included (it starts "TES4"; EsmParser.IsBigEndian is false); it loads (`show` on build 32 printed Baurus's Akaviri
Katana with the same 25 rows as Steam) and stores that katana (0x0006B843) and the Elven Long Sword (0x000229B3) with
the same DATA bytes; it has no 0x000972BB (it predates Shivering Isles). Measured 2026-11-17 by the lane's bounded
reader and by the review's own: Steam 1,319 WEAP and 996 ARMO, Xbox 360 917 and 681. After the change the katana prints
from both masters: Type Blade One Hand, Damage 15, Speed 1.00, Reach 1.00, Ignores Normal Weapon Resistance No, Weight
18.0, Value 0, Health 240, Model Weapons\Akaviri weapon\LongSword.NIF, Inventory Icon Weapons\AkaviriLongsword.dds.

Oblivion's creatures and NPCs took New Vegas's reading too until `c19462a81` (measured on build 32's program; what they
printed is in the section that follows) and read their own fields since. Skyrim's WEAP and ARMO also take the New
Vegas branch: unmeasured, open. `esm semdiff` shows Oblivion's 30-byte WEAP DATA raw, and `esm reports` and the CSV
/ GECK exports list no Oblivion item (they read the typed lists).

Tests: OblivionItemProfileTests (default suite, synthetic, each with the New Vegas reading as its near miss; the panel's
rows through RecordDetailPropertyAdapter.Convert); opt-in OblivionItemProfileRetailTests (both masters, gated on their
SHA-256; digests computed from the bytes outside BMT with the package's formatting rules).
Fallout4ProfileSyntheticTests.OtherGames_NeverReachTheFallout4Branch now asserts the absence of the Fallout 4 branch's
values for Skyrim and Oblivion rather than New Vegas's.
Built and tested by the Bethesda session in its own clone at 25edf755d with the Shared pin f854f4b0 and four packages
committed from this build (ACTOR-IDLE-WEAPON, OB-WEAP-SHOW, CONVERSATION, QUEST-VIEW), with ASSET-RECURSIVE,
FO76-BATCH-REBUILD, built here and not committed, and three test files of the Foundation session, compiled and run here
and not committed: build.ps1 -Full -AnalyzerProfile Development, both targets, 0 errors (00:15:15); the default suite:
45131 tests, 35006 passed, 0 failed, 10125 skipped. The Oblivion weapon and armor views on the Steam and the Xbox 360
master: 2 passed, 0 failed, 0 skipped; every real-data class of the record views: 286 passed, 0 failed, 0 skipped.
Printed with this build's program (TestOutput/evidence-20261116/26-ob-weap-show-cli/out-b35): `show` gives Baurus's
Akaviri Katana, from the Steam master and from the Xbox 360 master alike, as Blade One Hand, Damage 15, Speed 1.00,
Reach 1.00, Weight 18.0, Health 240, with its model and icon; Count Cirion's Helmet as Armor Rating 5.75, Weight 9.8,
Biped Flags 0x0003 (Head, Hair), General Flags 0x80 (Heavy armor), with its enchantment by name; a Dark Seducer armor
with Weight 15.75. The Records panel was not looked at in the app window.
Nobody has looked at the new rows in the app.

## Oblivion creatures and NPCs in the record views

Oblivion's CREA and NPC_ are schema-decoded GenericEsmRecords, built for `show` (ProfileShowRenderer) and the Records
panel (EsmBrowserTreeBuilder.BuildProperties) by CreatureProfile and NpcProfile. Until `c19462a81` those took New
Vegas's reading of the tree: Uncle Leo (CREA 0x0009661A) printed "Type: Mutated Insect" (stored 2, Undead), "Attack
Damage: 0" (stored 10), "Level: (unknown)" (stored 2), "Aggression: Unknown (5)", "Confidence: Unknown (30)" and
Assistance and Mood rows Oblivion does not store; every NPC printed "Female: No" (NpcProfile.Female requires a "Template
Flags" field a 16-byte ACBS lacks) and "Level: (unknown)", and no eyes, health, skills, attributes, inventory or AI
packages.

Since `c19462a81` Oblivion takes its own branch (OblivionActorProfileFields). ACBS (16 bytes, both records): Flags u32
+0, Base spell points u16 +4, Fatigue u16 +6, Barter gold u16 +8, Level (offset) s16 +10, Calc min u16 +12, Calc max u16
+14. ⚠ A LEVEL OFFSET IS NOT A LEVEL: with flag bit 7 ("PC Level Offset" in xEdit) the row is "Level Offset", without it
"Level"; that reading of the flag is its name's, not read from Oblivion.exe. Calc min and max print as stored either
way, as "Calc Min" and "Calc Max" (xEdit's names; the app states no meaning for them: 218 creatures and 352 NPCs without
the flag store one nonzero). AIDT (12 bytes): Aggression, Confidence, Energy Level, Responsibility u8 (the number as
stored; all four 0..100 in both masters), Buys/Sells and Services u32 flags, Teaches s8, Maximum training level u8. ⚠
Teaches 0 is "Armorer": every record without the Training service (bit 14) stores Teaches 0 and level 0, so both rows
print only with that bit (Steam 114 NPCs, Xbox 360 109). CREA DATA (20 bytes): Type u8 +0 (0 Creature, 1 Daedra, 2
Undead, 3 Humanoid, 4 Horse, 5 Giant), Combat / Magic / Stealth Skill u8 +1..+3, Soul u8 +4 (0 None .. 5 Grand), Health
u16 +6, Attack Damage u16 +10, the eight attributes +12..+19 (Strength, Intelligence, Willpower, Agility, Speed,
Endurance, Personality, Luck); RNAM Attack reach u8, TNAM Turning Speed, BNAM Base Scale, WNAM Foot Weight f32; NIFZ one
subrecord of NUL-separated model names. NPC_ DATA (33 bytes): the 21 skills u8 +0..+20, Health u16 +21, the attributes
+25..+32; HNAM hair, LNAM hair length f32, ENAM eyes (an array subrecord; every ENAM of both masters is 4 bytes), HCLR
hair color. ⚠ SPLO (spells) is an unsigned array of an opaque member in the schema: the decoder leaves each a top-level
RAW node, read little-endian; CNTO, SNAM and PKID decode inside the "Items", "Factions" and "AI Packages" arrays (New
Vegas's profile looked for top-level CNTO and a "Packages" label, so it showed none). Names: CREA and NPC_ in
Sample/Reference_Code/TES5Edit/Core/ wbDefinitionsTES4.pas lines 2077 to 2192 and 2955 to 3047, wbSkillEnum lines 1292
to 1317; wbSoulGemEnum and wbServiceFlags (Oblivion's names: Weapons, Armor, Clothing, Books, Ingredients, Lights,
Apparatus, Miscellaneous, Spells, Magic Items, Potions, Training, Recharge, Repair) in wbDefinitionsCommon.pas lines
6801 to 6809 and 6916 to 6942; not read from Oblivion.exe. ⚠ CREA flag bits 8 and 10 have no name (92 and 25 Steam
creatures set them): an unnamed bit prints as its own value, "0x00000740 (Walks, 0x00000100, No Low Level Processing,
0x00000400)" for Mehrunes Dagon. Floats print as stored (0.58, 1.3, 9.0). The Records panel shows the type, soul, skill
taught, flags and services by name and keeps the codes under Advanced (CodeMeaning / CodeText).

Measured 2026-11-17 by the lane's bounded readers (TestOutput/matrix-plan-20261116/OB-ACTOR-SHOW/measure): Steam
(SHA-256 a26e21ea...) 914 CREA (types 595 / 97 / 168 / 2 / 51 / 1; 284 with the PC Level Offset flag) and 2,482 NPC_
(778 female, 1,568 with the flag, 1,866 with eyes, 238 with services); Xbox 360 (SHA-256 ecaa3ad3..., little-endian,
pre-Shivering Isles) 574 CREA and 1,978 NPC_ (551 female); the four named base-game records and all 574 creatures read
the same on both masters; 12 of the 1,978 shared NPC_ records differ in a stored value (the review's rev_lines.py; for
example 0x00000007, the Player: calc min 1 on Steam, 0 on Xbox 360). Every ACBS is 16 bytes, AIDT 12, CREA DATA 20, NPC_
DATA 33 in both masters.

Not changed: the Actors tab (an Oblivion NPC shows only its inventory there, from the CNTO nodes; an Oblivion creature
is not inspected), `list`, `diff`, `esm reports` and the exports (no Oblivion actor field). `esm semdiff` has no layout
for Oblivion's ACBS, AIDT or actor DATA lengths: its DATA fallback reads a 20-byte CREA DATA as floats (derived, open).
QUST, PACK and DIAL took New Vegas's profiles for Oblivion until `4242b7fd8`, and DOOR, ACTI, STAT, FURN, LIGH and TREE
New Vegas's typed views until `4d1e2816a`; both read their own fields since (the next two sections).

Tests: OblivionActorProfileTests (default suite, synthetic, the stored bytes of Uncle Leo and the Knight of Order, each
case with New Vegas's reading of the same tree as its near miss; the panel through RecordDetailPropertyAdapter.Convert);
opt-in OblivionActorProfileRetailTests (both masters, gated on their SHA-256; digests computed outside BMT with the
package's formatting rules). Fallout4ProfileSyntheticTests and ActorFlagsDetailTests no longer pin New Vegas's reading
for an Oblivion NPC or creature.
Built and tested in the Bethesda session's commit build 39 (its clone at `392a94dad`, the Shared pin `decfa7f3`): 0
errors and no locked-file warning (00:16:25); the default suite 45,675 tests, 35,394 passed, 0 failed, 10,281 skipped;
the package's real-data groups (RUN_BUCKET_B): the Oblivion creature and NPC views on both masters, 2 of 2; every
real-data class of the record views, 341 of 341, 0 failed (build-39.log, touched-39.txt, tests-39-summary.txt).
Printed with this build's program (TestOutput/evidence-20261116/28-ob-actor-show-cli/out-b39; 13 runs of `show`, each
exit 0): Uncle Leo (0x0009661A) as a creature of Type Undead, Level 2, Calc Min 1, Actor Flags 0x00010248 (Respawn,
Walks, No Low Level Processing, No Right Arm), Soul Lesser, Foot Weight 9.0; the Mended Flesh Atronach (0x00094C2B) as
Daedra with Level Offset 0 and Calc Min 21; the Knight of Order (0x00096765) as an Imperial of class SEKnightOrder with
Level Offset -5 and Calc Min 3; TestKKWoman02 (0x00000882) with the Female flag; Magra gro-Naybek (0x0003E190) with
Barter Gold 600 and her Buys/Sells and Services list; Torbern (0x000613B8) with Services 0x00004000 (Training); the
player (0x00000007) with Calc Min 1 from the Steam master and Calc Min 0 from the Xbox 360 master. The Records panel was
not looked at in the app window on this build.

## Oblivion topics, quests and AI packages in the record views

Oblivion's DIAL, QUST and PACK are schema-decoded GenericEsmRecords; the Records panel
(EsmBrowserTreeBuilder.BuildProperties) builds them through DialogTopicProfile, QuestProfile and PackageProfile, and
`show` builds QUST and PACK the same way (ProfileShowRenderer). ⚠ `show` builds a DIAL from the TYPED topic instead:
Oblivion's DialogTopicRecords (OblivionDialogueExtractor) sit in RecordCollection.DialogTopics, so
SharedRecordDetailShowRenderer takes them before ProfileShowRenderer; RecordDetailBuilders.BuildDialogTopic therefore
sends an Oblivion topic whose decoded DIAL is in GenericRecords to the same Oblivion view. Until `4242b7fd8` the
profiles read Oblivion with New Vegas's labels: the panel named every topic "Topic" (Oblivion's DATA is one u8, a leaf
node, not a struct with a "Type" child) and showed no quest; `show` named the type right but printed "Responses: 0"
(nothing sets ResponseCount for an Oblivion topic), Flags, Priority and Journal Index rows; a quest printed "Quest
Delay: 0.00" and its profile stage list was always empty (the label is "Stage index", lowercase i); every package read
"Find" (the decoder has no arm for wbPACKPKDTDecider and keeps PKDT RAW), with Repeatable and Linked Start rows, no
location (PLDT is a decoded struct, read as raw bytes) and every target "count 0" (the label is "Count", not "Count /
Distance").

Since `4242b7fd8` Oblivion takes its own branch (OblivionTopicQuestPackageFields); the names are xEdit's
(wbDefinitionsTES4.pas), nothing was read from Oblivion.exe. DIAL (lines 2286 to 2296): DATA u8, the Type (0 Topic, 1
Conversation, 2 Combat, 3 Persuasion, 4 Detection, 5 Service, 6 Miscellaneous); QSTI "Associated Quests" and QSTR
"Removed Quests" as links (an array node of xEdit's name, one per run of the subrecord); Responses counts the topic's
distinct INFO FormIDs, and the INFO list shows each FormID once. QUST (lines 3227 to 3263): DATA 2 bytes, Flags u8 (bit
0 Start game enabled, 2 Allow repeated conversation topics, 3 Allow repeated stages) and Priority u8; SCRI (under
References, as in the Oblivion item views); ICON "Icon Filename"; the stages (INDX s16; each log entry starts at a QSDT,
a top-level RAW node after its "Stages" node); the targets (QSTA 8 bytes: Target FormID, Compass Marker Ignores Locks
u8). ⚠ QSDT is one boolean, "Complete Quest" (line 3248), not a flags byte: QuestStageEntrySection prints "Complete
Quest: Yes" or "No" for Oblivion (another stored value as its number), as the Quest mode names it; New Vegas and Fallout
3 keep "Flags 0x01". PACK (lines 3049 to 3190): ⚠ PKDT is 4 bytes (Flags u16, Type u8, 1 unused) or 8 (Flags u32, Type
u8, 3 unused), chosen by size, read here from the raw bytes little-endian; the type by wbPackageTypeEnum (11 Cast Magic
is Oblivion's) and the flags by wbPackageFlags as xEdit reads Oblivion (wbDefinitionsCommon.pas lines 6712 to 6731 and
6870 to 6914; bit 12 is "Skip Fallout Behavior" for Oblivion too; bits 11 and 14 to 16 and 25 to 31 have no Oblivion
name and print as their value), in the stored width. PSDT 8 bytes: Month and Day of week by name (255 "Any"), Date,
Time, Duration u32 as stored (no meaning is claimed for a time of 255). PLDT 12 bytes: Type u32, a union read by that
Type (0 Reference, 1 Cell, 4 Object ID: a FormID; 5 Object type: a number; 2 and 3 "Unused"), Radius s32. PTDT 12 bytes:
Type u32 (0 Specific Reference, 1 Object ID, 2 Object Type), the union (a FormID, or the object type by xEdit's 36
names), Count s32; no acquire radius. Conditions (CTDA) are not shown in these views.

Measured 2026-11-17 by the lane's bounded reader (TestOutput/matrix-plan-20261116/OB-TOPIC-QUEST-SHOW/measure): Steam
3,817 DIAL (3,184 Topic, 555 Conversation, 16 Combat, 39 Persuasion, 4 Detection, 14 Service, 5 Miscellaneous; up to 294
QSTI a topic; no QSTR), 390 QUST (all DATA 2 bytes; 208 Start game enabled; 265 with stages, 240 with targets; QSDT
2,600 times 0 and 378 times 1), 7,209 PACK (561 PKDT of 4 bytes, 6,648 of 8; 1,924 Travel, 1,820 Wander; one package,
0x000292A7, with the unnamed bits 11, 14 and 15; month always 255, time 255 in 3,295). Xbox 360 (2006-2-13,
little-endian): 2,871 DIAL, 328 QUST, 5,877 PACK. ⚠ It also holds 14,397 INFO records outside every group (8,392 at the
top level after the last group, 6,005 inside its TOFT block's data), each the complementary half, by FormID, of an INFO
in a topic group, not a copy: the in-group record is the INFO without its responses, the outside one its TRDT, NAM1 and
NAM2 and the compiled script (measured by the package review's rev_toft.py; the halves by SPLIT-INFO-SCHEMA, "Xbox 360
split INFO records" below). Until that merge BMT read them as two records, both linked to the topic by FormID; the
Oblivion topic view counts and lists a FormID once, keeping the record with text (Attack: Responses 220, not 439), a
rule that is now a guard, since the parse holds each FormID once. Examples: Attack (DIAL 0x000000DC) stores 2, Combat,
with 38 associated quests (Xbox 360: 27); SEBhishaWorship19x2 (PACK 0x00097641) stores PKDT 00 00 00 00 06 CD CD CD
(Travel) and read "Find" before.

Not changed: `dialogue topic` and the CSV keep New Vegas's topic rows (Flags, Priority, Response Count 0) for an
Oblivion topic, so `dialogue topic` disagrees with `show` and the panel there; the two Xbox 360 records of an INFO were
separate records elsewhere until the split INFO merge (below); the Dialogue tab and the GECK report name the type right
(DATA[0]). Tests: OblivionTopicQuestPackageProfileTests (default suite; each with the New Vegas reading as its near
miss, without pinning its wording), OblivionTopicQuestPackageProfileRetailTests (opt-in, both masters, gated on their
SHA-256; digests from the bytes outside BMT with the package's formatting rules). Fallout4ProfileSyntheticTests and
QuestStageEntrySectionTests no longer pin New Vegas's reading for an Oblivion quest. Seen in the app window on November
20, 2026 by a UI Automation look (TestOutput/evidence-20261116/looks/out/35-record-views-ob-topic-quest-b40r): Attack's
Type "Combat", Responses 302 and 38 associated quests; Newheim's Flagon's Priority 60, its icon, its stages' Complete
Quest "No, No, Yes" and 2 targets; a package's type "Travel", its "Near Reference" location, Radius 0, Time 19 and
Duration 2.

## Xbox 360 split INFO records: Skyrim and Oblivion

The Xbox 360 masters of Skyrim (2011-9-27, big-endian, 24-byte headers) and Oblivion (2006-2-13, little-endian, 20-byte
headers) store most INFO records as TWO records with one FormID. The first, in its topic's group, is the INFO without
its responses: Skyrim ENAM and CNAM (on every one), CTDA, VMAD, TCLT, CIS2, EDID, ONAM, RNAM, TWAT, ANAM; Oblivion DATA
and QSTI (on every one), CTDA, TCLT, SCTX, TCLF, NAME, SCHD, CTDT. The second, outside every group (at the top level,
or inside a TOFT block's data), is the COMPLEMENTARY half, never a copy: Skyrim TRDT and NAM1 (on every one), SNAM on
340 and LNAM on 1, nothing else; Oblivion TRDT, NAM1 and NAM2 (on every one) and the compiled script (SCHR and SCDA on
3,545, SCRO on 3,527), whose source, SCTX, stays with the first. No signature occurs in both halves of a pair.
Measured 2026-11-29 by read-only scripts over the retail masters (TestOutput/matrix-plan-20261116/SPLIT-INFO-SCHEMA/
measure; SHA-256 726e4e76..., bc84992a..., ecaa3ad3... and a26e21ea...):

| Count | Skyrim X360 | Skyrim Steam | Oblivion X360 | Oblivion Steam |
| --- | --- | --- | --- | --- |
| INFO records | 59,507 | 31,465 | 28,811 | 19,278 |
| INFO FormIDs | 31,465 | 31,465 | 14,414 | 19,278 |
| pairs / single records | 28,042 / 3,423 | 0 / 31,465 | 14,397 / 17 | 0 / 19,278 |
| response halves in TOFT data / at the top level | 18,805 / 9,237 | none | 6,005 / 8,392 | none |
| INFO with a speaker and a line, each stored record one INFO | 0 | 13,854 | 0 | 14,554 |
| the same, each pair one INFO / NAM1 lines | 13,854 / 18,912 | 13,854 / 18,912 | 10,426 / 13,823 | 14,554 / 19,024 |

⚠ An earlier count of 9,237 split FormIDs (VMAD-PAPYRUS) saw only the top-level halves: its walk did not descend into
TOFT data. VMAD sits on 4,414 base halves and on no response half (that count's 3,602 were the top-level pairs only).

The rule (ConsoleSplitInfo, read by SchemaDrivenRecordParser): Skyrim's response group is xEdit's TES5 Response struct,
TRDT, NAM1, NAM2, NAM3, SNAM and LNAM; Oblivion's is TRDT, NAM1, NAM2, SCHR, SCDA, SCRO and SCRV; no other game has one.
A record is a response half when it holds a NAM1 and every subrecord is in the group, a base half when it holds none,
else whole. A pair is a FormID with exactly two INFO records in one plugin, a base half and then, at a higher file
offset, a response half; anything else stays as stored. Every console pair qualifies; no PC master stores an INFO twice
and no other record type repeats a FormID on either console master. The parser reads a pair as ONE record, per plugin
and before any load-order merge: its typed INFO is the base half's with the response half's lines (both extractors read
only TRDT and NAM1 from a response half, Oblivion's also its compiled script, which joins the base half's source as one
result script: "Oblivion INFO result scripts" below); its generic record keeps the base half's header and offset and
carries the response half's header (GenericEsmRecord.SplitResponseDescriptor), through which its decoded tree and its
stored subrecords read both records, spliced in the PC record's order.
Skyrim: the base half up to its first CTDA, CIS1, CIS2,
RNAM, ANAM, TWAT or ONAM, then the response half, then the rest. Oblivion: the base half up to its first CTDA, CTDT,
TCLT, TCLF or script subrecord, then TRDT, NAM1 and NAM2, then the base half's other subrecords outside the script, then
SCHR and SCDA (response half), SCHD and SCTX (base half), SCRO and SCRV (response half). That is PC's order on 28,042 of
28,042 Skyrim pairs (less NAM2 and NAM3, the editor's notes the console does not store) and on the 14,387 Oblivion
pairs whose content matches Steam's (3,583 exactly and 10,804 less only the empty SCHR the console omits; 10 more
differ in content); plain concatenation gives it on 6,102 and 215. Both Skyrim halves carry form version 40 and the
same record flags (0 on 27,999 pairs, 0x2000 on 43), and the decode takes the base half's; Skyrim's INFO fields are
big-endian like the rest of the console record (esm-xbox360.md).

What the views show: the Dialogue tab, the `dialogue` commands, `list -t INFO` and the topic views hold one INFO a
FormID with its speaker, conditions, flags, quest and lines. The Records view's Other Records > INFO holds one row a
FormID (Skyrim 31,465, Oblivion 14,414), its tree in PC's order, and its Identity section names the two stored records
(Stored As "Two records, at file offsets 0x013AE813 and 0x02713B2F (the second holds the responses)"): the decision
SPLIT-INFO-SCHEMA puts on the owner's card is one row, the two stored records named in Identity. ⚠ The Skyrim views read
every plugin through the load-order selection view, whose index is built from the scanned headers: FromParsedSources
leaves out a merged response half's header, which would make the FormID an ambiguous winner and drop the record. Before
the merge all 28,042 split FormIDs were dropped that way (read from the code, not looked at in the window), so only the
3,423 single INFO records, none with a line, reached the Skyrim Records and Dialogue tabs. A clone the FormID rebaser
made carries the response half on its RebasedOrigin. `stats` counts INFO by the parse's dialogue list (31,465 and 14,414
now); its "Total processed" stays the stored count. The Fallout 3 and New Vegas merges
(DialogueConditionParser.MergeSplitInfoRecords, EsmInfoMerger) are not reused here: their winner would be the response
half, whose ENAM or DATA flags are 0, and the converter's roles classify 6,674 Skyrim base halves Unknown. The typed
merge names the records it merged for the same index since CONSOLE-DIAL-SELECTION ("Xbox 360 and PS3 split INFO
records: Fallout 3 and New Vegas" below).

Not changed: LoadOrderSelectionView.LoadAsync (`show --load-order`, `esm cell`, `dialogue tree --load-order`, the speech
runner) indexes both headers (LoadOrderRecordIndex.Build), so a console split INFO is still an ambiguous winner there, a
Fallout 3 or New Vegas one too; no Skyrim or Oblivion Xbox 360 to PC converter; console voice playback (a console Skyrim
line now has a speaker, so a voice lookup may offer it).
Examples: Skyrim 0x0001362F (topic 0x0001360E, GetIsID 0x0001334D; base half at 0x13AE813: VMAD, ENAM, CNAM, seven CTDA
and four CIS2; response half at 0x2713B2F, top level: three TRDT and NAM1; emotions (1, 75), (1, 50), (4, 50); ILSTRINGS
ids 58581, 51216, 47081, PC's ids, the first "I can't believe you did that. You people are monsters!" in PC's table);
0x00015465 (ANAM 0x0003BB85, its response half in TOFT data); Oblivion 0x0008587C (topic 0x000000C8, QSTI 0x00003961,
GetIsID 0x000038B5; base half at 0xB9F0C5, response half at 0x1086EB3 with three responses, the first "What have we
here? A visitor?", and the compiled script). Tests: ConsoleSplitInfoTests (default suite, synthetic, each fact with its
near miss) and ConsoleSplitInfoRetailTests (opt-in, the four masters, each fact gated on its master's SHA-256). Not yet
seen in the app window.

## Xbox 360 and PS3 split INFO records: Fallout 3 and New Vegas

The Fallout 3 Xbox 360 master (2008-8-22) and the New Vegas Xbox 360 (2010-8-22; the July 2010 prototype the same way)
and PS3 (2010-9-5) masters store EVERY INFO as two records with one FormID, both big-endian. The first, always at the
lower offset and in its topic's group, holds DATA, QSTI and PNAM (on every one), NAM3 (on as many as hold a line: 22,322
and 23,238), the conditions, the links (TCLT, TCLF, NAME, TCFU), ANAM, KNAM, RNAM, DNAM and the result script's source,
SCTX. The second, at the top level or inside a TOFT block's data, holds NEXT (on every one), TRDT, NAM1 and NAM2 (22,322
and 23,238), SNAM and LNAM on some, and the compiled result script (SCHR, SCDA, SCRO; New Vegas also SLSD, SCVR and
SCRV). No signature occurs in both records of a pair. Measured 2026-11-30 by a read-only script that walks the records
as EsmTes4RecordWalker does, TOFT data included (TestOutput/matrix-plan-20261116/CONSOLE-DIAL-SELECTION/tools/
console_info_halves.py, outputs in measure/; SHA-256 716baefb..., d9fb0a33..., 291213dc..., 9c6cc468... and
50991d36...):

| Count | FO3 X360 | FO3 Steam | NV X360 | NV PS3 | NV Steam |
| --- | --- | --- | --- | --- | --- |
| INFO records | 44,654 | 22,327 | 46,494 | 46,494 | 23,247 |
| INFO FormIDs, each two records / one | 22,327 / 0 | 0 / 22,327 | 23,247 / 0 | 23,247 / 0 | 0 / 23,247 |
| second records at the top level / in TOFT data | 9,984 / 12,343 | none | 14,278 / 8,969 | 14,278 / 8,969 | none |
| FormIDs with a NAM1 / with a QSTI | 22,322 / 22,327 | 22,322 / 22,327 | 23,238 / 23,247 | 23,238 / 23,247 | 23,238 / 23,247 |
| headers of another type sharing a FormID | none | none | none | none | none |

The July 2010 Xbox 360 prototype stores 43,926 INFO records over 21,963 FormIDs the same way (14,397 second records at
the top level, 7,566 in TOFT data); the August prototype's master is the Xbox 360 final's file; the February 2011
prototype's is little-endian and stores each INFO once (23,247), as on PC.

The two records of a pair carry the same record flags on every pair, neither the deleted flag 0x20, and no INFO record
holds an EDID (TestOutput/matrix-plan-20261116/CONSOLE-DIAL-SELECTION/tools/console_info_kept_header.py, outputs in
measure/*.kept.txt).

The typed parse merges a FormID's records into one INFO (DialogueConditionParser.MergeSplitInfoRecords: it starts from
the record with the most lines and fills the other fields from the rest). The merged INFO keeps that record's Offset
and, as before, the lowest stored offset as its RawRecordOffset. Since CONSOLE-DIAL-SELECTION it also names every other
stored record of the FormID, every one but the header at its Offset, in DialogueRecord.MergedRecordOffsets (internal:
the FormID rebaser's clone does not carry it, so it is read from a plugin's own parse), and only when every record was
read big-endian. FromParsedSources leaves those headers out of its index (ConsoleSplitInfo.MergedRecordOffsets, beside
the Skyrim and Oblivion response halves), so each console INFO is one version, the header at the INFO's own Offset, and
stays in the view. Modeled on the merge's order by the same script, that version is the record with the lines on 22,322
of the 22,327 Fallout 3 INFO and on 23,238 of the 23,247 New Vegas INFO (Xbox 360 and PS3); on the 5 and 9 with no line
in either record the merge starts from the first record in the scan, the lower one. ⚠ Do not keep the lowest header
instead: FalloutDialogueSpeakers (the speakers offered for a line's voice file) requires the winning version's offset to
equal the INFO's Offset, and would find no speaker for any console line. On a PC master the parse names nothing and
nothing is left out. A little-endian plugin that stores an INFO twice (the duplicate xEdit reports; no PC master or DLC
does) names nothing either: its FormID stays an ambiguous winner and leaves the view, since no read of that plugin gives
the field-by-field merge.

⚠ Before, both headers were indexed and every console INFO was an ambiguous winner. Since 4420f0a26 (November 23) the
Dialogue tab reads that view for a standalone Fallout 3 or New Vegas master (through the opt-in that 902636b17 added the
same minute), so on these masters it listed the quests and topics without one line: look 110 on build 69 (November 30)
logged "Topic INFO coverage: 0/6381 topics have INFOs" (Fallout 3) and "0/18215" (New Vegas Xbox 360 and PS3), and its
searches for "State your business in Rivet City" and "I think I have an extra shovel" found no topic (the triage:
TestOutput/evidence-20261116/looks/prep/110-plugin-dialogue/TRIAGE-b69-1130b.md). Every other reader of that view lost
the same INFO (inferred, not looked at: the Actors details' speech and dialogue audio once the tab opened, the world
map's actor selection). `dialogue tree` without `--load-order` reads the parse and kept every line (read from the code).

Examples: Fallout 3 0x00046BAA (Harkness, quest MQ03 0x00014E89, topic GREETING; first record at 0xB06E1D in the topic's
group, DATA, QSTI, PNAM, two NAM3, CTDA and six TCLT; second at 0x1412A98, top level, "Hold it right there." and "State
your business in Rivet City."); New Vegas 0x0015A207 (Morgan Blake, quest VES34Vault 0x00159FA0, topic GREETING; Xbox
360 at 0x102C194 and 0x1C1EA55, PS3 at 0x102DC32 and 0x1C21A4A; "Oh, you here to work? I think I have an extra shovel
around here somewhere."). The view's version of each is its second record (Fallout 3 0x1412A98; New Vegas 0x1C1EA55 and
0x1C21A4A). Tests: FalloutConsoleSplitInfoTests (default suite, synthetic: the merge's report; the window's route on a
big-endian plugin of each game, the INFO once, its version at its Offset, with its speaker and line and found by the
Quest picker's search; near misses, a topic stored twice stays an ambiguous winner, the same parse without the report
drops the INFO, and the same plugin little-endian keeps the INFO an ambiguous winner) and
FalloutConsoleSplitInfoRetailTests (opt-in, the three console masters and the two Steam masters, each gated on its
SHA-256). Not yet seen in the app window: look 110's console parts on the next build are the check.

## Oblivion INFO result scripts

An Oblivion INFO stores its result script as xEdit's TES4 "Result Script" (wbDefinitionsTES4.pas, wbResultScript):
SCHR (20 bytes: 4 unused, reference count, compiled size, variable count, type), SCDA "Compiled result script", SCTX
"Result script source", then SCRO and SCRV. OblivionDialogueExtractor reads it into DialogueRecord.ResultScripts as the
New Vegas INFO walk reads its own, little-endian on both masters, and decodes the bytecode with Oblivion's own command
table (DialogueResultScriptParser.BuildResultScriptsWithTable, as QuestStageEntryReader does; New Vegas's table names
0x107B IsGreetingPlayer where Oblivion's names it PayFine). The source is the stored text to its NUL (Windows-1252),
never trimmed or rewrapped. SCHD is not read, as the New Vegas walk does not read it. Measured by read-only scripts
(TestOutput/matrix-plan-20261116/OB-INFO-SCRIPTS/measure, from tools/):

| Count | Oblivion Steam | Oblivion X360 (each pair one INFO) |
| --- | --- | --- |
| INFO | 19,278 | 14,414 |
| with an SCHR | 19,231 (13,516 holding nothing else of a script) | 3,545 (in response halves) |
| with a result script (a source, bytecode or a reference) | 5,718 | 3,680 |
| ... with bytecode | 5,552 | 3,545 |
| ... a source alone | 166 (163 beside an empty SCHR, 3 beside an SCHD) | 135 (3 beside an SCHD) |
| with an SCHD in place of an SCHR (44 hold nothing else) | 47 | 47 (in base halves) |

Every SCHR on both masters agrees with its SCDA's length and its reference count and declares no variable, and no SCTX
is empty; on Steam's, no INFO stores NEXT, SLSD or SCVR, SCTX never comes before SCHR or SCDA, and no SCTX holds a byte
of 0x80 or above. On the Xbox 360 master the block is split (above): the response half holds SCHR, SCDA and SCRO, the
base half SCTX (or SCHD). ConsoleSplitInfo.Merge reads a pair's script as the extractor reads the spliced records: the
response half's compiled part, its reference table in the stored order the bytecode addresses by slot, with the base
half's source; a half without a script gives the other half's (3,545 pairs hold both parts, 135 the source alone, 44 an
SCHD alone; no other shape). Against Steam's record of the same FormID, of the 3,724 pairs holding a script subrecord:
SCTX equal on 3,718, SCDA on 3,720, the references in order on 3,719.

What the views show: the Dialogue tab's Details, "Result Script" (the source as a code block, else the decompiled text,
else "Compiled only (n bytes)") and a "Result Script Ref" link a reference, as for New Vegas; the Records panel's INFO
(its schema tree, where the decoder keeps SCTX as raw bytes) the source under "Result script source", inline code
(DecodedTreePropertyAdapter); `esm reports` a Result Scripts section (GeckDialogueWriter); the usage index ("Used by")
the INFO's topic for each form its script references. Still raw in that panel, a known gap: SCHR ("<20 bytes>"), each
SCRO and SCRV ("<4 bytes>"; an SCRO links no form), since the TES4 schema's Result Script group is entered only at SCDA
(SchemaRecordDecoder takes a group's direct signed children). Not changed: DialogueRecord.HasResultScript stays false
for Oblivion. New Vegas sets it on any SCHR (on all 23,247 of its INFO), which would mark 19,231 Oblivion INFO. The
Dialogue tab's end line reads it on a row with no linked choice and no Goodbye flag; counted by a proxy (an INFO with no
TCLT and no Goodbye flag: 11,794 on Steam; the viewer also counts its follow-ups' choices), New Vegas's rule would give
"Runs a result script; no replies stored" to 11,757 Steam INFO, and a rule on the scripts themselves
(ResultScripts.Count > 0) to 1,877. With the flag off, those rows keep their end line. `show` of an Oblivion INFO
(GenericShowRenderer) still prints its SCTX as raw bytes. The decompiled text resolves no other script's variables (the
schema parse reads none). Examples: 0x0008587C, "set MG14Plot.camillacombat to 1" CR LF "set MG14Plot.doonce to 2", 28
bytes, SCRO 0x00003961 (on Xbox 360 the source in the base half at 0xB9F0C5, the rest in the response half at
0x1086EB3); 0x0000C1BD, five lines, 86 bytes, six SCRO 0x00000014, 0x0006B690, 0x0000C1FC, 0x0000C1FD, 0x0000C1FE,
0x0000C1B8 (not FormID order); 0x0004575F, "player.PayFine". Tests: OblivionInfoResultScriptTests and
ConsoleSplitInfoTests (default suite, synthetic), OblivionInfoResultScriptRetailTests (opt-in, both masters, gated on
their SHA-256). Not yet looked at in the app.

## Oblivion activators, doors, furniture, lights, statics and trees in the record views

⚠ These six types are NOT profile records: an Oblivion load keeps New Vegas's typed handlers for them (RecordParser's
schema bridge overlays Activators, Doors, Furniture, Lights, Statics and Trees, which the world viewer reads), and the
same records also sit in GenericRecords as schema records. Until `4d1e2816a` `show` printed the typed records through
the typed renderers (ShowCommand's DoorShowRenderer to StaticShowRenderer; TREE, with no typed renderer, through
GenericShowRenderer's schema tree) and the Records panel through BuildProperties' reflection route, with FlagRegistry's
New Vegas names: an Oblivion Gate (DOOR FNAM bit 0) read "Automatic", Hidden (bit 2) "Minimal Use", Minimal Use (bit 3)
"Sliding"; furniture MNAM bits 0 to 4 read "Front" to "Up", names xEdit does not give; a light's Time read "Duration:
-1s"; a tree in `show` listed one SpeedTree seed (⚠ the schema decoder reads ONE u32 a SNAM subrecord, and an Oblivion
tree stores all its seeds in one); no door showed its random teleport destinations (TNAM;
MiscWorldObjectHandler.ParseDoorFromAccessor has no TNAM case).

Since `4d1e2816a` an Oblivion record of the six types takes OblivionWorldObjectFields, read from the record's STORED
subrecords (GenericEsmRecord.ReadSubrecords), little-endian, not from the decoded tree: OblivionWorldObjectShowRenderer
sits right before the typed world-object renderers, and BuildProperties takes the view for the typed row or the schema
record of its FormID, then adds Count and Use, placements and usage references as the typed route did. Every other game,
a record with no file behind it and a big-endian record keep the typed route; the typed records and handlers are
unchanged. ⚠ A record of a load order is a CLONE the FormID rebaser made, with no source of its own (ReadSubrecords is
null): the view reads its RebasedOrigin with the origin's MapFormId applied to every FormID it links, as
RecordScriptData reads a clone's VMAD. In the panel the placements and usage rows go after the view's own References
rows: one References heading. Layouts (wbDefinitionsTES4.pas; nothing was read from Oblivion.exe, the names are
xEdit's): the model group of all six (wbTexturedModel, Oblivion arm): MODL "Model" (xEdit's "Model Filename"), MODB
"Bound Radius" (⚠ a float; OblivionSchema.g.cs keeps it as a byte array "Model Info"), MODT "Textures", 24-byte hash
entries (shown by number). ACTI (lines 1746 to 1756): FULL, SCRI, SNAM "Sound". DOOR (2298 to 2319): SNAM Open, ANAM
Close, BNAM Loop Sound; FNAM u8 Flags (0 Oblivion Gate, 1 Automatic Door, 2 Hidden, 3 Minimal Use); TNAM "Random
Teleport Destinations" (CELL or WRLD each). FURN (2464 to 2473): MNAM "Marker Flags", 4 bytes with no named bit, shown
as stored ("01 00 00 40"). LIGH (2675 to 2712): FULL, ICON, DATA (Time s32, Radius u32, Color RGB and an unused byte,
Flags u32 with eleven names, bit 4 being xEdit's "Unused", Falloff Exponent, FOV, then Value u32 and Weight only in a
32-byte DATA: ⚠ 24 and 32 bytes are both stored), FNAM "Fade value", SNAM. STAT (3663 to 3675): the model only (no DMTL
stored). TREE (3677 to 3699): ICON "Leaf Texture", SNAM seeds (u32 each), CNAM "Tree Data" (seven floats and Shadow
Radius, an s32 at +20), BNAM "Billboard Dimensions". Floats print by OblivionActorProfileFields.AsStored, as the actor
views do (the shortest round-trip text, ".0" on a whole number: "90.0", "1500.0"): ⚠ three Steam lights store the
falloff exponent as the bits 0x00000001 or 0x00000002 ("1E-45", "3E-45"), which F2 formatting printed as "0.00".

Measured 2026-11-17 and 18 by the lane's bounded reader (TestOutput/matrix-plan-20261116/OB-WORLDOBJ-SHOW/measure):
Steam 1,252 ACTI, 501 DOOR, 186 FURN, 1,625 LIGH, 6,014 STAT, 142 TREE; Xbox 360 (2006-2-13, little-endian) 790, 415,
168, 1,451, 5,217, 116, none of them outside a group (its 14,397 INFO and 2 TOFT records outside every group hold no
record of these types; its other 16,025 TOFT records, inside a group, are all empty: the TOFT split corrected
2026-11-29, OB-X360-TOFT/measure). On both: 24 Oblivion gates; 18
doors with 98 destinations (up to 14 a door); 3 carried lights (bit 1), all with FULL and a 32-byte DATA; every 32-byte
DATA stores Value 0 and Weight 0; Time -1 in all lights but two (1 and 1000); 57 trees with more than one seed (up to
7); 30 distinct MNAM values. Steam only: 7 trees store Shadow Radius 0xCDCDCDC0 (-842,150,464, xEdit's default).
Examples: MS94OblivionGate (DOOR 0x0005A01A) stores FNAM 01 and four WRLD destinations; Torch02 (LIGH 0x0002CF9F) Time
1000, flags 0x3B; TreeDeodar (TREE 0x00022C53) seven seeds in one 28-byte SNAM.

Not changed: the GECK-style report's door, light and furniture sections (GeckWorldObjectWriter.cs:356-358 and 409: typed
records, New Vegas's rows: it still prints "Duration: -1s" and "Flags: 0x01" for the same records, a known disagreement
with `show`), `list`, `diff`, the CSV type map, the record header flags (shown nowhere), and the panel's second listing
of these records under Other Records, a fault older than this change (a follow-up: EsmBrowserTreeBuilder.cs:50-67, Pick
returns a non-empty typed list without consuming the schema type, and :144, Furniture takes result.Furniture without
Pick; those rows now take the same view). CELL, WRLD, WATR, WTHR, LTEX and REGN still take the typed routes. Tests:
OblivionWorldObjectFieldsTests (default suite; near misses the typed reading, without its wording),
OblivionWorldObjectPanelSourceContractTests (the panel's one call), OblivionWorldObjectFieldsRetailTests (opt-in, both
masters, gated on their SHA-256; digests from the bytes outside BMT with the package's formatting rules). Seen in the
app window on November 20, 2026 by a UI Automation look
(TestOutput/evidence-20261116/looks/out/35-record-views-ob-worldobj-b40r): MS94OblivionGate's Flags "Oblivion Gate" and
its 4 random teleport destinations; Torch02's Time 1000, Falloff Exponent "1E-45", its flags by name and no Duration
row; TreeDeodar's 7 SpeedTree seeds and tree data; a bed's Marker Flags "02 00 00 80". Remaining differences between the
Oblivion views (follow-ups): the weapon and armor views print floats by fixed formats
(OblivionItemProfileFields.cs:116-123, Fixed: F2 for speed and reach, "0.0#" for weight), the actor and world-object
views by AsStored. The profile route (weapons, armor, actors, topics, quests, packages:
EsmBrowserTreeBuilder.BuildProperties, the RecordProfiles branch) appends no placements or usage rows at all, so none of
those views has a second References heading; it also shows no Count, Use or placements for them.

## Morrowind records and dialogue

**Which game a load carries** (`1bf0d2526`). A plugin's game is decided once, by EsmFileAnalyzer, through
GameDetector.DetectFromBytes: for a file with a TES4 (or big-endian 4SET) header, the header's framing and HEDR version
refined by the master list and the file name (Oblivion, Fallout 3, New Vegas, Skyrim, Fallout 4, Fallout 76, Starfield);
for a file the scan walked as TES3 framing (Morrowind.esm, Tribunal, Bloodmoon, both Xbox masters, a .ess save through
the CLI), Morrowind; for anything else, Unknown (a "TES4" too short for a record header, a file of no format).
Tes3RecordParser and the TES4 parser copy the scan's game into the collection; MergeWith keeps the first game that is
not Unknown, so a merged Morrowind, Tribunal, Bloodmoon order is Morrowind. Memory dumps take MinidumpAnalyzer's game,
classic installs ClassicGameAnalyzer's. Before `1bf0d2526` the analyzer asked the detector only for a TES4 header, so
every TES3 load was Unknown and branches asking for Morrowind were passed over on real files. IsTes3 stays the record
stream's framing marker: it picks the TES3 parser (SemanticFileLoader.ParseRecords), the TES3 namespacing and dialogue
merge, the record tables (ClassicRecordCategories.RowsFor) and the record names (RecordNamesGame); on every loader route
`IsTes3 == (Game == Morrowind)` holds, and a hand-built collection with the framing and no game still takes Morrowind's
tables. The Actors tab waits for the semantic records for Skyrim, Morrowind and an unclassified plugin by name
(Core/Ui/ActorsTabSourcePolicy). Tests: Tes3GameIdentityLoadTests, ActorsTabSourcePolicyTests, opt-in
Tes3GameIdentityRetailTests (the Steam masters, both Xbox masters, the merged Data Files).
Built and tested in the Bethesda session's commit build 39 (its clone at `392a94dad`, the Shared pin `decfa7f3`): 0
errors and no locked-file warning (00:16:25); the default suite 45,675 tests, 35,394 passed, 0 failed, 10,281 skipped;
the package's real-data groups (RUN_BUCKET_B): the game of the five Morrowind masters, alone and merged, 13 of 13; every
real-data class of Morrowind's readers, 166 of 166; every real-data class of the dialogue view, 305 of 305, 0 failed
(build-39.log, touched-39.txt, tests-39-summary.txt).
Printed with this build's program (TestOutput/matrix-plan-20261116/MW-GAME-IDENTITY/measure/out-b39, beside out-b32 of
build 32) on the installed Morrowind.esm: `esm packages` no longer prints
"the game was not detected; condition functions are named from the FalloutNewVegas table (assumed)", and its JSON says
game Morrowind, gameAssumed false (before: Unknown, and FalloutNewVegas assumed); `world preview` prints
"game: Morrowind" (before: Unknown) and writes a PNG byte for byte the one build 32 wrote; `stats`, `list -t WRLD`,
`show` of Caius Cosades, `esm actor-details` and `dialogue stats` print what build 32 printed. `dialogue tree` counts
1,334 Choice steps for the file and 1,940 for the three masters merged: the counts build 36's program prints (build 32
printed 1,335 and 1,672, before the commits of builds 35 and 36), so this package does not move them. Not looked at in
the app window on this build: the Actors tab waiting for its records and then listing them is owed a look.

Records view and `show`, a Morrowind (TES3) plugin (`2b9b1e0c6`): every record carries its own data,
read at parse time from its stored subrecords by xEdit's TES3 layouts (`GenericEsmRecord.Tes3`, Tes3RecordData); its
presence is the only route to the Morrowind views (NPC\_, CREA, WEAP, ARMO, DIAL, INFO), and every other game's records
carry null. A reference is an editor id resolved case-insensitively in the record types its field names (xEdit's target
comments; Tes3ReferenceFields) and shown as a link; ids collide only between an object and a topic, class, faction or
spell (289 ids in Morrowind.esm, none between two objects: measured by the package, not pinned). The last loaded
definition wins (OURS: the highest synthetic FormID); in the GUI the primary plugin is stamped 0x00 and the Load Order
entries 1 to n, so an expansion opened as the primary loses to its entries (the app's rule, not the game's). A deleted
winner (a DELE subrecord or the deleted flag) shows "(deleted)" without a link (no master deletes a record, so this
branch has met no real data); an id that resolves nowhere shows the stored id and "(not found)", without a link; a
replaced INFO shows "Replaced by". Every other TES3 type keeps its decoded field tree, whose reference leaves link
through the same index. Labels and enum names are xEdit's (wbDefinitionsTES3.pas, wbDefinitionsCommon.pas), with these
of OURS: the SCVR operators '0' to '5' read =, !=, >, >=, <, <= (measured: `Item ... op '2' value 0` 279 times and
`Dead ... op '2' value 0` 332 times in Morrowind.esm, where only "greater than" can hold; xEdit labels '2' Less Than);
function code "25" is PC Mysticism and "35" PC Mercantile (Inferred from the table's column pattern; xEdit lists 13619
twice) and "29" PC Security (Inferred by elimination); an INFO speaker resolves in NPC\_ then CREA (xEdit names NPC\_
only).

A Morrowind topic lists at most 200 responses in its Responses list; when it has more, a row 'Not listed' after the list
says how many more ('N more; open the topic in the Dialogue tab'; `38ae81db7`; before, the note was a 201st item of the
list), and `show` prints it as "Not listed: N more; open the topic in the Dialogue tab". In the Records panel this row
is, since `8894fb7f9`, the link "Open all N in the Dialogue tab" under one heading that counts all N
responses (200 listed); `show` prints the line as before.

Script ids (`6ce4d90c2`): a TES3 SCPT has no NAME; its id is the first 32 bytes of its SCHD, read as NAME is read (ASCII
to the first zero, the end trimmed; a SCHD shorter than 32 bytes gives no id). Measured by the package's helper on the
installed masters: Morrowind.esm 632 SCPT, none with a NAME, all 632 starting with a 52-byte SCHD, 632 distinct ids,
SpyMasterScript among them; Tribunal 263 and Bloodmoon 336, the same shape. Before `6ce4d90c2` every Morrowind script
reference read "(not found)". Scripts now carry that id, so a script reference links to its SCPT, the record tree names
a script by its id and `list -t SCPT` fills the EditorID column. A script id never enters the maps keyed by id alone
that resolve a placed reference's base, type and model, so cell references resolve as before. Ten ids are shared by a
script and another record (the same helper): `rollie` and `sleepers` DIAL and `sound_boat_creak` SOUN in Morrowind.esm;
`matchmakefons`, `matchmakegoval` and `matchmakesunel` GLOB and `marktrstartscript`, `tribfabattackcheck` and
`tribunalmain` SSCR in Tribunal; `bmstartupscript` SSCR in Bloodmoon. `show <plugin> <id>` prints the record it printed
before and names the script on a line `Also SCPT 0x<FormID> <id>: show it by its FormID.`; the script of a shared id is
shown by its FormID (`show` has no type option). `export scripts` writes nothing for Morrowind before `d42285042`; since
then it writes each script's stored source (see the notes that followed `export scripts` in the command list). Tests:
Tes3ScriptIdTests and Tes3ScriptShowTests (default suite).

Where a Morrowind script lives (measured 2026-11-17 on the Steam masters, the 2002-5-18 Xbox master and the GOTY Xbox
master by MW-SCRIPTS-EXPORT's census): a SCPT holds SCHD (52 bytes in all of them: the name in 32 bytes, zero-padded,
then five u32: shorts, longs, floats, compiled size, local variable size), SCVR (the variable names, zero-separated;
present in 433 of Morrowind.esm's 632 scripts, the others declare none), SCDT (the compiled data, all 632) and SCTX (the
source text, all 632), in that order; none is deleted. Counts: Morrowind.esm 632 SCPT, Tribunal.esm 263, Bloodmoon.esm
336, Xbox 2002-5-18 631, Xbox GOTY 1,207. Every SCTX is CR LF, none is empty or holds a zero byte. Bytes above 0x7F, all
Windows-1252 punctuation: vampdreamScript (four 0x92, Morrowind.esm and both Xbox masters), playScript (four 0x93 and
four 0x94, Tribunal.esm and GOTY), WolfDoorScript (one 0x92, Bloodmoon.esm and GOTY). One name field holds bytes after
its zero: Bloodmoon.esm record 260 stores "begin", a zero byte, "venRock" (its source opens "Begin Pub_RavenRock", then
a line "begin "), so its id is "begin"; the GOTY Xbox master holds the same script (record 2625, the same 2,017 SCTX
bytes by SHA-256). The GOTY playScript is another text than Steam Tribunal's: 12,805 bytes (SHA-256 87387451...e9a2)
against 12,991. No name holds a character a file name cannot, and none occurs twice in one master ignoring case; 17
names occur in more than one of the three Steam masters (`endgame`, `float`, `signrotate` among them).

Dialogue (the Dialogue tab; `dialogue topic`, `tree` and `npc`): for Morrowind the Dialogue tab reads the whole load
order (before `2b9b1e0c6`, the primary plugin only, so Tribunal's and Bloodmoon's lines were reachable only with an
expansion opened as the primary); every other game reads what it read before. Topics merge by name and INFOs by id;
since `d07d305ad` an INFO takes its place in its topic by Morrowind rules 3 and 4 (read in Morrowind.exe,
DIALOGUE-SYSTEM-RE L2-MW, A-verify section 4), word for word:

3. List order at load: the first file's INFOs in stored order (an empty PNAM puts one at the head); a later file's new
   INFO goes after the INFO its PNAM names (case ignored), at the head when its PNAM is empty, at the tail when the name
   is not found. Read by both; measured 2,882 of 2,884 against the GOTY master.
4. A redefined INFO whose PNAM changed (exact compare) moves after the INFO its new PNAM names, to the head when the
   PNAM is empty or names nothing, and stays when it already follows that INFO. Read by both; it decides 16 retail
   topics.

A redefinition whose PNAM is unchanged keeps its place (rule 4's "changed" condition; before `d07d305ad` BMT put every
redefinition again right after its PNAM). The first file is stamp 0, the program's file index 0 (read, MW-A section 2
step 4, confirmed as F2-4; BMT stamps source i of a load order i). A deleted INFO (DELE) is placed like any other and
holds its place for the INFOs placed after it, as rule 2 implies ("a deleted INFO never passes. Read by both."); before
`d07d305ad` BMT removed it at once, so a later INFO naming it went to the end. No master deletes an INFO (0 of 36,954
INFO records). Inferred: the stored PNAM a later file is compared with is the last definition's (the two readings differ
for 562 INFOs and both give 2,882 equal topics), and a later definition of a deleted INFO brings it back. OURS: a
deleted INFO is left out of the view; an id the first file repeats is taken as a redefinition (none in the masters).
The Dialogue tab shows a topic's responses in story order since `e27751012` (When a response is said, above); this
merge's order, the order Morrowind.exe tests them in, is each response's Details line when every master of the opened
file is loaded.
Open: in the Dialogue tab the PRIMARY file is stamped 0, so a primary plugin counts as the first file although the game
loads it last. Speakers, factions and races resolve across the merged load order. Tested: the Steam masters merged as
Morrowind, Tribunal, Bloodmoon give the GOTY Xbox master's counts, 2,884 topics and 31,822 INFOs, and of an INFO both
expansions define, Bloodmoon's wins (Tes3RecordsRetailTests); the merge's INFO order equals that master's in 2,882 of
2,884 topics, where the rule before `d07d305ad` gave 2,881 (measured November 17, 2026 by MW-MERGE-ORDER's own reader
and again by its reviewer's; pinned by the opt-in Tes3DialogueMergeOrderRetailTests). "attack" and "greeting 1" differ
by content only: the GOTY master alone holds INFO 3188920798324024752 (the front of "attack"), the merge alone
Tribunal's 2736297202775214789 (Dandras Vules, in "greeting 1"); their common INFOs are in the same order. The change
reorders "idle" (269 of 879 rows; Tribunal's 16462055017136588 is now row 611, Bloodmoon's unchanged redefinition
2839423402756528244 row 679) and "greeting 1" (964 of 1,528 rows; row 554 is now Tribunal's 19137490125553988, where it
was Bloodmoon's 14849203321598615886). On the three masters (36,954 INFO records) the cases are: first file appended
21,338, first file to the front by an empty PNAM 2,355; later new after its PNAM 6,995, later new to the front 1,134,
later new naming nothing 0; redefinitions with an unchanged PNAM 4,502, already after the INFO their new PNAM names 613,
moved 17, moved by an empty PNAM 0, moved naming nothing 0. Each master opened alone, and the GOTY Xbox master, keeps
its stored order under both rules in every topic. Each line shows its filters, its decoded conditions and its result
script as stored; Journal, AddTopic and Goodbye are read from the script by OUR grammar (one command per line, a quoted
run one token, commands inside `if` blocks read too). The word Choice may end in one ':' (Inferred for Choice alone from
its 161 shipped `Choice:` lines; the colon is not stripped from any other command, and no `Journal:`, `AddTopic:` or
`Goodbye:` line is in the three masters, measured, so nothing a person sees differs). Since `43162f577` the argument of
Choice, the rest of its line, is read by Morrowind rule 27 (Tes3ChoiceArgument), so the 161 `Choice:` lines and two
others give the answers the game gives; a ';' outside quotes still ends a line (OURS: the compiler's handling is not
read), which keeps one line of "overdue payment" at two answers where the program's parser reads three. A STATED
DIFFERENCE: after an opening quote or a number with nothing appended since, the listing shows the program keeping the
buffer's previous text (read once, by this package's reviewer, in f_5bff00.txt at 0x5c002c and 0x5c000d; not a checked
rule); the app gives the empty answer there: a difference that no line of the three masters reaches (measured: 0). A
Choice n step lists the same topic's lines with the condition Choice = n, and Back and Forward walk it (OURS); the steps
live only in what the Dialogue tab and the CLI read, so `esm reports` sees no synthetic id. A line without a Choice
returns to the topic list (OURS). Since `43162f577` the topics a line names are the names Morrowind.exe marks in it, by
Morrowind rule 21 (Tes3TopicMarks, on the text's Windows-1252 bytes): load order, word start, no word end, the line's
own topic included, quest-name and Voice INFOs unmarked. The marked topics are listed under "Topics named in this
line:", except one with no response in the merged load order (rule 22 makes a mark a link only when the speaker has a
response; in the masters this leaves out "my tale", marked in 15 texts); whether THIS speaker has a passing response is
not applied yet (the label's tooltip says the list also holds names the game shows as plain text). The GOTY Xbox
master's INFO DATA is 8 bytes (type, a byte kept as stored, u16 index, ranks: tested on all its INFOs).

Morrowind rules read in Morrowind.exe that the dialogue readers apply (numbered as the verifier numbers them):

MW 21. Mark topic names in a response text each time it is read: for every non-deleted, non-Voice topic in the order
topics were first loaded (not longest first, not alphabetical), mark each place where the text, ASCII case ignored,
starts with the name, at the text start or after `"`, `'`, space, newline, 0x92 or 0xb4, at a letter or a byte
0x81..0xff other than 0x92 and 0xb4; do NOT require a word end; skip a place inside an earlier mark. Quest-name (QSTN),
Voice and deleted INFOs are not marked. Read by both; re-measured by both.

MW 22. When the line is shown, a mark is a live link only if the speaker has an INFO for that topic passing with the
disposition test off; showing it adds the topic to the known list at once. Otherwise the name is plain text. Read by
both.

MW 27. The Choice argument grammar at run time: quotes toggle (opening restarts the answer), outside quotes commas and
spaces are dropped, a number starts only at a digit after a space and ends one answer; the byte after the number's
digits is skipped. The argument is the compiled script's stored text; how the compiler stores it: Not read. Read by both
(storage at run time: Read by one).

Applied since `43162f577`: MW 21 in full except "non-deleted" for a topic (BMT does not read a DIAL's
deletion; no master DIAL is deleted, measured); MW 22 only where the data alone decides it (a topic with no response is
not listed); MW 27 on the source text, the ';' rule ours. Not part of a verified rule and taken as follows: an answer
keeps at most 200 characters, a further one replacing the last (read in the verifier's listing by this package's writer
and its reviewer, 0x5c0007 to 0x5c0014; reader B wrote 199; not a checked rule; the longest master answer is 197
characters, measured); a digit as the argument's first character is text (the program reads the byte before its buffer:
not read).

Measured by the package's helper on the Steam masters merged (Morrowind.esm 79,837,557 bytes, Tribunal.esm 4,565,686,
Bloodmoon.esm 9,631,798; 2,884 topics, 31,822 INFOs), equal to the second reader's counts: 24,962 marked texts, 63,347
marks, all of Regular topics, the own topic marked in 4,737 texts, and the old rule's topic set differing on 4,501
texts; the lists hold 56,264 (text, topic) pairs, the 56,279 marked pairs less the 15 of "my tale"; 1,413 result lines
start with Choice (case ignored), 161 of them `Choice:`, and the old and new readers differ on 163 of them (the 161,
"something special" and "Stalhrim"; the readers' 164 also counted "overdue payment", which the ';' rule keeps). Pinned
by Tes3TopicMarksRetailTests and Tes3InfoDetailReaderRetailTests (opt-in).
Seen in the app's window on build 36's program with the display on (November 17, looks 27 morrowind-marks,
morrowind-choice and morrowind-tale, chain x4): Vivec's response under "persecute the Dissident Priests" lists
Ordinators, Dagoth Ur, Shal and Dissident Priests under "Topics named in this line:", Huleeya's first response under
"persecution of the Nerevarine" lists seven names, Elbert Nermarc's third response to "strange devices" in Tribunal.esm
shows the one reply "Continue" read from its Choice line, and Athellor's refusal under "hire an explorer" names no topic
and shows no label; the owner has not seen it.

A Data Files folder given to `dialogue topic`, `tree` or `npc` is ordered by OUR rule (Tes3LoadOrderRule): (1)
dependency (a file after every master its header names; masters before plugins among files with no dependency between
them), (2) modification time in whole seconds, (3) the game's own masters in release order, Morrowind, Tribunal,
Bloodmoon, (4) ordinal file name; the commands print the order they used and any named master the folder lacks. On the
Steam install the three masters were written within 0.37 s of each other (2026-06-15 18:47:11) and Morrowind.ini lists
them alphabetically, so the release-order key decides: Morrowind, Tribunal, Bloodmoon. What the game's loader does is
not read.

Read in Morrowind.exe since the dialogue lane L2-MW (rules MW 19 to 33) but not yet applied (each rule marked OURS above
waits on one of them or on R5): R1, the INFO filter's comparison for each SCVR operator character (MW 9, 10); R2, what
`Choice` does after an answer is picked (MW 25, 26: the whole current topic walked again; the answers' words are
applied, MW 27); R3's last part, which marks become links (MW 22: the speaker must have a response; the marks themselves
are applied, MW 21); R4, what `Goodbye` does (MW 28) and where the conversation goes after a line with no Choice (MW
29). Not read: R5, the loader's order of Data Files; how the script compiler stores a Choice argument.

Tests: Tes3IdIndexTests, Tes3RecordViewsTests, Tes3DialogueTreeBuilderTests, Tes3LoadOrderRuleTests and the package's
other classes (default suite); opt-in Tes3RecordsRetailTests on the installed masters and the GOTY Xbox master, 4 of 4,
and the opt-in classes that reach the TES3 parse, the load order and the rebaser, 56 passed, 0 failed, 4 skipped. Built
and tested by the Bethesda session in its own build clone (at `f6c85d836` with the Shared pin `0a7c7b7d` and six
packages applied together; build.ps1 -Full -AnalyzerProfile Development, both targets, 0 errors); the Full analyzer
profile was not run.
Since `d07d305ad` the merge's order is pinned by Tes3DialogueMergeOrderTests (default suite: an unchanged PNAM keeps its
place, a moved INFO naming nothing goes to the front, a new one naming nothing to the end, the first file keeps its
stored order, a deleted INFO holds its place, an id redefined in another case names its replacement) and the opt-in
Tes3DialogueMergeOrderRetailTests (the three Steam masters merged against the GOTY Xbox master: 2,882 of 2,884 topics in
its order, "attack" and "greeting 1" each one INFO apart). The Records tab's "Replaced by" row matches a response id
with case ignored, as the merge does (no INAM or PNAM of the three masters holds a letter, measured).
Built and tested in the Bethesda session's commit build 39 (its clone at `392a94dad`, the Shared pin `decfa7f3`): 0
errors and no locked-file warning (00:16:25); the default suite 45,675 tests, 35,394 passed, 0 failed, 10,281 skipped;
the package's real-data groups (RUN_BUCKET_B): the merged Steam masters against the GOTY Xbox master, 1 of 1; every
real-data class of Morrowind's readers, 166 of 166, 0 failed (build-39.log, touched-39.txt, tests-39-summary.txt).
Not looked at in the app window on build 39; no command-line run of its program was recorded for it.

Looked at in the app on 2026-11-16 by the Bethesda session, four UI Automation looks on its own process started between
15:07 and 15:40 CST (build 12 at `6d7958b39`, whose TES3 code is that of `2b9b1e0c6`; Morrowind.esm of the Steam install
opened alone with --file; results and pictures in
TestOutput/evidence-20261116/looks/out/08-morrowind-records-{npc,items,dialogue,dial-link}-t12). Seen: the record tree,
nine roots from "Characters (4,209)" to "Other Records (27,246)"; Caius Cosades (NPC\_, 0x0000202C) with
"Race | Imperial", "Class | Monk (Monk Service)", "Faction | Blades" and both body parts as links, his inventory and
spells listed as links, the Class link opening the CLAS record Monk and Back returning to him; the rows of Iron Dagger
("Type | Short Blade One Hand", "Chop | 4-5") and of Netch Leather Boots ("Armor Rating | 5", four Body Parts links, the
Left Foot link opening the BODY record a_netch_m_boot_f and Back returning); Mudcrab (CREA) with its stats, skills,
attacks and a random_crab_meat link; the DIAL record murder of Processus Vitellius (0x00006324) with "Responses | 20"
and its 20 responses as links ("1. Socucius Ergalla (chargen class)"), one of which opened the Dialogue tab on that
topic. The Dialogue tab listed "Unassigned Topics | (2358)"; the topic showed
"20 possible responses (game selects based on conditions):" with their speakers (Socucius Ergalla, Thavere Vedrano,
Foryn Gilnith and others); one response offered the choices "Yes, I found 200 septims on his body." and
"No, he didn't have anything on him.", the first opened its step (the Player prompt and Socucius Ergalla's answer) and
Back returned to the topic; Forward showed the step's answer without its Player prompt, which the look did not count as
the step; Greeting 0 ("28 possible responses (showing first 25):") and MV_DeadTaxman's 14 journal texts were listed.
Seen there, three faults: (1) a script reference showed "Script | SpyMasterScript (not found)" without a link:
Tes3RecordParser took a record's id from NAME (read from the code), and a SCPT record's id is in its SCHD header
(xEdit's TES3 layout), so no script reference resolved (corrected by `6ce4d90c2`, the corrected view not
read back);
(2) a linked list item showed its label only (PropertyPanelBuilder), so the inventory counts (Common Belt 1, Moon Sugar
5) and the armor part ids were not on screen (corrected by `f0f2efef0`, the corrected view not read back); (3) a
response's "Record Details" opened only on a pointer press and its rows were collapsed out of the UI Automation tree
(DialogueTreeRenderer), so no filter, condition, result script, Choice or Journal row was read (corrected by
`f0f2efef0`, the corrected view not read back).
The look found no list of the topics a line names, and the merge with Tribunal and Bloodmoon was not looked at.

Morrowind actor plan (`6ce4d90c2`; the program's rules since `675e7c3d2`).
`esm actor-details <Morrowind plugin> <NAME id | 0x FormID>` prints as JSON what an actor is made of: an NPC's worn set,
its skeleton, the three layers of each of its 27 slots and the part each slot draws, with the slot, node, side, layer,
the skinned-shape name the program searches and the race scale; a creature is its one NIF. A "rules" object labels each
rule read, inferred or ours. --level, --seed, --engine-profile, --scenario, --load-order and --allow-missing-masters are
refused for a Morrowind plugin. The rules are read from Morrowind.exe (Steam, 2026-6-15) and checked by independent
readers (TestOutput/matrix-plan-20261116/MW-ACTORS-READS: A, B, A-verify, B-verify; A-verify: 50 of 54 claims confirmed,
2 partly, 2 with a part not reached; B-verify: 36 of 40 confirmed, 2 partly, 1 not reached, 1 refuted, R10-6, which no
rule here cites); none is read for the Xbox executable, whose rows inherit them as inferred.

- Worn set (A R3.15 to R3.19, A rule 1): the program's auto-equip. One CLOT per CTDT type, the strictly higher value
  (CTDT +8) wins, a tie keeps the earlier; one ARMO per AODT type, the strictly higher rating wins and it must beat the
  Unarmored floor (u x fUnarmoredBase1) x (u x fUnarmoredBase2); an exact armor tie keeps the earlier item unless the
  candidate's float rounding lifts it above the held rating (the rounding is inferred; no retail NPC meets the case).
  Rating (A R3.17): AR when weightless, else AR x skill / iBaseArmorSkill, the skill Light (weight <= iW x fLightMaxMod
  + 0.0005), Medium (<= iW x fMedMaxMod + 0.0005) or Heavy Armor, iW the type's weight setting; the settings come from
  the plugin's GMST records. Shoes and boots, gloves and gauntlets or bracers evict each other (A R3.18); skirt and robe
  go last (A R3.7, R3.8). Weapons are not drawn at rest (B R9-4, R9-6); the record walk equips no light (inferred).
- Beast races (A R6.1 to R6.3) refuse by INDX: a CLOT naming a foot (15, 16), an ARMO naming the head (0) or a foot.
- Layers (A R3.1 to R3.13): skin, clothing, armor (the BODY's BYDT type). The race skin rows, then BNAM into the head
  slot and KNAM into the hair slot, then the equipment: a robe or skirt pre-covers its slots, an ARMO part of INDX 0
  empties the hair, a part without a BODY covers its slot in the item's layers, a part is dropped on a covered entry;
  only the first seven parts count. Per slot the highest layer holding a part is drawn. A missing part leaves its slot
  empty: nothing refuses an actor for it.
- Female parts (A R4.1 to R4.4): CNAM, else BNAM; the skin part of her sex, else the man's.
- Race skin (A R5.1 to R5.5): a BODY of type 0 whose id does not contain ".1st" (case-sensitive), FNAM = the race,
  vampire byte 0.
- Skeleton (B R7-2 to R7-5): a stored "base_anim.nif", "base_anim_female.nif" or "man_size_test.nif" counts as empty;
  then a beast race takes base_animKnA.nif, a woman base_anim_female.nif, anyone else base_anim.nif.
- Shape names (A R2.3): "Tri " + the node's side ("Right ", "Left ") + the BODY's part name: a shield slot with a wrist
  BODY searches "Tri Right Wrist". Race scale (B R10-1, R10-2): width = RADT weight, height = RADT height of the sex.
  Since `ec56ade1d` the view applies both (morrowind-engine.md).

OURS until a read settles it: the NPCO stored order as the walk order (A open 1); an autocalculated NPC's armor skills
(iBaseArmorSkill for the three armor skills, Unarmored 0, so each armor type wears its highest AR: A open 2, an owner
decision); leveled lists not rolled and not worn (the program rolls them first: A R3.15, an owner decision); the
defaults of settings no plugin stores (fUnarmoredBase1 0.05 and fUnarmoredBase2 0.1 are the program's table, the others
Morrowind.esm's); which of two skin candidates is the later (the highest FormID: A R5.6); a creature is its
MODL alone, its x file first as for an NPC (read: morrowind-engine.md). Since `ec56ade1d` Explore > Data > Actors on a
Morrowind plugin lists its winning NPC_ and CREA definitions (2,675 and 260 on Morrowind.esm) and draws each from its
plan (morrowind-engine.md, "Morrowind actors drawn from their body parts"): the service every game's Actors tab uses,
built by NpcBrowserService.TryCreateMorrowind over the parsed TES3 records, never through the TES4-family appearance
scan. A missing slot node or part NIF leaves that slot bare and is shown ("missing parts (...)" in the "Not drawn:"
line, and an Info log line "left out"); only a missing skeleton or part model file
("Its skeleton {0} is not in the archives.", "Its model {0} is not in the archives."), or an actor of which nothing
could be drawn ("None of its {0} parts could be drawn.", "Its model holds nothing to draw."), is refused, in one
sentence, in the preview and in Export GLB. Under the preview one line, "Not drawn: {0}.", names by the items' display
names what the actor carries and the view does not draw: "weapons at rest" (read), "carried lights" (inferred),
"random items, not rolled" (OURS), "what its race cannot wear" and "spare clothing and armor" (read), a creature's
"its weapons and armor", then "missing parts". The controls that do nothing for a Morrowind source are off, and one line
says so ("Not available for Morrowind actors yet: sprites, batches, level and inventory."); Export GLB and Capture
Native PNG take the drawn scene. `render npc --gpu` draws the same (render-and-capture.md): on the Bethesda session's
build 20 it listed 2,675 NPCs and 260 creatures and wrote six PNGs, five NPCs and a mudcrab, printing for lord
cluttermonkey "not drawn: weapons at rest (Clutterbane);" and
"what its race cannot wear (Daedric Boots, Daedric Face of God)."
(TestOutput/evidence-20261116/19-evening-cli/out-b20/mw-actors.out.txt; the opt-in view group passed 5 of 5). Gallery
tiles stay refused (Morrowind is not a reviewed game for tiles). Nobody has looked at it in the app. The opt-in
Morrowind actor group passed 8 of 8 on the Bethesda session's build 16.

**Coded values in the Morrowind record panels** (TES3-CODED-VALUES, measured 2026-12-17 by
TestOutput/matrix-plan-20261116/TES3-CODED-VALUES/oracle/mw_coded_values_oracle.py over the Steam Morrowind.exe and its
three masters). The generated TES3 schema names 48 enum and flags fields by xEdit's symbol (EnumRefName: wbSkillEnum,
wbAttributeEnum, wbMagicEffectEnum, wbSpecializationEnum, wbBoolEnum, wbDialogTypeEnum, wbSexEnum, wbServiceFlags,
wbLeveledFlags, wbFRMRToString) and the generator writes no table for them, so a class's attributes, specialization and
skills, a spell's or enchantment's effects and a faction's attributes read as bare numbers. Tes3NamedEnums gives each
its table on the record route (EsmSchemas), shown as the meaning and the number ("Fire Damage (14)"); wbFRMRToString, a
reference index, stays a number. The indexes are Morrowind.exe's: its game-setting table (20-byte entries, a type word
and the setting id's pointer) holds sSkillBlock to sSkillHandtohand, sAttributeStrength to sAttributeLuck,
sSpecializationCombat to sSpecializationStealth and sEffectWaterBreathing to sEffectSummonCreature05 in index order, and
the game names an index by that setting's text. The effect names are the settings' text as the last English master
leaves it: Bloodmoon.esm names 138 to 140 (Call Wolf, Call Bear, Summon Bonewolf); 141 and 142 keep their setting ids as
their text; 11 is "SlowFall" and 126 "EXTRA SPELL" as stored. -1 is no skill, attribute or effect (None).
⚠ **Skills 24 and 25:** index 24 is Mercantile and 25 Speechcraft. xEdit's NPC_ NPDT field names (copied by the
generated schema and, until TES3-CODED-VALUES, by Tes3RecordLabels.Skills) swap them, so the NPC panels and the
Morrowind save's skill rows showed Mercantile's value as Speechcraft's. Measured: SKIL INDX 24's description is
Mercantile's; Morrowind.exe's table order; over Morrowind.esm's 908 NPCs with a 52-byte NPDT, bytes 24 and 25 against
their class's major and minor skills agree 25,245 to 1,912 read in index order and 22,146 to 4,067 swapped (all 27
bytes: 167,942 to 6,509). The save reader's CHRD stores its skills in the same order (takeover-claude, measured on two
saves). Tests: Tes3NamedEnumsTests (default suite: a class, a spell, a response and the NPC_ skill names decoded; the
tables' SHA-256 equal the oracle's).
**A response's conditions in the field list** (same package). An INFO's SCVR stores characters: the position '0' to '5',
the type '1' to 'C', two code characters (a function's number; for a global or local variable sX, lX or fX by its kind;
for each other type one fixed pair, JX, IX, DX, XX, FX, CX, RX or LX) and the operator '0' to '5', as the three masters'
36,656 conditions store them. The field list names them as the response view's Conditions section does, a pair that is
no function by its two characters. xEdit's union of the INTV and FLTV value has no decider, so the walk left both
outside their condition as raw bytes and split the list; read as two optional members, every condition holds its value
(each of the 36,656 has exactly one). The function numbers agree with the skill order: functions 11 to 37 are the PC
skills in index order, and xEdit's own function table names 36 PC Speechcraft.

**The last raw fields of the Morrowind field list** (TES3-PLAIN-FIELDS). An NPC's stored data (NPC_ NPDT) is decided by
its size, as xEdit's wbNPCDataDecider decides it (wbDefinitionsTES3.pas:378-384): 12 bytes are the autocalculated layout
(level, disposition, reputation, rank, three unused bytes, gold), any other size the full 52-byte one (level, eight
attributes, the 27 skills in index order, one unused byte, health, magicka, fatigue, disposition, reputation, rank, one
unused byte, gold); the three masters store 1,106 of 52 bytes and 1,943 of 12 and no other size. A game setting's value
is the one STRV, INTV or FLTV it stores (Morrowind.esm 1,034, 85 and 216; 114 store none; STRV has no terminating NUL).
A skill's four use values (SKIL SKDT) are named by the Construction Set's own table (TES Construction Set.exe of
September 2002, 27 rows of four string pointers at file offset 0x2A7E1C), verbatim ("Second of running", "Successful
pick-pock"); the slots it leaves empty are not shown, as the editor shows none, though Morrowind.esm stores 1.0 in them
for 26 of the 27 skills. The table agrees with the skill order too: its row 24 is Successful bargain and Successful
bribe, row 25 Successful persuasion and Failed persuasion. A path grid's points (PGRP, 16 bytes each: position, User
Created, connection count, two unused bytes that vary) and connections (PGRC, one u32 point index each) were left out by
the generator, as xEdit declares them inside an IfThen; they are read as xEdit reads them
(wbDefinitionsTES3.pas:1961-1984): each point's connections are the next run of PGRC as long as its count
(wbCalcPGRCSize, lines 107-122). In the three masters' 1,386 grids both fit exactly, and all 156,145 connections come
back mirrored (a point joined joins back); with the counts moved one point along, 54 percent do. A PGRC that does not
fit the counts stays raw. All four read "<n bytes>" before. Tests: Tes3PlainFieldsTests (records as Morrowind.esm stores
them; the use table's SHA-256 equals a read of the Construction Set,
TestOutput/matrix-plan-20261116/TES3-PLAIN-FIELDS/oracle).

## New Vegas people and creatures in a memory dump

Measured December 15, 2026 over the 50 dumps under `Sample/MemoryDumps` with a reader outside the app
(`TestOutput/matrix-plan-20261116/DUMP-ACTORS/oracle`: people.py, creatures.py), which uses no symbol file: a dump
keeps its run-time type information, so `.?AVTESNPC@@` leads to the type descriptor, the class's table and every object
that carries it, and the class hierarchy there gives the offsets of the base classes. `DumpActorsRetailTests` (opt-in)
holds the app to it.

- **Names.** An editor id is the key under which the game's own map holds the object. Such a key can be one to three
  letters long (the faction NCR, the creature Rex, the item Jet, the topic p): a key that leads to a form is an id
  however short, a key that leads nowhere still needs four letters (`EsmEditorIdValidator.IsMapKey`).
- **Two layouts of TESNPC.** Hair, eyes, combat style and head parts lie at 440, 448, 468 and 476 in the three
  `Fallout_Debug` dumps and at 456, 464, 484 and 492 in the others. The CLASS lies before them, at 320 in both: the
  appearance shift must not reach it, and while it did no person of any dump had a class.
- **Stored values that look like damage and are not.** A level with the flag 0x80 is a multiplier in THOUSANDTHS of the
  player's level (500 to 2000 in the masters, so 2000 is twice the level). An attribute can be over 10: 113 people of
  the 2022 master have one, up to 224. An inventory entry can have count 0 (105 entries of that master). A template can
  be a leveled list (TESLevCharacter, TESLevCreature) instead of an actor. An inventory can be longer than 50 entries
  (TestQAFodder has 72).
- **Display names** (TESFullName) belong to every class that has that base: creatures (778 of the 1,004 of
  Jacobstown.dmp have one) and terminals (310) as well as items. `EsmEditorIdConstants.FullNameOffsetByFormType` takes
  the offsets from `PdbStructLayouts`; the list typed by hand before it lacked both and about 25 other types.
- **One dump numbers its types otherwise.** In `Fallout_Release_Beta.xex.dmp` every type from WRLD on has the final
  number plus one (WRLD 0x42, VTYP 0x5E). `RuntimeBuildOffsets.ApplyDriftCorrection` corrects the ENTRIES; the bytes in
  memory stay, so a pointer target's type goes through `RuntimeMemoryContext.FormTypeRemap` before it is compared.
  Measured over every class the editor id maps name: the other 49 dumps have the final numbers.
- **Not listed by the app.** Every dump taken in play also holds 294 to 1,049 people without an editor id and with a
  form id of 0xFF......: the game made them from leveled lists while it ran.
- Dumps taken before the game data was loaded (about 146 MB each) hold no people.

## Placed mines, projectiles and hazards (Fallout 3 to Starfield)

Counted December 16, 2026 in the installed masters with a reader outside the app
(`TestOutput/matrix-plan-20261116/PLACED-HAZARDS/oracle/hazards.py`). `PlacedHazardRetailTests` (opt-in) holds the app
to it, cell by cell, with each one's base and its 24 stored bytes of place.

| Master | Mines (PGRE) | Hazards (PHZD) | Missiles (PMIS) |
| --- | --- | --- | --- |
| Fallout3.esm | 350 | 0 | 0 |
| FalloutNV.esm | 174 | 0 | 0 |
| Skyrim.esm (both editions, the same records) | 42 | 335 | 0 |
| Fallout4.esm | 395 | 981 | 1 |
| SeventySix.esm | 118 | 1,769 | 1 |
| Starfield.esm | 1,268 | 375 | 0 |

- **Where they are.** They lie in a cell's child groups beside REFR and ACHR and have the same NAME (a PROJ or HAZD) and
  DATA. Oblivion.esm has none. No installed master places a PARW, PBEA, PFLA, PCON, PBAR or PCBE.
- **A list of their own.** `CellRecord.PlacedHazards` holds them, never `PlacedObjects`, which the maps draw and the
  converter reads: neither shows a mine yet. `AllPlacements` gives both. A memory dump's cells have no groups and keep
  their mines in `PlacedObjects`.
- **The persistent cell keeps its own** (Fallout 76 59, Starfield 16): they are not moved to the cell they stand in.

## New Vegas cells and placed references in a memory dump

Measured December 15, 2026 over the 32 dumps that hold cells, with a reader outside the app that uses no symbol file
(`TestOutput/matrix-plan-20261116/DUMP-MAPS/oracle`: cells.py, cellfields.py, navcount.py). `DumpMapsRetailTests`
(opt-in) holds the app to it: 10,040 named cells, 925 nav meshes and 321,896 placed references.

- **Two layouts of TESObjectCELL.** Name (44), flags (52) and the extra data list (56) never move. From `pCellData` (PDB
  offset 88) on every member lies 4 bytes EARLIER in 29 of the 32 dumps; only the last build's three
  (`Fallout_Release_Beta.xex42` to `xex44`) match the symbol file. The tell is the water noise texture, a member OBJECT:
  its first word is one class table's address in the game's module, the same in most cells (100 or 104). Scoring
  plausible values chose 8 bytes in all 29 dumps and moved the flags as well: interiors read as exteriors.
- **Stored flags and the game's own.** An exterior cell's has-water bit (0x02) in memory is the RESULT of the game's
  land test, not the plugin's bit: with its LAND loaded (flag 0x10) it stays only where the land's minimum lies
  strictly below the water. All 706 such readings agree with the 2022 master's LAND (698 dry, 8 wet), an independent
  check of the rule in `terrain-and-water.md`. An interior keeps the plugin's bit and level.
- **Interior water** (9,972 readings): 1,407 have the bit, 716 of them a level, up to 30,345. Compare with the master
  nearest in DATE: 9,559 equal the July 2010 Xbox 360 prototype's bit and level and 235 are of cells it lacks (the 2022
  Steam master: 8,465 and 1,307). The other 178, in 14 cells, hold one state through a run of builds: authored, changed
  later. `bAutoWaterLoaded` is 0 in every one with a level: it says nothing about water.
- **An exterior cell's own level** is as sound: only 0x000DAF09 and 0x000DAF0A have one (11,850, in 4 dumps), as in the
  Xbox 360 masters of July and August 2010; the later releases store none there.
- **What the app does with them.** The views draw a dump's water by the rules for a plugin, and only where the dump
  holds the cell's land. An exported plugin takes an interior's flag and level as they are; an exterior cell gets the
  has-water bit back, which every exterior cell of the masters stores, and loses 0x10, which none does. A level far
  above its land is no error: 155 of the 437 exterior levels of the 2022 master lie more than 256 over the land's top.
- **Loaded terrain is exact.** The 742 loaded cells of 25 dumps hold all four 17 x 17 vertex arrays with every vertex
  on the 128-unit grid, and in 707 of them the height extents beside the arrays equal the lowest and highest vertex
  (`DUMP-TERRAIN/oracle/terrain.py`). Heights are relative to the middle of the cell's range. So nothing in such a mesh
  is an outlier: a filter by quartiles took 889 heights out of 41 cells (a ridge over a flat valley floor) and filled
  them from their neighbors, and the exporter then left out those cells' LAND as incomplete.
- **Plugin records in a dump.** The game reads plugin records into buffers it uses again, so a dump holds records as
  they lie in the file, little-endian or big-endian, and headers whose body is another record's by now (torn). A found
  record's extent is skipped only when its fields fill it exactly or its stream inflates; else a torn LAND or NAVM of
  20 KB hides what lies behind its header (1,070 whole records in the 50 dumps, most of them REFR). A header with the
  compressed bit counts only with a zlib header behind its 4-byte size: without that rule the end of the editor id
  `FollowersCharonShotgunENCH` was a record in 32 dumps. The scan looks for every type Fallout 3 and New Vegas store
  (`RecordScannerDispatch.RuntimeRecordTypes`): most dumps hold 120 to 150 TXST, and single ones all LGTM, RGDL, ECZN,
  ARMA, BPTD or ADDN that the game had just read (6,643 whole records of types it once left out). The outside search is
  `DUMP-SCAN/oracle/whole.py`.
- **One record, several copies.** A dump can hold a record twice or more: in the file's page as read and in the buffer
  the game parses (some dumps have all 588 GMST twice). Copies of one record have one size and one set of flags, and
  whole copies the same fields, in either byte order; the halves of a split INFO differ in size or fields and are two
  records. `DumpRecordCopies` gives the parsers the first whole copy, or the first where none is whole. The cell the
  game read last is typically the damaged case: in 27 dumps the first copy of one or two cells is torn and a later one
  whole. What lies behind ANY copy of a CELL belongs to that cell, so references are collected behind each. The lists of
  all copies stay in the scan result (`ScanResult.MainRecords`). Records with only torn copies are still listed with
  what is left of them (265 REFR, 198 LAND, 41 MESG and fewer of others).
- **Placed types.** Besides REFR, ACHR and ACRE a cell's list holds placed mines, PGRE (REFR's type byte + 4; 584). The
  missile, beam and flame types between and after them are only made by a fired weapon.
- **A place near the origin is a place.** Reference 0x00064C70 lies at (0.74, 0.37) in IsolatedCamp04Interior. Unset
  places are zero or denormal. An actor's unset tilt is FLT_MAX.
- **A reference's own cell pointer decides.** A captured REFR record can follow another cell's record in the file: 41
  references stood in such a cell while the game's memory named theirs.
