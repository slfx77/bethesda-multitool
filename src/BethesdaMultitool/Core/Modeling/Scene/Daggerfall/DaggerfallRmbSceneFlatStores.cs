using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The RMB scene's two flat builders (<see cref="DaggerfallSceneFlats" />): one for the block's own flats and the ground
///     grid's scenery flats in the RMB block style (<see cref="DaggerfallSceneFlatStyle.RmbBlock" />: lit, TEXTURE.210
///     included; FALL.EXE draws scenery with the same mode-4 rule) and, only when a sub-block
///     flat is drawn, one for the sub-blocks' flats in the RMB sub-block style (<see cref="DaggerfallSceneFlatStyle.RmbSubBlock" />:
///     TEXTURE.210 full bright), because FALL.EXE draws the two kinds by different rules (RE-31, kind 0x38 against kind 0x2B).
///     Each reads its TEXTURE files and palette within the allowance the pre-pass computed for it.
/// </summary>
internal sealed class DaggerfallRmbSceneFlatStores
{
    private readonly DaggerfallSceneFlats _block;
    private readonly DaggerfallSceneFlats? _subBlock;

    /// <summary>Creates the builders for one scene read.</summary>
    /// <param name="owner">The scene occurrence whose companions are resolved.</param>
    /// <param name="context">The scene's read context.</param>
    /// <param name="codec">The pixel codec.</param>
    /// <param name="prePass">The pre-pass, whose TEXTURE file counts size the allowances.</param>
    /// <param name="cancellationToken">Cancels resolution and reads.</param>
    public DaggerfallRmbSceneFlatStores(ModelSourceItem owner, ModelReadContext context, IXnGineTextureCodec codec,
        DaggerfallRmbScenePrePass prePass, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prePass);
        _block = new DaggerfallSceneFlats(owner, context, codec, Allowance(prePass.BlockFlatArchives),
            DaggerfallSceneFlatStyle.RmbBlock, cancellationToken);
        _subBlock = prePass.SubBlockFlatArchives > 0
            ? new DaggerfallSceneFlats(owner, context, codec, Allowance(prePass.SubBlockFlatArchives),
                DaggerfallSceneFlatStyle.RmbSubBlock, cancellationToken)
            : null;
    }

    /// <summary>Every sprite resolved so far: the block style's in first-use order, then the sub-block style's.</summary>
    public IReadOnlyList<DaggerfallSceneFlat> Resolved =>
        _subBlock is null ? _block.Resolved : [.. _block.Resolved, .. _subBlock.Resolved];

    /// <summary>Resolves one drawn flat's sprite once, through the builder of its kind.</summary>
    /// <param name="kind">The flat's kind (a sub-block flat or one of the block's own).</param>
    /// <param name="archive">The TEXTURE file the engine draws.</param>
    /// <param name="record">The record the engine draws.</param>
    /// <returns>The sprite, resolved or with its reason.</returns>
    /// <exception cref="InvalidOperationException">A sub-block flat while the pre-pass counted none.</exception>
    public DaggerfallSceneFlat Resolve(DaggerfallRmbSceneObjectKind kind, int archive, int record)
    {
        if (kind != DaggerfallRmbSceneObjectKind.SubBlockFlat)
        {
            return _block.Resolve(archive, record);
        }

        return _subBlock?.Resolve(archive, record) ??
               throw new InvalidOperationException("A drawn sub-block flat the pre-pass did not count.");
    }

    /// <summary>Resolves one scenery flat's sprite once, through the block style's builder.</summary>
    /// <param name="archive">The climate's nature set.</param>
    /// <param name="record">The nature record.</param>
    /// <returns>The sprite, resolved or with its reason.</returns>
    public DaggerfallSceneFlat ResolveScenery(int archive, int record)
    {
        return _block.Resolve(archive, record);
    }

    private static long Allowance(int archives)
    {
        return archives * DaggerfallSceneMemory.TextureFileBound + DaggerfallSceneMemory.PaletteAllowance;
    }
}
