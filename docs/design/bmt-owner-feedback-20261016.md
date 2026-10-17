# Owner feedback — October 16, 2026

All four outstanding media policy questions have saved answers. The Arena preview
is marked Needs work. The answers arrived between 11:20 PM and 11:43 PM Chicago
time and were read together with each item's complete note.

| Item | Owner decision | Implementation action |
| --- | --- | --- |
| Arena image preview | Needs work: fix the crash and shorten the tooltip. | Repair the palette selector after the retained dump identified ComboBox item generation/layout. The shorter tooltip is already edited, source-reviewed and awaiting a build. Native switching acceptance remains open; Computer Use remains stopped. |
| Music playback | Selected “MeltySynth now, FM path next”; preferred the sound of “BMT MIDI · game’s synth,” matching “Game · General MIDI / new game.” | Keep General MIDI first and FM next. Use the preferred game-synth recording as the sound target. The six clips contain no MeltySynth example; the selected order is not approval of its sound. Explain the renderer choice and prepare a clearly matched comparison before requesting sound acceptance. |
| Daggerfall volume | “127 default, 128 as an option.” | Retain 127 as the default. Add the measured loaded-save behavior as an explicit option, preserving the owner's concern that the dropped parts sound like a bug. Reproduce the dropped-message/reset behavior without emitting invalid MIDI data bytes. |
| Movie posters | “256 MiB + skip a flat frame.” | Qualify a successor that raises both poster admission and cache-key admission, selects a later non-flat frame with bounded work, and changes the cache recipe. Preserve the existing frame timing and presentation rules. |
| Redguard without SYSTEM.INI | “Line-doubled (the game default).” | Retain the current line-doubled missing-file fallback. Explicit install settings continue to select their own mode. This closes the policy question; existing implementation and native acceptance retain their own evidence. |

The notes are preserved verbatim:

**Arena:** “It shouldn't crash, and I already gave feedback about the tooltip being too wordy.”

**Music playback:** “BMT MIDI · game’s synth sounds the best, though these don't all appear to be the same song? Matches up well with Game · General MIDI / new game. Not sure what you're asking about MeltySynth for?”

**Daggerfall volume:** “128 almost seems like a bug to me unless that's intentional behavior.”

The saved song-selection probe explains one comparison difference: the FM clip
uses `FMOVER_S.HMI`, while the General MIDI comparison uses `OVERSNOW.HMI`.
These are different arrangements. The preferred BMT/game pair uses DOSBox-X's
built-in FluidSynth with GeneralUser GS and matching settings. The loaded-save
128 state drops parts. The four same-synth comparisons in
`TestOutput/daggerfall-music-dosbox-capture-20261016/RESULTS.txt` support the
conversion separately from a renderer choice. MeltySynth was proposed as the
in-app MIDI-to-audio renderer; it was not demonstrated in the six clips.

The poster and missing-INI answers had empty notes. The separate Arena palette
comparison card has no saved response; it was not one of the four policy questions
and is not treated as accepted. No new desktop permission was supplied.

The original append-only feedback log remains untouched. A byte-exact five-event
snapshot and the exact reviewed catalog are retained under
[`docs/validation/owner-feedback-20261016`](../validation/owner-feedback-20261016/receipt.json).
The live feedback API agreed with all five events and all item revisions matched.
Snapshot SHA256: `121eff9073e416fc9b8c4610fcdadfa0b34cfdf2bec6746b4160be3188668d8e`.
The ignored Redguard backlog's before/after text is also preserved in the packet.
The original 66 recovered Claude answers remain unchanged. This decision intake
does not claim new application builds, test executions or GUI results.

The [follow-up archive](../validation/owner-feedback-20261016/followups.zip)
preserves the music/media source inventories, independent intake reviews and the
unapplied one-file palette repair candidate with its eight native regression
scenarios. All 24 archived files passed byte-for-byte readback. The candidate still
needs independent implementation review, compilation and runtime qualification.
