# P82 notice placement follow-up

The existing literal gaps comprise 47 output occurrences: three portable, 21
Windows and 23 companion. They refer to 23 distinct cached source files with
15 distinct byte contents. Every source file still matches the earlier audit.
The proposed `licenses/nuget/<package>/<version>/<package-relative-path>`
destinations have no case-insensitive collisions. In particular, WinUI's root
`NOTICE.txt` and `tools/NOTICE.txt` retain different paths and contents.

Magick's main-application publish destination already exists in project
metadata; confirm its actual output before adding another copy. The ImageSharp
package text and the existing Apache grant/terms remain separate. No licensing
terms were changed or selected by this audit.

The main project explicitly excludes `notices/` from single-file bundles; the
companion has no equivalent target. That difference alone does not establish
a packaging failure. The local .NET SDK 10.0.401 returns files excluded by its
bundler to the publish list. Actual CLI/GUI/companion publication and readable
notice readback remain required.

Audit `5da208/0` rechecked 29 inputs. Initial `fa5117/1` stopped because the SDK
targets use an XML namespace; its original script and failure are preserved.
The corrected reader handles that namespace. No source application, notice
copy, build, application test, publish or desktop workload ran. No final P82
acceptance is recorded; this placement proposal awaits independent review.

The adjacent receipt and archive preserve both audit scripts, the failed
attempt record, the current placement map and all input hashes. Originals
remain in TestOutput. Apply or reuse publish-copy rules after the Scene7 source
transition, then verify the actual selected artifacts at the settled pin.
