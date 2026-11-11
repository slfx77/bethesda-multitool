using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Media.Images;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>Prepares source-retaining signed normal data only for an explicit conversion read.</summary>
internal static class NifSnormTextureFallback
{
    /// <summary>The producer identity; it is provenance, not executable writer instructions.</summary>
    internal const string Recipe = "dds-bc5-snorm-float32-v1";

    /// <summary>Returns FLOAT storage with a declared reference rounding bound, or retains only the original on refusal.</summary>
    /// <param name="bytes">Stable original DDS bytes already accounted by the read cache.</param>
    /// <param name="descriptor">Unchanged original numeric/surface metadata.</param>
    /// <param name="cache">Sequential original and retained output accounting.</param>
    /// <param name="codec">Counted conversion-only pixel operation.</param>
    /// <param name="token">Cancellation propagates before publishing a payload.</param>
    /// <param name="reason">Concrete refusal, or empty after successful preparation.</param>
    /// <returns>A derivation, never a lossless standard representation.</returns>
    internal static SceneImageDerivation? TryCreate(byte[] bytes, SceneTextureDescriptor descriptor,
        NifModelReadCache cache, INifTextureCodec codec, CancellationToken token, out string reason)
    {
        token.ThrowIfCancellationRequested();
        reason = string.Empty;
        try
        {
            Require((descriptor.PixelFormatNamespace == "FourCC" && descriptor.PixelFormatCode == "BC5S") ||
                    (descriptor.PixelFormatNamespace == "DXGI" && descriptor.PixelFormatCode == "84"),
                "Only explicitly declared BC5_SNORM storage is eligible.");
            using var input = new MemoryStream(bytes, false);
            var chain = DdsImageDecoder.InspectBc5SnormMipChain(input, token);
            Require(chain.FormatId == (descriptor.PixelFormatNamespace == "FourCC"
                    ? DdsImageFormatIds.Bc5S : DdsImageFormatIds.Bc5Snorm),
                "Original signed format identity contradicts its encoded DDS header.");
            Require(descriptor.Width == chain.Width && descriptor.Height == chain.Height &&
                    descriptor.Depth is null or 1 && descriptor.ArrayLayers is null or 1 && descriptor.IsCube == false &&
                    descriptor.Channels == SceneTextureChannels.Rg && descriptor.BitsPerPixel == 8 &&
                    descriptor.Compression == "BC5" && descriptor.Layout == "linear" &&
                    descriptor.ColorSpace is SceneColorSpace.Unknown or SceneColorSpace.Linear,
                "Original metadata contradicts the admitted signed RG data surface.");
            Require(descriptor.MipLevels.Count == chain.Levels.Count,
                "Original mip declarations do not match the complete encoded chain.");
            for (var index = 0; index < chain.Levels.Count; index++)
            {
                token.ThrowIfCancellationRequested();
                var source = descriptor.MipLevels[index];
                var level = chain.Levels[index];
                Require(source.Level == index && source.Width == level.Width && source.Height == level.Height &&
                        source.Depth is null or 1 && source.Presence is SceneTextureMipPresence.Authored or SceneTextureMipPresence.Unknown,
                    "An original mip declaration contradicts its validated encoded extent.");
            }
            var decodedLength = checked(16L * chain.Width * chain.Height);
            var encodedLength = OpenExrFloatEncoder.GetEncodedLength(chain.Width, chain.Height);
            var remaining = cache.MaximumCompanionBytes - cache.AccountedBytes;
            // Original owned copy is already counted. Read-buffer duplicate, decoded image, encoder output
            // and immutable payload copy coexist; admit their conservative peak before pixel work.
            var peak = checked(bytes.LongLength + decodedLength + 2 * encodedLength);
            Require(encodedLength <= SceneImagePayload.DefaultMaximumBytes && encodedLength <= Array.MaxLength &&
                    decodedLength <= Array.MaxLength && peak <= remaining,
                "Companion allowance cannot hold signed decoding and both FLOAT output copies.");
            var encoded = codec.EncodeBc5SnormFloatExr(bytes, decodedLength, encodedLength, token);
            token.ThrowIfCancellationRequested();
            Require(encoded.LongLength == encodedLength, "FLOAT encoder returned an unexpected complete extent.");
            var payload = new SceneImagePayload("exr", encoded, (int)encodedLength);
            var selected = new SceneTextureDescriptor(chain.Width, chain.Height, arrayLayers: 1, isCube: false,
                mipLevels: [new SceneTextureMip(0, SceneTextureMipPresence.Authored, chain.Width, chain.Height)],
                pixelFormatNamespace: "OpenEXR", pixelFormatCode: "FLOAT", bitsPerPixel: 128,
                channels: SceneTextureChannels.Rgba, colorSpace: SceneColorSpace.Linear,
                colorSpaceProvenance: SceneValueProvenance.Assumed,
                colorSpaceEvidence: "Signed RG normal data; no color transfer is applied.",
                alphaMeaning: SceneAlphaMeaning.Opaque, layout: "linear");
            var details = new JsonObject
            {
                ["sourceSha256"] = Convert.ToHexStringLower(SHA256.HashData(bytes)),
                ["outputSha256"] = payload.Sha256,
                ["reference"] = "dds-bc5-snorm-rational-v1",
                // Preserve the exact dyadic value as a JSON numeric token through serialization.
                ["maximumAbsoluteComponentError"] = JsonNode.Parse("2.98023223876953125e-8"),
                ["sampleDomain"] = "signed-rg",
                ["normalZ"] = "not-baked"
            };
            var result = new SceneImageDerivation(Recipe, [], details.ToJsonString(),
                "Level-zero signed RG Float32 rounding versus the canonical BC5 rational palette is at most 2^-25 per component. " +
                "FLOAT EXR preserves those words. Original mip chain remains retained; native GPU decoding, filtering and normal direction are not certified.",
                payload, selected);
            token.ThrowIfCancellationRequested();
            Require(cache.TryAccount(encodedLength), "Companion accounting changed before FLOAT publication.");
            return result;
        }
        catch (Exception failure) when (failure is InvalidDataException or NotSupportedException or OverflowException)
        {
            reason = failure.Message;
            return null;
        }
    }

    /// <summary>Refuses unsupported numeric metadata or a footprint before publication.</summary>
    private static void Require(bool accepted, string reason)
    {
        if (!accepted) throw new NotSupportedException(reason);
    }
}
