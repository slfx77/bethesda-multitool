// NIF converter - Discovery phase
// Combines parsing, triangle extraction, and geometry calculation methods
// that populate NifConversionState before the output-writing phase.

using System.Buffers.Binary;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.GeometryAnalysis;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Skinning;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Conversion;

/// <summary>
///     Discovery phase of NIF conversion: scans blocks to find packed geometry, Havok, skin, and node-name
///     data, populating <see cref="NifConversionState" /> before the output-writing phase runs.
/// </summary>
internal sealed class NifDiscovery(NifConversionState state)
{
    private static readonly Logger Log = Logger.Instance;

    private readonly NifConversionState _state = state;

    // ───────────────────────────────────────────────────────────────
    //  From NifConverter.Parsing.cs
    // ───────────────────────────────────────────────────────────────

    /// <summary>
    ///     Parse NiDefaultAVObjectPalette to extract node names.
    ///     Xbox 360 NIFs have NULL names on NiNode/BSFadeNode blocks, but the names
    ///     are preserved in the palette. We restore them by adding the names to the
    ///     string table and updating the Name field on node blocks.
    /// </summary>
    internal void ParseNodeNamesFromPalette(byte[] data, NifInfo info)
    {
        var nameMappings = NifPaletteParser.ParseAll(data, info);
        if (nameMappings.BlockNames.Count == 0)
        {
            return;
        }

        // Store original string count for index calculations
        _state.OriginalStringCount = info.Strings.Count;

        // Build a set of existing strings to avoid duplicates
        var existingStrings = new HashSet<string>(info.Strings);

        // For each block -> name mapping, determine if we need a new string
        foreach (var (blockIndex, name) in nameMappings.BlockNames)
        {
            // Check if this is a node block (NiNode, BSFadeNode, etc.)
            var typeName = info.GetBlockTypeName(blockIndex);
            if (!NifConverter.IsNodeType(typeName))
            {
                continue;
            }

            _state.NodeNamesByBlock[blockIndex] = name;
            _state.NodeNameStringIndices[blockIndex] = GetOrAddStringIndex(info, existingStrings, name);
        }

        // Handle Accum Root Name for the root BSFadeNode (block 0)
        ProcessAccumRootName(info, existingStrings, nameMappings);

        if (_state.NodeNamesByBlock.Count > 0)
        {
            Log.Debug(
                $"  Found {_state.NodeNamesByBlock.Count} node names from palette/sequence, adding {_state.NewStrings.Count} new strings");
        }
    }

    private int GetOrAddStringIndex(NifInfo info, HashSet<string> existingStrings, string name)
    {
        // Check if the name already exists in the string table
        var existingIndex = info.Strings.IndexOf(name);
        if (existingIndex >= 0)
        {
            return existingIndex;
        }

        // Already added as a new string - find its index
        if (existingStrings.Contains(name))
        {
            var newIdx = _state.NewStrings.IndexOf(name);
            if (newIdx >= 0)
            {
                return _state.OriginalStringCount + newIdx;
            }
        }

        // Need to add a new string
        var newIndex = _state.OriginalStringCount + _state.NewStrings.Count;
        _state.NewStrings.Add(name);
        existingStrings.Add(name);
        return newIndex;
    }

    private void ProcessAccumRootName(NifInfo info, HashSet<string> existingStrings, NifNameMappings nameMappings)
    {
        if (nameMappings.AccumRootName == null || _state.NodeNamesByBlock.ContainsKey(0))
        {
            return;
        }

        var rootTypeName = info.GetBlockTypeName(0);
        if (!NifConverter.IsNodeType(rootTypeName))
        {
            return;
        }

        var rootName = nameMappings.AccumRootName;
        _state.NodeNamesByBlock[0] = rootName;
        _state.NodeNameStringIndices[0] = GetOrAddStringIndex(info, existingStrings, rootName);

        Log.Debug($"  Root node (block 0) name from Accum Root Name: '{rootName}'");
    }

    /// <summary>
    ///     Find BSPackedAdditionalGeometryData blocks and extract their geometry data, reading packed vertex colors in
    ///     the memory order of <paramref name="platform" />.
    /// </summary>
    /// <param name="data">The NIF bytes.</param>
    /// <param name="info">The parsed header and block table of <paramref name="data" />.</param>
    /// <param name="platform">The console the file was shipped for.</param>
    internal void FindAndExtractPackedGeometry(byte[] data, NifInfo info, NifPackedPlatform platform)
    {
        Dictionary<int, (NifSkyrimXboxPackedGeometry Layout, bool Strips)>? skyrimLayouts = null;
        var globalPackedBlocks = new HashSet<int>();
        var mappedRows = new Dictionary<int, int>();
        var skyrimPartitions = new Dictionary<int, NifSkinPartitionExpander.SkinPartitionData>();
        if (platform == NifPackedPlatform.X360 && NifSkyrimXboxPackedSkin.IsOriginalConsole(info) &&
            info.Blocks.Any(block => block.TypeName == "BSPackedAdditionalGeometryData"))
        {
            skyrimLayouts = FindSkyrimPackedOwners(data, info);
            foreach (var (geometry, partition) in _state.GeometryToSkinPartition)
            {
                var block = info.Blocks[partition];
                var skin = NifSkinPartitionExpander.Parse(data, block.DataOffset, block.Size, true, info.BsVersion,
                    requireExactSize: true) ?? throw new InvalidDataException("Invalid Skyrim Xbox packed skin partition.");
                skyrimPartitions[partition] = skin;
                if (skin.Partitions.All(part => part.GlobalVertexBuffer == 0))
                {
                    var packed = info.Blocks[_state.SkyrimXboxGeometryToPacked[geometry]];
                    var packedRows = BinaryUtils.ReadUInt16BE(data, packed.DataOffset);
                    var shape = info.Blocks[geometry];
                    if (shape.Size < 6)
                    {
                        throw new InvalidDataException("Truncated Skyrim Xbox packed shape.");
                    }
                    var shapeCount = BinaryUtils.ReadUInt16BE(data, shape.DataOffset + 4);
                    mappedRows[packed.Index] = MappedSkyrimRows(geometry, packedRows, shapeCount, skin);
                }
                else
                {
                    globalPackedBlocks.Add(_state.SkyrimXboxGeometryToPacked[geometry]);
                }
            }
        }
        foreach (var block in info.Blocks)
        {
            if (block.TypeName == "BSPackedAdditionalGeometryData")
            {
                _state.BlocksToStrip.Add(block.Index);

                PackedGeometryData? packedData;
                if (skyrimLayouts is not null)
                {
                    if (!skyrimLayouts.TryGetValue(block.Index, out var owner))
                    {
                        throw new InvalidDataException($"Unsupported Skyrim Xbox packed layout or owner at block {block.Index}.");
                    }
                    packedData = owner.Layout.Read(data.AsSpan(block.DataOffset, block.Size), owner.Strips,
                        globalPackedBlocks.Contains(block.Index),
                        mappedRows.TryGetValue(block.Index, out var rows) ? rows : null);
                }
                else
                {
                    packedData = NifPackedDataExtractor.Extract(data, block.DataOffset, block.Size, info.IsBigEndian, platform);
                }

                if (packedData != null)
                {
                    _state.PackedGeometryByBlock[block.Index] = packedData;
                    Log.Debug(
                        $"  Block {block.Index}: BSPackedAdditionalGeometryData - extracted {packedData.NumVertices} vertices");
                }
                else
                {
                    Log.Debug($"  Block {block.Index}: BSPackedAdditionalGeometryData - extraction failed");
                }
            }
        }
        if (skyrimLayouts is not null)
        {
            foreach (var (geometry, partition) in _state.GeometryToSkinPartition)
            {
                var packed = _state.PackedGeometryByBlock[_state.SkyrimXboxGeometryToPacked[geometry]];
                var skin = skyrimPartitions[partition];
                var shapeVertices = BinaryUtils.ReadUInt16BE(data, info.Blocks[geometry].DataOffset + 4);
                var global = NifSkyrimXboxGlobalPartition.Normalize(skin, packed, shapeVertices);
                if (!_state.SkinPartitionToPackedData.TryAdd(partition, global?.Influences ?? packed))
                {
                    throw new InvalidDataException("Skyrim Xbox skin partition has multiple packed owners.");
                }
                if (global is not null)
                {
                    _state.SkyrimXboxGlobalPartitions.Add(partition, skin);
                    _state.VertexMaps.Add(partition, global.VertexMap);
                    _state.SkinPartitionTriangles.Add(partition, global.ShapeTriangles);
                }
            }
        }
    }

    private Dictionary<int, (NifSkyrimXboxPackedGeometry Layout, bool Strips)> FindSkyrimPackedOwners(byte[] data, NifInfo info)
    {
        var layouts = new Dictionary<int, (NifSkyrimXboxPackedGeometry Layout, bool Strips)>();
        var geometryByPacked = new Dictionary<int, int>();
        foreach (var shape in info.Blocks.Where(block => block.TypeName is "NiTriShape" or "NiTriStrips" or "BSLODTriShape"))
        {
            var geometry = NifSceneGraphBlockReader.ParseShapeDataRef(data, shape, info.BsVersion, info.BinaryVersion, true);
            var instance = NifSceneGraphBlockReader.ParseShapeSkinInstanceRef(data, shape, info.BsVersion, info.BinaryVersion, true);
            var geometryType = info.GetBlockTypeName(geometry);
            if (geometryType is not ("NiTriShapeData" or "NiTriStripsData"))
            {
                continue;
            }

            var packed = NifSceneGraphBlockReader.ParseGeometryAdditionalDataRef(
                data, info.Blocks[geometry], info.BsVersion, info.BinaryVersion, true);
            if (info.GetBlockTypeName(packed) != "BSPackedAdditionalGeometryData")
            {
                continue;
            }
            var skinned = instance >= 0;
            if (geometryType != (shape.TypeName == "NiTriStrips" ? "NiTriStripsData" : "NiTriShapeData") ||
                instance < -1 || (skinned && (shape.TypeName != "NiTriShape" ||
                info.GetBlockTypeName(instance) is not ("NiSkinInstance" or "BSDismemberSkinInstance"))))
            {
                throw new InvalidDataException($"Unsupported Skyrim Xbox owner of packed block {packed}.");
            }
            var payload = info.Blocks[packed];
            var layout = NifSkyrimXboxPackedGeometry.Match(data.AsSpan(payload.DataOffset, payload.Size), skinned) ??
                         throw new InvalidDataException($"Unsupported Skyrim Xbox layout or owner of packed block {packed}.");
            if (geometryByPacked.TryGetValue(packed, out var previousGeometry) && previousGeometry != geometry)
            {
                throw new InvalidDataException($"Skyrim Xbox packed block {packed} has conflicting geometry owners.");
            }
            geometryByPacked[packed] = geometry;
            _state.SkyrimXboxGeometryToPacked[geometry] = packed;
            layouts[packed] = (layout, geometryType == "NiTriStripsData");
            _state.SkyrimXboxShapeBlocks.Add(shape.Index);
            if (!skinned)
            {
                continue;
            }

            var skin = info.Blocks[instance];
            if (skin.Size < 16)
            {
                throw new InvalidDataException("Truncated Skyrim Xbox packed skin instance.");
            }
            var skinData = BinaryUtils.ReadInt32BE(data, skin.DataOffset);
            var partition = BinaryUtils.ReadInt32BE(data, skin.DataOffset + 4);
            if (info.GetBlockTypeName(skinData) != "NiSkinData" || info.GetBlockTypeName(partition) != "NiSkinPartition")
            {
                throw new InvalidDataException("Incomplete Skyrim Xbox packed skin linkage.");
            }
            if (!_state.GeometryToSkinPartition.TryAdd(geometry, partition) || !_state.GeometryToSkinData.TryAdd(geometry, skinData))
            {
                throw new InvalidDataException("Skyrim Xbox packed skin has ambiguous geometry owners.");
            }
        }
        return layouts;
    }

    /// <summary>
    ///     Find geometry blocks (NiTriStripsData, NiTriShapeData) that reference packed data.
    /// </summary>
    internal void FindGeometryExpansions(byte[] data, NifInfo info)
    {
        foreach (var block in info.Blocks.Where(b => b.TypeName is "NiTriStripsData" or "NiTriShapeData"))
        {
            // Parse the geometry block to find its Additional Data reference
            var skyrimPacked = _state.SkyrimXboxGeometryToPacked.TryGetValue(block.Index, out var additionalDataRef);
            if (!skyrimPacked)
            {
                additionalDataRef = ParseAdditionalDataRef(data, block);
            }

            if (additionalDataRef >= 0 &&
                _state.PackedGeometryByBlock.TryGetValue(additionalDataRef, out var packedData) &&
                packedData.IsSkyrimXboxPacked == skyrimPacked)
            {
                // Check if this is a skinned mesh - affects vertex color handling
                var isSkinned = _state.GeometryToSkinPartition.ContainsKey(block.Index);

                // Calculate size increase needed for expanded geometry
                if (skyrimPacked)
                {
                    if (packedData.IsSkyrimXboxPackedSkin)
                    {
                        ValidateSkyrimGeometry(data, block);
                    }
                    else
                    {
                        ValidateSkyrimStaticGeometry(data.AsSpan(block.DataOffset, block.Size), block.TypeName, packedData.NumVertices);
                    }
                }
                var expansion = NifGeometryCalculator.CalculateGeometryExpansion(data, block, packedData, isSkinned,
                    hasMaterialCrc: skyrimPacked);
                if (expansion != null)
                {
                    expansion.BlockIndex = block.Index;
                    expansion.PackedBlockIndex = additionalDataRef;
                    _state.GeometryExpansions[block.Index] = expansion;

                    Log.Debug(
                        $"  Block {block.Index}: {block.TypeName} -> expand from {expansion.OriginalSize} to {expansion.NewSize} bytes");
                }
            }
        }

    }

    /// <summary>Checks the inline topology before the writer copies it to the converted static shape.</summary>
    private static void ValidateSkyrimStaticGeometry(ReadOnlySpan<byte> data, string type, ushort packedVertices)
    {
        if (data.Length < 44 || BinaryPrimitives.ReadUInt16BigEndian(data[4..]) != packedVertices ||
            data[8] != 0 || BinaryPrimitives.ReadUInt16BigEndian(data[9..]) != 0 || data[15] != 0 || data[32] != 0)
        {
            throw new InvalidDataException("Unsupported Skyrim Xbox static geometry streams or vertex count.");
        }

        var triangles = BinaryPrimitives.ReadUInt16BigEndian(data[39..]);
        if (type == "NiTriStripsData")
        {
            var strips = BinaryPrimitives.ReadUInt16BigEndian(data[41..]);
            var flag = 43 + 2 * strips;
            if (strips == 0 || flag >= data.Length || data[flag] != 1)
            {
                throw new InvalidDataException("Invalid Skyrim Xbox static strip table.");
            }
            long points = 0, storedTriangles = 0;
            for (var strip = 0; strip < strips; strip++)
            {
                var length = BinaryPrimitives.ReadUInt16BigEndian(data[(43 + strip * 2)..]);
                points += length;
                storedTriangles += Math.Max(0, length - 2);
            }
            if (storedTriangles != triangles || data.Length != flag + 1L + 2L * points)
            {
                throw new InvalidDataException("Invalid Skyrim Xbox static strip counts.");
            }
            ValidateIndices(data[(flag + 1)..], packedVertices);
            return;
        }

        var indexCount = 3 * triangles;
        var groupsOffset = 46 + 2 * indexCount;
        if (data.Length < groupsOffset + 2 || BinaryPrimitives.ReadUInt32BigEndian(data[41..]) != indexCount ||
            data[45] != 1)
        {
            throw new InvalidDataException("Invalid Skyrim Xbox static triangle list.");
        }
        ValidateIndices(data[46..groupsOffset], packedVertices);
        var groups = BinaryPrimitives.ReadUInt16BigEndian(data[groupsOffset..]);
        var at = groupsOffset + 2;
        for (var group = 0; group < groups; group++)
        {
            if (at > data.Length - 2)
            {
                throw new InvalidDataException("Truncated Skyrim Xbox static match group.");
            }
            var bytes = 2 * BinaryPrimitives.ReadUInt16BigEndian(data[at..]);
            at += 2;
            if (at > data.Length - bytes)
            {
                throw new InvalidDataException("Invalid Skyrim Xbox static match group size.");
            }
            ValidateIndices(data.Slice(at, bytes), packedVertices);
            at += bytes;
        }
        if (at != data.Length)
        {
            throw new InvalidDataException("Unexpected Skyrim Xbox static triangle data.");
        }

        static void ValidateIndices(ReadOnlySpan<byte> indices, int vertices)
        {
            for (var i = 0; i < indices.Length; i += 2)
            {
                if (BinaryPrimitives.ReadUInt16BigEndian(indices[i..]) >= vertices)
                {
                    throw new InvalidDataException("Skyrim Xbox static index exceeds the vertex count.");
                }
            }
        }
    }

    /// <summary>
    ///     The rows of a local vertex buffer that its skin partitions own, first to last. A shape can have vertices
    ///     that no partition maps, so that nothing draws them: the buffer holds no values for them (they are written as
    ///     0), and rows after the mapped ones hold what the builder's memory held. The PC files of those shapes leave
    ///     the very same vertices out of their maps (102 shapes in 86 models of Skyrim's discs).
    /// </summary>
    private static int MappedSkyrimRows(int geometry, ushort packedRows, ushort shapeCount,
        NifSkinPartitionExpander.SkinPartitionData skin)
    {
        var mappedRows = skin.Partitions.Sum(part => part.VertexMap.Length);
        if (mappedRows > packedRows)
        {
            throw new InvalidDataException($"Incomplete Skyrim Xbox vertex buffer at geometry block {geometry}: " +
                $"{mappedRows} mapped rows for {packedRows} packed rows.");
        }

        if (skin.Partitions.Any(part => part.VertexMap.Any(vertex => vertex >= shapeCount)))
        {
            throw new InvalidDataException("Skyrim Xbox partition vertex exceeds the shape vertex count.");
        }

        return mappedRows;
    }

    private void ValidateSkyrimGeometry(byte[] data, BlockInfo block)
    {
        var pos = block.DataOffset;
        // Only the empty, CRC-bearing NiTriShapeData with topology supplied by a skin partition is verified.
        if (block.TypeName != "NiTriShapeData" || block.Size != 48 || data[pos + 8] != 0 ||
            BinaryUtils.ReadUInt16BE(data, pos + 9) != 0 || data[pos + 15] != 0 || data[pos + 32] != 0 ||
            data[pos + 45] != 0 || BinaryUtils.ReadUInt16BE(data, pos + 46) != 0 ||
            !_state.GeometryToSkinPartition.TryGetValue(block.Index, out var partition) ||
            !_state.VertexMaps.TryGetValue(partition, out var map) ||
            !_state.SkinPartitionTriangles.TryGetValue(partition, out var faces) || faces.Length / 3 > ushort.MaxValue)
        {
            throw new InvalidDataException("Unsupported Skyrim Xbox packed shape or partition linkage.");
        }
        var count = BinaryUtils.ReadUInt16BE(data, pos + 4);
        if (_state.SkyrimXboxGlobalPartitions.ContainsKey(partition) && map.Distinct().Count() != count)
        {
            throw new InvalidDataException($"Incomplete Skyrim Xbox partition map at geometry block {block.Index}.");
        }
        if (faces.Any(index => index >= count))
        {
            throw new InvalidDataException($"Skyrim Xbox face index exceeds the vertex count at geometry block {block.Index}.");
        }
    }

    /// <summary>
    ///     Find hkPackedNiTriStripsData blocks with compressed vertices that need expansion.
    /// </summary>
    internal void FindHavokExpansions(byte[] data, NifInfo info)
    {
        foreach (var block in info.Blocks)
        {
            if (block.TypeName == "hkPackedNiTriStripsData")
            {
                var expansion = NifRefFinders.ParseHavokBlock(data, block, info.IsBigEndian);
                if (expansion != null)
                {
                    _state.HavokExpansions[block.Index] = expansion;

                    Log.Debug(
                        $"  Block {block.Index}: hkPackedNiTriStripsData -> expand from {expansion.OriginalSize} to {expansion.NewSize} bytes ({expansion.NumVertices} vertices)");
                }
            }
        }
    }

    /// <summary>
    ///     Find NiSkinPartition blocks that need bone weights/indices expansion.
    /// </summary>
    internal void FindSkinPartitionExpansions(byte[] data, NifInfo info)
    {
        // Build mapping from NiSkinPartition block index -> packed geometry data
        foreach (var kvp in _state.GeometryExpansions)
        {
            var geomBlockIndex = kvp.Key;
            var packedBlockIndex = kvp.Value.PackedBlockIndex;

            if (!_state.GeometryToSkinPartition.TryGetValue(geomBlockIndex, out var skinPartitionIndex))
            {
                continue;
            }

            if (!_state.PackedGeometryByBlock.TryGetValue(packedBlockIndex, out var packedData))
            {
                continue;
            }

            if (packedData is { BoneIndices: not null, BoneWeights: not null } && !packedData.IsSkyrimXboxPackedSkin)
            {
                if (_state.SkinPartitionToPackedData.TryGetValue(skinPartitionIndex, out var previous) && previous.IsSkyrimXboxPackedSkin)
                {
                    throw new InvalidDataException("Skyrim Xbox skin partition has conflicting packed streams.");
                }
                _state.SkinPartitionToPackedData[skinPartitionIndex] = packedData;
            }
        }

        // Find all NiSkinPartition blocks that need expansion
        foreach (var block in info.Blocks.Where(b => b.TypeName == "NiSkinPartition"))
        {
            if (!_state.SkinPartitionToPackedData.TryGetValue(block.Index, out var partitionPackedData))
            {
                continue;
            }

            var skinData = _state.SkyrimXboxGlobalPartitions.GetValueOrDefault(block.Index) ?? NifSkinPartitionExpander.Parse(
                data,
                block.DataOffset,
                block.Size,
                info.IsBigEndian,
                info.BsVersion);
            if (partitionPackedData.IsSkyrimXboxPackedSkin)
            {
                if (skinData is null)
                {
                    throw new InvalidDataException("Invalid Skyrim Xbox packed skin partition.");
                }
                foreach (var partition in skinData.Partitions)
                {
                    if (partition.Triangles is not { } faces)
                    {
                        continue;
                    }
                    foreach (var vertex in faces)
                    {
                        if (vertex >= partition.NumVertices)
                        {
                            throw new InvalidDataException("Skyrim Xbox face exceeds its partition vertex map.");
                        }
                    }
                }
                ValidateSkyrimPalette(skinData, partitionPackedData);
            }
            if (skinData == null)
            {
                continue;
            }

            var newSize = NifSkinPartitionExpander.CalculateExpandedSize(skinData);
            var sizeIncrease = newSize - block.Size;

            if (sizeIncrease > 0)
            {
                _state.SkinPartitionExpansions[block.Index] = new SkinPartitionExpansion
                {
                    BlockIndex = block.Index,
                    OriginalSize = block.Size,
                    NewSize = newSize,
                    ParsedData = skinData
                };

                Log.Debug(
                    $"  Block {block.Index}: NiSkinPartition -> expand from {block.Size} to {newSize} bytes (+{sizeIncrease} for bone weights/indices)");
            }
        }
    }

    /// <summary>Checks the original Xbox packed rows against each partition's local bone palette.</summary>
    internal static void ValidateSkyrimPalette(NifSkinPartitionExpander.SkinPartitionData skin, PackedGeometryData packed)
    {
        var firstRowByVertex = new Dictionary<ushort, (int Row, ushort[] Palette)>();
        var first = 0;
        foreach (var part in skin.Partitions)
        {
            if (part.NumWeightsPerVertex != 4 || part.HasVertexWeights || part.HasBoneIndices || !part.HasFaces ||
                !part.HasVertexMap || part.NumStrips != 0 || first + part.NumVertices > packed.NumVertices)
            {
                throw new InvalidDataException("Unsupported Skyrim Xbox partition storage.");
            }
            for (var row = first; row < first + part.NumVertices; row++)
            {
                var total = 0f;
                for (var channel = row * 4; channel < row * 4 + 4; channel++)
                {
                    var weight = packed.BoneWeights![channel];
                    if (weight > 0 && packed.BoneIndices![channel] >= part.NumBones)
                    {
                        throw new InvalidDataException("Skyrim Xbox packed skin palette index is out of range.");
                    }
                    total += weight;
                }
                if (MathF.Abs(total - 1f) > 0.002f)
                {
                    throw new InvalidDataException("Invalid Skyrim Xbox packed skin weight sum.");
                }

                // The converted shape has only one row per shape vertex, even across different partitions.
                var vertex = part.VertexMap[row - first];
                if (!firstRowByVertex.TryAdd(vertex, (row, part.Bones)))
                {
                    var previous = firstRowByVertex[vertex];
                    if (!SameGlobalWeights(previous.Row, previous.Palette, row, part.Bones))
                    {
                        throw new InvalidDataException($"Conflicting Skyrim Xbox skin weights for shared vertex {vertex}.");
                    }
                    if (!SameRow(packed.Positions, 3, previous.Row, row) || !SameRow(packed.Normals, 3, previous.Row, row) ||
                        !SameRow(packed.Tangents, 3, previous.Row, row) || !SameRow(packed.Bitangents, 3, previous.Row, row) ||
                        !SameRow(packed.UVs, 2, previous.Row, row) || !SameRow(packed.VertexColors, 4, previous.Row, row))
                    {
                        throw new InvalidDataException($"Conflicting Skyrim Xbox vertex attributes for shared vertex {vertex}.");
                    }
                }
            }
            first += part.NumVertices;
        }
        if (first != packed.NumVertices)
        {
            throw new InvalidDataException("Incomplete Skyrim Xbox packed skin partitions.");
        }

        static bool SameRow<T>(T[]? channel, int width, int left, int right) where T : IEquatable<T> =>
            channel is null || channel.AsSpan(left * width, width).SequenceEqual(channel.AsSpan(right * width, width));

        bool SameGlobalWeights(int leftRow, ushort[] leftPalette, int rightRow, ushort[] rightPalette)
        {
            // Each input is an exact binary16 value. Accumulate by global bone in double so slot order,
            // multiple slots for the same bone and unused indices do not affect the comparison.
            var differences = new Dictionary<ushort, double>(8);
            AddWeights(leftRow, leftPalette, 1);
            AddWeights(rightRow, rightPalette, -1);
            return differences.Values.All(difference => difference == 0);

            void AddWeights(int row, ushort[] palette, int sign)
            {
                for (var slot = row * 4; slot < row * 4 + 4; slot++)
                {
                    var weight = packed.BoneWeights![slot];
                    if (weight == 0)
                    {
                        continue;
                    }
                    var bone = palette[packed.BoneIndices![slot]];
                    differences[bone] = differences.GetValueOrDefault(bone) + sign * (double)weight;
                }
            }
        }
    }

    /// <summary>
    ///     Find NiSkinData blocks that need vertex weight expansion from packed geometry data.
    /// </summary>
    internal void FindSkinDataExpansions(byte[] data, NifInfo info)
    {
        Log.Debug(
            $"  FindSkinDataExpansions: {_state.GeometryExpansions.Count} geometry expansions, " +
            $"{_state.GeometryToSkinData.Count} geom->skinData mappings, " +
            $"{_state.VertexMaps.Count} vertex maps");

        var expansionsFound = 0;

        // For each geometry block with packed data, find its NiSkinData block
        foreach (var kvp in _state.GeometryExpansions)
        {
            var geomBlockIndex = kvp.Key;
            var packedBlockIndex = kvp.Value.PackedBlockIndex;

            if (!_state.GeometryToSkinData.TryGetValue(geomBlockIndex, out var skinDataIndex))
            {
                Log.Debug($"    Geom block {geomBlockIndex}: no GeometryToSkinData mapping, skipping");
                continue;
            }

            if (!_state.PackedGeometryByBlock.TryGetValue(packedBlockIndex, out var packedData))
            {
                Log.Debug($"    Geom block {geomBlockIndex}: packed block {packedBlockIndex} not found, skipping");
                continue;
            }

            if (packedData is not { BoneIndices: not null, BoneWeights: not null })
            {
                Log.Debug(
                    $"    Geom block {geomBlockIndex}: packed data has no bone data (BoneIndices={packedData.BoneIndices != null}, BoneWeights={packedData.BoneWeights != null}), skipping");
                continue;
            }

            // Find the NiSkinData block
            var skinDataBlock = info.Blocks.FirstOrDefault(b => b.Index == skinDataIndex);
            if (skinDataBlock?.TypeName != "NiSkinData")
            {
                Log.Debug(
                    $"    Geom block {geomBlockIndex}: skinData ref {skinDataIndex} is not NiSkinData (type={skinDataBlock?.TypeName}), skipping");
                continue;
            }

            // Skip if already has vertex weights (already expanded)
            // Parse the NiSkinData block
            var skinData = NifSkinDataExpander.Parse(data, skinDataBlock.DataOffset, skinDataBlock.Size,
                info.IsBigEndian);
            if (skinData == null)
            {
                Log.Debug($"    Geom block {geomBlockIndex}: NiSkinData parse failed, skipping");
                continue;
            }

            Log.Debug(
                $"    Geom block {geomBlockIndex}: NiSkinData block {skinDataBlock.Index} - {skinData.NumBones} bones, HasVertexWeights={skinData.OriginalHasVertexWeights}, size={skinDataBlock.Size}");

            if (skinData.OriginalHasVertexWeights)
            {
                Log.Debug(
                    $"  Block {skinDataBlock.Index}: NiSkinData already has vertex weights, skipping expansion");
                continue;
            }

            // Look up vertex map and partition data for bone index mapping
            ushort[]? vertexMap = null;
            List<NifSkinPartitionExpander.PartitionInfo>? partitions = null;
            if (_state.GeometryToSkinPartition.TryGetValue(geomBlockIndex, out var skinPartIdx))
            {
                _state.VertexMaps.TryGetValue(skinPartIdx, out vertexMap);
                if (_state.SkyrimXboxGlobalPartitions.ContainsKey(skinPartIdx))
                {
                    packedData = _state.SkinPartitionToPackedData[skinPartIdx];
                }

                // Parse the NiSkinPartition to get per-partition Bones[] arrays
                // Needed to map partition-local bone indices → global bone indices
                var skinPartBlock = info.Blocks.FirstOrDefault(b => b.Index == skinPartIdx);
                if (skinPartBlock != null)
                {
                    var skinPartData = NifSkinPartitionExpander.Parse(
                        data,
                        skinPartBlock.DataOffset,
                        skinPartBlock.Size,
                        info.IsBigEndian,
                        info.BsVersion);
                    partitions = skinPartData?.Partitions;
                }

                Log.Debug(
                    $"    Geom block {geomBlockIndex}: skinPartition={skinPartIdx}, vertexMap={vertexMap?.Length ?? -1}, partitions={partitions?.Count ?? 0}, packedVerts={packedData.NumVertices}");
            }
            else
            {
                Log.Debug($"    Geom block {geomBlockIndex}: no skin partition mapping, using raw indices");
            }

            // Populate per-bone weights from packed data
            // Partition info is needed to map partition-local bone indices to global
            NifSkinDataExpander.PopulateWeightsFromPackedData(skinData, packedData, vertexMap, partitions);

            // Calculate expanded size
            var newSize = NifSkinDataExpander.CalculateExpandedSize(skinData);
            var sizeIncrease = newSize - skinDataBlock.Size;

            if (sizeIncrease > 0)
            {
                _state.SkinDataExpansions[skinDataBlock.Index] = new SkinDataExpansion
                {
                    BlockIndex = skinDataBlock.Index,
                    OriginalSize = skinDataBlock.Size,
                    NewSize = newSize,
                    ParsedData = skinData
                };

                Log.Debug(
                    $"  Block {skinDataBlock.Index}: NiSkinData -> expand from {skinDataBlock.Size} to {newSize} bytes (+{sizeIncrease} for vertex weights)");
                expansionsFound++;
            }
            else
            {
                Log.Debug(
                    $"    Geom block {geomBlockIndex}: NiSkinData expansion size increase is {sizeIncrease}, skipping");
            }
        }

        Log.Debug($"  FindSkinDataExpansions complete: {expansionsFound} expansions found");
    }

    /// <summary>
    ///     Parse a geometry block to find its Additional Data block reference.
    /// </summary>
    private static int ParseAdditionalDataRef(byte[] data, BlockInfo block)
    {
        var pos = block.DataOffset;
        var end = block.DataOffset + block.Size;

        // GroupId (int)
        pos += 4;

        // NumVertices (ushort)
        if (pos + 2 > end)
        {
            return -1;
        }

        var numVertices = BinaryUtils.ReadUInt16BE(data, pos);
        pos += 2;

        // KeepFlags, CompressFlags (bytes)
        pos += 2;

        // HasVertices (bool as byte)
        if (pos + 1 > end)
        {
            return -1;
        }

        var hasVertices = data[pos++];
        if (hasVertices != 0)
        {
            pos += numVertices * 12; // Vector3 * numVerts
        }

        // BSDataFlags (ushort)
        if (pos + 2 > end)
        {
            return -1;
        }

        var bsDataFlags = BinaryUtils.ReadUInt16BE(data, pos);
        pos += 2;

        // HasNormals (bool)
        if (pos + 1 > end)
        {
            return -1;
        }

        var hasNormals = data[pos++];
        if (hasNormals != 0)
        {
            pos += numVertices * 12; // Normals
            if ((bsDataFlags & 4096) != 0)
            {
                pos += numVertices * 24; // Tangents + Bitangents
            }
        }

        // BoundingSphere (16 bytes)
        pos += 16;

        // HasVertexColors (bool)
        if (pos + 1 > end)
        {
            return -1;
        }

        var hasVertexColors = data[pos++];
        if (hasVertexColors != 0)
        {
            pos += numVertices * 16; // Color4 * numVerts
        }

        // UV Sets based on BSDataFlags bit 0
        var numUVSets = bsDataFlags & 1;
        if (numUVSets != 0)
        {
            pos += numVertices * 8; // TexCoord * numVerts
        }

        // ConsistencyFlags (ushort)
        pos += 2;

        // AdditionalData (Ref = int)
        if (pos + 4 > end)
        {
            return -1;
        }

        var additionalDataRef = BinaryUtils.ReadInt32BE(data, pos);

        return additionalDataRef;
    }

    // ───────────────────────────────────────────────────────────────
    //  Delegated to NifDiscoveryValidator
    // ───────────────────────────────────────────────────────────────

    /// <summary>
    ///     Extract vertex maps from NiSkinPartition blocks for skinned meshes.
    /// </summary>
    internal void ExtractVertexMaps(byte[] data, NifInfo info)
    {
        NifDiscoveryValidator.ExtractVertexMaps(_state, data, info);
    }

    /// <summary>
    ///     Update geometry expansion sizes to account for triangle data from NiSkinPartition.
    ///     Only applies to NiTriShapeData blocks - NiTriStripsData keeps its strip format.
    /// </summary>
    internal void UpdateGeometryExpansionsWithTriangles()
    {
        NifDiscoveryValidator.UpdateGeometryExpansionsWithTriangles(_state);
    }

    /// <summary>
    ///     Extract triangle strips from NiTriStripsData blocks that have HasPoints=1.
    /// </summary>
    internal void ExtractNiTriStripsDataTriangles(byte[] data, NifInfo info)
    {
        NifDiscoveryValidator.ExtractNiTriStripsDataTriangles(_state, data, info);
    }
}
