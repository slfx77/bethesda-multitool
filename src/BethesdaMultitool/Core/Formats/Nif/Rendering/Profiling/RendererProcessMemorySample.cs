namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;

/// <summary>
///     One reading of this process's memory counters for the renderer-profiler trace, taken by
///     <see cref="RendererProcessMemorySampler" /> at the trace's aggregate cadence and never per frame.
///     <para>
///         The four process counters are <see langword="null" /> when the operating system refused every reading, and
///         <see cref="Error" /> then names why, so a gap in a trace is never read as zero memory. The managed heap is
///         always available.
///     </para>
/// </summary>
/// <param name="PrivateBytes">
///     Private bytes, the commit charge (<see cref="System.Diagnostics.Process.PrivateMemorySize64" />): the CPU-memory
///     measure of the renderer merge's gate A.
/// </param>
/// <param name="WorkingSetBytes">The working set (<see cref="System.Diagnostics.Process.WorkingSet64" />).</param>
/// <param name="PeakWorkingSetBytes">
///     The working-set high-water over the process lifetime (<see cref="System.Diagnostics.Process.PeakWorkingSet64" />).
/// </param>
/// <param name="PeakPagefileBytes">
///     The lifetime peak of the commit charge, Windows' <c>PeakPagefileUsage</c>
///     (<see cref="System.Diagnostics.Process.PeakPagedMemorySize64" />). It catches a private-bytes spike that falls
///     between two samples, which <see cref="PrivateBytes" /> alone cannot.
/// </param>
/// <param name="ManagedHeapBytes">
///     <see cref="GC.GetTotalMemory(bool)" /> without a collection: the managed heap a frame aggregate also reports in
///     MiB as <c>managedHeapMb</c>.
/// </param>
/// <param name="ManagedCommittedBytes">
///     What the collector held from the system after its last collection
///     (<see cref="GCMemoryInfo.TotalCommittedBytes" />): the managed heap with the room it keeps free.
/// </param>
/// <param name="SampleMicroseconds">
///     Wall time the reading took, reported beside the values so a trace shows whether sampling touched the interval of
///     the frame that followed it.
/// </param>
/// <param name="Source">
///     Which read produced the counters (<see cref="RendererProcessMemorySampler.WindowsCountersSource" /> or
///     <see cref="RendererProcessMemorySampler.ProcessSource" />); <see langword="null" /> when none did.
/// </param>
/// <param name="Error">
///     <see langword="null" />, or the exception type and message that stopped the process counters from being read.
/// </param>
internal readonly record struct RendererProcessMemorySample(
    long? PrivateBytes,
    long? WorkingSetBytes,
    long? PeakWorkingSetBytes,
    long? PeakPagefileBytes,
    long ManagedHeapBytes,
    long ManagedCommittedBytes,
    double SampleMicroseconds,
    string? Source,
    string? Error)
{
    /// <summary>Trace field for <see cref="PrivateBytes" />.</summary>
    internal const string PrivateBytesField = "processPrivateBytes";

    /// <summary>Trace field for <see cref="WorkingSetBytes" />.</summary>
    internal const string WorkingSetBytesField = "processWorkingSetBytes";

    /// <summary>Trace field for <see cref="PeakWorkingSetBytes" />.</summary>
    internal const string PeakWorkingSetBytesField = "processPeakWorkingSetBytes";

    /// <summary>Trace field for <see cref="PeakPagefileBytes" />.</summary>
    internal const string PeakPagefileBytesField = "processPeakPagefileBytes";

    /// <summary>Trace field for <see cref="ManagedHeapBytes" />.</summary>
    internal const string ManagedHeapBytesField = "managedHeapBytes";

    /// <summary>Trace field for <see cref="ManagedCommittedBytes" />.</summary>
    internal const string ManagedCommittedBytesField = "managedCommittedBytes";

    /// <summary>Trace field for <see cref="SampleMicroseconds" />.</summary>
    internal const string SampleMicrosecondsField = "processMemorySampleMicroseconds";

    /// <summary>Trace field for <see cref="Source" />.</summary>
    internal const string SourceField = "processMemorySource";

    /// <summary>Trace field for <see cref="Error" />, written only when the process counters could not be read.</summary>
    internal const string ErrorField = "processMemoryError";

    /// <summary>
    ///     Writes the sample into a trace event's fields: the four process counters (each possibly
    ///     <see langword="null" />), the managed heap and its commit, the sample's cost and source, plus <see cref="ErrorField" /> when
    ///     the counters could not be read. A field already present under one of these names is replaced.
    /// </summary>
    /// <param name="fields">The event's field dictionary.</param>
    internal void AddTo(IDictionary<string, object?> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        fields[PrivateBytesField] = PrivateBytes;
        fields[WorkingSetBytesField] = WorkingSetBytes;
        fields[PeakWorkingSetBytesField] = PeakWorkingSetBytes;
        fields[PeakPagefileBytesField] = PeakPagefileBytes;
        fields[ManagedHeapBytesField] = ManagedHeapBytes;
        fields[ManagedCommittedBytesField] = ManagedCommittedBytes;
        fields[SampleMicrosecondsField] = SampleMicroseconds;
        fields[SourceField] = Source;
        if (Error is not null)
        {
            fields[ErrorField] = Error;
        }
    }
}
