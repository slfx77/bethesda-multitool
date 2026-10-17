# Q4a/music prerequisite guard correction

The independently reported helper-list defect now has a staged correction.
The actual P1 supervisor records three helpers in order: `guard-before`,
`guard-under-leases`, `guard-after`. The old integration check expected only
two. The patch requires all three, preserving integer-zero exit and absent-process
checks for every helper. Its protocol documentation now matches.

At BMT `c7a7b5508` / Shared `8a72ce17`, staging `7b0381/0` checked 165 hashed
inputs, the original candidate/review seals, all nine source-file bases or new-path
absences and all 120 named component dependency entries. The nine application/test
candidate files are unchanged. No production source, original package or receipt
was modified.

Controls `fb4895/0` passed **35/35 expected outcomes** using the exact extracted
old/new helper predicate. The saved real receipt fails the old predicate and
passes the corrected one. Negative controls reject the missing middle helper,
wrong order, duplicate/empty population, and each helper's nonzero or incorrectly
typed exit, missing fields or non-true absence flag.

These are guard controls, not application tests or complete prerequisite
acceptance. The actual P1 wrapper exit remains **1**, with failed process and
visual gates. No GUI success was inferred from successful helper retirement.

The [receipt](codex-q4a-music-guard-repair-20261017.json) binds the private patch
and [preservation archive](evidence/bmt-q4a-music-guard-repair-20261017.zip), including
the actual failed receipt and original independent review. The old rejected
integration package remains intact. This narrow repair is awaiting independent
review; it is not a runnable successor bound to the current source and payload.

Next compose the reviewed repair with a deliberate transition after the pending
Scene7 work, preserving the old cleanup/P1 evidence. The current-source/producer
checks, Full builds and 61 application cases remain unexecuted for Q4a/music.
Quest host/navigation, optional data, native music and the full adopted program
remain open. This batch ran no application, build, corpus or desktop workload.
