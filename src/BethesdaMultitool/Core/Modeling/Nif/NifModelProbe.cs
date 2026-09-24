using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The bounded content probe behind <see cref="NifModelReader.Probe" /> and the scope rule
///     <see cref="NifModelReader.Read" /> shares with it (plan section 6, slice 2). Recognition needs the NIF header
///     line ("Gamebryo File Format, Version " or "NetImmerse File Format, Version " with a newline in the first 60
///     bytes, as NifParser requires); the file extension is never consulted.
/// </summary>
/// <remarks>
///     <para>
///         Supported: 20.2.0.7, user 11, BS 14, 21, 26, 32 or 34, in either byte order, whose root is not an animation
///         sequence. Unsupported with a stated reason: 20.0.0.4 (<c>later-cut(2)</c>), BS 24, 25, 27, 28, 30, 31 or 33
///         (<c>later-cut(1b)</c>), a <c>.kf</c>-style NiControllerSequence root (<c>later-cut(1b)</c>) and every other
///         version (<c>other version</c>). The root is taken from the footer when the whole file is in the prefix, and
///         from block 0 (the Gamebryo convention) otherwise.
///     </para>
///     <para>
///         Confidence is Confirmed when the header lies wholly inside the prefix, Tentative when it does not (the
///         prefix ran out, or the content is complete but the header is truncated or implausible). A supported key
///         stays Supported in those cases, so the read reports the precise corruption instead of the probe hiding it.
///         The evidence description is always the header identity, for example
///         <c>NIF 20.2.0.7, user 11, BS 34, little-endian</c>, which Shared's info formatter prints beside the format.
///     </para>
/// </remarks>
internal static class NifModelProbe
{
    /// <summary>The cut-1a binary version, 20.2.0.7.</summary>
    public const uint SupportedVersion = 0x14020007;

    /// <summary>The cut-1a user version.</summary>
    public const uint SupportedUserVersion = 11;

    private const uint LaterCutTwoVersion = 0x14000004;
    private const uint FirstVersionWithEndianByte = 0x14000003;
    private const int MaximumHeaderLine = 60;

    private static readonly byte[] GamebryoSignature = "Gamebryo File Format, Version "u8.ToArray();
    private static readonly byte[] NetImmerseSignature = "NetImmerse File Format, Version "u8.ToArray();

    /// <summary>The BS versions cut 1a reads.</summary>
    public static IReadOnlyList<uint> SupportedBsVersions { get; } = [14, 21, 26, 32, 34];

    /// <summary>The 20.2.0.7 user-11 BS versions deferred to cut 1b.</summary>
    public static IReadOnlyList<uint> LaterCutOneBBsVersions { get; } = [24, 25, 27, 28, 30, 31, 33];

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

        // The cut-1a key has a fixed identity layout: version, endian byte, user version, Num Blocks, BS version.
        var blockCount = BinaryPrimitives.ReadUInt32LittleEndian(content[(identityEnd - 8)..]);
        var header = NifModelProbeHeader.Read(content, identityEnd, blockCount, id.IsBigEndian);
        var complete = header.Status == NifModelProbeHeaderStatus.Complete;
        var examined = header.ExaminedBytes;
        var rootTypes = RootTypes(content, candidate.IsComplete, header, blockCount, id.IsBigEndian, ref examined);
        var animationRoot = rootTypes.FirstOrDefault(IsAnimationRoot);
        var confidence = complete ? ModelProbeConfidence.Confirmed : ModelProbeConfidence.Tentative;
        var evidence = new ModelProbeEvidence(0, Math.Clamp(examined, 1, content.Length), description);
        if (animationRoot is not null)
        {
            return new ModelProbeResult(ModelProbeKind.Unsupported, confidence, evidence,
                AnimationRootReason(animationRoot));
        }

        return header.Status switch
        {
            NifModelProbeHeaderStatus.Complete => new ModelProbeResult(ModelProbeKind.Supported, confidence, evidence),
            NifModelProbeHeaderStatus.Exhausted when !candidate.IsComplete => new ModelProbeResult(
                ModelProbeKind.Supported, confidence, evidence, string.Create(CultureInfo.InvariantCulture,
                    $"The header extends past the {content.Length}-byte probe prefix (the prefix ends inside " +
                    $"{header.Problem}); the rest of the header was not checked.")),
            NifModelProbeHeaderStatus.Exhausted => new ModelProbeResult(ModelProbeKind.Supported, confidence,
                evidence, string.Create(CultureInfo.InvariantCulture,
                    $"truncated: the complete {content.Length}-byte content ends inside {header.Problem}; " +
                    $"reading reports the error.")),
            _ => new ModelProbeResult(ModelProbeKind.Supported, confidence, evidence,
                $"malformed header: {header.Problem}; reading reports the error.")
        };
    }

    /// <summary>
    ///     The reason a header identity is outside cut 1a, or null when it is the supported key. Used by the probe and,
    ///     as a <see cref="NotSupportedException" /> message, by the read.
    /// </summary>
    public static string? ScopeRejection(uint version, uint userVersion, uint bsVersion)
    {
        if (version == SupportedVersion && userVersion == SupportedUserVersion)
        {
            if (SupportedBsVersions.Contains(bsVersion))
            {
                return null;
            }

            if (LaterCutOneBBsVersions.Contains(bsVersion))
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"later-cut(1b): NIF 20.2.0.7, user 11, BS {bsVersion} is read from cut 1b (animation); " +
                    $"cut 1a reads BS 14, 21, 26, 32 and 34.");
            }
        }

        if (version == LaterCutTwoVersion)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"later-cut(2): NIF 20.0.0.4 (user {userVersion}, BS {bsVersion}) streams, the Oblivion-era meshes and " +
                $"the FNV 20.0.0.4 .kf files, are read from cut 2.");
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"other version: NIF {FormatVersion(version)}, user {userVersion}, BS {bsVersion} is outside the cut-1a " +
            $"key (20.2.0.7, user 11, BS 14, 21, 26, 32 or 34).");
    }

    /// <summary>The reason a file whose root is an animation sequence is declined.</summary>
    public static string AnimationRootReason(string rootType)
    {
        return $"later-cut(1b): the root block is an {rootType} (a .kf animation stream); animation is read from cut 1b.";
    }

    /// <summary>True for NiSequence and its subclasses (NiControllerSequence), the root type of a .kf stream.</summary>
    public static bool IsAnimationRoot(string typeName)
    {
        return NifSchema.LoadEmbedded().Inherits(typeName, "NiSequence");
    }

    /// <summary>The header identity, for example <c>NIF 20.2.0.7, user 11, BS 34, little-endian</c>.</summary>
    public static string Describe(uint version, uint userVersion, uint bsVersion, bool bigEndian)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"NIF {FormatVersion(version)}, user {userVersion}, BS {bsVersion}, " +
            $"{(bigEndian ? "big-endian" : "little-endian")}");
    }

    /// <summary>A binary version in dotted form, for example 0x14020007 as <c>20.2.0.7</c>.</summary>
    public static string FormatVersion(uint version)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"{version >> 24}.{(version >> 16) & 0xFF}.{(version >> 8) & 0xFF}.{version & 0xFF}");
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
    ///     The root block types: every footer root when the whole file is in the prefix and its footer reads cleanly,
    ///     otherwise block 0 when its type index was read, otherwise none.
    /// </summary>
    private static List<string> RootTypes(ReadOnlySpan<byte> content, bool isComplete, NifModelProbeHeader header,
        uint blockCount, bool bigEndian, ref int examined)
    {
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
