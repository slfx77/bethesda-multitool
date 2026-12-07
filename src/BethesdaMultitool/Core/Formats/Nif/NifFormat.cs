using System.Text;
using System.Text.RegularExpressions;
using BethesdaMultitool.Core.Carving;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif;

/// <summary>
///     NetImmerse/Gamebryo (NIF) 3D model format module.
///     Parses NIF header structure to calculate accurate file size.
///     Attempts partial conversion of big-endian Xbox 360 NIFs.
/// </summary>
/// <remarks>
///     NIF header structure (version 20.2.0.7+, used by Fallout 3/NV):
///     - Header string: "Gamebryo File Format x.x.x.x\n"
///     - Version: uint32 (binary version, e.g., 0x14020007)
///     - Endian Type: byte (0 = big-endian/Xbox 360, 1 = little-endian)
///     - User Version: uint32
///     - Num Blocks: uint32
///     - BS Header (Bethesda): variable size
///     - Num Block Types: ushort
///     - Block Types: SizedString[]
///     - Block Type Index: ushort[Num Blocks]
///     - Block Size: uint[Num Blocks] (since 20.2.0.5)
///     - Num Strings: uint
///     - Max String Length: uint
///     - Strings: SizedString[]
///     - Num Groups: uint
///     - Groups: uint[]
///     - [Blocks data...]
///     - Footer
///     XBOX 360 NIF LIMITATIONS:
///     - Xbox 360 NIFs use big-endian byte order for most data
///     - Header fields (version, userVersion, numBlocks, bsVersion) are always little-endian
///     - Post-header data (block types, sizes, block data) follows endian byte
///     - Xbox 360 NIFs may contain platform-specific blocks (e.g., BSPackedAdditionalGeometryData)
///     - Full BE to LE conversion requires per-block-type parsing (not implemented)
///     - Use tools like Noesis for better Xbox 360 NIF support
/// </remarks>
public sealed partial class NifFormat : FileFormatBase, IFileConverter, IGapAssessor
{
    // Block type names that indicate geometry meshes
    private static readonly HashSet<string> GeometryBlockTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "BSFadeNode", "NiNode", "NiTriStrips", "NiTriStripsData", "NiTriShape", "NiTriShapeData",
        "bhkRigidBody", "bhkCollisionObject", "bhkCompressedMeshShape", "bhkMoppBvTreeShape",
        "BSShaderPPLightingProperty", "BSShaderTextureSet", "NiMaterialProperty",
        "BSPackedAdditionalGeometryData", "NiSkinInstance", "NiSkinData", "NiSkinPartition"
    };

    // Block type names that indicate animation controllers
    private static readonly HashSet<string> AnimationBlockTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "NiControllerSequence", "NiTransformInterpolator", "NiTransformData",
        "NiBSplineCompTransformInterpolator", "NiBSplineData", "NiBSplineBasisData",
        "NiTextKeyExtraData", "NiStringPalette", "NiControllerManager",
        "NiMultiTargetTransformController", "NiBlendTransformInterpolator"
    };

    public override string FormatId => "nif";
    public override string DisplayName => "NIF";
    public override string Extension => ".nif";
    public override FileCategory Category => FileCategory.Model;
    public override string OutputFolder => "models";
    public override int MinSize => 100;
    public override int MaxSize => 20 * 1024 * 1024;

    public override IReadOnlyList<FormatSignature> Signatures { get; } =
    [
        new()
        {
            Id = "nif",
            MagicBytes = "Gamebryo File Format"u8.ToArray(),
            Description = "NetImmerse/Gamebryo 3D model"
        }
    ];

    /// <summary>
    ///     A NIF header carries the block-type table, the per-block sizes and the string table —
    ///     lose any of it and the block stream cannot be located at all. Past the header, blocks are
    ///     read strictly in order, so a hole costs the block it lands in and every block after it.
    /// </summary>
    public string? AssessGaps(
        ReadOnlySpan<byte> data,
        IReadOnlyList<CarveHole> holes,
        IReadOnlyDictionary<string, object>? metadata)
    {
        var headerSize = metadata?.TryGetValue("headerSize", out var value) == true && value is int size
            ? size
            : 0;

        if (headerSize <= 0)
        {
            // The header could not be walked at parse time, so its extent is unknown. Any hole is
            // reported rather than silently cleared — the safe direction for a usability verdict.
            return holes.Count > 0 ? "an unwalked NIF header (extent unknown)" : null;
        }

        if (GapAssessment.Overlaps(holes, 0, headerSize))
        {
            return "the NIF header (block table, block sizes and strings are unreadable)";
        }

        return GapAssessment.Overlaps(holes, headerSize, data.Length - headerSize)
            ? "NIF block data (blocks are read in order, so this block and every later one are lost)"
            : null;
    }

    [GeneratedRegex(@"^\d{1,2}\.\d{1,2}\.\d{1,2}\.\d{1,2}$")]
    private static partial Regex VersionPattern();

    /// <summary>Reads sequence name fields only. A missing name can indicate that its block follows this prefix.</summary>
    internal static List<string?> ReadSequenceNames(ReadOnlySpan<byte> prefix)
    {
        var names = new List<string?>();
        if (!prefix.StartsWith("Gamebryo File Format"u8) || ValidateAndExtractVersion(prefix, 0) is not { } version)
            return names;
        ParseNifHeader(prefix, 0, version.newlinePos, names);
        return names;
    }

    public override ParseResult? Parse(ReadOnlySpan<byte> data, int offset = 0)
    {
        if (data.Length < offset + 64)
        {
            return null;
        }

        var headerMagic = data.Slice(offset, 20);
        if (!headerMagic.SequenceEqual("Gamebryo File Format"u8))
        {
            return null;
        }

        try
        {
            var versionInfo = ValidateAndExtractVersion(data, offset);
            if (versionInfo == null)
            {
                return null;
            }

            var (versionString, majorVersion, newlinePos) = versionInfo.Value;

            // Try to parse full header structure for accurate size calculation and content type detection
            var headerInfo = ParseNifHeader(data, offset, newlinePos);

            // If ParseNifHeader returns -1, this is not a valid NIF file (e.g., false positive)
            if (headerInfo.Size < 0)
            {
                return null;
            }

            // Determine if this is animation or geometry based on block types
            var (contentType, outputFolder, extension) = ClassifyNifContent(headerInfo.BlockTypes);

            var metadata = new Dictionary<string, object>
            {
                ["version"] = versionString,
                ["majorVersion"] = majorVersion,
                ["bigEndian"] = headerInfo.IsBigEndian,
                ["contentType"] = contentType,
                ["blockTypes"] = string.Join(", ", headerInfo.BlockTypes.Take(10)),
                // Where the block data starts. Carried so a gap assessment can tell a hole in the
                // header (block table, sizes, strings — fatal) from one in the block payload.
                ["headerSize"] = headerInfo.HeaderSize
            };

            // For animations (KF), prefer the NiControllerSequence Name (e.g., "SpecialIdle_RGraze")
            // over the file offset as the carved filename.
            if (contentType == "animation" && !string.IsNullOrEmpty(headerInfo.AnimationName))
            {
                metadata["safeName"] = BinaryUtils.SanitizeFilename(headerInfo.AnimationName);
            }

            return new ParseResult
            {
                Format = "NIF",
                EstimatedSize = headerInfo.Size,
                OutputFolderOverride = outputFolder,
                ExtensionOverride = extension,
                Metadata = metadata
            };
        }
        catch (ArgumentOutOfRangeException)
        {
            // Invalid offset or data bounds - not a valid NIF
            return null;
        }
    }

    private static (string versionString, int majorVersion, int newlinePos)? ValidateAndExtractVersion(
        ReadOnlySpan<byte> data, int offset)
    {
        if (data.Length < offset + 50)
        {
            return null;
        }

        // Check for ", Version " after the magic
        var versionPrefixSpan = data.Slice(offset + 20, 10);
        if (!versionPrefixSpan.SequenceEqual(", Version "u8))
        {
            return null;
        }

        var versionOffset = offset + 30;
        var newlinePos = FindNewlinePosition(data, versionOffset);
        if (newlinePos == -1 || newlinePos <= versionOffset || newlinePos > data.Length)
        {
            return null;
        }

        var versionString = Encoding.ASCII.GetString(data[versionOffset..newlinePos]).TrimEnd('\r');
        if (!VersionPattern().IsMatch(versionString))
        {
            return null;
        }

        var majorVersion = ExtractMajorVersion(versionString);
        if (majorVersion < 2 || majorVersion > 30)
        {
            return null;
        }

        return (versionString, majorVersion, newlinePos);
    }

    private static int FindNewlinePosition(ReadOnlySpan<byte> data, int start)
    {
        for (var i = start; i < Math.Min(start + 20, data.Length); i++)
        {
            if (data[i] == 0x0A)
            {
                return i;
            }
        }

        return -1;
    }

    private static int ExtractMajorVersion(string versionString)
    {
        var dotIdx = versionString.IndexOf('.');
        if (dotIdx > 0 && int.TryParse(versionString[..dotIdx], out var major))
        {
            return major;
        }

        return 0;
    }

    /// <summary>
    ///     Classify NIF content as animation or geometry based on block types.
    ///     Returns the content type, output folder, and file extension.
    /// </summary>
    private static (string contentType, string outputFolder, string? extension) ClassifyNifContent(
        List<string> blockTypes)
    {
        var hasGeometry = blockTypes.Any(bt => GeometryBlockTypes.Contains(bt));
        var hasAnimation = blockTypes.Any(bt => AnimationBlockTypes.Contains(bt));

        return (hasGeometry, hasAnimation) switch
        {
            (true, false) => ("geometry", "meshes", null), // Geometry only
            (false, true) => ("animation", "anims", ".kf"), // Animation only (.kf extension)
            (true, true) => ("mixed", "meshes", null), // Mixed content - prefer meshes
            _ => ("unknown", "models", null) // Fallback for unknown content
        };
    }

    /// <summary>
    ///     Parse the NIF header to calculate accurate file size and extract block type names.
    ///     Returns NifHeaderInfo with size=-1 if the file is not a valid NIF.
    /// </summary>
    private static NifHeaderInfo ParseNifHeader(ReadOnlySpan<byte> data, int fileOffset, int newlinePos,
        List<string?>? sequenceNames = null)
    {
        const int maxSize = 10 * 1024 * 1024;

        try
        {
            var pos = newlinePos + 1;
            var blockTypes = new List<string>();

            // Parse initial header fields
            if (!TryParseInitialHeader(data, ref pos, out var binaryVersion, out var isBigEndian, out var userVersion))
            {
                return NifHeaderInfo.Invalid;
            }

            // Parse number of blocks
            if (!TryReadNumBlocks(data, ref pos, out var numBlocks))
            {
                return new NifHeaderInfo(FallbackSize(data, fileOffset), isBigEndian, blockTypes, null);
            }

            // Skip Bethesda header if present
            if (IsBethesdaVersion(binaryVersion, userVersion) && !TrySkipBethesdaHeader(data, ref pos))
            {
                return new NifHeaderInfo(FallbackSize(data, fileOffset), isBigEndian, blockTypes, null);
            }

            // Handle optional alignment padding
            TrySkipAlignmentPadding(data, ref pos, isBigEndian);

            // Read block types
            if (!TryReadBlockTypes(data, ref pos, isBigEndian, blockTypes))
            {
                return new NifHeaderInfo(FallbackSize(data, fileOffset), isBigEndian, blockTypes, null);
            }

            // Read block-type indices (one ushort per block, indexing into blockTypes)
            if (!TryReadBlockTypeIndices(data, ref pos, isBigEndian, numBlocks, out var blockTypeIndices))
            {
                return new NifHeaderInfo(FallbackSize(data, fileOffset), isBigEndian, blockTypes, null);
            }

            // Oblivion KFs have no size or string tables. Their root sequence stores its name inline.
            if (sequenceNames is not null && binaryVersion is 0x14000004 or 0x14000005)
            {
                TrySkipGroupsSection(data, ref pos, isBigEndian);
                if (blockTypeIndices[0] < blockTypes.Count && blockTypes[blockTypeIndices[0]] == "NiControllerSequence" &&
                    TryReadSizedString(data, ref pos, isBigEndian, out var name) && !string.IsNullOrWhiteSpace(name))
                    sequenceNames.Add(name);
                return NifHeaderInfo.Invalid;
            }

            // Read block sizes and calculate total
            if (!TryReadBlockSizes(data, ref pos, isBigEndian, numBlocks, out var totalBlockSize, out var blockSizes))
            {
                return new NifHeaderInfo(FallbackSize(data, fileOffset), isBigEndian, blockTypes, null);
            }

            // Read strings section (collect them so NiControllerSequence Name can be resolved)
            var strings = TryReadStringsSection(data, ref pos, isBigEndian);

            // Skip groups section
            TrySkipGroupsSection(data, ref pos, isBigEndian);

            // Locate the first NiControllerSequence block and resolve its Name (used as KF filename)
            var animationName = TryResolveControllerSequenceName(
                data, pos, blockTypes, blockTypeIndices, blockSizes, strings, isBigEndian, sequenceNames);

            // Calculate final size
            var headerSize = pos - fileOffset;
            const int footerEstimate = 8;
            var calculatedSize = headerSize + (int)totalBlockSize + footerEstimate;
            var totalSize = Math.Max(100, Math.Min(calculatedSize, maxSize));

            return new NifHeaderInfo(totalSize, isBigEndian, blockTypes, animationName)
            {
                HeaderSize = headerSize
            };
        }
        catch
        {
            return new NifHeaderInfo(FallbackSize(data, fileOffset), false, [], null);
        }
    }

    /// <summary>
    ///     Read block-type indices: one uint16 per block, indexing into <c>blockTypes</c>.
    /// </summary>
    private static bool TryReadBlockTypeIndices(
        ReadOnlySpan<byte> data,
        ref int pos,
        bool isBigEndian,
        uint numBlocks,
        out ushort[] indices)
    {
        indices = [];
        if (pos + (long)numBlocks * 2 > data.Length)
        {
            return false;
        }

        indices = new ushort[numBlocks];
        for (var i = 0; i < numBlocks; i++)
        {
            indices[i] = isBigEndian
                ? BinaryUtils.ReadUInt16BE(data, pos)
                : BinaryUtils.ReadUInt16LE(data, pos);
            pos += 2;
        }

        return true;
    }

    /// <summary>
    ///     Find the first NiControllerSequence block and read its Name (first uint32 of block data,
    ///     interpreted as a string-table index). Returns null if not present or out of range.
    /// </summary>
    private static string? TryResolveControllerSequenceName(
        ReadOnlySpan<byte> data,
        int blockDataStart,
        List<string> blockTypes,
        ushort[] blockTypeIndices,
        uint[] blockSizes,
        List<string>? strings,
        bool isBigEndian,
        List<string?>? sequenceNames)
    {
        if (strings == null || strings.Count == 0 || blockSizes.Length != blockTypeIndices.Length)
        {
            return null;
        }

        long blockOffset = blockDataStart;
        for (var i = 0; i < blockTypeIndices.Length; i++)
        {
            var typeIdx = blockTypeIndices[i];
            if (typeIdx < blockTypes.Count &&
                blockTypes[typeIdx].Equals("NiControllerSequence", StringComparison.Ordinal))
            {
                string? name = null;
                if (blockOffset >= 0 && blockOffset + 4 <= data.Length && blockSizes[i] >= 4)
                {
                    var nameIndex = isBigEndian ? BinaryUtils.ReadUInt32BE(data, (int)blockOffset)
                        : BinaryUtils.ReadUInt32LE(data, (int)blockOffset);
                    if (nameIndex < strings.Count && !string.IsNullOrWhiteSpace(strings[(int)nameIndex]))
                        name = strings[(int)nameIndex];
                }
                if (sequenceNames is null) return name;
                sequenceNames.Add(name);
                if (sequenceNames.Count == 64) break;
            }

            blockOffset += blockSizes[i];
        }

        return null;
    }

    /// <summary>
    ///     Parse initial header: binary version, endian byte, user version.
    /// </summary>
    private static bool TryParseInitialHeader(
        ReadOnlySpan<byte> data,
        ref int pos,
        out uint binaryVersion,
        out bool isBigEndian,
        out uint userVersion)
    {
        binaryVersion = 0;
        isBigEndian = false;
        userVersion = 0;

        if (pos + 9 > data.Length)
        {
            return false;
        }

        binaryVersion = BinaryUtils.ReadUInt32LE(data, pos);
        pos += 4;

        // Validate binary version
        if (binaryVersion < 0x04000000 || binaryVersion > 0x20000000)
        {
            return false;
        }

        var endianByte = data[pos];
        if (endianByte > 1)
        {
            return false;
        }

        pos += 1;
        isBigEndian = endianByte == 0;

        userVersion = BinaryUtils.ReadUInt32LE(data, pos);
        pos += 4;

        return true;
    }

    /// <summary>
    ///     Read number of blocks.
    /// </summary>
    private static bool TryReadNumBlocks(ReadOnlySpan<byte> data, ref int pos, out uint numBlocks)
    {
        numBlocks = 0;
        if (pos + 4 > data.Length)
        {
            return false;
        }

        numBlocks = BinaryUtils.ReadUInt32LE(data, pos);
        pos += 4;

        return numBlocks is > 0 and <= 100000;
    }

    /// <summary>
    ///     Skip Bethesda-specific header (BSStreamHeader).
    /// </summary>
    private static bool TrySkipBethesdaHeader(ReadOnlySpan<byte> data, ref int pos)
    {
        if (pos + 4 > data.Length)
        {
            return false;
        }

        var bsVersion = BinaryUtils.ReadUInt32LE(data, pos);
        pos += 4;

        // Skip Author string
        if (!TrySkipExportString(data, ref pos))
        {
            return false;
        }

        // Unknown int if bsVersion > 130
        if (bsVersion > 130)
        {
            pos += 4;
        }

        // Skip Process Script if bsVersion < 131
        if (bsVersion < 131 && !TrySkipExportString(data, ref pos))
        {
            return false;
        }

        // Skip Export Script
        if (!TrySkipExportString(data, ref pos))
        {
            return false;
        }

        // Skip Max Filepath — present for bsVersion 103..169 only (FO4, FO76). nif.xml gates it
        // "(BS Version #GTE# 103) #AND# (BS Version #LT# 170)"; the missing upper bound made this
        // consume a field Starfield does not write.
        if (bsVersion is >= 103 and < 170 && !TrySkipExportString(data, ref pos))
        {
            return false;
        }

        // Starfield (bsVersion >= 170) instead appends ExportDataSF, which has an ExportString's
        // layout (1-byte length including terminator, then the bytes). See NifParser.ParseBethesdaHeader.
        if (bsVersion >= 170 && !TrySkipExportString(data, ref pos))
        {
            return false;
        }

        return true;
    }

    /// <summary>
    ///     Skip an ExportString (1 byte length + chars).
    /// </summary>
    private static bool TrySkipExportString(ReadOnlySpan<byte> data, ref int pos)
    {
        if (pos + 1 > data.Length)
        {
            return false;
        }

        var len = data[pos];
        pos += 1 + len;
        return true;
    }

    /// <summary>
    ///     Try to skip alignment padding byte if present.
    /// </summary>
    private static void TrySkipAlignmentPadding(ReadOnlySpan<byte> data, ref int pos, bool isBigEndian)
    {
        if (pos + 4 > data.Length)
        {
            return;
        }

        var testNumBlockTypes = isBigEndian
            ? BinaryUtils.ReadUInt16BE(data, pos)
            : BinaryUtils.ReadUInt16LE(data, pos);

        if (testNumBlockTypes == 0 || testNumBlockTypes > 500)
        {
            var testNumBlockTypes2 = isBigEndian
                ? BinaryUtils.ReadUInt16BE(data, pos + 1)
                : BinaryUtils.ReadUInt16LE(data, pos + 1);

            if (testNumBlockTypes2 is > 0 and < 500)
            {
                pos += 1;
            }
        }
    }

    /// <summary>
    ///     Read block types section.
    /// </summary>
    private static bool TryReadBlockTypes(
        ReadOnlySpan<byte> data,
        ref int pos,
        bool isBigEndian,
        List<string> blockTypes)
    {
        if (pos + 2 > data.Length)
        {
            return false;
        }

        var numBlockTypes = isBigEndian
            ? BinaryUtils.ReadUInt16BE(data, pos)
            : BinaryUtils.ReadUInt16LE(data, pos);
        pos += 2;

        if (numBlockTypes == 0 || numBlockTypes > 1000)
        {
            return false;
        }

        for (var i = 0; i < numBlockTypes; i++)
        {
            if (!TryReadSizedString(data, ref pos, isBigEndian, out var blockTypeName))
            {
                return false;
            }

            if (!string.IsNullOrEmpty(blockTypeName))
            {
                blockTypes.Add(blockTypeName);
            }
        }

        return true;
    }

    /// <summary>
    ///     Read a SizedString (uint32 length + chars).
    /// </summary>
    private static bool TryReadSizedString(
        ReadOnlySpan<byte> data,
        ref int pos,
        bool isBigEndian,
        out string result)
    {
        result = string.Empty;
        if (pos + 4 > data.Length)
        {
            return false;
        }

        var strLen = isBigEndian
            ? BinaryUtils.ReadUInt32BE(data, pos)
            : BinaryUtils.ReadUInt32LE(data, pos);
        pos += 4;

        if (strLen > 256)
        {
            return false;
        }

        if (pos + strLen <= data.Length && strLen > 0)
        {
            result = Encoding.ASCII.GetString(data.Slice(pos, (int)strLen));
        }

        pos += (int)strLen;
        return true;
    }

    /// <summary>
    ///     Read block sizes and calculate total. Also returns the individual sizes so callers
    ///     can compute offsets into the block-data section.
    /// </summary>
    private static bool TryReadBlockSizes(
        ReadOnlySpan<byte> data,
        ref int pos,
        bool isBigEndian,
        uint numBlocks,
        out long totalBlockSize,
        out uint[] blockSizes)
    {
        totalBlockSize = 0;
        blockSizes = [];
        if (pos + (long)numBlocks * 4 > data.Length)
        {
            return false;
        }

        blockSizes = new uint[numBlocks];
        for (var i = 0; i < numBlocks; i++)
        {
            var blockSize = isBigEndian
                ? BinaryUtils.ReadUInt32BE(data, pos)
                : BinaryUtils.ReadUInt32LE(data, pos);
            pos += 4;

            if (blockSize > 50 * 1024 * 1024)
            {
                return false;
            }

            blockSizes[i] = blockSize;
            totalBlockSize += blockSize;
        }

        return true;
    }

    /// <summary>
    ///     Read the strings section into a list. Returns null if the section is malformed.
    /// </summary>
    private static List<string>? TryReadStringsSection(ReadOnlySpan<byte> data, ref int pos, bool isBigEndian)
    {
        if (pos + 8 > data.Length)
        {
            return null;
        }

        var numStrings = isBigEndian
            ? BinaryUtils.ReadUInt32BE(data, pos)
            : BinaryUtils.ReadUInt32LE(data, pos);
        pos += 4;

        // Skip Max String Length
        pos += 4;

        if (numStrings > 100_000)
        {
            return null;
        }

        var strings = new List<string>((int)numStrings);
        for (var i = 0; i < numStrings; i++)
        {
            if (pos + 4 > data.Length)
            {
                return strings;
            }

            var strLen = isBigEndian
                ? BinaryUtils.ReadUInt32BE(data, pos)
                : BinaryUtils.ReadUInt32LE(data, pos);
            pos += 4;

            if (strLen > 1024 || pos + strLen > data.Length)
            {
                return strings;
            }

            strings.Add(strLen > 0
                ? Encoding.ASCII.GetString(data.Slice(pos, (int)strLen))
                : string.Empty);
            pos += (int)strLen;
        }

        return strings;
    }

    /// <summary>
    ///     Skip groups section.
    /// </summary>
    private static void TrySkipGroupsSection(ReadOnlySpan<byte> data, ref int pos, bool isBigEndian)
    {
        if (pos + 4 > data.Length)
        {
            return;
        }

        var numGroups = isBigEndian
            ? BinaryUtils.ReadUInt32BE(data, pos)
            : BinaryUtils.ReadUInt32LE(data, pos);
        pos += 4;
        pos += (int)numGroups * 4;
    }

    /// <summary>
    ///     Determine if this is a Bethesda NIF (has BSStreamHeader).
    /// </summary>
    private static bool IsBethesdaVersion(uint binaryVersion, uint userVersion)
    {
        // Bethesda NIFs typically have:
        // Version 20.2.0.7 (0x14020007) with user version 11, 12, or similar
        // Version 20.0.0.5 (0x14000005) with user version 11
        // Or other combinations with non-zero user version
        return binaryVersion is 0x14020007 or 0x14000005 or 0x14000004
               && userVersion is > 0 and < 100;
    }

    /// <summary>
    ///     Fallback size estimation using boundary scanning.
    /// </summary>
    private static int FallbackSize(ReadOnlySpan<byte> data, int offset)
    {
        const int minSize = 100;
        const int maxScan = 5 * 1024 * 1024;
        const int defaultSize = 64 * 1024;

        return SignatureBoundaryScanner.FindBoundary(
            data, offset, minSize, maxScan, defaultSize,
            "Gamebryo File Format"u8);
    }

    /// <summary>
    ///     Result from parsing NIF header.
    /// </summary>
    private readonly record struct NifHeaderInfo(
        int Size,
        bool IsBigEndian,
        List<string> BlockTypes,
        string? AnimationName)
    {
        public static NifHeaderInfo Invalid { get; } = new(-1, false, [], null);

        /// <summary>
        ///     Bytes from the start of the file to the first block. Zero when the header could not
        ///     be walked (a fallback size was used), in which case the extent is unknown rather than
        ///     empty — <see cref="AssessGaps" /> treats it that way.
        /// </summary>
        public int HeaderSize { get; init; }
    }

    #region IFileConverter Implementation

    /// <inheritdoc />
    public string TargetExtension => ".nif";

    /// <inheritdoc />
    public string TargetFolder => "models_converted";

    /// <inheritdoc />
    public bool IsInitialized => true;

    /// <inheritdoc />
    public int ConvertedCount { get; private set; }

    /// <inheritdoc />
    public int FailedCount { get; private set; }

    /// <inheritdoc />
    public bool Initialize(bool verbose = false, Dictionary<string, object>? options = null)
    {
        // No external dependencies needed for NIF conversion
        return true;
    }

    /// <inheritdoc />
    public bool CanConvert(string signatureId, IReadOnlyDictionary<string, object>? metadata)
    {
        // Only convert big-endian NIF files
        if (metadata?.TryGetValue("bigEndian", out var beValue) == true && beValue is bool isBigEndian)
        {
            return isBigEndian;
        }

        return false;
    }

    /// <inheritdoc />
    public Task<ConversionResult> ConvertAsync(byte[] data, IReadOnlyDictionary<string, object>? metadata = null)
    {
        try
        {
            var verbose = metadata?.TryGetValue("verbose", out var v) == true && v is true;
            if (verbose) Logger.Instance.Level = LogLevel.Debug;
            var nifResult = NifConverter.Convert(data);

            if (nifResult.Success)
            {
                ConvertedCount++;
                // NifConversionResult inherits from ConversionResult, so we can return it directly
                // Just add the success notes if not already set
                if (string.IsNullOrEmpty(nifResult.Notes))
                {
                    return Task.FromResult<ConversionResult>(new NifConversionResult
                    {
                        Success = true,
                        OutputData = nifResult.OutputData,
                        SourceInfo = nifResult.SourceInfo,
                        OutputInfo = nifResult.OutputInfo,
                        ErrorMessage = "Successfully converted Xbox 360 NIF to PC format with geometry unpacking."
                    });
                }

                return Task.FromResult<ConversionResult>(nifResult);
            }

            FailedCount++;
            return Task.FromResult<ConversionResult>(nifResult);
        }
        catch (Exception ex)
        {
            FailedCount++;
            return Task.FromResult<ConversionResult>(new NifConversionResult
            {
                Success = false,
                ErrorMessage = $"NIF conversion error: {ex.Message}"
            });
        }
    }

    #endregion
}
