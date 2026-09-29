# Shared byte-arena adoption

Mesh and terrain GPU arenas now use Shared `ByteArenaAllocator` and its exact-owner
allocation tokens. The application-local allocator is removed. BMT retains native
backing, stream layout, upload/copy recording, physical residency, pending-copy
holds and completed-use proofs. No shader, geometry interpretation or frame policy
changes with this extraction.

The shared implementation preserves global best-fit packing, coalescing, stable
block indices, aligned long ranges and reuse of oversized blocks. It checks owner
identity and overflow before mutation. Liveness is available even when additional
overlap diagnostics are disabled. Two old tests that explicitly permitted repeated
free-list corruption now require rejection and unchanged accounting; this is a
deliberate safety repair, not relaxed verification.

Terrain cells retain one deferred range owner and transfer it only after queue
acceptance. Terrain release handles mark completion after a successful return, so
failed synchronous release remains retryable. The stopped-queue path and idempotent
late disposal remain supported. Terrain's borrowed global deletion queue stays
owned by the host.

Shared metadata now always tracks exact live allocation identities. This increases
managed bookkeeping over the donor's default diagnostics-off path; no performance
improvement is claimed. Logical emptiness alone never authorizes native release.

Validation is pending. Focused checks retain the existing BMT allocator, mesh and
upload-retirement workloads and add an actual WARP terrain release/retry case.
Terrain cache failure retention, partial native upload ownership, native-release
failure injection and actual world/GUI fidelity remain separate integration gaps.
