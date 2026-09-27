using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The bounded content probe behind <see cref="NifModelReader.Probe" /> and the scope rule
///     <see cref="NifModelReader.Read" /> shares with it (plan section 6, slice 2; cut-1b slice 10). Recognition needs the
///     NIF header line ("Gamebryo File Format, Version " or "NetImmerse File Format, Version " with a newline in the first
///     60 bytes, as NifParser requires); the file extension is never consulted.
/// </summary>
/// <remarks>
///     <para>
///         Supported: a scene graph at 20.2.0.7, user 11, BS 14, 21, 26, 32 or 34, in either byte order; and, since
///         cut-1b slice 10, a <c>.kf</c> animation stream (a root that is an NiSequence, the read requiring every root to
///         be an NiControllerSequence) at 20.2.0.7, user 11 and any of the BS versions
///         <see cref="AnimationStreamBsVersions" /> lists, the scene-graph ones plus BS 24, 25, 27, 28, 30, 31 and 33,
///         which only animation streams use. Unsupported with a stated reason: 20.0.0.4 (<c>later-cut(2)</c>, the
///         Oblivion-era meshes and the five FNV 20.0.0.4 <c>.kf</c> files), a scene graph at an animation-only BS
///         version (<c>animation-stream key</c>) and every other version (<c>other version</c>). The root is taken from
///         the footer when the whole file is in the prefix, and from block 0 (the Gamebryo convention) otherwise.
///     </para>
///     <para>
///         Confidence is Confirmed when the header lies wholly inside the prefix, Tentative when it does not (the prefix
///         ran out, or the content is complete but the header is truncated or implausible). A supported key stays
///         Supported in those cases, so the read reports the precise corruption instead of the probe hiding it; an
///         animation-only BS version whose footer the prefix does not reach is Supported and Tentative for the same
///         reason (a block-0 root is only a convention), the read deciding from the footer. The evidence description is the header identity, for example
///         <c>NIF 20.2.0.7, user 11, BS 34, little-endian</c>, with <see cref="AnimationStreamSuffix" /> appended for a
///         <c>.kf</c> stream; Shared's info formatter prints it beside the format.
///     </para>
/// </remarks>
internal static class NifModelProbe
{
    /// <summary>The binary version the reader reads, 20.2.0.7.</summary>
    public const uint SupportedVersion = 0x14020007;

    /// <summary>The user version the reader reads.</summary>
    public const uint SupportedUserVersion = 11;

    /// <summary>The suffix the evidence description carries for a <c>.kf</c> animation stream.</summary>
    public const string AnimationStreamSuffix = ", .kf animation stream";

    /// <summary>The reason category of a scene graph at a BS version only animation streams use.</summary>
    public const string AnimationStreamKeyCategory = "animation-stream key";

    private const uint LaterCutTwoVersion = 0x14000004;
    private const uint FirstVersionWithEndianByte = 0x14000003;
    private const int MaximumHeaderLine = 60;
    private const string SequenceType = "NiSequence";
    private const string ControllerSequenceType = "NiControllerSequence";

    private static readonly byte[] GamebryoSignature = "Gamebryo File Format, Version "u8.ToArray();
    private static readonly byte[] NetImmerseSignature = "NetImmerse File Format, Version "u8.ToArray();

    /// <summary>The BS versions a scene graph (<c>.nif</c>) is read at.</summary>
    public static IReadOnlyList<uint> SupportedBsVersions { get; } = [14, 21, 26, 32, 34];

    /// <summary>The 20.2.0.7 user-11 BS versions only <c>.kf</c> animation streams use; read as <c>.kf</c> streams only.</summary>
    public static IReadOnlyList<uint> AnimationStreamOnlyBsVersions { get; } = [24, 25, 27, 28, 30, 31, 33];

    /// <summary>Every BS version a <c>.kf</c> animation stream is read at, ascending (the two lists above together).</summary>
    public static IReadOnlyList<uint> AnimationStreamBsVersions { get; } = [14, 21, 24, 25, 26, 27, 28, 30, 31, 32, 33, 34];

    /// <summary>Probes one bounded candidate.</summary>
    public static ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var content = candidate.Content;
        if (!HasHeaderLine(content, out var newline))
        {
            return ModelProbeResult.NotAModel;
        }

        var identity = NifParser.ProbeVersionInfo(content.ToArray());
        if (identity is not { } id || IdentityEnd(newline, id.BinaryVersion, id.UserVersion) > content.Length)
        {
            return new ModelProbeResult(ModelProbeKind.Unsupported, ModelProbeConfidence.Tentative,
                new ModelProbeEvidence(0, content.Length, "NIF header line without complete version fields"),
                string.Create(CultureInfo.InvariantCulture,
                    $"truncated: the {content.Length}-byte content ends before the NIF version fields are complete."));
        }

        var identityEnd = IdentityEnd(newline, id.BinaryVersion, id.UserVersion);
        var description = Describe(id.BinaryVersion, id.UserVersion, id.BsVersion, id.IsBigEndian);
        if (ScopeRejection(id.BinaryVersion, id.UserVersion, id.BsVersion) is { } rejection)
        {
            return new ModelProbeResult(ModelProbeKind.Unsupported, ModelProbeConfidence.Confirmed,
                new ModelProbeEvidence(0, identityEnd, description), rejection);
        }

        // The key has a fixed identity layout: version, endian byte, user version, Num Blocks, BS version.
        var blockCount = BinaryPrimitives.ReadUInt32LittleEndian(content[(identityEnd - 8)..]);
        var header = NifModelProbeHeader.Read(content, identityEnd, blockCount, id.IsBigEndian);
        var complete = header.Status == NifModelProbeHeaderStatus.Complete;
        var examined = header.ExaminedBytes;
        var rootTypes = RootTypes(content, candidate.IsComplete, header, blockCount, id.IsBigEndian, ref examined,
            out var fromFooter);
        var isAnimationStream = rootTypes.Any(IsAnimationRoot);
        var confidence = complete ? ModelProbeConfidence.Confirmed : ModelProbeConfidence.Tentative;
        var length = Math.Clamp(examined, 1, content.Length);
        if (isAnimationStream)
        {
            var streamEvidence = new ModelProbeEvidence(0, length,
                DescribeAnimationStream(id.BinaryVersion, id.UserVersion, id.BsVersion, id.IsBigEndian));
            return ByHeaderStatus(header, candidate.IsComplete, content.Length, confidence, streamEvidence);
        }

        var evidence = new ModelProbeEvidence(0, length, description);
        if (!SupportedBsVersions.Contains(id.BsVersion))
        {
            if (fromFooter)
            {
                return new ModelProbeResult(ModelProbeKind.Unsupported, confidence, evidence,
                    AnimationStreamKeyReason(id.BsVersion));
            }

            // Only an animation stream uses this BS version, but the footer is beyond the prefix (block 0 is only the
            // Gamebryo convention for the root): the read decides from the footer, as it reports any corruption the
            // probe cannot see.
            return new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Tentative, evidence,
                string.Create(CultureInfo.InvariantCulture,
                    $"The footer roots are not within the {content.Length}-byte probe content; NIF 20.2.0.7, user 11, " +
                    $"BS {id.BsVersion} is read only as a .kf animation stream, which the read checks."));
        }

        return ByHeaderStatus(header, candidate.IsComplete, content.Length, confidence, evidence);
    }

    /// <summary>
    ///     The reason a header identity is outside every key the reader reads, or null when it is 20.2.0.7, user 11 at
    ///     one of <see cref="AnimationStreamBsVersions" /> (whether a scene graph at that BS version is read depends on
    ///     its roots: <see cref="AnimationStreamKeyReason" />). Used by the probe and, as a
    ///     <see cref="NotSupportedException" /> message, by the read.
    /// </summary>
    public static string? ScopeRejection(uint version, uint userVersion, uint bsVersion)
    {
        if (version == SupportedVersion && userVersion == SupportedUserVersion &&
            AnimationStreamBsVersions.Contains(bsVersion))
        {
            return null;
        }

        if (version == LaterCutTwoVersion)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"later-cut(2): NIF 20.0.0.4 (user {userVersion}, BS {bsVersion}) streams, the Oblivion-era meshes and " +
                $"the FNV 20.0.0.4 .kf files, are read from cut 2.");
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"other version: NIF {FormatVersion(version)}, user {userVersion}, BS {bsVersion} is outside the reader's " +
            $"keys (20.2.0.7, user 11: a scene graph at BS 14, 21, 26, 32 or 34; a .kf animation stream also at BS 24, " +
            $"25, 27, 28, 30, 31 or 33).");
    }

    /// <summary>
    ///     The reason a scene graph (no animation-stream root) at a BS version only <c>.kf</c> streams use is not read,
    ///     or null when the BS version is one a scene graph is read at.
    /// </summary>
    public static string? GraphScopeRejection(uint bsVersion)
    {
        return SupportedBsVersions.Contains(bsVersion) ? null : AnimationStreamKeyReason(bsVersion);
    }

    /// <summary>The reason text of <see cref="GraphScopeRejection" /> for an animation-only BS version.</summary>
    public static string AnimationStreamKeyReason(uint bsVersion)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"{AnimationStreamKeyCategory}: NIF 20.2.0.7, user 11, BS {bsVersion} is read only as a .kf animation " +
            $"stream (its roots NiControllerSequence blocks); a scene graph is read at BS 14, 21, 26, 32 and 34.");
    }

    /// <summary>
    ///     The reason a file whose roots mix an animation sequence with other blocks, or name an NiSequence that is not an
    ///     NiControllerSequence, is not read.
    /// </summary>
    public static string MixedRootsReason(string rootType)
    {
        return $"{AnimationStreamKeyCategory}: the footer names an {rootType} root beside roots that are not all " +
               "NiControllerSequence blocks; a .kf animation stream is read only when every root is an " +
               "NiControllerSequence.";
    }

    /// <summary>True for NiSequence and its subclasses (NiControllerSequence), the root type of a .kf stream.</summary>
    public static bool IsAnimationRoot(string typeName)
    {
        return NifSchema.LoadEmbedded().Inherits(typeName, SequenceType);
    }

    /// <summary>True for NiControllerSequence and its subclasses, the root type a <c>.kf</c> stream is read from.</summary>
    public static bool IsAnimationStreamRoot(string typeName)
    {
        return NifSchema.LoadEmbedded().Inherits(typeName, ControllerSequenceType);
    }

    /// <summary>The header identity, for example <c>NIF 20.2.0.7, user 11, BS 34, little-endian</c>.</summary>
    public static string Describe(uint version, uint userVersion, uint bsVersion, bool bigEndian)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"NIF {FormatVersion(version)}, user {userVersion}, BS {bsVersion}, " +
            $"{(bigEndian ? "big-endian" : "little-endian")}");
    }

    /// <summary>
    ///     The header identity of a <c>.kf</c> animation stream, for example
    ///     <c>NIF 20.2.0.7, user 11, BS 24, little-endian, .kf animation stream</c>.
    /// </summary>
    public static string DescribeAnimationStream(uint version, uint userVersion, uint bsVersion, bool bigEndian)
    {
        return Describe(version, userVersion, bsVersion, bigEndian) + AnimationStreamSuffix;
    }

    /// <summary>A binary version in dotted form, for example 0x14020007 as <c>20.2.0.7</c>.</summary>
    public static string FormatVersion(uint version)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"{version >> 24}.{(version >> 16) & 0xFF}.{(version >> 8) & 0xFF}.{version & 0xFF}");
    }

    /// <summary>The Supported result for a header status: Confirmed and silent when complete, else Tentative with the problem.</summary>
    private static ModelProbeResult ByHeaderStatus(NifModelProbeHeader header, bool isComplete, int contentLength,
        ModelProbeConfidence confidence, ModelProbeEvidence evidence)
    {
        return header.Status switch
        {
            NifModelProbeHeaderStatus.Complete => new ModelProbeResult(ModelProbeKind.Supported, confidence, evidence),
            NifModelProbeHeaderStatus.Exhausted when !isComplete => new ModelProbeResult(
                ModelProbeKind.Supported, confidence, evidence, string.Create(CultureInfo.InvariantCulture,
                    $"The header extends past the {contentLength}-byte probe prefix (the prefix ends inside " +
                    $"{header.Problem}); the rest of the header was not checked.")),
            NifModelProbeHeaderStatus.Exhausted => new ModelProbeResult(ModelProbeKind.Supported, confidence,
                evidence, string.Create(CultureInfo.InvariantCulture,
                    $"truncated: the complete {contentLength}-byte content ends inside {header.Problem}; " +
                    $"reading reports the error.")),
            _ => new ModelProbeResult(ModelProbeKind.Supported, confidence, evidence,
                $"malformed header: {header.Problem}; reading reports the error.")
        };
    }

    private static bool HasHeaderLine(ReadOnlySpan<byte> content, out int newline)
    {
        newline = content[..Math.Min(MaximumHeaderLine, content.Length)].IndexOf((byte)0x0A);
        return newline > 0 &&
               ((content.StartsWith(GamebryoSignature) && newline > GamebryoSignature.Length) ||
                (content.StartsWith(NetImmerseSignature) && newline > NetImmerseSignature.Length));
    }

    /// <summary>
    ///     One past the identity fields NifParser.ProbeVersionInfo reads: version, the endian byte (since 20.0.0.3), the
    ///     user version (since 10.0.1.8), Num Blocks and, when the BSStreamHeader gate holds, the BS version.
    /// </summary>
    private static int IdentityEnd(int newline, uint version, uint userVersion)
    {
        var position = newline + 1 + 4;
        if (version >= FirstVersionWithEndianByte)
        {
            position += 1;
        }

        if (NifVersions.HasUserVersion(version))
        {
            position += 4;
        }

        position += 4;
        if (NifVersions.HasBsStreamHeader(version, userVersion))
        {
            position += 4;
        }

        return position;
    }

    /// <summary>
    ///     The root block types: every footer root when the whole file is in the prefix and its footer reads cleanly
    ///     (<paramref name="fromFooter" /> true), otherwise block 0 when its type index was read, otherwise none.
    /// </summary>
    private static List<string> RootTypes(ReadOnlySpan<byte> content, bool isComplete, NifModelProbeHeader header,
        uint blockCount, bool bigEndian, ref int examined, out bool fromFooter)
    {
        fromFooter = false;
        var types = header.BlockTypeNames;
        var indices = header.BlockTypeIndices;
        if (header.Status == NifModelProbeHeaderStatus.Complete && isComplete)
        {
            var footerOffset = (long)header.HeaderEnd + header.BlockSizes.Sum(size => (long)size);
            if (footerOffset <= content.Length - 4)
            {
                try
                {
                    var footer = NifFooterReader.Read(content, bigEndian, (int)footerOffset, (int)blockCount);
                    examined = content.Length;
                    fromFooter = true;
                    return footer.Roots.Select(root => types[indices[root]]).ToList();
                }
                catch (InvalidDataException)
                {
                    // A broken footer is the read's to report; fall back to the block-0 convention here.
                }
            }
        }

        return indices.Count > 0 ? [types[indices[0]]] : [];
    }
}
