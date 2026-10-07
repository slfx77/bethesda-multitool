namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>Whether a supplied part was bound to exactly one source geometry block.</summary>
public enum ActorSpeechPartStatus
{
    /// <summary>One geometry block carries the TRI's exact indexed topology; the part's channels are evaluated.</summary>
    Bound,

    /// <summary>The TRI or the NIF could not be read, or the NIF is outside the binding's supported profile.</summary>
    Unreadable,

    /// <summary>No geometry block (or not the explicitly selected one) carries the TRI's exact indexed topology.</summary>
    NoGeometryMatch,

    /// <summary>Several geometry blocks carry the TRI's topology; none is chosen by order or count.</summary>
    AmbiguousGeometry,

    /// <summary>The supplied actor shape does not have one displacement per vertex of the TRI's V+K domain.</summary>
    ShapeMismatch
}
