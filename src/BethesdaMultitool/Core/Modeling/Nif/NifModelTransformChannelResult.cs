namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>The outcome of mapping one transform channel: the channel, or why it stays native.</summary>
/// <param name="Channel">The mapped channel; null when blocked.</param>
/// <param name="Block">Why the channel cannot be mapped; <see cref="NifModelCurveBlock.None" /> otherwise.</param>
internal readonly record struct NifModelTransformChannelResult(NifModelTransformChannel? Channel, NifModelCurveBlock Block)
{
    /// <summary>True when the channel cannot be mapped.</summary>
    public bool IsBlocked => Block != NifModelCurveBlock.None;

    /// <summary>A mapped channel.</summary>
    /// <param name="channel">The channel.</param>
    /// <returns>The result carrying the channel.</returns>
    public static NifModelTransformChannelResult Mapped(NifModelTransformChannel channel)
    {
        ArgumentNullException.ThrowIfNull(channel);
        return new NifModelTransformChannelResult(channel, NifModelCurveBlock.None);
    }

    /// <summary>A channel the mapping refuses.</summary>
    /// <param name="block">The reason; never <see cref="NifModelCurveBlock.None" />.</param>
    /// <returns>The blocked result.</returns>
    public static NifModelTransformChannelResult Blocked(NifModelCurveBlock block)
    {
        if (block == NifModelCurveBlock.None)
        {
            throw new ArgumentOutOfRangeException(nameof(block), block, "A blocked result needs a reason.");
        }

        return new NifModelTransformChannelResult(null, block);
    }
}
