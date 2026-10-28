using BethesdaMultitool.Core.Formats.Bsa.Index;
using System.Buffers.Binary;
using BethesdaMultitool.Core.Compression;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;

namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>
///     The Arena half of the asset browser's 3D LEVEL pane: recognises a <c>.MIF</c> by its
///     <c>MHDR</c> tag and a compressed <c>.RMD</c> by its word-RLE tiling, assembles the map's
///     starting level or the wilderness chunk through <see cref="ArenaSceneAssembler" /> and hands
///     the viewer the level's art as generated textures — the same route
///     <c>classic level export</c> takes to a GLB, so the two cannot disagree on geometry.
///     <para>
///         ⚠ An <c>.RMD</c> has no magic. Its first word is the uncompressed length in words, or, on
///         the four raw city quarters, already the first floor voxel; so a compressed chunk is claimed
///         only by <see cref="IsCompressedRmd" />, a content probe with a stated near miss, and the raw
///         form is deliberately NOT claimed here (its reader has no rule beyond a zero word and the
///         24,576-byte length, which any zero-led file of that size satisfies). WILD001 to WILD004 open
///         in the 2D pane and export through the CLI, as every <c>.RMD</c> did until 2026-10-09.
///     </para>
/// </summary>
internal static class ArenaLevelPreview
{
    /// <summary>The word count every compressed <c>.RMD</c> declares: three 64 x 64 layers of u16.</summary>
    public const int RmdWordCount = ArenaRmdFile.UncompressedFileLength / 2;

    /// <summary>True when the bytes open with a .MIF header.</summary>
    public static bool IsMif(ReadOnlySpan<byte> data)
    {
        return data.Length >= 4 && data[..4].SequenceEqual("MHDR"u8);
    }

    /// <summary>
    ///     True when the bytes are a compressed <c>.RMD</c> wilderness chunk: the count word declares
    ///     <see cref="RmdWordCount" /> (12,288) words, and the word-RLE packets after it reach exactly that
    ///     count with no zero header, no overrun and no truncation
    ///     (<see cref="RleCodec.TryMeasureWords" />, the grammar <see cref="ArenaRmdFile.Parse" /> decodes by).
    ///     <para>
    ///         The near miss: a same-size file opening with any other word fails on the count alone, and one
    ///         opening with 12,288 must then carry a packet stream that lands exactly on the 12,288th word.
    ///         Measured on the retail GLOBAL.BSA (2026-10-09, read-only Python over the raw bytes): all 66
    ///         compressed chunks pass; 0 of 13,200 random same-size payloads with the count word forced to
    ///         12,288 pass; 0 of 264 constant-filled payloads (0x00, 0xFF, 0x01, 0x80) pass; 1,263 of 3,300
    ///         single-byte corruptions of retail streams are rejected (the rest land inside a literal run,
    ///         which no grammar can see); and no other entry of the archive opens with 12,288.
    ///     </para>
    ///     <para>
    ///         ⚠ The probe does NOT require the packets to consume the payload exactly: 7 of the 66 retail
    ///         chunks carry 2 to 458 bytes after their last packet (WILD032, 043, 044, 045, 047, 049, 051), so
    ///         an exact-tiling gate would refuse shipped files. <see cref="ArenaRmdFile.Parse" /> ignores the
    ///         tail too.
    ///     </para>
    /// </summary>
    public static bool IsCompressedRmd(ReadOnlySpan<byte> data)
    {
        // Two bytes of count word and at least one packet header.
        if (data.Length < 4)
        {
            return false;
        }

        return BinaryPrimitives.ReadUInt16LittleEndian(data) == RmdWordCount
               && RleCodec.TryMeasureWords(data[2..], RmdWordCount, out _);
    }

    /// <summary>
    ///     The level a map is previewed at: the one the player enters on
    ///     (<see cref="ArenaMifFile.StartingLevelIndex" />), clamped into the levels the file carries, or 0
    ///     for a map with none. The 3D level pane (<see cref="Assemble" />) and the 2D Maps pane
    ///     (<c>AssetLevel2DSource</c>) both ask here, so the two show the same level.
    /// </summary>
    /// <param name="map">The parsed map.</param>
    /// <returns>An index into <see cref="ArenaMifFile.Levels" />, or 0 when it is empty.</returns>
    public static int PreviewLevelIndex(ArenaMifFile map)
    {
        ArgumentNullException.ThrowIfNull(map);

        return map.Levels.Count == 0 ? 0 : Math.Clamp(map.StartingLevelIndex, 0, map.Levels.Count - 1);
    }

    /// <summary>
    ///     Assembles a map's starting level or a compressed wilderness chunk and resolves its textures,
    ///     or returns an empty list when the install cannot be found beside <paramref name="meshDirectory" />.
    ///     A chunk is textured through the wilderness default <see cref="ArenaLevelLibrary.DefaultWildernessInf" />,
    ///     the .INF <c>classic level export</c> resolves an <c>.RMD</c> through (<c>ArenaLevelCommandSupport</c>).
    /// </summary>
    /// <param name="bytes">The .MIF or compressed .RMD payload.</param>
    /// <param name="name">The entry or file name, for labels.</param>
    /// <param name="meshDirectory">The directory the browser hands over — the opened source's parent.</param>
    /// <param name="generated">Receives the RGBA textures the scene must register, keyed by viewer path.</param>
    /// <param name="textureFor">Material (archive, record) → registered texture; null when untextured.</param>
    public static IReadOnlyList<XnGineMeshInstance> Assemble(
        IArchiveOpener archiveOpener, byte[] bytes, string name, string meshDirectory,
        Dictionary<string, DecodedTexture> generated, out Func<int, int, XnGineViewerTexture?>? textureFor)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(archiveOpener);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(meshDirectory);
        ArgumentNullException.ThrowIfNull(generated);

        textureFor = null;
        var stem = Path.GetFileNameWithoutExtension(name).ToUpperInvariant();
        ArenaLevelPlanes planes;
        ArenaMapKind kind;
        string? infoName;
        string label;
        if (IsCompressedRmd(bytes))
        {
            planes = ArenaLevelPlanes.FromRmd(ArenaRmdFile.Parse(bytes, name));
            kind = ArenaMapKind.Wilderness;
            infoName = null;
            label = stem;
        }
        else
        {
            var map = ArenaMifFile.Parse(bytes, name);
            if (map.Levels.Count == 0)
            {
                return [];
            }

            var levelIndex = PreviewLevelIndex(map);
            var level = map.Levels[levelIndex];
            planes = ArenaLevelPlanes.FromMifLevel(level);
            kind = ArenaLevelLibrary.KindOf(level);
            infoName = level.InfoFile;
            label = map.Levels.Count == 1 ? stem : $"{stem}_L{levelIndex:D2}";
        }

        return AssembleLevel(archiveOpener, planes, kind, infoName, label, meshDirectory, generated, out textureFor);
    }

    /// <summary>
    ///     Builds one level's planes and resolves its art through the install found near
    ///     <paramref name="meshDirectory" />, the one route both file kinds take.
    /// </summary>
    private static IReadOnlyList<XnGineMeshInstance> AssembleLevel(
        IArchiveOpener archiveOpener, ArenaLevelPlanes planes, ArenaMapKind kind, string? infoName, string label, string meshDirectory,
        Dictionary<string, DecodedTexture> generated, out Func<int, int, XnGineViewerTexture?>? textureFor)
    {
        textureFor = null;
        var root = ArenaLevelLibrary.FindDataRootNear(meshDirectory);
        if (root is null)
        {
            // No install, no .INF: authored art is unresolved, but the declared black roof needs neither.
            var bare = ArenaInfVoxelTextures.FromInf(ArenaInfFile.ParseText(string.Empty, "NONE.INF"));
            var bareAssembly = ArenaSceneAssembler.Assemble(planes, bare, kind, label);
            var bareLookup = new Dictionary<(int Archive, int Record), XnGineViewerTexture>();
            AddUndefinedRoofTexture(bareAssembly, generated, bareLookup);
            if (bareLookup.Count > 0)
            {
                textureFor = (archive, record) => bareLookup.GetValueOrDefault((archive, record));
            }

            return bareAssembly.Instances;
        }

        using var library = ArenaLevelLibrary.Open(archiveOpener, root);
        var textures = library.ResolveTextures(infoName, kind, null, out _)
                       ?? ArenaInfVoxelTextures.FromInf(ArenaInfFile.ParseText(string.Empty, "NONE.INF"));
        var assembly = ArenaSceneAssembler.Assemble(planes, textures, kind, label,
            waterLines: library.WaterLinesFor(textures));
        if (assembly.Instances.Count == 0)
        {
            return [];
        }

        // Resolved EAGERLY: the library (and its archive) is disposed when this returns, and the
        // adapter asks for textures afterwards.
        var lookup = new Dictionary<(int Archive, int Record), XnGineViewerTexture>();
        AddUndefinedRoofTexture(assembly, generated, lookup);
        foreach (var slotIndex in assembly.UsedSlots)
        {
            var slot = textures.Slots[slotIndex];
            var path = ArenaLevelLibrary.ViewerTexturePathFor(slot);
            if (!generated.TryGetValue(path, out var texture))
            {
                texture = library.ResolveDecoded(slot.FileName, slot.SetIndex);
                if (texture is null)
                {
                    continue;
                }

                generated[path] = texture;
            }

            lookup[(ArenaSceneAssembler.TextureArchive, slotIndex)] = new XnGineViewerTexture(path, texture.Width, texture.Height);
        }

        // The faces ACD.EXE draws with palette index 0 transparent: transparent walls, edge plates, doors, platform sides.
        foreach (var slotIndex in assembly.UsedKeyedSlots)
        {
            var slot = textures.Slots[slotIndex];
            var path = ArenaLevelLibrary.ViewerTexturePathFor(slot, keyed: true);
            if (!generated.TryGetValue(path, out var texture))
            {
                texture = library.ResolveDecoded(slot.FileName, slot.SetIndex, keyed: true);
                if (texture is null)
                {
                    continue;
                }

                generated[path] = texture;
            }

            lookup[(ArenaSceneAssembler.TextureArchive, ArenaSceneAssembler.KeyedRecordBase + slotIndex)] =
                new XnGineViewerTexture(path, texture.Width, texture.Height);
        }

        // The chasm surfaces (ArenaChasmSurfaces), in the form a repeating sampler draws as the scene readers do.
        foreach (var record in assembly.UsedSurfaces)
        {
            var path = ArenaLevelLibrary.ViewerSurfacePathFor(record);
            if (!generated.TryGetValue(path, out var texture))
            {
                texture = library.ResolveChasmSurface(record);
                if (texture is null)
                {
                    continue;
                }

                generated[path] = texture;
            }

            lookup[(ArenaSceneAssembler.TextureArchive, record)] = new XnGineViewerTexture(path, texture.Width, texture.Height);
        }

        textureFor = (archive, record) => lookup.GetValueOrDefault((archive, record));
        return assembly.Instances;
    }

    /// <summary>Registers only existing undefined roof faces under the explicit presentation identity.</summary>
    private static void AddUndefinedRoofTexture(ArenaSceneAssembly assembly,
        Dictionary<string, DecodedTexture> generated,
        Dictionary<(int Archive, int Record), XnGineViewerTexture> lookup)
    {
        if (!assembly.Mesh.SubMeshes.Any(static mesh => mesh.TextureRecord == ArenaSceneAssembler.UndefinedRoofRecord))
        {
            return;
        }

        const string path = ArenaLevelLibrary.UndefinedRoofPresentation;
        if (!generated.ContainsKey(path))
        {
            generated[path] = ArenaLevelLibrary.UndefinedRoofTexture();
        }

        lookup[(ArenaSceneAssembler.TextureArchive, ArenaSceneAssembler.UndefinedRoofRecord)] =
            new XnGineViewerTexture(path, 1, 1) { Unlit = true };
    }
}
