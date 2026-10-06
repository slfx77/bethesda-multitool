using System.Globalization;
using BethesdaMultitool.Core.Formats.Battlespire;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Composition;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     The memory estimate of one Battlespire level scene (cut-2 SCENE-3D plan, slice S1, "Memory"): a pre-pass reads only
///     the level's mesh list, placements and flats (<see cref="Bs6ScenePrePass" />) and bounds what the read can load, so
///     Shared's gate admits the item against the level's real size instead of the ~60 KB the level file is; the per-mesh
///     and per-sprite bounds are enforced by the read, and pixel preparation has a separate enforced allowance. These are conservative admission estimates,
///     not a managed-runtime heap measurement; oversized records are refused before decoding.
/// </summary>
/// <remarks>
///     <para>
///         The estimate (Shared <see cref="ModelMemoryEstimate" /> then requires max(4 GiB, 8 x source + companions +
///         2 GiB) available): source = the level's bytes + distinct meshes x <see cref="MeshRecordBound" />, because the
///         mesh records are read and decoded like the level; companions = distinct meshes x
///         <see cref="MeshCompanionAllowance" /> (each mesh read loads its BSI textures on its own) + distinct sprites x
///         <see cref="SpriteAllowance" /> + (placements + flats) x <see cref="PlacementRowBytes" /> + the
///         <see cref="BethesdaModelWorkflow.WriterWorkspaceBytes" /> writer workspace.
///     </para>
///     <para>
///         Bounds, measured on the retail install (receipt <c>measure_bs6_scene.json</c>, 2026-10-04): the largest of the
///         4,760 Battlespire mesh records is 226,824 bytes decompressed (80,570 among the placed ones); the most BSI bytes
///         one placed mesh loads is 694,602 (3D.BSA LND_C7.3D, 27 images); the largest flat sprite is 67,762 bytes; a level
///         uses at most 319 distinct mesh names and places at most 1,210 meshes and flats. The current estimate additionally reserves a bounded texture workspace per distinct model or sprite;
///         a large level can consequently require more than the 4 GiB minimum.
///     </para>
/// </remarks>
internal static class Bs6SceneMemory
{
    /// <summary>The most bytes one mesh record may hold in a scene read (retail maximum 226,824).</summary>
    public const long MeshRecordBound = 256L * 1024;

    /// <summary>The companion allowance of one mesh read in a scene (retail maximum 694,602 BSI bytes).</summary>
    public const long MeshCompanionAllowance = 1024L * 1024;

    /// <summary>The most bytes one flat sprite's BSI entry may hold (retail maximum 67,762).</summary>
    public const long SpriteAllowance = 256L * 1024;

    /// <summary>Per distinct mesh or sprite pixel preparation budget, including every decoded BSI frame.</summary>
    public const long TextureWorkingAllowance = 16L * 1024 * 1024;

    /// <summary>The composed rows, nodes and native payload charged per placement and flat (Assumed).</summary>
    public const long PlacementRowBytes = 4L * 1024;

    /// <summary>The source bound of an item whose length is unknown: the reader's level bound.</summary>
    public const long UnknownLevelBytes = Bs6SceneFormat.MaximumSourceBytes;

    /// <summary>Counts what a parsed level will load (see <see cref="Bs6ScenePrePass" />).</summary>
    /// <param name="level">The parsed level.</param>
    /// <param name="cancellationToken">Cancels counting placements and flats.</param>
    /// <returns>The pre-pass counts.</returns>
    public static Bs6ScenePrePass Measure(Bs6File level, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(level);
        cancellationToken.ThrowIfCancellationRequested();
        var meshes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var placements = 0;
        foreach (var placement in level.Objects)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (placement.MeshIndex >= 0 && placement.MeshIndex < level.MeshNames.Count)
            {
                placements++;
                meshes.Add(level.MeshNames[placement.MeshIndex]);
            }
        }

        var sprites = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var flats = 0;
        foreach (var flat in level.Flats)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!string.IsNullOrEmpty(flat.FileName))
            {
                flats++;
                sprites.Add(flat.FileName);
            }
        }

        if ((long)placements + flats > ModelSceneComposer.MaximumPlacements)
        {
            throw new NotSupportedException("The level exceeds the scene placement budget before companion loading.");
        }

        return new Bs6ScenePrePass(meshes.Count, sprites.Count, placements, flats);
    }

    /// <summary>The estimate of a level of <paramref name="levelBytes" /> bytes and its pre-pass (see the type remarks).</summary>
    /// <param name="levelBytes">The level's length.</param>
    /// <param name="prePass">The pre-pass counts.</param>
    /// <returns>The estimate the gate admits against.</returns>
    public static ModelMemoryEstimate Estimate(long levelBytes, Bs6ScenePrePass prePass)
    {
        ArgumentNullException.ThrowIfNull(prePass);
        ArgumentOutOfRangeException.ThrowIfNegative(levelBytes);
        var source = checked(levelBytes + prePass.DistinctMeshes * MeshRecordBound);
        var companions = checked(prePass.DistinctMeshes * (MeshCompanionAllowance + TextureWorkingAllowance) +
                                 prePass.DistinctSprites * (SpriteAllowance + TextureWorkingAllowance) +
                                 (long)(prePass.Placements + prePass.Flats) * PlacementRowBytes +
                                 BethesdaModelWorkflow.WriterWorkspaceBytes);
        return new ModelMemoryEstimate(source, companions, string.Create(CultureInfo.InvariantCulture,
            $"Battlespire level pre-pass: {levelBytes} level bytes + {prePass.DistinctMeshes} distinct meshes x " +
            $"{MeshRecordBound} record bytes; companions {prePass.DistinctMeshes} meshes x {MeshCompanionAllowance} BSI " +
            $"bytes + {prePass.DistinctSprites} sprites x {SpriteAllowance} + {prePass.Placements + prePass.Flats} " +
            $"placements and flats x {PlacementRowBytes} + {BethesdaModelWorkflow.WriterWorkspaceBytes} writer " +
            $"workspace, plus {(prePass.DistinctMeshes + prePass.DistinctSprites) * TextureWorkingAllowance} pixel " +
            $"preparation bytes; the read enforces record, companion and pixel admission bounds"));
    }

    /// <summary>
    ///     Runs the pre-pass on an item when it is a Battlespire level: reads at most <see cref="Bs6SceneFormat.MaximumSourceBytes" />
    ///     bytes, parses the chunk tree and estimates. Anything that is not a parseable level answers false, and the caller's
    ///     generic estimate applies (the read then fails or declines on its own).
    /// </summary>
    /// <param name="item">The planned item.</param>
    /// <param name="estimate">The estimate, or null.</param>
    /// <param name="cancellationToken">Cancels before opening and between bounded reads.</param>
    /// <returns>True for a parseable level.</returns>
    public static bool TryEstimate(ModelInputItem item, out ModelMemoryEstimate? estimate,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        cancellationToken.ThrowIfCancellationRequested();
        estimate = null;
        if (item.Source.Length is > Bs6SceneFormat.MaximumSourceBytes)
        {
            return false;
        }

        byte[] bytes;
        try
        {
            using var stream = item.Source.OpenReadAsync(cancellationToken).AsTask().GetAwaiter().GetResult();
            bytes = Bs6SceneModelReader.ReadBounded(stream, Bs6SceneFormat.MaximumSourceBytes, cancellationToken);
        }
        catch (Exception error) when (error is IOException or NotSupportedException or UnauthorizedAccessException or
                                          InvalidDataException or ArgumentException)
        {
            return false;
        }

        if (bytes.Length < 4 || !bytes.AsSpan(0, 4).SequenceEqual("GNRL"u8))
        {
            return false;
        }

        Bs6File level;
        try
        {
            level = Bs6File.Parse(bytes, item.RelativePath);
        }
        catch (InvalidDataException)
        {
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();
        estimate = Estimate(bytes.Length, Measure(level, cancellationToken));
        return true;
    }
}
