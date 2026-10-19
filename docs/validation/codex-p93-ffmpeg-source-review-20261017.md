# FFmpeg pipe helper: bounded manual callable review

Source `src/BethesdaMultitool/Core/Media/FfmpegPipeRunner.cs`, SHA-256 `9fbd60d0ca8d37b87f804429f346cf53aca06bb4ddb3b08dbc5a2ba31c3a15e1`. This reviews four explicit methods and two anonymous function bodies. It is not a complete DevTools inventory or full P93 acceptance.

| Body | Managed time | Auxiliary space |
| --- | --- | --- |
| RunAsync | Managed I/O and result copying O(I + O + E); a fixed number of tasks. Child execution, process start, scheduling and stream operations remain external costs. | O(O + E) plus fixed task/process state; input memory is borrowed. MemoryStream capacity plus ToArray temporarily retain multiple output buffers. |
| RunAsync cleanup async lambda | Fixed managed orchestration plus process-tree termination, callback costs and bounded waits. The OS implementation determines descendant traversal cost. | Fixed locally declared state; native process enumeration/cancellation internals are external. Pending tasks can retain input/output after the outer wait returns. |
| ObserveBoundedAsync | O(1) local control work, excluding the awaited task, scheduler latency and exception materialization. | O(1) local task/continuation state; does not own or bound the task result. |
| ObserveBoundedAsync fault-observer lambda | O(1) local property access; AggregateException construction is owned by the runtime and can depend on the fault graph. | No application collection; runtime exception representation is external. |
| WriteInputAsync | O(I) transfer work plus external stream-write and Close behavior. | O(1) local state; ReadOnlyMemory is borrowed and stream buffering is external. |
| ReadOutputAsync | Amortized O(O) MemoryStream growth/copy plus O(O) ToArray copy; external read latency excluded. | O(O), with both MemoryStream storage and returned copy alive during ToArray. |

I is input bytes, O stdout bytes, E stderr characters. Child execution, OS process traversal, stream behavior and scheduling remain external costs. No build, test, media or native operation ran.

The review preserves the existing two-second cleanup wait and request-independent cleanup. It identifies two remaining lifecycle limits: no stdout/stderr byte cap, and incomplete descendant reach after a parent exits. A synchronous stdin Close is also outside an absolute wall-clock proof. Existing fixture scenarios require fresh runtime qualification; their presence is not an execution result.

At settled source, merge only after matching the complete DevTools callable identities and source fingerprints. Continue all-authored review beyond this one file. The separate explicit-token source candidate remains unapplied and awaits independent review.

[Preserved review](evidence/bmt-p93-ffmpeg-source-review-20261017.zip): 69d1f9bfcc8850a56071deff0dd625d7288ea6d748f0f2436c6d3e5203b56b05. Every archive member was read back.
