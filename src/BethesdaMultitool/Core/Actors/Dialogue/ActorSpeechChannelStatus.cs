namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>How one LIP channel resolved on one bound part.</summary>
public enum ActorSpeechChannelStatus
{
    /// <summary>Exactly one source morph carries the channel under the rig's naming policy; its weight is applied.</summary>
    Mapped,

    /// <summary>No source morph carries the channel on this part; its weight has no effect here.</summary>
    Missing,

    /// <summary>Several source morphs qualify; none is applied and every candidate is reported.</summary>
    Ambiguous,

    /// <summary>
    ///     One of the three head transform tracks (HeadPitch, HeadRoll, HeadYaw). They are not morph channels, so
    ///     they are never routed through a morph naming policy, and this rig does not apply them.
    /// </summary>
    HeadTransformUnsupported,

    /// <summary>The selected statistical morph requires an actor-shaped V+K domain that this baked binding has not proved.</summary>
    StatisticalDomainUnsupported
}
