# P91 retained-output process controls

Candidate `cf9b96e2` adds three small process controls over the unchanged reviewed
supervisor `930cd186` and monitor. All three process controls passed at actual terminal `794a82/0`: 3 executed, 3 succeeded, 0 skipped and 0 failed. Independent source review and root intake preceded execution.

- **Short producer at limit:** 64 bytes, normal target and worker exits, first
  output observation at final inspection, accepted.
- **Short producer over limit:** 65 bytes, normal target and worker exits, first
  overflow observation at final inspection, refused.
- **Live growth:** 16 bytes observed while the producer is in its assigned Job,
  then growth to 65 bytes, live refusal and actual Job/worker retirement.

The controls select the monitor's existing smaller-limit option. Production's
512 MiB video ceiling, separate 4,096-file and 4,096-directory limits, and legacy
16 MiB temporary-output ceiling stay unchanged. The producer receives its start
signal only after an actual absent live sample; growth follows an actual 16-byte
sample. The observer returns unchanged base results and propagates exceptions.
Short controls fail if scheduling prevents them from exercising final inspection.

Five sealed members and nine references are prepared. Python AST parsing and
PowerShell syntax checks pass at `6ee440/0`, zero candidate/helper imports or
process-control executions. All 14 original component members and eight original
references match. At that source checkpoint, actual run binding, control runtime
and wrapper outcome were absent. The owner requires normal 6 GiB physical / 4 GiB commit admission,
30 seconds per case, a 300-second outer watchdog and existing pooled closure.
A failed case stops the batch and retains its files without retry or deletion.

[Source package](evidence/bmt-p91-video-process-controls-source-20261018.zip):
seven files / 11,572 bytes, SHA256
`7acec87354526e5a3a9db6bfcb3c3689c49d3922b0964f542989258a78c8c137`.
All member bytes read back exactly at `33402f/0`. Product source was not edited;
HEAD `a2ecd0701`, Shared `8a72ce17`, empty index and sprite-test preimage `0218c77c`
remain. Foundation's GFC build was confirmed live at `76c30d/0`; no BMT workload
was queued alongside it.

Independent source review `2fa144d1` accepts the complete package with no findings.
Root intake `05e4515f` at `bea1eb/0` rechecked all five members/nine references,
the original 14 component members/eight references, pinned Python and exact
owner patch. At that checkpoint, fresh actual run binding `5219c61c` was prepared and zero controls had run. [Review and binding archive](evidence/bmt-p91-video-process-controls-review-20261018.zip)
retains three files / 4,739 bytes, SHA256
`78f8ed56d47b4ab95923d0f9c8b1259cea7c548676820ddce050209d3142f3bc`,
with full byte readback at `bea1eb/0`. Foundation subsequently released the normal window; Bethesda claimed it before the actual run.

## Actual process results

The admitted wrapper completed with process/wrapper exit 0, no watchdog or
cleanup intervention, process absent and lease released. Admission observed
10.428 GiB free physical memory and 45.602 GiB commit headroom against 6/4 GiB
minimums. Each control released its gate and drained its owned Job. The
64-byte producer completed normally; final inspection accepted it. The
65-byte short producer also exited normally; final inspection refused its
output. The growing producer was sampled at 16 bytes while its Job contained
live processes; the next live sample refused growth to 65 bytes and retired
the Job. The two intended refusals are successful negative controls.

Wrapper `57c9d961`, outcome `425c36ad`, root intake `d8aa1911`.
[Runtime archive](evidence/bmt-p91-video-process-controls-runtime-20261018.zip)
preserves all three attempts and observations: 38 files / 17,822 compressed bytes,
SHA256 `f5804edf89dca4eaaff97bf4810c82bf82598e4bf9386c1d19c222e3b5c29b4b`.
Full byte readback passed `b9f5cc/0`. The original source/review packages are unchanged.

Independent saved-runtime review `d8f5bfed` accepts these three controls with
no findings. Root read the complete review (`b0e9f7/0`) and rechecked source
seals and all 38 runtime archive members (`abc63c/0`). Intake `478e8af9` and the
[review archive](evidence/bmt-p91-video-process-controls-runtime-review-20261018.zip)
are retained: two files / 4,255 bytes, SHA256
`6f44d0b412ecb04afbdc100efc3d3c4a24e079e95da686252f7da3cc93815cda`.
This acceptance covers the saved 64/65-byte controls. Retail capture and the
independent frozen-file comparison remain open. The foundation session is
staging the requested production launcher source; it has not run.

Next: Video adapter
application/build/discovery, the actual retail launcher and capture, independent
frozen-file equality, donor/ESM/music/four uncaptured BSAs and full P91 acceptance
remain separate open work. No screenshot, audio or video was produced by this
process-control batch.
