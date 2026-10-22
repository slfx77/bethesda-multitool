using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Media.Images;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The DDX gate's verdict on one DDXConv relayout, with every fact it was judged on: Shared's inspection of the
///     trimmed output, the output's own header and descriptor, and the output facts <see cref="NifDdxGate" /> reads. One
///     evaluation serves the model reader (<see cref="NifModelTextureSource" />, which records these facts on the image
///     and chooses a standard payload or a recovery derivation by them) and the Assets gallery
///     (<c>AssetTextureDecoding</c>, which labels and stores a texture tile by them), so the two cannot judge the same
///     conversion differently.
/// </summary>
/// <param name="Header">The DDX header the relayout came from.</param>
/// <param name="Counters">DDXConv's counters for the relayout.</param>
/// <param name="Info">Shared's inspection of the trimmed output, or null when it did not admit the output.</param>
/// <param name="InspectionFailure">Why the inspection did not admit the output, or null.</param>
/// <param name="OutputHeader">The trimmed output's own DDS header, or null when it is not readable.</param>
/// <param name="OutputDescriptor">
///     The trimmed output's descriptor: from the inspection, else from its header, else empty.
/// </param>
/// <param name="Output">The output facts the gate reads.</param>
/// <param name="Gate">The gate's verdict on the whole conversion, every level.</param>
internal sealed record NifDdxRelayoutVerdict(
    NifDdxHeader Header,
    NifDdxCounters Counters,
    DdsImageInfo? Info,
    string? InspectionFailure,
    NifDdsHeader? OutputHeader,
    SceneTextureDescriptor OutputDescriptor,
    NifDdxOutputFacts Output,
    NifDdxGateResult Gate)
{
    /// <summary>
    ///     Judges a relayout whose fabricated levels were already trimmed (<see cref="NifDdsMipTrim" />): inspects the
    ///     output through <paramref name="codec" />, reads its header, builds its descriptor, counts the levels the payload
    ///     does not fully hold, and evaluates the gate.
    /// </summary>
    /// <param name="header">The DDX header.</param>
    /// <param name="counters">DDXConv's counters for this one relayout.</param>
    /// <param name="trim">The trimmed relayout.</param>
    /// <param name="codec">The codec whose inspection judges the output (the production one, or a test double).</param>
    /// <param name="cancellationToken">Observed by the inspection.</param>
    /// <returns>The verdict and its facts.</returns>
    public static NifDdxRelayoutVerdict Evaluate(NifDdxHeader header, NifDdxCounters counters, NifDdsTrimResult trim,
        INifTextureCodec codec, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(counters);
        ArgumentNullException.ThrowIfNull(trim);
        ArgumentNullException.ThrowIfNull(codec);
        var output = trim.Bytes;
        DdsImageInfo? info = null;
        string? inspectionFailure = null;
        try
        {
            info = codec.InspectDds(output, cancellationToken);
        }
        catch (Exception failure) when (failure is InvalidDataException or NotSupportedException or OverflowException)
        {
            inspectionFailure = failure.Message;
        }

        NifDdsHeader.TryRead(output, out var outputHeader);
        SceneTextureDescriptor outputDescriptor;
        if (info is not null)
        {
            outputDescriptor = NifTextureDescriptors.FromDdsInfo(info, output);
        }
        else if (outputHeader is not null)
        {
            outputDescriptor = NifTextureDescriptors.FromDdsHeader(outputHeader);
        }
        else
        {
            outputDescriptor = new SceneTextureDescriptor();
        }

        var missingLevels = info is null
            ? 0
            : outputDescriptor.MipLevels.Count(m => m.Presence != SceneTextureMipPresence.Authored);
        var facts = new NifDdxOutputFacts(outputHeader?.Width ?? 0, outputHeader?.Height ?? 0, trim.Levels,
            trim.TrimmedLevels, trim.UndeclaredNonZeroLevels, info is not null, inspectionFailure, missingLevels);
        return new NifDdxRelayoutVerdict(header, counters, info, inspectionFailure, outputHeader, outputDescriptor,
            facts, NifDdxGate.Evaluate(header, counters, facts));
    }

    /// <summary>
    ///     The gate's verdict on level 0 alone, the level a gallery tile and the preview pane draw: every check, except
    ///     the two that only the levels after the first can fail. Those are the declared mip count (the output is taken to
    ///     hold the declared count) and the non-zero blocks DDXConv dropped after mip 0; of the missing levels only level
    ///     0 counts. Everything else stays, as a check that can reach level 0 (the untile permutation, truncated reads,
    ///     padding, a whole-atlas fallback, inferred mip-tail blocks, the format, the inspection and the size). A 3XDR
    ///     whose declared chain DDXConv could not rebuild therefore passes here when its mip 0 converted exactly, while
    ///     <see cref="Gate" /> still fails it.
    /// </summary>
    /// <returns>The level-0 verdict.</returns>
    public NifDdxGateResult BaseLevel()
    {
        var levelZeroMissing = Info is not null && OutputDescriptor.MipLevels.Count > 0 &&
                               OutputDescriptor.MipLevels[0].Presence != SceneTextureMipPresence.Authored
            ? 1
            : 0;
        return NifDdxGate.Evaluate(Header, Counters with { DroppedTrailingDataBlocks = 0 },
            Output with { MipCount = Header.DeclaredMipCount, MissingLevels = levelZeroMissing });
    }
}
