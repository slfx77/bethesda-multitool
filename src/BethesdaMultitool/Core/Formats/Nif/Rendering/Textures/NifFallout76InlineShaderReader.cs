using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Core.Modeling.Nif;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;

/// <summary>Bridges BS155 inline shader data into the renderer without treating CRC flags as older bit fields.</summary>
/// <remarks>
/// The shipped Duchess FaceGen uses this branch for every head shape. Named BGSM/BGEM shaders store no inline data
/// and keep the existing material-file route. The typed view retains fields the static renderer does not implement.
/// </remarks>
internal static class NifFallout76InlineShaderReader
{
    /// <summary>Reads an original BS155 inline property, or returns null for another profile or a named material.</summary>
    /// <param name="data">Borrowed original file bytes.</param>
    /// <param name="info">Matching parsed source header and block table.</param>
    /// <param name="propertyIndex">The shape's shader property reference.</param>
    /// <returns>Source-owned slots and typed shader fields; no replacement colors or inferred texture names.</returns>
    /// <exception cref="InvalidDataException">The source shader or texture-set link is malformed.</exception>
    /// <remarks>Decodes only the property and its optional texture set; it never copies mesh or image payloads.</remarks>
    internal static NifShaderTextureMetadata? Read(byte[] data, NifInfo info, int propertyIndex)
    {
        if (info.BsVersion != 155 || info.BinaryVersion != 0x14020007 || info.UserVersion != 12 || info.IsBigEndian ||
            info.Blocks[propertyIndex].TypeName is not (NifFallout76ShaderView.LightingType or
                NifFallout76ShaderView.EffectType))
        {
            return null;
        }

        // The common named-material route needs no schema decoder or additional per-shape source allocation.
        if (NifBlockParsers.ReadBlockName(data, info.Blocks[propertyIndex], info) is { Length: > 0 })
        {
            return null;
        }

        var decoder = new NifBlockDecoder(NifSchema.LoadEmbedded(), info, data);
        var view = NifFallout76ShaderView.Read(Decode(decoder, propertyIndex));
        if (!view.HasData)
        {
            return null;
        }

        var slots = view.IsLighting ? LightingSlots(decoder, info, view) : EffectSlots(view);
        return new NifShaderTextureMetadata
        {
            PropertyType = view.Block.Type,
            ShaderType = view.IsLighting ? view.ShaderType : null,
            Fallout76InlineShader = view,
            TextureSlots = slots,
            UvOffset = view.UvOffset,
            UvScale = view.UvScale,
            EffectBaseColor = view.IsLighting ? null :
                (view.BaseColor.X, view.BaseColor.Y, view.BaseColor.Z, view.BaseColor.W),
            EffectBaseColorScale = view.IsLighting ? null : view.BaseColorScale
        };
    }

    private static IReadOnlyList<string?> LightingSlots(NifBlockDecoder decoder, NifInfo info,
        NifFallout76ShaderView view)
    {
        if (view.TextureSet == -1)
        {
            return [];
        }

        if ((uint)view.TextureSet >= (uint)info.Blocks.Count ||
            info.Blocks[view.TextureSet].TypeName != "BSShaderTextureSet")
        {
            throw new InvalidDataException($"Fallout 76 shader {view.Block.Index} has an invalid texture-set link.");
        }

        var set = NifTextureSetView.Read(Decode(decoder, view.TextureSet));
        return Array.AsReadOnly(set.Textures.Select(static path => Present(path.Text)).ToArray());
    }

    private static IReadOnlyList<string?> EffectSlots(NifFallout76ShaderView view)
    {
        // Preserve the established renderer slot meanings; the typed view also retains every named effect field.
        return Array.AsReadOnly<string?>([
            Present(view.SourceTexture?.Text), Present(view.EffectString("Normal Texture")?.Text), null,
            Present(view.EffectString("Greyscale Texture")?.Text),
            Present(view.EffectString("Env Map Texture")?.Text),
            Present(view.EffectString("Env Mask Texture")?.Text)
        ]);
    }

    private static string? Present(string? path) => string.IsNullOrWhiteSpace(path) ? null : path;

    private static NifDecodedBlock Decode(NifBlockDecoder decoder, int block)
    {
        try
        {
            return decoder.Decode(block, NifDecodeMode.Strict);
        }
        catch (NifDecodeException exception)
        {
            throw new InvalidDataException(exception.Message, exception);
        }
    }
}
