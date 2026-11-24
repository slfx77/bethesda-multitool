namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;

/// <summary>How a frame that does not reuse the published reference batches builds their replacement.</summary>
internal enum ReferenceBatchBuildMode
{
    /// <summary>Build and publish in this frame.</summary>
    Synchronous,

    /// <summary>Advance the staged build by one budgeted slice while the published batches keep drawing.</summary>
    Slice,

    /// <summary>The camera left the published envelope but is inside the staged cull's: finish that build in this
    /// frame without a budget and publish it.</summary>
    FinishNow,
}
