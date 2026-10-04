namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     The terminal state of one census item (plan section 2, <c>files[].verdict</c>): what the registry's probe and the
///     reader's full inspection read made of it.
/// </summary>
internal enum MeshCensusVerdict
{
    /// <summary>Exactly one reader recognized and read the item; its facts and tags come from the read.</summary>
    Supported,

    /// <summary>
    ///     A reader recognized the item and declined it, in its probe or in its read (a <c>.kf</c> with no skeleton, an
    ///     out-of-scope NIF key); the reason is the reader's.
    /// </summary>
    Unsupported,

    /// <summary>No registered reader recognized the item's bounded content prefix.</summary>
    NotAModel,

    /// <summary>More than one reader recognized the item; nothing was read.</summary>
    Ambiguous,

    /// <summary>The probe or the read failed on corrupt input or an IO error; the reason is the failure's message.</summary>
    Failed,

    /// <summary>
    ///     The memory gate did not admit the read within its wait (the census stops after such an item), or an earlier
    ///     item stopped the census and this one was not probed.
    /// </summary>
    NotAttempted,

    /// <summary>
    ///     The caller canceled the census while the item was being read. The schema keeps the value, but the census never
    ///     writes it: cancellation ends the run and publishes nothing.
    /// </summary>
    Canceled
}
