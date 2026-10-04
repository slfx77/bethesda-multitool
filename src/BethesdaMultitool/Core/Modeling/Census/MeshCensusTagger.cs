using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     Dispatches a read to its reader's tagger by format id (plan section 3): NIF (<see cref="NifCensusTags" />),
///     Starfield <c>.mesh</c> (<see cref="StarfieldCensusTags" />), XnGine <c>.3D</c> and Redguard <c>.3DC</c>
///     (<see cref="XnGineCensusTags" />), and the Shadowkey mesh record and zone (<see cref="ShadowkeyCensusTags" />). A
///     reader with no tagger yields no tags; its block-type census still counts.
/// </summary>
internal static class MeshCensusTagger
{
    /// <summary>Tags one read.</summary>
    /// <param name="formatId">The reader that read the item.</param>
    /// <param name="read">The read's document and coverage.</param>
    /// <param name="probe">The probe result the reader was selected with.</param>
    /// <param name="platform">The census platform (<c>x360</c>, <c>ps3</c> or null).</param>
    /// <param name="size">The item's byte length, or null when unknown.</param>
    /// <returns>The tags and undecidable families.</returns>
    public static MeshCensusTagSet Tag(string formatId, ModelReadResult read, ModelProbeResult probe, string? platform,
        long? size)
    {
        ArgumentNullException.ThrowIfNull(formatId);
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(probe);
        return formatId switch
        {
            MeshCensusVocabulary.NifFormatId => NifCensusTags.Tag(read.Document, read.Coverage, platform),
            MeshCensusVocabulary.StarfieldFormatId => StarfieldCensusTags.Tag(read.Document, probe),
            MeshCensusVocabulary.XnGineFormatId => XnGineCensusTags.TagStatic(read.Document),
            MeshCensusVocabulary.RedguardFormatId => XnGineCensusTags.TagAnimated(read.Document),
            MeshCensusVocabulary.ShadowkeyMeshFormatId => ShadowkeyCensusTags.TagMesh(read.Document, size),
            MeshCensusVocabulary.ShadowkeyZoneFormatId => ShadowkeyCensusTags.TagZone(read.Document),
            _ => new MeshCensusTagSet()
        };
    }
}
