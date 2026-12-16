using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Core.Modeling.Nif;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>Reads the admitted SSE actor's exact shader fields without marking them as original TESV.</summary>
/// <remarks>The existing K5 field layout is proven; TESV-derived skin, QNAM and shader math remain explicit compatibility assumptions.
/// One reader borrows a model only during assembly; no persistent world cache or generic material route changes.</remarks>
internal sealed class SkyrimSeActorMaterial
{
    private readonly byte[] _data;
    private readonly NifInfo _info;
    private readonly Lazy<NifBlockDecoder> _decoder;

    /// <summary>Creates a source-scoped decoder after profile admission.</summary>
    /// <param name="data">Borrowed original bytes, never modified or retained beyond assembly.</param>
    /// <param name="info">Matching source metadata.</param>
    internal SkyrimSeActorMaterial(byte[] data, NifInfo info)
    {
        SkyrimActorSource.Require(info, "actor material", SkyrimActorSourceProfile.SkyrimSpecialEdition);
        _data = data;
        _info = info;
        _decoder = new Lazy<NifBlockDecoder>(() => new NifBlockDecoder(NifSchema.LoadEmbedded(), info, data));
    }

    /// <summary>
    ///     Copies a selected shape with its strict typed BS100 lighting values. A glowing effect surface, such as a wisp's body or
    ///     the fire of a flame atronach, has no lighting values and is given back as it is.
    /// </summary>
    /// <param name="mesh">Borrowed extracted geometry and shader metadata.</param>
    /// <returns>An owned geometry/descriptor copy with explicit SSE values; original TESV metadata remains null.</returns>
    /// <exception cref="InvalidDataException">The source shape or material identity is malformed.</exception>
    /// <exception cref="NotSupportedException">The selected actor material has no qualified lighting route.</exception>
    /// <remarks>Linear time/storage in copied geometry and decoded shader fields; source data is unchanged.</remarks>
    internal RenderableSubmesh Prepare(RenderableSubmesh mesh)
    {
        if ((uint)mesh.SourceBlockIndex >= (uint)_info.Blocks.Count)
        {
            throw new InvalidDataException("SSE actor material has no source shape identity.");
        }
        var header = NifSceneGraphBlockReader.ParseBsTriShapeHeader(_data, _info.Blocks[mesh.SourceBlockIndex],
            _info.BsVersion, _info.BinaryVersion, false);
        if (header is { } effect && (uint)effect.ShaderRef < (uint)_info.Blocks.Count &&
            _info.Blocks[effect.ShaderRef].TypeName == "BSEffectShaderProperty")
        {
            return mesh;
        }
        if (header is null || (uint)header.Value.ShaderRef >= (uint)_info.Blocks.Count ||
            _info.Blocks[header.Value.ShaderRef].TypeName != NifSkyrimLightingShaderView.Type ||
            mesh.ShaderMetadata is not { PropertyType: NifSkyrimLightingShaderView.Type } shader)
        {
            throw new NotSupportedException("SSE actor geometry requires a complete authored lighting material.");
        }
        var view = NifSkyrimLightingShaderView.Read(_decoder.Value.Decode(header.Value.ShaderRef, NifDecodeMode.Strict));
        if (shader.ShaderFlags != view.ShaderFlags1 || shader.ShaderFlags2 != view.ShaderFlags2 ||
            shader.OriginalSkyrimLighting is not null)
        {
            throw new InvalidDataException("SSE actor material metadata disagrees with its strict source shader.");
        }
        if (view.HairTintColor is { } hair &&
            (!float.IsFinite(hair.X) || !float.IsFinite(hair.Y) || !float.IsFinite(hair.Z)))
        {
            throw new NotSupportedException("SSE actor hair tint is not finite.");
        }
        var lighting = new SkyrimSeActorLightingParameters(view.Glossiness, view.SpecularColor,
            view.SpecularStrength, view.LightingEffect1, view.HairTintColor);
        return RenderableSubmeshCloner.DeepCloneWithShaderMetadata(mesh, shader.WithSkyrimSeActorLighting(lighting));
    }
}
