using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     MW-K8 over the three retail Morrowind archives (the staged Steam 2026-6-15 build, else the Steam install): the
///     property census the binding verifier counted (VERDICT.md K8-1b, K8-2b, K8-3) read through BMT's block table and
///     property readers, and the texture-name rule R4 over the verifier's population (every external NiSourceTexture name
///     of the 7,320 .nif entries) with the engine's archive order and BMT's production order (design review DR-4).
/// </summary>
/// <remarks>
///     The texture census tests the rule (<see cref="NifTexturePathUtility.TrySwapTes3TextureExtension" />, .dds
///     spelling first, then as stored, each looked up as textures\ + name, ASCII case folded) over the census's names,
///     not the model reader's own population (which leaves out the NiTextureEffect and controller sources of files it
///     types natively, and the two pixel-data files it declines). The stager's mirror
///     (TestOutput/re-wave-20261028/MW-K8/stage/s_texmirror.py and .out) reproduced every number here first.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Cut2NifK8FixedFunctionRetailTests
{
    private const string GameFolder = "Morrowind";

    private const string StagedDataFiles =
        @"Sample\Builds\The Elder Scrolls III - Morrowind (2026-6-15, Steam - Final)\Data Files\";

    /// <summary>The archives in registration order (Morrowind.ini [Archives]: Archive 0 Tribunal, 1 Bloodmoon).</summary>
    private static readonly string[] Archives = ["Morrowind.bsa", "Tribunal.bsa", "Bloodmoon.bsa"];

    /// <summary>
    ///     Counts 1,069 real NiZBufferProperty Flags-1 blocks and 307 Flags-3 blocks, eight NiSpecularProperty
    ///     Flags-1 blocks, 554 NiVertexColorProperty blocks as (0, 1) x 553 and (1, 0) x 1, and 6,999 of 19,416
    ///     NiMaterialProperty blocks with nonzero specular color. Every property is read through BMT's block table.
    ///     The historical 1,070 raw Flags-1 markers include a serialized fragment inside bloodsplat3.nif's particle
    ///     array. The already visited entry pins its bytes and schema-derived array boundary independently of the
    ///     parser's classification, so the correction cannot hide a skipped property or a mismeasured controller.
    /// </summary>
    [Fact]
    public void PropertyCensusMatchesTheVerifier()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var zBuffer = new Dictionary<ushort, int>();
        var specular = new Dictionary<ushort, int>();
        var vertexColor = new Dictionary<(uint, uint), int>();
        var materials = 0;
        var specularMaterials = 0;
        var unmatchedZBufferCandidates = new List<string>();
        var embeddedMarkerEntries = 0;
        var nifs = ForEachNif((bytes, nif) =>
        {
            for (var i = 0; i < nif.Blocks.Count; i++)
            {
                List<int> refs = [i];
                switch (nif.Blocks[i].TypeName)
                {
                    case "NiZBufferProperty":
                        var flags = Assert.IsType<ushort>(NifRenderPropertyReader.ReadTes3ZBufferFlags(bytes, nif, refs));
                        zBuffer[flags] = zBuffer.GetValueOrDefault(flags) + 1;
                        break;
                    case "NiSpecularProperty":
                        var specularFlags = FlagsOnly(bytes, nif, i);
                        specular[specularFlags] = specular.GetValueOrDefault(specularFlags) + 1;
                        break;
                    case "NiVertexColorProperty":
                        var property = Assert.IsType<NifRenderPropertyReader.VertexColorPropertyInfo>(
                            NifRenderPropertyReader.ReadVertexColorProperty(bytes, nif, refs));
                        var pair = (property.SourceVertexMode, property.LightingMode);
                        vertexColor[pair] = vertexColor.GetValueOrDefault(pair) + 1;
                        break;
                    case "NiMaterialProperty":
                        materials++;
                        var (r, g, b) = NifRenderPropertyReader.ReadMaterialSpecularColor(bytes, nif, refs);
                        specularMaterials += MathF.Abs(r) > 0f || MathF.Abs(g) > 0f || MathF.Abs(b) > 0f ? 1 : 0;
                        break;
                }
            }
        }, (archive, entry, bytes, nif) =>
        {
            RecordUnmatchedZBufferCandidates(archive, entry, bytes, nif, unmatchedZBufferCandidates);
            if (archive == "Morrowind.bsa" &&
                entry.Replace('\\', '/').Equals("meshes/bloodsplat3.nif", StringComparison.OrdinalIgnoreCase))
            {
                AssertBloodsplatParticlePayload(bytes, nif);
                embeddedMarkerEntries++;
            }
        });

        if (zBuffer.GetValueOrDefault((ushort)1) != 1_069)
        {
            var output = TestContext.Current.TestOutputHelper;
            output?.WriteLine("NiZBufferProperty Flags-1 mismatch. Unmatched raw type-name candidates follow " +
                "(at most 32; byte offsets are within the NIF entry). A marker may occur inside another payload; " +
                "these are diagnostic leads, not additional parsed blocks or a replacement census.");
            if (unmatchedZBufferCandidates.Count == 0)
            {
                output?.WriteLine("No unmatched type-name candidate was found; this diagnostic does not locate the discrepancy.");
            }

            foreach (var candidate in unmatchedZBufferCandidates)
            {
                output?.WriteLine(candidate);
            }
        }

        Assert.Equal(7_320, nifs);
        Assert.Equal(2, zBuffer.Count);
        Assert.Equal(1, embeddedMarkerEntries);
        // stage/s_zbuf.out's 1,070 includes the independently pinned particle-array fragment, not another block.
        Assert.Equal(1_069, zBuffer[1]);
        Assert.Equal(307, zBuffer[3]);
        Assert.Equal(8, Assert.Single(specular, entry => entry.Key == 1).Value);
        Assert.Single(specular);
        Assert.Equal(2, vertexColor.Count);
        Assert.Equal(553, vertexColor[(0, 1)]);
        Assert.Equal(1, vertexColor[(1, 0)]);
        Assert.Equal(19_416, materials);
        Assert.Equal(6_999, specularMaterials);
    }

    /// <summary>
    ///     Pins the raw marker that inflated the historical census, using nif.xml's 4.0.0.2 particle layout:
    ///     a 141-byte controller prefix, Num Particles records of 40 bytes, and a 13-byte reference/flag trailer.
    /// </summary>
    /// <param name="bytes">The original bloodsplat3.nif bytes already read by the census.</param>
    /// <param name="parsed">The same entry's parser result, whose ownership boundaries must match the stored layout.</param>
    private static void AssertBloodsplatParticlePayload(byte[] bytes, NifInfo? parsed)
    {
        Assert.Equal(17_836, bytes.Length);
        Assert.Equal("56B10B4B7C9116EA2BD377110F25ADD7AF9FFF2982C939C1C073504D8BD461DD",
            Convert.ToHexString(SHA256.HashData(bytes)));
        var nif = Assert.IsType<NifInfo>(parsed);
        Assert.Equal(25, nif.BlockCount);
        Assert.Equal(25, nif.Blocks.Count);
        var controller = nif.Blocks[21];
        Assert.Equal("NiParticleSystemController", controller.TypeName);
        Assert.Equal(0x1FAC, controller.DataOffset);
        var particles = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(0x2035));
        Assert.Equal((ushort)168, particles);
        Assert.Equal((ushort)1, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(0x2037))); // Num Valid
        const int particleStart = 0x2039;
        Assert.Equal(controller.DataOffset + 141, particleStart);
        var particleEnd = particleStart + particles * 40;
        Assert.Equal(0x3A79, particleEnd);
        Assert.Equal(0x3A86, particleEnd + 13);
        Assert.Equal(particleEnd + 13, controller.DataOffset + controller.Size);
        Assert.Equal(-1, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(particleEnd))); // Emitter Modifier
        Assert.Equal(22, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(particleEnd + 4))); // Particle Modifier
        Assert.Equal(-1, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(particleEnd + 8))); // Particle Collider
        Assert.Equal((byte)0, bytes[particleEnd + 12]); // Static Target Bound

        ReadOnlySpan<byte> marker = "\x11\0\0\0NiZBufferProperty"u8;
        const int markerOffset = 0x244B;
        Assert.True(bytes.AsSpan(markerOffset, marker.Length).SequenceEqual(marker));
        Assert.Equal(particleStart + 26 * 40 + 2, markerOffset); // Capacity record 26, not a block boundary.
        Assert.Equal(0x2460, markerOffset + marker.Length);
        Assert.Equal((ushort)1, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(0x246C)));
        Assert.DoesNotContain(nif.Blocks, block => block.DataOffset == 0x2460);
        Assert.Equal(18u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(particleEnd + 13)));
        Assert.True(bytes.AsSpan(particleEnd + 17, 18).SequenceEqual("NiParticleRotation"u8));
        Assert.Equal("NiParticleRotation", nif.Blocks[22].TypeName);
        Assert.Equal(particleEnd + 35, nif.Blocks[22].DataOffset);
    }

    /// <summary>
    ///     R4 over the census's 4,420 names (22,021 references): 4,367 names (21,928 references) resolve and 53 (93) do not,
    ///     every hit a .dds; 3,668 names (18,527 references) resolve only through the .dds spelling (VERDICT.md K8-4d).
    ///     With the engine's fresh-start archive order (the last registered first: Bloodmoon, Tribunal, Morrowind) the
    ///     hits split 3,481 / 463 / 423 (Morrowind, Tribunal, Bloodmoon); with BMT's sorted production order (Bloodmoon,
    ///     Morrowind, Tribunal) 3,527 / 417 / 423, the 46 names Morrowind and Tribunal both hold moving (owner call 7.3).
    ///     Near miss: BMT's former any-extension swap leaves 85 references (45 names) unresolved.
    /// </summary>
    [Fact]
    public void TextureNamesResolveAsTheEngineDoes()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var references = new Dictionary<string, int>(StringComparer.Ordinal);
        var nifs = ForEachNif((bytes, nif) =>
        {
            for (var i = 0; i < nif.Blocks.Count; i++)
            {
                if (nif.Blocks[i].TypeName == "NiSourceTexture" && ExternalName(bytes, nif, i) is { } name)
                {
                    references[name] = references.GetValueOrDefault(name) + 1;
                }
            }
        });

        var contents = Archives.ToDictionary(archive => archive, TexturePaths, StringComparer.Ordinal);
        Assert.Equal(7_320, nifs);
        Assert.Equal(4_420, references.Count);
        Assert.Equal(22_021, references.Values.Sum());

        var engine = Resolve(references, contents, ["Bloodmoon.bsa", "Tribunal.bsa", "Morrowind.bsa"], Tes3Spellings);
        Assert.Equal((4_367, 53, 21_928, 93), (engine.Names, engine.MissingNames, engine.References,
            engine.MissingReferences));
        Assert.Equal((3_668, 18_527), (engine.DdsOnlyNames, engine.DdsOnlyReferences));
        Assert.Equal(3_481, engine.ByArchive["Morrowind.bsa"]);
        Assert.Equal(463, engine.ByArchive["Tribunal.bsa"]);
        Assert.Equal(423, engine.ByArchive["Bloodmoon.bsa"]);

        var production = Resolve(references, contents, ["Bloodmoon.bsa", "Morrowind.bsa", "Tribunal.bsa"],
            Tes3Spellings);
        Assert.Equal(engine.Names, production.Names);
        Assert.Equal(3_527, production.ByArchive["Morrowind.bsa"]);
        Assert.Equal(417, production.ByArchive["Tribunal.bsa"]);
        Assert.Equal(423, production.ByArchive["Bloodmoon.bsa"]);

        var anyExtension = Resolve(references, contents, ["Bloodmoon.bsa", "Tribunal.bsa", "Morrowind.bsa"],
            AnyExtensionSpellings);
        Assert.Equal((45, 85), (anyExtension.MissingNames, anyExtension.MissingReferences));
    }

    /// <summary>
    ///     Visits every .nif entry of the three archives that NifParser reads, and returns how many .nif entries there are
    ///     (the census counts every one; an entry NifParser cannot read, if any, holds none of the counted blocks, and the
    ///     totals pinned above would show a loss).
    /// </summary>
    private static int ForEachNif(Action<byte[], NifInfo> visit,
        Action<string, string, byte[], NifInfo?>? observe = null)
    {
        var count = 0;
        foreach (var archive in Archives)
        {
            var path = ArchivePath(archive);
            Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(archive));
            using var reader = ArchiveReader.Open(path);
            foreach (var entry in reader.EnumerateFilePaths().ToList())
            {
                TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
                if (!entry.EndsWith(".nif", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                count++;
                var bytes = Assert.IsType<byte[]>(reader.ReadFile(entry));
                var nif = NifParser.Parse(bytes);
                observe?.Invoke(archive, entry, bytes, nif);
                if (nif is not null)
                {
                    visit(bytes, nif);
                }
            }
        }

        return count;
    }

    /// <summary>
    ///     Retains bounded diagnostic leads during the existing census pass, without reopening any archive.
    ///     This mirrors the stager's type-name and NiObjectNET layout probe only to locate raw candidates that
    ///     have no matching parsed block. It never changes census counts or establishes that a candidate is a block.
    /// </summary>
    private static void RecordUnmatchedZBufferCandidates(string archive, string entry, byte[] bytes,
        NifInfo? nif, List<string> candidates)
    {
        const int limit = 32;
        ReadOnlySpan<byte> marker = "\x11\0\0\0NiZBufferProperty"u8;
        var searchOffset = 0;
        while (candidates.Count < limit && searchOffset <= bytes.Length - marker.Length)
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            var relativeOffset = bytes.AsSpan(searchOffset).IndexOf(marker);
            if (relativeOffset < 0)
            {
                break;
            }

            var markerOffset = searchOffset + relativeOffset;
            var bodyOffset = markerOffset + marker.Length;
            searchOffset = markerOffset + 1;
            if (nif?.Blocks.Any(block => block.TypeName == "NiZBufferProperty" &&
                    block.DataOffset == bodyOffset) == true)
            {
                continue;
            }

            var flagsContext = "raw Flags unavailable (truncated name or property)";
            if (bodyOffset <= bytes.Length - sizeof(uint))
            {
                var nameLength = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(bodyOffset));
                // 4.0.0.2 NiObjectNET: SizedString Name, Extra Data ref, Controller ref, then Flags.
                var flagsOffset = (long)bodyOffset + sizeof(uint) + nameLength + 2 * sizeof(uint);
                if (flagsOffset <= bytes.Length - sizeof(ushort))
                {
                    var flags = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan((int)flagsOffset));
                    flagsContext = $"raw Flags={flags} at 0x{flagsOffset:X8}";
                }
            }

            var containingBlock = nif?.Blocks.LastOrDefault(block => block.DataOffset <= markerOffset &&
                markerOffset < (long)block.DataOffset + block.Size);
            var parserContext = nif is null ? "parser returned null" :
                $"parsed {nif.Blocks.Count}/{nif.BlockCount} declared blocks";
            var blockContext = containingBlock is null ? "outside every parsed block range" :
                $"inside parsed block #{containingBlock.Index} {containingBlock.TypeName} " +
                $"[0x{containingBlock.DataOffset:X8}, 0x{(long)containingBlock.DataOffset + containingBlock.Size:X8})";
            candidates.Add($"{archive} :: {entry}; type marker=0x{markerOffset:X8}, " +
                $"candidate body=0x{bodyOffset:X8}; {flagsContext}; {parserContext}; {blockContext}");
        }
    }

    private static HashSet<string> TexturePaths(string archive)
    {
        var path = ArchivePath(archive);
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(archive));
        using var reader = ArchiveReader.Open(path);
        return reader.EnumerateFilePaths().Select(static entry => Fold(entry.Replace('/', '\\')))
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The spellings R4 tries: the .dds spelling of a .tga or .bmp name first, then the name as stored.</summary>
    private static string[] Tes3Spellings(string name)
    {
        return NifTexturePathUtility.TrySwapTes3TextureExtension(name, out var dds) ? [dds, name] : [name];
    }

    /// <summary>The near miss: the name as stored, then any non-.dds extension swapped (BMT's former rule).</summary>
    private static string[] AnyExtensionSpellings(string name)
    {
        return NifTexturePathUtility.TrySwapToDdsExtension(name, out var dds) ? [name, dds] : [name];
    }

    private static Resolution Resolve(Dictionary<string, int> references,
        Dictionary<string, HashSet<string>> contents, string[] order, Func<string, string[]> spellings)
    {
        var result = new Resolution();
        foreach (var (name, count) in references)
        {
            string? hit = null;
            foreach (var spelling in spellings(name))
            {
                var key = Fold(@"textures\" + spelling);
                hit = order.FirstOrDefault(archive => contents[archive].Contains(key));
                if (hit is not null)
                {
                    break;
                }
            }

            if (hit is null)
            {
                result.MissingNames++;
                result.MissingReferences += count;
                continue;
            }

            result.Names++;
            result.References += count;
            result.ByArchive[hit] = result.ByArchive.GetValueOrDefault(hit) + 1;
            if (!order.Any(archive => contents[archive].Contains(Fold(@"textures\" + name))))
            {
                result.DdsOnlyNames++;
                result.DdsOnlyReferences += count;
            }
        }

        return result;
    }

    /// <summary>ASCII case folding (the archive hash 0x494380 folds case, verifier K8-4c).</summary>
    private static string Fold(string value)
    {
        return string.Create(value.Length, value, static (span, source) =>
        {
            for (var i = 0; i < source.Length; i++)
            {
                span[i] = source[i] is >= 'A' and <= 'Z' ? (char)(source[i] + 32) : source[i];
            }
        });
    }

    /// <summary>An NiSourceTexture's external File Name at 4.0.0.2 (Use External 1), or null.</summary>
    private static string? ExternalName(byte[] bytes, NifInfo nif, int index)
    {
        var block = nif.Blocks[index];
        var pos = block.DataOffset;
        var end = block.DataOffset + block.Size;
        if (!NifBinaryCursor.SkipNiObjectNET(bytes, ref pos, end, nif.IsBigEndian, nif.HasInlineStrings,
                nif.BinaryVersion) || pos >= end || bytes[pos] != 1)
        {
            return null;
        }

        pos++;
        return NifBinaryCursor.ReadSizedString(bytes, ref pos, end, nif.IsBigEndian);
    }

    /// <summary>The u16 Flags of a property that stores only Flags after NiObjectNET at 4.0.0.2.</summary>
    private static ushort FlagsOnly(byte[] bytes, NifInfo nif, int index)
    {
        var block = nif.Blocks[index];
        var pos = block.DataOffset;
        Assert.True(NifBinaryCursor.SkipNiObjectNET(bytes, ref pos, block.DataOffset + block.Size, nif.IsBigEndian,
            nif.HasInlineStrings, nif.BinaryVersion));
        return BinaryUtils.ReadUInt16(bytes, pos, nif.IsBigEndian);
    }

    private static string? ArchivePath(string archive)
    {
        return RealAssetPaths.SteamGameFile(GameFolder, @"Data Files\" + archive, StagedDataFiles + archive);
    }

    private sealed class Resolution
    {
        public int Names { get; set; }

        public int MissingNames { get; set; }

        public int References { get; set; }

        public int MissingReferences { get; set; }

        public int DdsOnlyNames { get; set; }

        public int DdsOnlyReferences { get; set; }

        public Dictionary<string, int> ByArchive { get; } = new(StringComparer.Ordinal);
    }
}
