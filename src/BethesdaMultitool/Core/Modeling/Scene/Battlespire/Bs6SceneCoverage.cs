using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     The source census of a level (cut-2 SCENE-3D plan, slice S1): every chunk of the GNRL tree, walked by its own
///     declared lengths and identified by its header offset (<see cref="Bs6SceneChunk.Identity" />), each classified once.
/// </summary>
/// <remarks>
///     <para>
///         Typed: GNRL; the first OBJS group, its first LFIL, and each OBJD whose mesh is placed with its IDFI, POSI and
///         ANGS; the first FLAS group and each FLAD whose sprite is placed with its FILN and POSI. NativeOnly, with the
///         row that keeps it: an OBJD or FLAD that is not placed (and its fields), every IDNB (the placement identity is
///         the record's ordinal), SELE, SCAL, the lights (until SA-L1), every chunk the parser does not interpret (TEXI,
///         BBOX, RADI, CENT, WATR, BITS, VIEW, SNAP, STRU, CTRL, LINK, any unknown tag), and every group or field after
///         the first of its tag (the parser reads the first). Nothing is Dropped.
///     </para>
/// </remarks>
internal static class Bs6SceneCoverage
{
    /// <summary>The census evidence.</summary>
    public const string CensusEvidence =
        "every chunk of the GNRL tree, walked by its own declared lengths (4-byte tag, little-endian u32 length; the " +
        "groups GNRL TEXI STRU SNAP VIEW CTRL LINK OBJS OBJD LITS LITD FLAS FLAD recurse), identified chunk@<header offset>";

    private const string LevelRow = "kept in " + Bs6SceneNativeState.LevelKind;
    private const string PlacementsRow = "kept in " + Bs6SceneNativeState.PlacementsKind;
    private const string FlatsRow = "kept in " + Bs6SceneNativeState.FlatsKind;
    private const string LightsRow = "a light: kept in " + Bs6SceneNativeState.LightsKind + " until Shared's SceneLight (SA-L1)";

    /// <summary>Builds the census and its classifications.</summary>
    /// <param name="reference">The level occurrence.</param>
    /// <param name="level">The parsed level.</param>
    /// <param name="objectPlaced">Per OBJD, whether its mesh is placed.</param>
    /// <param name="objectReasons">Per OBJD, why it is not placed (null when placed).</param>
    /// <param name="flatPlaced">Per FLAD, whether its sprite is placed.</param>
    /// <param name="flatReasons">Per FLAD, why it is not placed (null when placed).</param>
    /// <param name="cancellationToken">Cancels the census.</param>
    /// <returns>The coverage.</returns>
    public static ModelSourceCoverage Build(AssetReference reference, Bs6SceneLevel level,
        IReadOnlyList<bool> objectPlaced, IReadOnlyList<string?> objectReasons, IReadOnlyList<bool> flatPlaced,
        IReadOnlyList<string?> flatReasons, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(level);
        var classification = new ModelSourceClassification?[level.Chunks.Count];
        classification[0] = Typed(level.Chunks[0]);

        var objs = level.FirstChild(0, "OBJS");
        var flas = level.FirstChild(0, "FLAS");
        var lits = level.FirstChild(0, "LITS");
        if (objs >= 0)
        {
            classification[objs] = Typed(level.Chunks[objs]);
            var lfil = level.FirstChild(objs, "LFIL");
            if (lfil >= 0)
            {
                classification[lfil] = Typed(level.Chunks[lfil]);
            }
        }

        for (var k = 0; k < level.ObjectChunks.Count; k++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Record(level, classification, level.ObjectChunks[k], objectPlaced[k], ["IDFI", "POSI", "ANGS"],
                objectReasons[k] ?? "a placement that is not placed", PlacementsRow);
        }

        if (flas >= 0)
        {
            classification[flas] = Typed(level.Chunks[flas]);
        }

        for (var k = 0; k < level.FlatChunks.Count; k++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Record(level, classification, level.FlatChunks[k], flatPlaced[k], ["FILN", "POSI"],
                flatReasons[k] ?? "a flat that is not placed", FlatsRow);
        }

        if (lits >= 0)
        {
            Subtree(level, classification, lits, LightsRow);
        }

        var elements = new List<ModelSourceElement>(level.Chunks.Count);
        var rows = new List<ModelSourceClassification>(level.Chunks.Count);
        for (var index = 0; index < level.Chunks.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var chunk = level.Chunks[index];
            elements.Add(new ModelSourceElement(chunk.Identity, chunk.Kind));
            rows.Add(classification[index] ?? new ModelSourceClassification(chunk.Identity,
                ModelSourceCoverageKind.NativeOnly,
                "not interpreted by the scene (" + chunk.Kind + "): " + LevelRow + " (raw bytes with full native detail)"));
        }

        return new ModelSourceCoverage(reference, CensusEvidence, elements, rows, cancellationToken);
    }

    /// <summary>Classifies one OBJD or FLAD and its direct fields.</summary>
    private static void Record(Bs6SceneLevel level, ModelSourceClassification?[] classification, int record,
        bool placed, string[] typedFields, string reason, string row)
    {
        var chunk = level.Chunks[record];
        classification[record] = placed
            ? Typed(chunk)
            : new ModelSourceClassification(chunk.Identity, ModelSourceCoverageKind.NativeOnly, reason + "; " + row);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var index = record + 1; index < level.Chunks.Count && level.Chunks[index].Depth > chunk.Depth; index++)
        {
            var field = level.Chunks[index];
            if (field.Parent != record)
            {
                classification[index] = new ModelSourceClassification(field.Identity, ModelSourceCoverageKind.NativeOnly,
                    "inside a record field the parser does not interpret; " + LevelRow);
                continue;
            }

            var first = seen.Add(field.Tag);
            classification[index] = placed && first && typedFields.Contains(field.Tag, StringComparer.Ordinal)
                ? Typed(field)
                : new ModelSourceClassification(field.Identity, ModelSourceCoverageKind.NativeOnly,
                    (first ? FieldReason(field.Tag, placed) : "a repeated " + field.Tag + " (the parser reads the first)") +
                    "; " + row);
        }
    }

    /// <summary>Why a record field is native only.</summary>
    private static string FieldReason(string tag, bool placed)
    {
        return tag switch
        {
            "IDNB" => "the record's id (the placement identity is its ordinal)",
            "SELE" => "the editor selection flag",
            "SCAL" => "SCAL is not the size (0 on 2,262 of 2,272 retail flats); not applied",
            "IDFI" or "POSI" or "ANGS" or "FILN" when !placed => "a field of a record that is not placed",
            _ => "a field the scene does not interpret (" + tag + ")"
        };
    }

    /// <summary>Classifies a chunk and its whole subtree as native only with one reason.</summary>
    private static void Subtree(Bs6SceneLevel level, ModelSourceClassification?[] classification, int root,
        string reason)
    {
        var depth = level.Chunks[root].Depth;
        for (var index = root; index < level.Chunks.Count && (index == root || level.Chunks[index].Depth > depth); index++)
        {
            classification[index] = new ModelSourceClassification(level.Chunks[index].Identity,
                ModelSourceCoverageKind.NativeOnly, reason);
        }
    }

    private static ModelSourceClassification Typed(Bs6SceneChunk chunk)
    {
        return new ModelSourceClassification(chunk.Identity, ModelSourceCoverageKind.Typed);
    }
}
