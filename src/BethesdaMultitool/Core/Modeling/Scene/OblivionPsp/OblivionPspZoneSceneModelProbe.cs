using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.OblivionPsp;

/// <summary>
///     The bounded content probe of <c>bmt.oblivionpsp.world</c> (psp-zone-export): exactly the world catalog's zone rule
///     (<see cref="OblivionPspWorldCatalogBuilder.DeclaresZone" />) on the candidate's prefix: a first <c>0x071C</c> class
///     registry chunk of at most <see cref="OblivionPspWorldCatalogBuilder.MaximumRegistryBytes" /> (what a 64 KiB prefix
///     holds after the chunk header), read strictly, declaring at least one <c>CZone</c>.
/// </summary>
/// <remarks>
///     <para>
///         One rule with one bound (design review R-8): the catalog lists a zone exactly when this probe claims its entry,
///         so the source's entries and the probe agree by construction. Measured on retail over the 690 pack entries: 281
///         claimed (2 / 61 / 71 / 72 / 72 / 3), none missed and none false (psp-zone-export ei-4); the near misses "first
///         chunk 0x071C" and "any registry" claim 553 (272 false). No loose file of the 68 corpus builds opens with
///         <c>1C 07 00 00</c> (ei-6), and the other scene probes admit no zone entry (export-integration e01).
///     </para>
///     <para>
///         A zone entry is 2.6 to 6.4 MB, never inside the prefix, so the claim is Tentative: the reader's
///         <see cref="OblivionPspZoneSceneModelReader.Read" /> refuses a zone that its pack's catalog does not serve.
///     </para>
/// </remarks>
internal static class OblivionPspZoneSceneModelProbe
{
    /// <summary>The evidence description of a recognized zone head.</summary>
    public const string Evidence = "Oblivion PSP zone: a first 0x071C class registry chunk, read strictly, declaring CZone";

    /// <summary>Probes one candidate (see the type remarks).</summary>
    /// <param name="candidate">The bounded content prefix.</param>
    /// <returns>Supported (Tentative) or not a model.</returns>
    public static ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var content = candidate.Content;
        if (!OblivionPspWorldCatalogBuilder.DeclaresZone(content, out var registryLength))
        {
            return ModelProbeResult.NotAModel;
        }

        var registry = OblivionPspEntryContent.TryReadRegistry(content[..registryLength], out _);
        var zones = registry?.Count(OblivionPspWorldZone.ZoneClass) ?? 0;
        var evidence = new ModelProbeEvidence(0, registryLength, string.Create(CultureInfo.InvariantCulture,
            $"{Evidence}; the registry is {registryLength} bytes and declares {zones} CZone"));
        return new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Tentative, evidence);
    }
}
