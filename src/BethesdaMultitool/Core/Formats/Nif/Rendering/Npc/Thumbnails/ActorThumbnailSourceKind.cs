namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>What the Actors tab composed its actors from, as part of a tile's source identity.</summary>
internal enum ActorThumbnailSourceKind
{
    /// <summary>One plugin analyzed on its own.</summary>
    Plugin,

    /// <summary>A selected load order, listed in load order.</summary>
    LoadOrder,

    /// <summary>A memory dump, followed by the companion master its creatures are read from.</summary>
    MemoryDump
}
