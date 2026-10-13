using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The memory estimate of one Brotherhood of Steel level scene (BoS level plan, slices S4 and S5, "memory pre-pass"): a
///     pre-pass reads only the level <c>.DDF</c> (within <see cref="BosLevelSceneFormat.MaximumSourceBytes" />), requires
///     exactly one level record, and asks the operation's companion resolver for the clumps the read loads, by name,
///     without reading them, so Shared's gate admits the item against the clumps' real sizes instead of the ~250 KB the
///     level file is. These are conservative admission estimates, not a managed-runtime heap measurement; the read
///     enforces every bound charged here.
/// </summary>
/// <remarks>
///     <para>
///         The estimate (Shared <see cref="ModelMemoryEstimate" /> then requires max(4 GiB, 8 x source + companions + 2 GiB)
///         available): source = the <c>.DDF</c> + the level clump + the <c>_T</c> clump (the files the read parses and
///         decodes: the world, the placement list and the water texture are level-clump sections, the pack a <c>_T</c>
///         section), each at most <see cref="BosLevelSceneFormat.MaximumClumpBytes" />; companions = the other clumps asked
///         for (<c>_S</c>, GLOBAL, INVENTRY, GLOBAL_S, and the Xbox order's GLOBAL_X and INV_SWAP, charged on either console
///         because the pre-pass does not read the world: the PS2 disc ships an INV_SWAP.CLP the read never opens, so a PS2
///         level is overcharged by its size) + the geometry (at most <see cref="BosLevelSceneFormat.MaximumVertices" />
///         vertices, and never more than one per four bytes of the level clump: a world section lies inside its clump; on
///         the PS2 a packet qword is 16 bytes and carries at most four output slots (1.12 measured); on the Xbox an element
///         copies its record's 16-byte vertices and no retail level holds more than a quarter of its clump's bytes (0 of
///         53, scripts/census_xbox_scene.py), each charged <see cref="BytesPerVertex" />) + the texel budget
///         (<see cref="BosLevelSceneFormat.MaximumTexels" /> x
///         <see cref="BytesPerTexel" />) + the <see cref="BethesdaModelWorkflow.WriterWorkspaceBytes" /> writer workspace.
///         A clump the resolver does not find is charged nothing (the read notes it, or refuses a missing level clump); an
///         ambiguous name is charged its largest candidate; a candidate of unknown length is charged the bound.
///     </para>
///     <para>
///         Without a resolver every clump is charged at <see cref="BosLevelSceneFormat.MaximumClumpBytes" /> and the
///         geometry at <see cref="BosLevelSceneFormat.MaximumVertices" />. Measured (scripts/census_memory.py and a file
///         census of the PS2 build): the largest retail level clump is 5,568,512 bytes (LAB_1B), <c>_T</c> clump 37,177,344
///         (CRB_1A), <c>_S</c> clump 956,416 (CRTR_2); GLOBAL.CLP 2,988,032, INVENTRY.CLP 552,960, GLOBAL_S.CLP 829,440; the
///         most vertices one level holds 762,806 (LAB_2B) and the most texels 51,196,863 (LAB_1). Xbox (S5,
///         scripts/census_xbox_scene.py): level clump at most 5,824,512 bytes (LAB_3a), <c>_T</c> 38,250,496 (CRB_1a),
///         <c>_S</c> 3,907,584 (CRTR_2); global.clp 2,342,912, inventry.clp 743,424, global_s.clp 2,885,632, global_x.clp
///         1,556,480, inv_swap.clp 499,712; the most vertices 529,333 (CRB_6) and texels 51,181,911 (LAB_1).
///     </para>
///     <para>
///         The one-vertex-per-four-clump-bytes bound also covers the placed objects and actors (slices S9 and S9b) and the
///         collision layer's patch meshes (slice S7, <see cref="BosLevelSceneGround" />): world, objects, actors and ground
///         together keep at most 0.715 vertex per four level-clump bytes (PS2 BRDG_2; Xbox BRDG_2 0.605; slice S7
///         scripts/census_terrace.py), so no level is charged less geometry than it builds.
///     </para>
/// </remarks>
internal static class BosLevelSceneMemory
{
    /// <summary>The bytes charged per vertex: a vertex and its share of the indices in the world document, the composed document and a writer's copy (Assumed).</summary>
    public const long BytesPerVertex = 384;

    /// <summary>The bytes charged per texel of the budget: one decoded index, its share of the PNG and four bytes a writer may prepare (Assumed).</summary>
    public const long BytesPerTexel = 6;

    /// <summary>The level clump bytes per vertex the geometry can build at most (see the type remarks).</summary>
    public const long ClumpBytesPerVertex = 4;

    /// <summary>The level clump suffix.</summary>
    private const string LevelClumpSuffix = ".CLP";

    /// <summary>The texture clump suffix.</summary>
    private const string TextureClumpSuffix = "_T.CLP";

    /// <summary>The other sibling clumps the read asks for, as suffixes of the level stem.</summary>
    private static readonly string[] OtherSiblingSuffixes = ["_S.CLP"];

    /// <summary>The global clumps the read asks for (the last two on an Xbox level only; see the type remarks).</summary>
    private static readonly string[] GlobalClumps =
        ["GLOBAL.CLP", "INVENTRY.CLP", "GLOBAL_S.CLP", "GLOBAL_X.CLP", "INV_SWAP.CLP"];

    /// <summary>The estimate of a level with the given clump sizes (see the type remarks).</summary>
    /// <param name="dataFileBytes">The level <c>.DDF</c>'s length.</param>
    /// <param name="levelClumpBytes">The level clump's length (0 when absent).</param>
    /// <param name="textureClumpBytes">The <c>_T</c> clump's length (0 when absent).</param>
    /// <param name="otherClumpBytes">The other clumps' summed length.</param>
    /// <param name="basis">How the sizes were found, for the evidence.</param>
    /// <returns>The estimate the gate admits against.</returns>
    public static ModelMemoryEstimate Estimate(long dataFileBytes, long levelClumpBytes, long textureClumpBytes,
        long otherClumpBytes, string basis)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(dataFileBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(levelClumpBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(textureClumpBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(otherClumpBytes);
        ArgumentException.ThrowIfNullOrWhiteSpace(basis);
        var vertices = Math.Min(BosLevelSceneFormat.MaximumVertices, levelClumpBytes / ClumpBytesPerVertex);
        var source = checked(dataFileBytes + levelClumpBytes + textureClumpBytes);
        var companions = checked(otherClumpBytes + vertices * BytesPerVertex +
                                 BosLevelSceneFormat.MaximumTexels * BytesPerTexel +
                                 BethesdaModelWorkflow.WriterWorkspaceBytes);
        return new ModelMemoryEstimate(source, companions, string.Create(CultureInfo.InvariantCulture,
            $"Brotherhood of Steel level pre-pass ({basis}): {dataFileBytes} level-file bytes + {levelClumpBytes} level " +
            $"clump + {textureClumpBytes} texture clump; companions {otherClumpBytes} other clump bytes + {vertices} " +
            $"vertices x {BytesPerVertex} + {BosLevelSceneFormat.MaximumTexels} budget texels x {BytesPerTexel} + " +
            $"{BethesdaModelWorkflow.WriterWorkspaceBytes} writer workspace; the read enforces the clump, vertex and texel bounds"));
    }

    /// <summary>
    ///     Runs the pre-pass on an item when it is a level <c>.DDF</c> (see the type remarks). Anything that is not a level
    ///     file with exactly one level record answers false, and the caller's generic estimate applies (the read then
    ///     declines or refuses on its own: ALL.DDF is refused as a master table).
    /// </summary>
    /// <param name="item">The planned item.</param>
    /// <param name="estimate">The estimate, or null.</param>
    /// <param name="resolver">The operation's companion resolver, or null to charge every clump at its bound.</param>
    /// <param name="cancellationToken">Cancels before opening, between resolutions and reads.</param>
    /// <returns>True for a level file.</returns>
    public static bool TryEstimate(ModelInputItem item, out ModelMemoryEstimate? estimate,
        ModelCompanionResolver? resolver, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        cancellationToken.ThrowIfCancellationRequested();
        estimate = null;
        if (item.Source.Length is > BosLevelSceneFormat.MaximumSourceBytes)
        {
            return false;
        }

        byte[] bytes;
        try
        {
            using var stream = item.Source.OpenReadAsync(cancellationToken).AsTask().GetAwaiter().GetResult();
            bytes = Bs6SceneModelReader.ReadBounded(stream, BosLevelSceneFormat.MaximumSourceBytes, cancellationToken);
        }
        catch (Exception error) when (error is IOException or NotSupportedException or UnauthorizedAccessException or
                                          InvalidDataException or ArgumentException)
        {
            return false;
        }

        var fileName = Path.GetFileName(item.Source.Reference.Path);
        if (!BosDataFile.IsDataFile(bytes) || !BosLevelLocator.TryReadLevelRecord(bytes, fileName, out _, out _))
        {
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (resolver is null)
        {
            const long bound = BosLevelSceneFormat.MaximumClumpBytes;
            estimate = Estimate(bytes.Length, bound, bound, (OtherSiblingSuffixes.Length + GlobalClumps.Length) * bound,
                "no companion resolver: every clump at its bound");
            return true;
        }

        var stem = BosLevelLongName.Stem(fileName);
        var level = Length(item.Source, stem + LevelClumpSuffix, resolver, cancellationToken);
        var texture = Length(item.Source, stem + TextureClumpSuffix, resolver, cancellationToken);
        long others = 0;
        foreach (var suffix in OtherSiblingSuffixes)
        {
            others = checked(others + Length(item.Source, stem + suffix, resolver, cancellationToken));
        }

        foreach (var name in GlobalClumps)
        {
            others = checked(others + Length(item.Source, name, resolver, cancellationToken));
        }

        estimate = Estimate(bytes.Length, level, texture, others, "clump sizes from the companion resolver");
        return true;
    }

    /// <summary>The bytes one companion name is charged (see the type remarks).</summary>
    private static long Length(ModelSourceItem owner, string name, ModelCompanionResolver resolver,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<ModelSourceItem> found;
        try
        {
            found = resolver(owner, name, cancellationToken).AsTask().GetAwaiter().GetResult();
        }
        catch (Exception error) when (error is IOException or NotSupportedException or UnauthorizedAccessException or
                                          InvalidDataException or ArgumentException)
        {
            return 0;
        }

        long charged = 0;
        foreach (var candidate in found)
        {
            charged = Math.Max(charged, Math.Min(candidate.Length ?? BosLevelSceneFormat.MaximumClumpBytes,
                BosLevelSceneFormat.MaximumClumpBytes));
        }

        return charged;
    }
}
