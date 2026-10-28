namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     Why an actor tile, or every tile of one open, stays out of the disk cache (plan slice A4). A refused tile is still
///     drawn while its tile is realized, then regenerated when needed; it is never stored or served from disk.
/// </summary>
internal enum ActorTileRefusal
{
    /// <summary>Nothing is refused.</summary>
    None,

    /// <summary>The records' content identity is still being computed for this open; tiles drawn meanwhile stay session-only.</summary>
    IdentityPending,

    /// <summary>
    ///     A memory dump. Its NPC appearances are read from runtime memory (the identity would be the whole dump) and its
    ///     archives are opened from path lists without read receipts, so neither its NPC tiles nor its companion-master
    ///     creature tiles can be stated.
    /// </summary>
    MemoryDump,

    /// <summary>A record file could not be stated: a null, relative or missing path.</summary>
    SourceUnstated,

    /// <summary>A record file could not be read in full.</summary>
    SourceUnreadable,

    /// <summary>A record file changed after the actor service was attached, or while it was being hashed.</summary>
    SourceChanged,

    /// <summary>
    ///     The service's archives leave no read receipts (a path-list archive set, or no texture source plan), so no
    ///     composition's inputs can be stated. A loose-directory mount is persisted only through receipts: its plan
    ///     identity carries no content and no write time.
    /// </summary>
    NoDependencyReceipts,

    /// <summary>
    ///     The game's compositions have not been reviewed for a complete statement. Oblivion, Fallout 3 and New Vegas were:
    ///     every mesh and texture their NPC and creature compositions read leaves a receipt or a mesh observation. Later
    ///     games resolve materials through a parsed-material cache that replays no receipt
    ///     (NifTextureResolver.TryGetMaterial), so a statement there could omit an input.
    /// </summary>
    UnreviewedGame,

    /// <summary>
    ///     A composition looked something up that it cannot state: an ambiguous or unavailable read, a read that fell
    ///     back past a failed candidate, a read without a hash, a failed bounded read, one lookup with two different
    ///     results, or no lookup at all.
    /// </summary>
    IncompleteDependencies,

    /// <summary>A NifSpriteRenderer diagnostic switch was not at its default while the tile was drawn.</summary>
    RasterizerSwitches,

    /// <summary>
    ///     A generated inventory (ActorInventoryGeneration) would shape the composition. Tiles never compose one, and a
    ///     generation is not part of any identity, so a generated preview can neither produce nor reuse a stored tile.
    /// </summary>
    InventoryGeneration,

    /// <summary>The identity exceeds the thumbnail cache's 64 KiB bound or contains text that cannot be encoded strictly.</summary>
    IdentityTooLarge,

    /// <summary>The disk cache could not be opened or failed to store the tile.</summary>
    StorageUnavailable,

    /// <summary>The native target, output transform or process overrides differ from the persistent tile recipe.</summary>
    NativeRenderingProfile,

    /// <summary>
    ///     The disk cache is at the limit set in Settings (or the tile can never fit it): it keeps what it has and saves
    ///     nothing new. The tile remains visible while realized and is regenerated after recycling.
    /// </summary>
    StorageFull,

    /// <summary>The thumbnail cache is turned off in Settings: nothing is read from or saved to disk.</summary>
    StorageOff
}
