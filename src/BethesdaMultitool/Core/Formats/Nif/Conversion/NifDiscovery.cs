// NIF converter - Discovery phase
// Combines parsing, triangle extraction, and geometry calculation methods
// that populate NifConversionState before the output-writing phase.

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
        Dictionary<int, int>? skyrimPartitions = null;
        if (platform == NifPackedPlatform.X360 && NifSkyrimXboxPackedSkin.IsOriginalConsole(info) &&
            info.Blocks.Any(block => block.TypeName == "BSPackedAdditionalGeometryData"))
            skyrimPartitions = FindSkyrimPackedOwners(data, info);
        foreach (var block in info.Blocks)
        {
            if (block.TypeName == "BSPackedAdditionalGeometryData")
            {
                _state.BlocksToStrip.Add(block.Index);

                PackedGeometryData? packedData;
                if (skyrimPartitions is not null && skyrimPartitions.TryGetValue(block.Index, out var partition))
                {
                    packedData = NifSkyrimXboxPackedSkin.Read(data.AsSpan(block.DataOffset, block.Size));
                    if (!_state.SkinPartitionToPackedData.TryAdd(partition, packedData))
                        throw new InvalidDataException("Skyrim Xbox skin partition has multiple packed owners.");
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
    }

    private Dictionary<int, int> FindSkyrimPackedOwners(byte[] data, NifInfo info)
    {
        var packedToPartition = new Dictionary<int, int>();
        foreach (var shape in info.Blocks.Where(block => block.TypeName == "NiTriShape"))
        {
            var geometry = NifSceneGraphBlockReader.ParseShapeDataRef(data, shape, info.BsVersion, info.BinaryVersion, true);
            var instance = NifSceneGraphBlockReader.ParseShapeSkinInstanceRef(data, shape, info.BsVersion, info.BinaryVersion, true);
            if (info.GetBlockTypeName(geometry) != "NiTriShapeData" ||
                info.GetBlockTypeName(instance) != "NiSkinInstance")
                continue;

            var packed = NifSceneGraphBlockReader.ParseGeometryAdditionalDataRef(
                data, info.Blocks[geometry], info.BsVersion, info.BinaryVersion, true);
            if (info.GetBlockTypeName(packed) != "BSPackedAdditionalGeometryData")
                continue;
            var payload = info.Blocks[packed];
            if (!NifSkyrimXboxPackedSkin.MatchesChannels(data.AsSpan(payload.DataOffset, payload.Size)))
                continue;

            var skin = info.Blocks[instance];
            if (skin.Size < 16)
                throw new InvalidDataException("Truncated Skyrim Xbox packed skin instance.");
            var skinData = BinaryUtils.ReadInt32BE(data, skin.DataOffset);
            var partition = BinaryUtils.ReadInt32BE(data, skin.DataOffset + 4);
            if (info.GetBlockTypeName(skinData) != "NiSkinData" || info.GetBlockTypeName(partition) != "NiSkinPartition")
                throw new InvalidDataException("Incomplete Skyrim Xbox packed skin linkage.");
            if (!packedToPartition.TryAdd(packed, partition) || !_state.SkyrimXboxGeometryToPacked.TryAdd(geometry, packed))
                throw new InvalidDataException("Skyrim Xbox packed skin has ambiguous geometry owners.");
            _state.SkyrimXboxShapeBlocks.Add(shape.Index);
            _state.GeometryToSkinPartition.Add(geometry, partition);
            _state.GeometryToSkinData.Add(geometry, skinData);
        }
        return packedToPartition;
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
                additionalDataRef = ParseAdditionalDataRef(data, block);

            if (additionalDataRef >= 0 &&
                _state.PackedGeometryByBlock.TryGetValue(additionalDataRef, out var packedData) &&
                packedData.IsSkyrimXboxPackedSkin == skyrimPacked)
            {
                // Check if this is a skinned mesh - affects vertex color handling
                var isSkinned = _state.GeometryToSkinPartition.ContainsKey(block.Index);

                // Calculate size increase needed for expanded geometry
                if (skyrimPacked)
                    ValidateSkyrimGeometry(data, block, packedData);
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

    private void ValidateSkyrimGeometry(byte[] data, BlockInfo block, PackedGeometryData packed)
    {
        var pos = block.DataOffset;
        // Only the empty, CRC-bearing NiTriShapeData with topology supplied by a skin partition is verified.
        if (block.TypeName != "NiTriShapeData" || block.Size != 48 || data[pos + 8] != 0 ||
            BinaryUtils.ReadUInt16BE(data, pos + 9) != 0 || data[pos + 15] != 0 || data[pos + 32] != 0 ||
            data[pos + 45] != 0 || BinaryUtils.ReadUInt16BE(data, pos + 46) != 0 ||
            !_state.GeometryToSkinPartition.TryGetValue(block.Index, out var partition) ||
            !_state.VertexMaps.TryGetValue(partition, out var map) || map.Length != packed.NumVertices ||
            !_state.SkinPartitionTriangles.TryGetValue(partition, out var faces) || faces.Length / 3 > ushort.MaxValue)
            throw new InvalidDataException("Unsupported Skyrim Xbox packed shape or partition linkage.");
        var count = BinaryUtils.ReadUInt16BE(data, pos + 4);
        var covered = new bool[count];
        foreach (var index in map)
        {
            if (index >= count)
                throw new InvalidDataException("Skyrim Xbox partition vertex exceeds the shape vertex count.");
            covered[index] = true;
        }
        if (covered.Contains(false) || faces.Any(index => index >= count))
            throw new InvalidDataException("Incomplete Skyrim Xbox partition vertex map or topology.");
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

            if (packedData is { BoneIndices: not null, BoneWeights: not null })
            {
                if (_state.SkinPartitionToPackedData.TryGetValue(skinPartitionIndex, out var previous) &&
                    !ReferenceEquals(previous, packedData) && (previous.IsSkyrimXboxPackedSkin || packedData.IsSkyrimXboxPackedSkin))
                    throw new InvalidDataException("Skyrim Xbox skin partition has conflicting packed streams.");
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

            var skinData = NifSkinPartitionExpander.Parse(
                data,
                block.DataOffset,
                block.Size,
                info.IsBigEndian,
                info.BsVersion);
            if (partitionPackedData.IsSkyrimXboxPackedSkin)
            {
                if (skinData is null)
                    throw new InvalidDataException("Invalid Skyrim Xbox packed skin partition.");
                foreach (var partition in skinData.Partitions)
                {
                    if (partition.Triangles is not { } faces) continue;
                    foreach (var vertex in faces)
                        if (vertex >= partition.NumVertices)
                            throw new InvalidDataException("Skyrim Xbox face exceeds its partition vertex map.");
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
                throw new InvalidDataException("Unsupported Skyrim Xbox partition storage.");
            for (var row = first; row < first + part.NumVertices; row++)
            {
                var total = 0f;
                for (var channel = row * 4; channel < row * 4 + 4; channel++)
                {
                    var weight = packed.BoneWeights![channel];
                    if (weight > 0 && packed.BoneIndices![channel] >= part.NumBones)
                        throw new InvalidDataException("Skyrim Xbox packed skin palette index is out of range.");
                    total += weight;
                }
                if (MathF.Abs(total - 1f) > 0.002f)
                    throw new InvalidDataException("Invalid Skyrim Xbox packed skin weight sum.");

                // The viewer stores one influence list per shape vertex, even when two partitions use it.
                var vertex = part.VertexMap[row - first];
                if (!firstRowByVertex.TryAdd(vertex, (row, part.Bones)))
                {
                    var previous = firstRowByVertex[vertex];
                    if (!SameGlobalWeights(previous.Row, previous.Palette, row, part.Bones))
                        throw new InvalidDataException($"Conflicting Skyrim Xbox skin weights for shared vertex {vertex}.");
                }
            }
            first += part.NumVertices;
        }
        if (first != packed.NumVertices)
            throw new InvalidDataException("Incomplete Skyrim Xbox packed skin partitions.");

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
                    if (weight == 0) continue;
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
