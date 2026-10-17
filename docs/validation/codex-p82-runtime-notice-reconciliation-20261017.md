# P82 runtime and notice reconciliation

The read-only audit matched all declared third-party output assets in three
existing build directories against exact restored package bytes. It ran no
application, restore, build or publish. These are observations of existing
outputs; they do not qualify a new publication or the companion build.

| Inspected build directory | Declared assets | Project assets | Exact package/cache matches | Notice files |
| --- | ---: | ---: | ---: | ---: |
| Portable main application | 47 | 8 | 39 | 41 |
| Windows main application | 278 | 10 | 268 | 65 |
| Windows audio companion | 315 | 11 | 304 | 65 |

No declared asset was missing. The 611 third-party matches include managed,
native, satellite-resource and runtime-pack assets. Project assets are recorded
separately and are not verified as fresh compiled source by this audit.

The selected dependency manifests lead to 47 package versions. Three runtime
pack versions were outside the earlier 79-version lockfile inventory:
`Microsoft.NETCore.App.Runtime.win-x64/10.0.12`,
`Microsoft.WindowsDesktop.App.Runtime.win-x64/10.0.12`, and
`Microsoft.Windows.SDK.NET.Ref/10.0.19041.57`.

The initial audit also searches output DLL/EXE/SO/DYLIB files that the selected
manifest does not list. A separate, lock-bound supplement matches all twelve
Whisper native binaries in the companion's x86, x64 and ARM64 directories to
`Whisper.net.Runtime/1.9.0`, and both Windows/companion `DWriteCore.dll` copies
to `Microsoft.WindowsAppSDK.DWrite/2.1.0`. Those packages copy build content
outside the selected dependency-library list. The initial unmatched records
are preserved; the supplement supplies the additional origins.

The portable directory contains a distinct `win-x64` child build, with its
own `.deps.json` and RID target. Its 229 binary files remain explicitly
attributed to that nested tree. They are neither unexplained parent artifacts
nor removal candidates. The remaining unmatched root entries are application
and DDXConv apphosts; the companion also has its own apphost. This audit does
not establish those apphosts' producers.

Literal notice comparison found three cached notice files without full-text
coverage in the portable notice set, 21 in Windows and 23 in the companion.
These are per-output file counts, not distinct packages or compliance findings.
The checked notice sets include the full `notices`/`licenses` directories and
root license files when present. Exact-byte and normalized full-text containment
matches are recorded separately.

The unmatched texts include Magick's package notice/copyright, runtime-pack
notices and several Windows dependency notices. The existing ImageSharp notice
states the project's Apache grant and includes the Apache terms; the restored
package contains the fuller Six Labors split-license text. That explains a
literal mismatch and does not itself establish a licensing defect. Magick's
notice is already configured for publish-only copying. Root notices likewise
need actual publication readback. Keep existing source attribution and genuine
third-party terms intact while reconciling the complete distribution set.

Actual audit terminal: `7d724d/0`, with 1,739 hashed input files. Explicit
build-content supplement: `4a4f5b/0`, 14 byte-identical pairs. Nested-output
classification: `13ce1c/0`. Input digests bind observed bytes; final size/mtime
checks do not establish concurrent immutability. The archive preserves the
original audit and both supplements without copying binaries or package text.

Next: reconcile the full notice texts and nonbinary native/SDK assets, then
validate actual P84/P85/P86 CLI, GUI and companion publish outputs, including
readable notices outside single-file bundles. P82 remains open. No source,
license terms, Shared pin, output files or originals were changed.
