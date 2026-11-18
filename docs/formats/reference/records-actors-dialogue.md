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
                                #   offered for plugins, dumps, classic installs and before a source is opened, never
                                #   for a save; the picker works without a record source and the diagram fills the tab;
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

## Notes that followed `dialogue audio-catalog` in the command list

```text
                                #   Both take Skyrim .fuz since 2026-10-24 (DialogueAudioIndex.IsAudioExtension); a FUZ
                                #   never takes a same-stem .lip: its embedded LIP owns the line.
```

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
                                #   parts, --meshes, --interval and --speech-delay refused), portrait-framed (no bounds
                                #   = refused, no full-body fallback), the head moving as below.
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
IsGreetingPlayer in New Vegas's); a stage with no log entry says "(this stage has no log entry)", an entry without a
script "Result Script: None". Skyrim, Fallout 4 and Fallout 76 keep the index-and-flags list, each row followed by its
Papyrus fragment (VMAD, since `de98f8e60`); their log text is a nested lstring array. INDX is read
little-endian on PC and Xbox 360 alike. `show <plugin> <quest> --full` prints the same section. In a load-order view a
reconstruction (a stage script with no SCTX) names its referenced objects from the SCRO FormIDs as the override plugin
stores them, not mapped into the load order, so a reference to another plugin's record can show the wrong name or a raw
FormID; stored SCTX text is not affected (Read; not run).

Papyrus script data, VMAD (`de98f8e60`): Skyrim (PC, SE, Xbox 360), Fallout 4, Fallout 76 and Starfield
records show their Papyrus script data under Papyrus Scripts, Papyrus Fragments and Papyrus Alias Scripts, read on
demand from the stored subrecord by VmadReader under the game's own layout (VmadLayout: versions Skyrim 4 and 5, Fallout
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
SeventySix.esm's 17,290 and 3,659 of Starfield.esm's 9,044. Nobody has looked at it in the app.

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
- The objectives, then the speakers of the quest's dialogue (gathered by the app), then the Quest picker's topic count.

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
(QuestStageEntrySection reads no condition).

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
the list's own, folded at more than 8 items as before; 'Related NPCs, 1 item' for one item). A capped list's footer row
(over 1,000 items) is banded as a row. The rows of a section are shaded alternately, inner rows of an open list
included, the first row under a heading unshaded, re-planned on each open or close (PropertyRowBanding, OURS). Section
titles are level 3 headings. The world map's cell panel keeps its own banding, without inner rows. Nobody has looked at
it in the app.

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
read "Used By (2)"). Values are in Body, Consolas only in Advanced and code; links take the theme's hyperlink color. The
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
row's click area stays the original's; the count keeps 8 px inside the fill. The ten edits: (1) the key and TargetType;
(2) the template's TargetType; (3) the root ContentPresenterGrid's Background is Transparent, its margin the original;
(4) its Padding 0; (5) its BorderBrush and BorderThickness moved off it; (6) a SelectionVisuals grid with Margin
0,0,12,0 holding (7) the SelectionBackground Border at the indentation with the templated Background, BorderBrush,
BorderThickness and CornerRadius and (8) the SelectionIndicator at the indentation; (9) MultiSelectGrid's Margin
0,3,12,5; (10) the seven Background and seven BorderBrush setters of the visual states retargeted from
ContentPresenterGrid to SelectionBackground. One attribute is added: the hidden multi-select CheckBox's
AutomationProperties.Name. A Windows App SDK update must compare the new generic.xaml's TreeViewItem template with this
copy and carry the ten edits over (BrowserTreeItemStyleSourceContractTests pins them). Nobody has looked at it in the
app.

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
the order is named in its Info tooltip where it is ours (merged, the dump's, the file's chain), never for one plugin. A
mark or a When line every row shares is said once in the header ("Every response: ..."). The speech column (Fallout 3,
New Vegas, Skyrim with a voice source; under the conversation below a tab width of 1,236) holds the speaker head and lip
sync player. Morrowind rows say when they are said from what the INFO stores (Tes3ResponseWhen): the filters as xEdit's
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

Open: what keeps the window's thread busy. On a 400-step run down Morrowind's Greeting 5 on trial build 36t's program
with these lines (display off; TestOutput/evidence-20261116/looks/out/27-conversation-morrowind-long-v10), the handler
stays near 2 ms (the median of its 402 lines 2.1 ms, of each later hundred 1.8 to 2.3 ms), and the 51 selections of 50
ms or more are the footer's redraws (102 in the run); but the window's thread stays busy: the lines, written when it is
idle, came in two bursts, the first two at once and the other 400 at 13:52:56, 18 s after Close was asked; at the close
the step reset released a loop-back list of 2,355 topic buttons, and the UI dispatcher's shutdown took 20.3 s. So the
rise the earlier runs on trial build 34t measured through UI Automation (-v8b: from 18 ms at step 50 to 70 ms at step
300; -v8c: an exit 28.8 s after the close) is not the handler. Candidate, not measured: the loop-back list, every topic
of the orphan group as a button (2,355), added to the footer again at each change of its state and laid out.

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
its state (holds, does not hold, play decides) and a mark beside the speaker reads "Said at a new game",
"Not said at a new game" or "Depends on play". The mark judges the response's quest gate and its own conditions, each an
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
Unknown, any leveled list in the inventory makes every GetItemCount Unknown, and for a Fallout 3 or New Vegas NPC with a
template (TPLT) the template-dependent facts are Unknown. Skyrim, Fallout 4, Fallout 76 and Starfield show the plain
lines, no gate and no mark. `dialogue topic` prints the same lines (+ holds, - does not hold, ? play decides) and an
"At a new game" row from the same Core result.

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

No order among responses is claimed. The responses stand in stored order: since `f4d95153f` a stable sort
on InfoIndex alone (DialogueInfoOrder), equal keys in the parse order; before it, Fallout 3 and New Vegas topics with
more than 16 responses could show in an unstable order (every Fallout 3 and New Vegas INFO of a plugin carries InfoIndex
0). What New Vegas does with an order is READ in its Xbox 360 MemDebug program (TESTopic::GetMatchingInfo) and NOT
APPLIED: the first passing response wins; a passing response with the Random flag (0x02) joins a pool instead, and the
run ends at the first passing non-Random response or a Random End response (0x20), after which one of the pool is
picked. The walk goes per quest group and, inside a group, over a stored array followed by positioned insertions whose
filling is not read, so the stored INFO order is NOT established as the order the game tries; nothing of this is read
for Oblivion or Fallout 3. Measured on the Steam masters by the opt-in NewGameMarksRetailTests, which asserts the exact
counts (3 of 3 passed on the Bethesda session's build 20): Oblivion 19,278 INFOs, 219 said, 10,368 not said, 8,691
depending on play; New Vegas 23,247 INFOs, 8,603 said, 4,431 not said, 10,213 depending on play. Nobody has looked at it
in the app.

## A response's stored flags (all games; read in New Vegas only)

Every surface that reads a response's (INFO's) flags reads them through ONE accessor, `StoredInfoFlags.For(info, game)`
(Core/EsmView/Dialogue, since `b2f859e7c`): the Dialogue tab (the row's words, the Goodbye end line, the
reply lists' and the footer's Goodbye tests, the speech challenge banner, a reply button's goodbye mark), the Details
Flags and Extended Flags rows, the CLI (`dialogue npc`'s line suffix and, new, `dialogue topic`'s Flags row),
dialogue.csv (InfoFlags and FlagsDescription), dialogue_report.txt, dialogue_tree.txt, the structured dialogue report
(`dmp compare`, `report validate`) and version tracking's snapshot (SnapshotMapper; SnapshotCache.SchemaVersion 3).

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

Data > Actors (`1c054b670`) plays the KF the actor's static pose is sampled from (BethesdaViewerActorIdleAnimation; the
pose is that KF's first key, so time zero is the old still): NPCs `_Male\locomotion\mtidle.kf` (Fallout; female
skeletons take the male file, no build ships a female KF) or `_Male\idle.kf` (Oblivion, every actor: the weapon stands
sheathed on its Prn node and follows that node; oblivion-engine.md); creatures the KFFZ idle, the folder
idle, the skeleton's embedded sequence, then the Fallout fallback idles. OURS, not the game's: the accum root and its
NonAccum node are held (no root motion), only the base idle plays (the game chooses special idles by IDLE conditions,
not read), bones a holster layer posed keep their pose, and rigid parts are re-hung under the bone they were placed on
(head parts `Bip01 Head`, Prn and wrist equipment their node, weapons the holster `prn:` bone or the attachment node); a
rigid shape inside a skinned NIF and a weapon addon stay still and are counted. Movement clips (`mtforward.kf`) and
skeleton node controllers are never played. The console archives' idle KFs are the PC files (little-endian, the same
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
pixel (the retail test records the maximum); why one bone of Baurus, 'Bip01 L UpperArmTwist', stands 0.00053 apart in
local rotation at time zero where every other bone is within 2.3e-5 (measured by the package at build 12, before the
rebase; Inferred by reading: the static first-key reader takes an NiTransformInterpolator's inline transform where the
clip plays its keys); whether the Oblivion SKIN2000 head and the eyes draw from the animated vertex buffer, and creature
bodies with rigid shapes under named bones (robots) stand still (not counted across the games). The static pose's
rotations are normalized since then, as the game does (fallout3-newvegas-engine.md,
"Fallout 3 / New Vegas actor pose rotations are normalized"). The commit message records the build and the tests. Nobody
has looked at an idle playing in the app.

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
(measured by the design's scripts, not pinned): the game takes their inventory from the template (GECK semantics, not
read in the engine), while BMT draws their own CNTO when it is non-empty (NpcInventoryResolver), so BMT shows these
armors, and their swap, on them, a difference from the game that predates `cb7c95e9c`.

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

Armor choice and list order (`95be4c767`, tests only): the actor preview gives each biped slot to the first listed armor
(NpcEquipmentResolver; BMT's rule, the game's is not read). Because the consoles store inventories in another order
(esm-xbox360.md), 28 Fallout 3 and 90 New Vegas NPCs draw other armor there than on PC (PaladinKodiak 0x000156E6: merc
outfit on Xbox 360, Lyons' Pride power armor on PC; measured 2026-11-16 by the package's scripts, not by a test).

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
Still on New Vegas's profiles for Oblivion: QUST (a "Quest Delay" row), PACK ("Repeatable", "Linked Start"), DIAL (the
topic type read from a child its one-byte DATA does not have); DOOR, ACTI, STAT, FURN and TREE through the typed
handlers.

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
Morrowind.esm's); which of two skin candidates is the later (the highest FormID: A R5.6); the x skeleton file listed
first (B R7-8 partly); a creature is its MODL alone. Since `ec56ade1d` Explore > Data > Actors on a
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
