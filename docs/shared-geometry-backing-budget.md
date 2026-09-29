# Physical geometry backing admission

The production BMT geometry arena now uses Shared `ResourceResidencyCache` for
complete committed blocks. The existing mesh residency cache continues to count
attributed mesh ranges. These are separate limits: a hole in a live block can be
reused, but it does not release the block's physical memory.

`GpuGeometryArena12` queries the device's allocation size, including its alignment,
before creating backing. An initially empty `GpuGeometryBlock12` transfers into
the reserved entry before native creation or mapping. Failed initialization and
failed release retain ownership and their charge until cleanup succeeds.

The default physical ceiling is four GiB. The world cache inherits its configured
logical geometry ceiling unless an explicit physical ceiling is supplied. Staging
ring and transient copy resources remain separately owned and accounted; this is
not a ceiling on all renderer or process memory.

An empty block can release only after all its mesh ranges and pending copies have
retired through the existing recorder and deletion queue. No new fence or playback
clock is introduced. Reusing a slot preserves allocation identities. Diagnostic
readers receive published counters without entering the render-thread ledger.

World pressure requests one eligible least-recent resident at a time, protects the
current demand, and waits for that exact victim's release before requesting another.
This avoids treating either logical holes or freshly rejected candidates as freed
physical memory. A block larger than the complete ceiling does not evict unrelated
meshes. Existing source retry debt and standalone preview failure handling remain.

Validation is pending on the committed implementation. Focused checks cover actual
native allocation alignment, packed ranges, fragmentation, rejected provisional
ownership, copied-block retirement, thread access and the pressure policy. Retail
world performance/fidelity, injected native release failure and full program
acceptance remain separate work.
