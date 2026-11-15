# Actor animation capture from the CLI

The Windows `render npc` command can save a PNG sequence from a qualified Skyrim
actor's neutral playback. Add `--animation-frames` and repeat `--animation-step`
for each elapsed-time update. The source, native renderer and actor composition
are the same as the existing `--gpu` still capture.

For example, with the normal mesh, texture and plugin arguments already selected:

```text
render npc <meshes-archive> --esm <Skyrim.esm> --npc 0x000A2C8E --gpu --portrait --size 512 --output <directory> --animation-frames --animation-step 0.03125 --animation-step 0.03125
```

That request writes three frames: the initial pose, the pose after 1/32 second,
and the pose after 2/32 second. Keep the mesh and texture archives required by the
selected installation, including its animations archive. This abbreviated example
does not replace those source arguments.

Each actor gets a directory named `<actor>-<form-id>-animation`, containing
`frame000000.png`, `frame000001.png`, and so on, plus `timeline.csv` with
`Frame,ElapsedSeconds,DeltaSeconds` columns. The deltas are the requested float32
values in their original order; elapsed seconds accumulate those values. The
camera stays fixed at its initial framing. Texture-loading retries do not advance
playback. Only the current frame's pixel buffer is retained by the writer.

The command refuses a nonempty destination for an actor. Completed frames remain
available after cancellation or a later failure; only rows successfully written
to the timeline describe completed frames. A failed write can leave an incomplete
last PNG. The command returns failure if any actor sequence fails or none
completes. A source with no drawable geometry is reported as skipped. Without
`--animation-frames`, the existing still-capture behavior is unchanged.

This route requires Windows, Direct3D 12, `--gpu`, and explicit steps. It does not
accept CPU, head-only, bind-pose, KF override, explicit HKX/time sampling, or GLB
export options. The source must already qualify for neutral playback; the command
does not infer missing behavior. Current Special Edition qualification covers the
two admitted actor starts with frozen actor inputs, including continuation past
the first idle request. Other source events retain their refusal boundaries.
Original-game motion equivalence and GLB/Blender animation fidelity remain separate
acceptance obligations.
