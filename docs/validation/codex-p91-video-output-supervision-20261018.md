# P91 retained video output supervision

The next independent repacker phase is video. Its frozen baseline contains
`Data/Video/FNVIntro.bik` and `Fallout_default.ini`, totaling 353,321,853 bytes.
The existing supervisor watches scratch and its old temporary-output layout;
it does not monitor the proposed retained capture directory.

Private packet `codex-p91-video-output-supervision-20261018`, manifest
`930cd186b8aa081cffb46ba2a8389589210409b3c287726570001a31d75c7a38`,
adds that exact-directory monitor and an optional integration in the original
supervisor. All existing definitions except `run` remain AST-identical; its gated
worker remains byte-identical. Existing scratch, process, Job, timeout, memory,
log and exit gates remain. The proposed retained-video cap is 512 MiB, with
4,096 files and 4,096 directories, with the existing 4 GiB free-disk floor. The donor's old
16 MiB output gate is unchanged.

Twenty synthetic metadata controls executed and succeeded at `392892/0`, zero
skips, failures or errors. They cover exact/over-limit bytes and entry counts,
fresh ownership, replacement/disappearance, no payload reads, and the disk floor
before launch and at final observation. Reparse checks use synthetic metadata;
actual Job/target and live junction checks remain separate. The first 18-control
source and result are preserved alongside the final source.

[The preserved packet](evidence/bmt-p91-video-output-supervision-20261018.zip)
contains 15 files / 25,228 bytes, SHA256
`2a3c1ec8b2852367e7438560c47d0446d1390b366de829a9e0ce61a3c6bb5ba4`;
all bytes passed readback at `05657b/0`.

This is a private, unintegrated supervisor component. No product source, build,
application test, corpus read, video conversion, Job process or desktop work ran.
BMT remains at `a2ecd0701`, exact Shared `8a72ce17`; the applied UI snapshot is
`35ef6208` and remains awaiting historical-check recovery and qualification.

Independent review `0965e7a1` accepts the source, with the clarification that
the separate file/directory limits permit 8,192 descendants. Root read the
complete review at `a09a01/0` and checked all fourteen sealed members at
`89356c/0`. Review archive `8ae6fe63` passed full byte readback. Runtime and
retail admission remain unqualified.

Next: current video adapter and actual root binding,
normal-admission process controls, qualified retail capture and independent
comparison of every frozen output. The old adapter still refuses video. The
donor remains refused; ESM, music, four uncaptured BSAs and full P91 remain open.
