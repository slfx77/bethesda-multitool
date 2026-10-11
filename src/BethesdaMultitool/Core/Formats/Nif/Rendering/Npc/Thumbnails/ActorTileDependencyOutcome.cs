namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>What one actor tile dependency's lookup found.</summary>
internal enum ActorTileDependencyOutcome
{
    /// <summary>Bytes were read; the dependency carries their SHA-256.</summary>
    Read,

    /// <summary>Nothing answered the path.</summary>
    Missing,

    /// <summary>A path probe found the path; its bytes, when used, are a separate read dependency.</summary>
    Present,

    /// <summary>
    ///     A verification could not observe the lookup cleanly (ambiguous, failed, or changed while it was read). It never
    ///     matches a stated dependency and never appears in a stated set.
    /// </summary>
    Unavailable
}
