using System.Globalization;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The placed objects' share of the level census (BoS level plan, slices S9 and S9c), added to the S4/S5 census
///     (<see cref="BosLevelSceneCoverage" />) only when the level has a placement of a drawn-class record.
/// </summary>
/// <remarks>
///     Added: every object mesh section a (mesh, texture) pair names (<c>object-mesh:0xXXXXXXXX</c>), Typed when its
///     document is drawn, NativeOnly with the reason otherwise; every texture section a drawn document names
///     (<c>object-texture:0xXXXXXXXX</c>), Typed when bound, NativeOnly with the reason otherwise; every rest animation an
///     actor asked for (<c>object-animation:0xXXXXXXXX</c>, slice S9c), Typed when a drawn actor is posed by it,
///     NativeOnly with the reason otherwise (its header and palette stay in the actor-animations row). Re-classified: a level
///     <c>.DDF</c> record with at least one placed object becomes Typed (the document draws its mesh, texture, scale and
///     placements; its other fields stay in the level row). Everything else keeps its S4/S5 classification.
/// </remarks>
internal static class BosLevelSceneObjectCoverage
{
    /// <summary>The evidence appended to the census evidence.</summary>
    public const string CensusEvidence =
        "; the placed objects' mesh sections (object-mesh:<tag>), the texture sections their drawn documents bind " +
        "(object-texture:<tag>) and the actors' rest animations (object-animation:<tag>), found in the resident clumps " +
        "(spec 15)";

    private const string DocumentsRow = "kept in " + BosLevelSceneObjectNativeState.DocumentsKind;

    /// <summary>The census with the objects' share (see the type remarks), or the census unchanged.</summary>
    /// <param name="coverage">The S4/S5 census.</param>
    /// <param name="objects">The placed objects.</param>
    /// <param name="cancellationToken">Cancels the census.</param>
    /// <returns>The coverage.</returns>
    public static ModelSourceCoverage Extend(ModelSourceCoverage coverage, BosLevelSceneObjectsResult objects,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(coverage);
        ArgumentNullException.ThrowIfNull(objects);
        if (objects.IsEmpty)
        {
            return coverage;
        }

        var culture = CultureInfo.InvariantCulture;
        var placedRecords = objects.Placed.Select(static outcome => outcome.Record!.Index).ToHashSet();
        var elements = new List<ModelSourceElement>(coverage.Elements);
        var rows = new List<ModelSourceClassification>(coverage.Classifications.Count);
        foreach (var row in coverage.Classifications)
        {
            cancellationToken.ThrowIfCancellationRequested();
            rows.Add(IsPlacedRecord(row.ElementIdentity, placedRecords)
                ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.Typed)
                : row);
        }

        var seen = new HashSet<string>(elements.Select(static element => element.Identity), StringComparer.Ordinal);
        foreach (var document in objects.Documents)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var mesh = string.Create(culture, $"object-mesh:0x{document.MeshTag:X8}");
            if (seen.Add(mesh))
            {
                elements.Add(new ModelSourceElement(mesh, "object mesh section"));
                rows.Add(document.Document is not null
                    ? new ModelSourceClassification(mesh, ModelSourceCoverageKind.Typed)
                    : new ModelSourceClassification(mesh, ModelSourceCoverageKind.NativeOnly,
                        "not drawn (" + document.Problem + "); " + DocumentsRow));
            }

            if (document.Document is null || document.TextureTag == 0)
            {
                continue;
            }

            var texture = string.Create(culture, $"object-texture:0x{document.TextureTag:X8}");
            if (seen.Add(texture))
            {
                elements.Add(new ModelSourceElement(texture, "object texture section"));
                rows.Add(document.Texture!.IsBound
                    ? new ModelSourceClassification(texture, ModelSourceCoverageKind.Typed)
                    : new ModelSourceClassification(texture, ModelSourceCoverageKind.NativeOnly,
                        "not bound (" + document.Texture.UntexturedReason + "); " + DocumentsRow));
            }
        }

        foreach (var animation in objects.Animations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var element = string.Create(culture, $"object-animation:0x{animation.Tag:X8}");
            if (!seen.Add(element))
            {
                continue;
            }

            elements.Add(new ModelSourceElement(element, "actor rest animation section"));
            rows.Add(animation.IsUsable && animation.Placements > 0
                ? new ModelSourceClassification(element, ModelSourceCoverageKind.Typed)
                : new ModelSourceClassification(element, ModelSourceCoverageKind.NativeOnly,
                    "not drawn (" + (animation.Problem ?? "no drawn actor is posed by it") + "); kept in " +
                    BosLevelSceneObjectNativeState.ActorAnimationsKind));
        }

        return new ModelSourceCoverage(coverage.Source, coverage.CensusEvidence + CensusEvidence, elements, rows,
            cancellationToken);
    }

    private static bool IsPlacedRecord(string identity, HashSet<int> placedRecords)
    {
        const string prefix = "record:";
        return identity.StartsWith(prefix, StringComparison.Ordinal) &&
               int.TryParse(identity.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture,
                   out var index) &&
               placedRecords.Contains(index);
    }
}
