using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Availability describes observed bytes and framing, never inferred game behavior.</summary>
internal enum DaggerfallQuestAvailability
{
    Readable,
    AbsentObserved,
    Unavailable,
    InvalidInput,
    NotPrepared
}

/// <summary>Source-qualified copied evidence. No reader, source lease, service or native resource is retained.</summary>
internal sealed record DaggerfallQuestComponent(DaggerfallQuestAvailability Availability, string VirtualPath,
    string? ActualSource, string? ActualPath, int? ByteLength, string? Sha256, string Reason,
    IReadOnlyList<string> ObservedSources);

internal enum DaggerfallQuestPreparationStatus
{
    Prepared,
    Unavailable,
    InvalidInput,
    Busy,
    CleanupRequired,
    Retired
}

/// <summary>A detached preparation result; its identity does not authorize navigation on another snapshot.</summary>
internal sealed record DaggerfallQuestPreview(
    Guid ServiceId,
    string SourceId,
    long SourceGeneration,
    long SettlementVersion,
    DaggerfallQuestPreparationStatus Status,
    string Reason,
    string SelectedPath,
    DaggerfallQuestComponent? Program,
    DaggerfallQuestComponent? Text,
    DaggerfallQuestPreviewLimits.QuestAdmission? Admission,
    DaggerfallQuestFile? Quest,
    DaggerfallQuestView? View,
    DaggerfallQuestDocument? Document,
    IReadOnlyList<DaggerfallQuestComponent> OptionalComponents)
{
    internal DaggerfallQuestAvailability StartedBy { get; } = DaggerfallQuestAvailability.NotPrepared;
    internal DaggerfallQuestAvailability ProbablePairing { get; } = DaggerfallQuestAvailability.NotPrepared;

    /// <summary>
    ///     The quest's candidate faces, drawn from the sheets beside it in this opening for the page's faces
    ///     (<see cref="DaggerfallQuestFacePictures.Draw" />); empty for a quest with no face action and for every
    ///     preparation that produced no document.
    /// </summary>
    internal DaggerfallQuestFaceGallery Faces { get; init; } = DaggerfallQuestFaceGallery.Empty;
}
