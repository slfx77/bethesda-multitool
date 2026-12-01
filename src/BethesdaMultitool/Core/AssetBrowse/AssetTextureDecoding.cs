using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Ddx;
using BethesdaMultitool.Core.Modeling.Nif;
using DDXConv;
using Slfx77.Multitool.Core.Documents;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>What the texture decode behind a gallery tile and the preview pane made of one texture file.</summary>
/// <param name="Texture">The decoded texture, or null when nothing decoded.</param>
/// <param name="ApproximationReason">
///     Why the drawn base level is not exact, in the DDX gate's words, or null when it is exact or nothing decoded.
/// </param>
/// <param name="Diagnostic">
///     What the tile says beside its picture or in place of one: the approximation, a failed conversion's reason or a
///     decline's reason; null otherwise.
/// </param>
/// <param name="Declined">
///     True when the bytes are a texture this build has no exact reader for (an Xbox 360 DDX format byte DDXConv does
///     not map exactly): the tile keeps its declined glyph and states <paramref name="Diagnostic" />.
/// </param>
internal sealed record AssetTextureDecode(
    DecodedTexture? Texture,
    string? ApproximationReason,
    DocumentText? Diagnostic,
    bool Declined)
{
    /// <summary>Nothing decoded and nothing to say: the gallery's ordinary failure.</summary>
    internal static AssetTextureDecode None { get; } = new(null, null, null, false);

    /// <summary>
    ///     The DDX gate's verdict on the whole conversion, every level, exactly as the model reader records it
    ///     (<see cref="NifDdxRelayoutVerdict.Gate" />), or null when no DDX was converted. The label and the decision to
    ///     store follow the base-level verdict instead (<see cref="NifDdxRelayoutVerdict.BaseLevel" />).
    /// </summary>
    internal NifDdxGateResult? Gate { get; init; }
}

/// <summary>
///     The one decode behind a texture's gallery tile and its preview: a DDS through <see cref="DdsTextureDecoder" />, and
///     an Xbox 360 DDX (3XDO or 3XDR) relaid out to DDS by DDXConv through the model reader's codec
///     (<see cref="NifTextureCodec.RelayoutDdx" />, the same <c>DdxParser.ConvertDdxToDds</c> call the Assets export makes
///     through <c>DdxConverter</c>), then decoded the same way. The route follows the bytes, not the name: a <c>.ddx</c>
///     holding DDS bytes decodes as a DDS, and so does a nameless DDS entry the tree's content sniff named a texture.
///     <para>
///         A DDX conversion is judged by BMT's DDX gate through the one evaluation the model reader uses
///         (<see cref="NifDdxRelayoutVerdict" />), on the fabricated-level-trimmed output it decodes. A tile and the pane
///         draw level 0 only, so the label follows the gate's verdict on level 0
///         (<see cref="NifDdxRelayoutVerdict.BaseLevel" />): a conversion whose only failures are in the levels after the
///         first (a 3XDR whose declared chain DDXConv could not rebuild) draws an exact base level, unlabeled and stored;
///         any other failure draws labeled approximate with the gate's reason, and is never stored. Measured on the two
///         Fallout Xbox 360 finals' <c>Fallout - Textures.bsa</c> (2026-10-21): New Vegas 21,750 3XDO and 866 3XDR,
///         Fallout 3 12,089 and 1,801, all version 4; every New Vegas 3XDR takes DDXConv's engine chain and passes the
///         whole gate (<c>NifDdxThreeXdrChainRetailTests</c>).
///     </para>
///     <para>
///         Declined with a stated reason, never drawn: a DDX whose format byte DDXConv does not map exactly, which it
///         would convert as DXT1 (<c>TextureUtilities.GetDxgiFormat</c>: 0x86 "DXT1 variant", any unknown byte the DXT1
///         default). Those bytes are not block formats: read as the Xenos fetch constant stores them (format in bits 0
///         to 5, endian in bits 6 and 7, the rule that makes 0x52 k_DXT1), 0x86 is k_8_8_8_8 and 0x43 k_1_5_5_5, and
///         the PC builds ship the 0x86 strips as A8R8G8B8 at the same size (10 strips in New Vegas, 6 in Fallout 3).
///     </para>
///     <para>
///         Oblivion's Xbox 360 textures (magic XDDO or XDDC, 12,341 entries named <c>.ddx</c>) are rebuilt into a PC
///         DDS (<see cref="OblivionXboxTextureContainer" />) and decoded as a DDS: the rebuild is a relayout (untile
///         and byte order, no pixel changed), so the picture is exact and unlabeled. A tile and the pane draw the
///         container's first stored texture: an XDDO's one texture, an XDDC set's first diffuse name (its base, or for
///         the 14 sets with no base their first variant); the set's other names, normal and glow maps are read where a
///         model or a world asks for their PC names. A refusal states its reason.
///     </para>
///     <para>
///         A PlayStation 3 3PZO container (New Vegas's <c>.ddx</c> on that console) is rebuilt into its PC DDS
///         (<see cref="Ps3TextureContainer" />) and decoded as a DDS: the rebuild is the PC file byte for byte on
///         19,588 of the 19,590 textures with a PC twin, so its picture is exact and unlabeled; a refusal states its
///         reason.
///     </para>
/// </summary>
internal static class AssetTextureDecoding
{
    /// <summary>The localization key of an approximate DDX picture's label; its argument is the gate's reason.</summary>
    internal const string DdxApproximateKey = "AssetGallery_DdxApproximate";

    /// <summary>The localization key of a DDX conversion failure; its argument is DDXConv's message.</summary>
    internal const string DdxFailedKey = "AssetGallery_DdxConversionFailed";

    /// <summary>The localization key of a DDX DDXConv converted whose DDS the decoder does not read; no argument.</summary>
    internal const string DdxUndecodedKey = "AssetGallery_DdxOutputUndecoded";

    /// <summary>
    ///     The localization key of a DDX whose format byte DDXConv does not map exactly; its argument is the byte in hex.
    /// </summary>
    internal const string DdxFormatUnmappedKey = "AssetGallery_DdxFormatUnmapped";

    /// <summary>
    ///     The localization key of an Oblivion Xbox 360 texture (XDDO or XDDC) the rebuild refused; its argument is the
    ///     reason.
    /// </summary>
    internal const string OblivionXboxRefusedKey = "AssetGallery_OblivionXboxTextureRefused";

    /// <summary>
    ///     The localization key of a rebuilt Oblivion Xbox 360 texture whose DDS the decoder does not read; no
    ///     argument.
    /// </summary>
    internal const string OblivionXboxUndecodedKey = "AssetGallery_OblivionXboxTextureUndecoded";

    /// <summary>
    ///     The localization key of a PlayStation 3 container the rebuild refused; its argument is the reason.
    /// </summary>
    internal const string Ps3RefusedKey = "AssetGallery_Ps3TextureRefused";

    /// <summary>
    ///     The localization key of a rebuilt PlayStation 3 texture whose DDS the decoder does not read; no argument.
    /// </summary>
    internal const string Ps3UndecodedKey = "AssetGallery_Ps3TextureUndecoded";

    /// <summary>Whether the bytes open with the DDS magic.</summary>
    internal static bool IsDds(ReadOnlySpan<byte> bytes) => bytes.StartsWith("DDS "u8);

    /// <summary>Whether the bytes open with an Xbox 360 DDX magic DDXConv reads (3XDO or 3XDR).</summary>
    internal static bool IsDdx(ReadOnlySpan<byte> bytes) => bytes.StartsWith("3XDO"u8) || bytes.StartsWith("3XDR"u8);

    /// <summary>Whether the bytes open with the PlayStation 3 texture container's mark (3PZO).</summary>
    internal static bool IsPs3Container(ReadOnlySpan<byte> bytes) => Ps3TextureContainer.IsContainer(bytes);

    /// <summary>Whether the bytes open with an Oblivion Xbox 360 texture container's mark (XDDO or XDDC).</summary>
    internal static bool IsOblivionXboxContainer(ReadOnlySpan<byte> bytes) =>
        OblivionXboxTextureContainer.IsContainer(bytes);

    /// <summary>
    ///     Whether the bytes are a texture container this decode owns: a DDS, a DDX, a PlayStation 3 3PZO, or one of
    ///     Oblivion's Xbox 360 containers. Anything else (a PNG, a TGA, a classic image) belongs to the sprite
    ///     pipeline.
    /// </summary>
    internal static bool IsTextureContainer(ReadOnlySpan<byte> bytes) =>
        IsDds(bytes) || IsDdx(bytes) || IsPs3Container(bytes) || IsOblivionXboxContainer(bytes);

    /// <summary>
    ///     Decodes one texture file. Never throws for a file it cannot decode: an unreadable conversion is a failure
    ///     with DDXConv's reason, a refused PlayStation 3 or Oblivion Xbox 360 container a failure with the rebuild's
    ///     reason, an unmapped DDX format a decline, and anything else that is not a DDS nothing.
    /// </summary>
    /// <param name="bytes">The whole file.</param>
    /// <param name="cancellationToken">Observed between the conversion and its judgement.</param>
    /// <param name="largeSurface">Optional gallery reader for large first surfaces.</param>
    /// <returns>The texture with its label, or what the tile says instead.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken" /> was signaled.</exception>
    internal static AssetTextureDecode Decode(byte[] bytes, CancellationToken cancellationToken = default,
        DdsTextureDecoder.LargeSurfaceReader? largeSurface = null)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (IsPs3Container(bytes))
        {
            return DecodePs3(bytes);
        }

        if (IsDdx(bytes))
        {
            return DecodeDdx(bytes, cancellationToken, largeSurface);
        }

        if (IsOblivionXboxContainer(bytes))
        {
            return DecodeOblivionXbox(bytes, largeSurface);
        }

        return new AssetTextureDecode(DdsTextureDecoder.Decode(bytes, largeSurface), null, null, false);
    }

    /// <summary>
    ///     Rebuilds an Oblivion Xbox 360 container's first stored texture into a PC DDS and decodes it as a DDS,
    ///     unlabeled (the rebuild is a relayout); a refusal is a failure stating the refusal's sentence, and a rebuilt
    ///     DDS the decoder does not read says so.
    /// </summary>
    private static AssetTextureDecode DecodeOblivionXbox(byte[] container,
        DdsTextureDecoder.LargeSurfaceReader? largeSurface)
    {
        if (!OblivionXboxTextureContainer.TryRebuild(container, OblivionXboxTextureMember.First, out var dds,
                out var refusal))
        {
            return new AssetTextureDecode(null, null, DocumentText.Resource(OblivionXboxRefusedKey, refusal), false);
        }

        var texture = DdsTextureDecoder.Decode(dds, largeSurface);
        return texture is null
            ? new AssetTextureDecode(null, null, DocumentText.Resource(OblivionXboxUndecodedKey), false)
            : new AssetTextureDecode(texture, null, null, false);
    }

    /// <summary>
    ///     Rebuilds a PlayStation 3 3PZO container into its PC DDS and decodes it as a DDS, unlabeled (the rebuild is
    ///     lossless); a refusal is a failure stating the refusal's sentence, and a rebuilt DDS the decoder does not
    ///     read says so.
    /// </summary>
    private static AssetTextureDecode DecodePs3(byte[] container)
    {
        if (!Ps3TextureContainer.TryRebuild(container, out var dds, out var refusal))
        {
            return new AssetTextureDecode(null, null, DocumentText.Resource(Ps3RefusedKey, refusal), false);
        }

        var texture = DdsTextureDecoder.Decode(dds);
        return texture is null
            ? new AssetTextureDecode(null, null, DocumentText.Resource(Ps3UndecodedKey), false)
            : new AssetTextureDecode(texture, null, null, false);
    }

    /// <summary>
    ///     Relays a DDX out to DDS, judges it with the DDX gate, decodes it, and labels the picture when its base level
    ///     is not exact; declines a format byte DDXConv does not map before converting anything.
    /// </summary>
    private static AssetTextureDecode DecodeDdx(byte[] ddx, CancellationToken cancellationToken,
        DdsTextureDecoder.LargeSurfaceReader? largeSurface)
    {
        if (!NifDdxHeader.TryRead(ddx, out var header, out var headerFailure))
        {
            return new AssetTextureDecode(null, null, DocumentText.Resource(DdxFailedKey, headerFailure), false);
        }

        if (!NifDdxGate.AdmittedFormats.Contains(header.FormatByte))
        {
            return new AssetTextureDecode(null, null,
                DocumentText.Resource(DdxFormatUnmappedKey, NifDdxHeader.Hex(header.FormatByte)), true);
        }

        var diagnostics = new DecodeDiagnostics();
        byte[] relayout;
        try
        {
            relayout = NifTextureCodec.Instance.RelayoutDdx(ddx, diagnostics);
        }
        catch (Exception failure) when (failure is not OperationCanceledException and not OutOfMemoryException)
        {
            // As the model reader treats a relayout that throws (NifModelTextureSource.BuildDdx): DDXConv's reason.
            return new AssetTextureDecode(null, null,
                DocumentText.Resource(DdxFailedKey, failure.GetType().Name + ": " + failure.Message), false);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var trim = NifDdsMipTrim.Trim(relayout, header.DeclaredMipCount);
        var verdict = NifDdxRelayoutVerdict.Evaluate(header, NifDdxCounters.From(diagnostics), trim,
            NifTextureCodec.Instance, cancellationToken);
        var texture = DdsTextureDecoder.Decode(trim.Bytes, largeSurface);
        if (texture is null)
        {
            return new AssetTextureDecode(null, null, DocumentText.Resource(DdxUndecodedKey), false)
            {
                Gate = verdict.Gate
            };
        }

        return verdict.BaseLevel().Reason is { } reason
            ? new AssetTextureDecode(texture, reason, DocumentText.Resource(DdxApproximateKey, reason), false)
            {
                Gate = verdict.Gate
            }
            : new AssetTextureDecode(texture, null, null, false) { Gate = verdict.Gate };
    }
}
