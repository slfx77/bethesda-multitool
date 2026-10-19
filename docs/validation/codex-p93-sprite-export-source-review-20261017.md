# Sprite frame export: manual callable review

Six explicit method bodies were read: SpriteRenderPipeline.Render, LoadSource,
DecodePng, and PngWriter.SaveRgba, ApplyFastEncodeSettings, WritePngViaStream.
Their exact source and span hashes are retained in the accompanying review.
The decode dispatcher, CLI caller and three PngWriter test bodies were also read
as dependencies. No source change, conversion, native call or test execution
occurred. The running R6 quest/music build uses unchanged application source.

Let F be the decoded frame count, S the input byte count, P the total decoded
pixel storage, L the total output-path text and E the encoded output bytes.
Decoder, archive, filesystem and ImageMagick work is delegated and must be
measured separately; these methods do not impose a shared resource budget.

| Body | Managed work and lifetime |
| --- | --- |
| Render | Decodes all frames before writing. Local iteration and result bookkeeping are O(F + L); decoding, PNG encoding and E output bytes are additional costs. All decoded frame textures remain reachable throughout export, alongside O(F + L) result/path storage and the current encoder's workspace. No cancellation token is accepted. |
| LoadSource | Reads a complete loose file or extracted archive entry into one byte array. O(S) byte transfer/allocation plus archive opening/index/decode costs. No explicit input limit is passed here. The archive reader is disposed before returning. File.Exists is a preliminary observation, not a stable input handle. |
| DecodePng | Delegates PNG decoding, derives a basename in O(name length), and allocates one frame/result wrapper. It returns an empty frame label and zero offsets; the decoded pixel buffer remains owned by the result. PNG decoder allocation/validation is outside this six-body review. |
| SaveRgba | Creates read settings and one disposable MagickImage, then delegates writing. Native pixel/cache/codec storage is additional to the borrowed RGBA array. It does not create a managed encoded-PNG byte array. Dimensions are cast to uint here; valid dimensions and pixel length depend on callers/native validation. |
| ApplyFastEncodeSettings | Three fixed setting assignments: compression level 2, filter 1, and exclusion of date/time chunks. Local work is constant; native setting behavior and codec cost are delegated. |
| WritePngViaStream | Opens a FileStream and writes through ImageMagick. The stream is disposed on return or exception. Output I/O scales with E; encoding/native workspace is separate. No staged publication, cancellation token or output-size budget is present. |

The source confirms the owner's frame question: Render writes one PNG per stored
frame, using the basename and nonempty frame label. It neither builds nor saves
a combined sheet. Frame offsets survive in RenderResult and CLI text, but this
path does not write a placement sidecar.

Two preservation findings require correction and focused qualification:

1. A loose PNG can be its own output. LoadSource reads `folder/image.png`,
   DecodePng returns basename `image` and an empty label, and Render with output
   `folder` passes `folder/image.png` to WritePngViaStream. FileMode.Create opens
   that existing input for replacement. There is no input/output identity check
   in these bodies. This is a source-derived path, not a destructive reproduction.
2. Each destination is written directly with FileMode.Create. An encoder or I/O
   failure after opening can leave a partial current file or truncate a previous
   output. Earlier frames remain published. Disposal closes resources but does
   not restore overwritten bytes or make publication atomic.

A separate platform finding remains for the Linux matrix: LoadSource converts
archive-entry `/` separators to `\\` before applying host Path.GetFileName.
Backslash is not the Unix path separator, so nested logical names need a
platform-neutral basename rule and Windows/Linux qualification. No Linux run
was performed in this review.

The three existing PngWriter Facts cover RGBA pixel/8-bit round-trip, deterministic
encoding without wall-clock metadata, and a successful file write. Their source
does not exercise same-input replacement or interrupted publication. A literal
search of the maintained test tree found no direct SpriteRenderPipeline.Render
call; this search does not prove the absence of indirect or external coverage.

Next: preserve the input and existing destination in a focused sprite-export
correction, qualify failure/cancellation/publication behavior with disposable
fixtures, and cover nested archive names on both platforms. Keep that correction
separate from the frozen R6 cohort. Reconcile these six manual scopes against the
semantic callable inventory at settled source; P93, P94 and the wider lifecycle
and platform gates remain open.
