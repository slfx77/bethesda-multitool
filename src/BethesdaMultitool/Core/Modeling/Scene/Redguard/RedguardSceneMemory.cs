using System.Globalization;
using Slfx77.Multitool.Core.Models.Export;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     The memory estimate of one Redguard map scene (cut-2 SCENE-3D plan, slice S2, "Memory"): a pre-pass reads only
///     the RGM (<see cref="RedguardSceneSource" />, bounded) and charges the bounds the read enforces, so Shared's gate
///     admits the item against what the scene can load instead of the RGM's few hundred kilobytes.
/// </summary>
/// <remarks>
///     <para>
///         The estimate (Shared <see cref="ModelMemoryEstimate" /> then requires max(4 GiB, 8 x source + companions +
///         2 GiB) available): source = the RGM's bytes + min(distinct mesh names x <see cref="RedguardSceneRob.MaximumMeshBytes" />,
///         <see cref="RedguardSceneRob.MaximumSelectedBytes" />), the selected ROB payloads the mesh reads decode;
///         companions = <see cref="SceneCompanionAllowance" /> (the ROB, WORLD.INI, the WLD and the loose .3DC files the
///         scene's own store loads) + <see cref="MeshReadCompanionAllowance" /> (one mesh, flat or terrain read's TEXTURE
///         files, released when that read ends) + <see cref="TextureWorkingAllowance" /> (the scene-wide pixel budget
///         <see cref="RedguardSceneTextureCodec" /> enforces) + <see cref="TerrainWorkspaceBytes" /> + (placements + 1) x
///         <see cref="PlacementRowBytes" /> + the <see cref="BethesdaModelWorkflow.WriterWorkspaceBytes" /> writer workspace.
///     </para>
///     <para>
///         Bounds, measured: the selected-payload maxima come from the independent October 5 source collection (largest
///         ROB 3,738,798 bytes, largest TEXTURE file 1,097,216, largest selected segment 105,358, most selected per map
///         3,548,284); the most companion bytes one mesh read loads is 2,502,121 (CATACOMB PIBLRMTP, the same figure the
///         cut-1c slice-7 receipt records); the scene-wide pixel charge, at the S1 rule of 16 bytes a pixel plus 128 a frame
///         and 4 KiB a record, peaks at 546,054,784 bytes on ISLAND (this stage's receipt
///         <c>texture_budget_measure.json</c>). The allowances keep at least twice that headroom; they are enforced
///         admission bounds, not a managed-heap measurement.
///     </para>
/// </remarks>
internal static class RedguardSceneMemory
{
    /// <summary>The per-companion bound of a Redguard scene's companion source (largest ROB 3,738,798 bytes).</summary>
    public const long CompanionEntryBytes = 8L * 1024 * 1024;

    /// <summary>The companion allowance of the scene's own store: ROB, WORLD.INI, WLD and loose .3DC files.</summary>
    public const long SceneCompanionAllowance = 16L * 1024 * 1024;

    /// <summary>The companion allowance of one mesh, flat or terrain read (retail maximum 2,502,121 bytes).</summary>
    public const long MeshReadCompanionAllowance = 8L * 1024 * 1024;

    /// <summary>The scene-wide pixel preparation budget the texture codec enforces (retail maximum charge 546,054,784).</summary>
    public const long TextureWorkingAllowance = 1024L * 1024 * 1024;

    /// <summary>The terrain document's geometry workspace (255 x 255 quads, four vertices each; Assumed).</summary>
    public const long TerrainWorkspaceBytes = 64L * 1024 * 1024;

    /// <summary>The composed rows, nodes and native payload charged per placement (Assumed, the S1 figure).</summary>
    public const long PlacementRowBytes = 4L * 1024;

    /// <summary>The estimate of a map of <paramref name="mapBytes" /> bytes and its pre-pass counts (see the type remarks).</summary>
    /// <param name="mapBytes">The RGM's length.</param>
    /// <param name="distinctMeshes">The distinct mesh names the statics, objects and actor stills request.</param>
    /// <param name="placements">The mesh, actor and flat placements, without the terrain.</param>
    /// <returns>The estimate the gate admits against.</returns>
    public static ModelMemoryEstimate Estimate(long mapBytes, int distinctMeshes, int placements)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(mapBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(distinctMeshes);
        ArgumentOutOfRangeException.ThrowIfNegative(placements);
        var selected = Math.Min(checked(distinctMeshes * (long)RedguardSceneRob.MaximumMeshBytes),
            RedguardSceneRob.MaximumSelectedBytes);
        var source = checked(mapBytes + selected);
        var companions = checked(SceneCompanionAllowance + MeshReadCompanionAllowance + TextureWorkingAllowance +
                                 TerrainWorkspaceBytes + (placements + 1L) * PlacementRowBytes +
                                 BethesdaModelWorkflow.WriterWorkspaceBytes);
        return new ModelMemoryEstimate(source, companions, string.Create(CultureInfo.InvariantCulture,
            $"Redguard map pre-pass: {mapBytes} map bytes + {selected} selected ROB payload bytes ({distinctMeshes} " +
            $"distinct meshes x {RedguardSceneRob.MaximumMeshBytes}, at most {RedguardSceneRob.MaximumSelectedBytes}); " +
            $"companions {SceneCompanionAllowance} scene store + {MeshReadCompanionAllowance} per read + " +
            $"{TextureWorkingAllowance} pixel budget + {TerrainWorkspaceBytes} terrain workspace + {placements + 1} " +
            $"placements x {PlacementRowBytes} + {BethesdaModelWorkflow.WriterWorkspaceBytes} writer workspace; the read " +
            $"enforces the ROB, companion and pixel bounds"));
    }

    /// <summary>
    ///     Runs the pre-pass on an item when it is a Redguard map: an item that does not open with <c>RAHD</c> is answered
    ///     from a four-byte prefix, else at most <see cref="RedguardSceneFormat.MaximumSourceBytes" /> bytes are read, the
    ///     bounded source is prepared and estimated. Anything that is not a readable map answers false, and the caller's
    ///     generic estimate applies (the read then fails or declines on its own).
    /// </summary>
    /// <param name="item">The planned item.</param>
    /// <param name="estimate">The estimate, or null.</param>
    /// <param name="cancellationToken">Cancels before opening and between bounded reads.</param>
    /// <returns>True for a readable map.</returns>
    public static bool TryEstimate(ModelInputItem item, out ModelMemoryEstimate? estimate,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        cancellationToken.ThrowIfCancellationRequested();
        estimate = null;
        if (item.Source.Length is > RedguardSceneFormat.MaximumSourceBytes)
        {
            return false;
        }

        RedguardSceneSource source;
        try
        {
            if (!OpensWithRahd(item, cancellationToken))
            {
                return false;
            }

            using var stream = item.Source.OpenReadAsync(cancellationToken).AsTask().GetAwaiter().GetResult();
            source = RedguardSceneSource.Read(stream, Path.GetFileName(item.RelativePath), cancellationToken);
        }
        catch (Exception error) when (error is IOException or NotSupportedException or UnauthorizedAccessException or
                                          InvalidDataException or ArgumentException)
        {
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();
        estimate = Estimate(source.Bytes.Length, source.MeshNames.Count + source.ActorMeshNames.Count,
            source.ComposedPlacementCount);
        return true;
    }

    /// <summary>Whether the item's first four bytes are the RAHD tag every map opens with (a shorter item is not a map).</summary>
    private static bool OpensWithRahd(ModelInputItem item, CancellationToken cancellationToken)
    {
        using var stream = item.Source.OpenReadAsync(cancellationToken).AsTask().GetAwaiter().GetResult();
        Span<byte> prefix = stackalloc byte[4];
        var filled = 0;
        while (filled < prefix.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var read = stream.Read(prefix[filled..]);
            if (read == 0)
            {
                return false;
            }

            filled += read;
        }

        return prefix.SequenceEqual("RAHD"u8);
    }
}
