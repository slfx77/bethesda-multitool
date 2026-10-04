namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     The memory gate's sampled evidence for one admitted read (plan section 2, <c>files[].memory</c>): the available
///     physical memory the estimate required, and the sampled process peak and system minimum.
/// </summary>
/// <param name="EstimatedBytes">The available physical bytes the estimate required before the read was admitted.</param>
/// <param name="PeakPrivateBytes">The sampled peak process-private bytes, or null when not observed.</param>
/// <param name="MinimumAvailableBytes">The least observed available physical memory, or null when not observed.</param>
internal readonly record struct MeshCensusMemory(long EstimatedBytes, long? PeakPrivateBytes,
    long? MinimumAvailableBytes);
