using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Media.Images;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>Adapts one explicitly typed original DXGI10 surface to Shared's finite HALF storage encoder.</summary>
/// <remarks>No source descriptor, binding, pixel word or color interpretation is rewritten.</remarks>
internal static class NifHalfTextureFallback
{
    /// <summary>The source-bound finite storage operation, without native renderer qualification.</summary>
    public const string Note = "Finite RGBA binary16 DDS to scanline HALF EXR; exact sample bits, no transfer or alpha operation";

    /// <summary>Returns an independently owned standard payload, or leaves the exact original as the only representation.</summary>
    /// <param name="bytes">Stable companion bytes already accounted by the cache, with an original payload copy retained.</param>
    /// <param name="descriptor">The original descriptor, which must agree with independently validated source declarations.</param>
    /// <param name="cache">Sequential per-read accounting for originals and retained produced payloads.</param>
    /// <param name="codec">The existing counted image-work seam.</param>
    /// <param name="token">Cancellation propagates without a standard payload.</param>
    /// <param name="reason">Concrete refusal, or empty after complete success.</param>
    /// <returns>A source-preserving standard representation; null is an explicit unsupported/budget/malformed result.</returns>
    public static SceneStandardImagePayload? TryCreate(byte[] bytes, SceneTextureDescriptor descriptor,
        NifModelReadCache cache, INifTextureCodec codec, CancellationToken token, out string reason)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(cache);
        ArgumentNullException.ThrowIfNull(codec);
        token.ThrowIfCancellationRequested();
        reason = string.Empty;
        try
        {
            Require(descriptor.PixelFormatNamespace == "DXGI" && descriptor.PixelFormatCode == "10",
                "Only explicit DXGI10 is admitted; numeric legacy FourCC lacks caller-proven D3D9 provenance here.");
            var surface = DdsRgbaHalfSurface.Read(bytes, DdsRgbaHalfStorage.DxgiR16G16B16A16Float,
                cache.MaximumCompanionBytes, token);
            Require(descriptor.Width == surface.Width && descriptor.Height == surface.Height &&
                descriptor.Depth is null or 1 && descriptor.ArrayLayers == 1 && descriptor.IsCube == false &&
                descriptor.Channels == SceneTextureChannels.Rgba && descriptor.BitsPerPixel == 64 &&
                descriptor.Compression == "none" && descriptor.Layout == "linear",
                "Original descriptor disagrees with the explicit single tight RGBA HALF source.");
            Require(descriptor.MipLevels.Count == 1 && descriptor.MipLevels[0].Level == 0 &&
                descriptor.MipLevels[0].Width == surface.Width && descriptor.MipLevels[0].Height == surface.Height &&
                descriptor.MipLevels[0].Depth is null or 1 &&
                descriptor.MipLevels[0].Presence is SceneTextureMipPresence.Unknown or SceneTextureMipPresence.Authored,
                "Original mip metadata is missing, contradictory or cannot be represented by one complete surface.");
            Require(descriptor.ColorSpace is SceneColorSpace.Unknown or SceneColorSpace.Linear,
                "The fixed HALF profile has not qualified another color-space interpretation.");
            var alpha = surface.Dx10AlphaModeCode switch
            {
                0 => descriptor.AlphaMeaning,
                1 => SceneAlphaMeaning.Straight,
                2 => SceneAlphaMeaning.Premultiplied,
                3 => SceneAlphaMeaning.Opaque,
                _ => throw new NotSupportedException("Custom/absent alpha cannot be assigned an invented HALF interpretation.")
            };
            Require(alpha is not SceneAlphaMeaning.Auxiliary &&
                (descriptor.AlphaMeaning == SceneAlphaMeaning.Unknown || descriptor.AlphaMeaning == alpha),
                "Original alpha metadata contradicts the DX10 declaration or needs a separate numeric meaning.");
            var encodedLength = OpenExrHalfEncoder.GetEncodedLength(surface.Width, surface.Height);
            var remaining = cache.MaximumCompanionBytes - cache.AccountedBytes;
            // The cache includes one original. During this call the read array and original-owned copy both exist;
            // the encoder array and immutable SceneImagePayload copy also coexist. Admit that additional peak first.
            Require(encodedLength <= SceneImagePayload.DefaultMaximumBytes && encodedLength <= Array.MaxLength &&
                bytes.LongLength <= remaining && encodedLength <= (remaining - bytes.LongLength) / 2,
                "Companion allowance cannot hold the original read-buffer duplicate and both HALF output copies.");
            token.ThrowIfCancellationRequested();
            var encoded = codec.EncodeHalfExr(surface.Width, surface.Height, surface.Pixels, encodedLength, token);
            token.ThrowIfCancellationRequested();
            Require(encoded.LongLength == encodedLength, "The encoder returned an unexpected complete payload extent.");
            var payload = new SceneImagePayload("exr", encoded, (int)encodedLength);
            token.ThrowIfCancellationRequested();
            var selected = new SceneTextureDescriptor(surface.Width, surface.Height, isCube: false,
                mipLevels: [new SceneTextureMip(0, SceneTextureMipPresence.Authored, surface.Width, surface.Height)],
                pixelFormatNamespace: "OpenEXR", pixelFormatCode: "HALF", bitsPerPixel: 64,
                channels: SceneTextureChannels.Rgba, colorSpace: descriptor.ColorSpace,
                colorSpaceProvenance: descriptor.ColorSpaceProvenance, colorSpaceEvidence: descriptor.ColorSpaceEvidence,
                alphaMeaning: alpha, layout: "linear");
            var result = new SceneStandardImagePayload(payload, selected, Note,
                "Original DXGI10 header, complete one-surface extent and descriptor agree; Shared finite prescan and raw-word " +
                "copy preserve signed zero/subnormals/HDR/hidden RGB; no quantization or clipping. Source color interpretation " +
                "is retained, including Unknown. Fixed zero-origin square-texel EXR storage; native writer/sampling fidelity remains separate.");
            Require(cache.TryAccount(encodedLength), "Sequential companion accounting changed before payload publication.");
            return result;
        }
        catch (Exception failure) when (failure is InvalidDataException or NotSupportedException or OverflowException)
        {
            reason = failure.Message;
            return null;
        }
    }

    /// <summary>Refuses a source interpretation or footprint the bounded adapter has not established.</summary>
    private static void Require(bool accepted, string reason)
    {
        if (!accepted) throw new NotSupportedException(reason);
    }
}
