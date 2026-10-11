using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the world texture pack and its codec over every level of both discs
///     (implementation plan S3): the PS2 build tree and the Xbox extracted tree. Every figure was measured beforehand by
///     the reference decoder and census scripts staged with this slice (scripts/census_pack_structure.py,
///     census_decode_all.py, census_cross_platform.py, census_uv.py), never read back from the code under test. Each
///     disc is swept once and its figures asserted together.
///     <para>
///         Not here, by design: the PS2 UV bound (every V2-16 UV inside 16 x the bound texture's size; control: the
///         whole-texel reading fits no element). The UVs live in the VIF packets, which slice S2's VIF reader walks; the
///         check belongs beside it once S2 has landed (the measured figures are in the S3 package notes).
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosWorldTextureRetailTests
{
    /// <summary>The five levels the plan pairs across the consoles.</summary>
    private static readonly string[] PairedLevels = ["BAR", "CRTR_B", "DCKS_B", "FACL_B", "T_GAZ"];

    [Fact]
    public void Ps2Packs_EveryDescriptorDecodesAndIsNamedByExactlyOneElement()
    {
        var root = RequirePs2Build();
        var sweep = PackSweep.Run(root);

        Assert.Equal("54 packs, 2816 chunks (632 empty), 79449 descriptors, 44126 palette blocks", sweep.Census);

        // ⚑ Every descriptor decodes, and each is named by exactly one element (its +0x34 cell, its +0x30 offset).
        Assert.Empty(sweep.Failures);
        Assert.Equal(79449, sweep.Decoded);
        Assert.Equal("79449 textured elements, 764 untextured, 0 unresolved; 79449 named once, 0 never, 0 twice or more",
            sweep.Naming);
        Assert.Equal("41698 partial textures, 4944343 blocks listed, 1054789 omitted", sweep.Coverage);
        Assert.Equal(
            "flags 0x10C 79449, reserved zero 79449, chunk headers zero 2816, packs opening with 2048 zero bytes 54",
            sweep.Consistency);

        // ⚑ PS2 palette alpha stays inside 0..0x80 on every palette block.
        Assert.Equal(0x80, sweep.MaxAlpha);

        // ⚑ Two implementations agree texel for texel: BAR's index images and logical palettes, in cell and descriptor
        // order, hash to what the reference decoder (scripts/bostex.py) produced.
        Assert.Equal("1c840cd03ea02ac22065a36de44b7a55ab2a5ac827e991461aff992030353fa6", sweep.Digests["BAR"]);

        // ⚑ No listed block's bitstream runs into the structure that follows it in the chunk (a consistency check: the
        // encoder leaves 2 or 4 bytes after most blocks, more where alignment or ordering puts something else next).
        Assert.Equal(
            "4944343 blocks: 0 past the next structure, 606115 end 2 bytes short of it, 4292150 4 bytes short, " +
            "46078 further (at most 4090)", sweep.BlockEndGaps);

        // ⚑ Row-major placement keeps block seams as smooth as block interiors on the five paired levels; control:
        // transposing every block makes the seams 3.5 times rougher than the interiors.
        AssertSeams(sweep);
    }

    [Fact]
    public void XboxPacks_EveryDescriptorDecodesAndIsNamedByExactlyOneElement()
    {
        var root = RequireXboxTree();
        var sweep = PackSweep.Run(root);

        Assert.Equal("53 packs, 2696 chunks (606 empty), 76342 descriptors, 43195 palette blocks", sweep.Census);
        Assert.Empty(sweep.Failures);
        Assert.Equal(76342, sweep.Decoded);
        Assert.Equal("76342 textured elements, 764 untextured, 0 unresolved; 76342 named once, 0 never, 0 twice or more",
            sweep.Naming);
        Assert.Equal("40123 partial textures, 4818350 blocks listed, 1012232 omitted", sweep.Coverage);
        Assert.Equal(
            "flags 0x10C 76342, reserved zero 76342, chunk headers zero 2696, packs opening with 2048 zero bytes 53",
            sweep.Consistency);
        Assert.Equal(0xFF, sweep.MaxAlpha);
        Assert.Equal("9071c5b5fa88765c3e0dd9d3f5517086d647e1901c61436f448ec864841daf0c", sweep.Digests["BAR"]);
        Assert.Equal(
            "4818350 blocks: 0 past the next structure, 590695 end 2 bytes short of it, 4182686 4 bytes short, " +
            "44969 further (at most 4094)", sweep.BlockEndGaps);
    }

    [Fact]
    public void XboxUvs_StayInsideTheRealWidthOfThePowerOfTwoTexture()
    {
        var root = RequireXboxTree();
        var census = new UvCensus();
        var locator = new BosLevelLocator(root);
        foreach (var directory in locator.Levels)
        {
            if (locator.TryLoad(directory, out var level, out _))
            {
                census.Add(level, ReadPack(root, level));
            }
        }

        // ⚑ Spec 7.4: texel x = u / 32767 x pow2(width). On every non-power-of-two width the largest u stays within one
        // texel of the real width, and on most it reaches the real width's edge.
        Assert.Equal(
            "76342 textured elements; 75961 of non-power-of-two width: u within one texel of the width on 75961, " +
            "reaching it within two on 69993, reaching the padded width within two on 9562; v within one texel of the " +
            "height on 76342, reaching it within two on 76340", census.Describe());

        // Control: had u spanned the padded power-of-two texture, its largest value would sit at the padded edge; it
        // does so only where the real width is within two texels of the padded one.
        Assert.True(census.ReachesPaddedEdge < census.ReachesRealEdge / 5);
    }

    [Fact]
    public void PairedLevels_XboxPalettesAreThePs2PalettesInLogicalOrderAndTheIndexImagesAgree()
    {
        var ps2Root = RequirePs2Build();
        var xboxRoot = RequireXboxTree();
        var ps2 = LoadPairedPacks(ps2Root);
        var xbox = LoadPairedPacks(xboxRoot);
        var tally = new PairTally();
        foreach (var code in PairedLevels)
        {
            var (ps2Pack, xboxPack) = (ps2[code], xbox[code]);
            foreach (var chunk in ps2Pack.Chunks)
            {
                if (!xboxPack.TryGetChunk(chunk.CellNumber, out var other))
                {
                    continue;
                }

                foreach (var descriptor in chunk.Descriptors)
                {
                    // Pair by (cell, descriptor index) where both consoles store the same size.
                    if (descriptor.Index >= other.Descriptors.Count)
                    {
                        continue;
                    }

                    var partner = other.Descriptors[descriptor.Index];
                    if ((partner.Width, partner.Height) == (descriptor.Width, descriptor.Height))
                    {
                        tally.Add(Decode(chunk, descriptor), Decode(other, partner));
                    }
                }
            }
        }

        // ⚑ Xbox entry i equals the PS2 LOGICAL entry i (stored position swap34(i)) on 2,643 of the 2,675 pairs;
        // control: reading the PS2 palette linearly matches only 50.
        Assert.Equal(2675, tally.Pairs);
        Assert.Equal(2643, tally.PalettesInLogicalOrder);
        Assert.Equal(50, tally.PalettesInStoredOrder);

        // On those 2,643 the Xbox alpha is 0 where the PS2 alpha is 0, else 2a - 1, entry for entry.
        Assert.Equal(2643 * 256, tally.AlphaEntriesMapped);

        // ⚑ The index images are byte-identical on 2,623 pairs.
        Assert.Equal(2623, tally.ImagesIdentical);
    }

    private static void AssertSeams(PackSweep sweep)
    {
        var row = sweep.Seams[0];
        var transposed = sweep.Seams[1];
        Assert.Equal("seam 106773216 over 4070848 pairs, interior 1981165554 over 72011040 pairs, ratio 0.9534",
            row.Describe());
        Assert.Equal("seam 393553154 over 4070848 pairs, interior 1981165554 over 72011040 pairs, ratio 3.5140",
            transposed.Describe());
        Assert.True(row.Ratio < 1.2, row.Describe());
        Assert.True(transposed.Ratio > 2.5, transposed.Describe());
    }

    private static BosWorldTextureImage Decode(BosWorldTextureChunk chunk, BosWorldTextureDescriptor descriptor)
    {
        Assert.True(BosWorldTextureCodec.TryDecode(chunk, descriptor, out var image, out var error), error);
        return image;
    }

    private static Dictionary<string, BosWorldTexturePack> LoadPairedPacks(string root)
    {
        var packs = new Dictionary<string, BosWorldTexturePack>(StringComparer.OrdinalIgnoreCase);
        var locator = new BosLevelLocator(root);
        foreach (var directory in locator.Levels)
        {
            if (PairedLevels.Contains(directory.Code, StringComparer.OrdinalIgnoreCase) &&
                locator.TryLoad(directory, out var level, out _))
            {
                packs[directory.Code] = ReadPack(root, level);
            }
        }

        Assert.Equal(PairedLevels.Length, packs.Count);
        return packs;
    }

    /// <summary>Reads a loaded level's texture pack section from its <c>_T</c> clump and parses it.</summary>
    private static BosWorldTexturePack ReadPack(string root, BosLevel level)
    {
        var clumpPath = level.TextureClumpPath;
        Assert.NotNull(clumpPath);
        var section = Assert.NotNull(level.TexturePack);
        using var stream = File.OpenRead(Path.Combine(root, clumpPath));
        var bytes = BosClumpFile.ReadSection(stream, section);
        Assert.True(BosWorldTexturePack.TryRead(bytes, level.World, level.Directory.Code, out var pack, out var error),
            error);
        return pack;
    }

    private static string RequirePs2Build()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var build = RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build();
        Assert.SkipWhen(build is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel PS2 build tree"));
        Assert.SkipWhen(!Directory.Exists(Path.Combine(build, "DATA")),
            RealAssetPaths.SkipMessage("the PS2 build's DATA tree"));
        return build;
    }

    private static string RequireXboxTree()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var extracted = RealAssetPaths.Consoles.BrotherhoodOfSteelXboxExtracted();
        Assert.SkipWhen(extracted is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel Xbox tree"));
        Assert.SkipWhen(!Directory.Exists(Path.Combine(extracted, "resx")),
            RealAssetPaths.SkipMessage("the Xbox disc's resx tree"));
        return extracted;
    }

    /// <summary>Block-seam colour roughness for one placement reading, as integer sums (spec 9.6's seam test).</summary>
    private sealed class SeamSums
    {
        public long SeamDifference { get; set; }
        public long SeamPairs { get; set; }
        public long InteriorDifference { get; set; }
        public long InteriorPairs { get; set; }

        public double Ratio => (double)SeamDifference / SeamPairs / ((double)InteriorDifference / InteriorPairs);

        public string Describe()
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"seam {SeamDifference} over {SeamPairs} pairs, interior {InteriorDifference} over {InteriorPairs} pairs, ratio {Ratio:F4}");
        }

        /// <summary>
        ///     Adds the RGB L1 difference of every horizontally or vertically adjacent texel pair inside FULL listed blocks
        ///     (16 x 16 texels inside the image), split into pairs straddling a block edge and pairs inside one block.
        ///     <paramref name="transpose" /> places each block's texel i at (i div 16, i mod 16) instead: the rival reading.
        /// </summary>
        public void Add(BosWorldTextureImage image, bool transpose)
        {
            var side = BosWorldTextureCodec.BlockSide;
            var full = new bool[image.BlockColumns * image.BlockRows];
            for (var by = 0; by < image.BlockRows; by++)
            {
                for (var bx = 0; bx < image.BlockColumns; bx++)
                {
                    full[by * image.BlockColumns + bx] = image.BlockPresent[by * image.BlockColumns + bx] &&
                                                         side * (bx + 1) <= image.Width &&
                                                         side * (by + 1) <= image.Height;
                }
            }

            int Texel(int x, int y)
            {
                if (!transpose)
                {
                    return image.Indices[y * image.Width + x];
                }

                var (bx, by) = (x / side, y / side);
                return image.Indices[(by * side + x % side) * image.Width + bx * side + y % side];
            }

            bool Inside(int x, int y)
            {
                return x < image.Width && y < image.Height && full[y / side * image.BlockColumns + x / side];
            }

            for (var y = 0; y < image.Height; y++)
            {
                for (var x = 0; x < image.Width; x++)
                {
                    if (!Inside(x, y))
                    {
                        continue;
                    }

                    var a = image.Palette[Texel(x, y)];
                    if (Inside(x + 1, y))
                    {
                        Count(a, image.Palette[Texel(x + 1, y)], (x + 1) % side == 0);
                    }

                    if (Inside(x, y + 1))
                    {
                        Count(a, image.Palette[Texel(x, y + 1)], (y + 1) % side == 0);
                    }
                }
            }
        }

        private void Count(uint a, uint b, bool seam)
        {
            var difference = Math.Abs((int)(a & 0xFF) - (int)(b & 0xFF)) +
                             Math.Abs((int)((a >> 8) & 0xFF) - (int)((b >> 8) & 0xFF)) +
                             Math.Abs((int)((a >> 16) & 0xFF) - (int)((b >> 16) & 0xFF));
            if (seam)
            {
                SeamDifference += difference;
                SeamPairs++;
            }
            else
            {
                InteriorDifference += difference;
                InteriorPairs++;
            }
        }
    }

    /// <summary>One pass over every level of a tree: reads each pack once, resolves every element, decodes every descriptor.</summary>
    private sealed class PackSweep
    {
        public List<string> Failures { get; } = [];
        public Dictionary<string, string> Digests { get; } = new(StringComparer.OrdinalIgnoreCase);
        public SeamSums[] Seams { get; } = [new SeamSums(), new SeamSums()];
        public string Census { get; private set; } = string.Empty;
        public string Naming { get; private set; } = string.Empty;
        public string Coverage { get; private set; } = string.Empty;
        public string Consistency { get; private set; } = string.Empty;
        public string BlockEndGaps { get; private set; } = string.Empty;
        public int Decoded { get; private set; }
        public int MaxAlpha { get; private set; }

        private int _packs;
        private int _chunks;
        private int _emptyChunks;
        private int _descriptors;
        private int _palettes;
        private int _textured;
        private int _untextured;
        private int _unresolved;
        private int _namedOnce;
        private int _namedNever;
        private int _namedMore;
        private int _partial;
        private long _blocks;
        private long _omitted;
        private int _flags10C;
        private int _reservedZero;
        private int _chunkHeadersZero;
        private int _leadingZero;
        private long _gapFour;
        private long _gapLargest;
        private long _gapOther;
        private long _gapTwo;
        private long _overruns;

        public static PackSweep Run(string root)
        {
            var sweep = new PackSweep();
            var locator = new BosLevelLocator(root);
            foreach (var directory in locator.Levels)
            {
                if (!locator.TryLoad(directory, out var level, out _))
                {
                    continue;
                }

                sweep.Add(level, ReadPack(root, level));
            }

            sweep.Census = string.Create(CultureInfo.InvariantCulture,
                $"{sweep._packs} packs, {sweep._chunks} chunks ({sweep._emptyChunks} empty), {sweep._descriptors} descriptors, {sweep._palettes} palette blocks");
            sweep.Naming = string.Create(CultureInfo.InvariantCulture,
                $"{sweep._textured} textured elements, {sweep._untextured} untextured, {sweep._unresolved} unresolved; {sweep._namedOnce} named once, {sweep._namedNever} never, {sweep._namedMore} twice or more");
            sweep.Coverage = string.Create(CultureInfo.InvariantCulture,
                $"{sweep._partial} partial textures, {sweep._blocks} blocks listed, {sweep._omitted} omitted");
            sweep.Consistency = string.Create(CultureInfo.InvariantCulture,
                $"flags 0x10C {sweep._flags10C}, reserved zero {sweep._reservedZero}, chunk headers zero {sweep._chunkHeadersZero}, packs opening with 2048 zero bytes {sweep._leadingZero}");
            sweep.BlockEndGaps = string.Create(CultureInfo.InvariantCulture,
                $"{sweep._blocks} blocks: {sweep._overruns} past the next structure, {sweep._gapTwo} end 2 bytes short of it, {sweep._gapFour} 4 bytes short, {sweep._gapOther} further (at most {sweep._gapLargest})");
            return sweep;
        }

        private void Add(BosLevel level, BosWorldTexturePack pack)
        {
            _packs++;
            _leadingZero += pack.LeadingBytesZero ? 1 : 0;
            Name(level, pack);
            var paired = PairedLevels.Contains(level.Directory.Code, StringComparer.OrdinalIgnoreCase);
            using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (var chunk in pack.Chunks)
            {
                _chunks++;
                _emptyChunks += chunk.Descriptors.Count == 0 ? 1 : 0;
                _chunkHeadersZero += chunk.HeaderReservedZero ? 1 : 0;
                _palettes += chunk.Descriptors.Select(d => d.PaletteBlockOffset).Distinct().Count();
                var starts = new SortedSet<long>(chunk.Descriptors.Select(d => d.PaletteBlockOffset)) { chunk.Length };
                foreach (var descriptor in chunk.Descriptors)
                {
                    starts.Add(descriptor.Offset + (long)descriptor.DataOffset);
                    foreach (var block in descriptor.Blocks)
                    {
                        starts.Add(block.Offset);
                    }
                }

                foreach (var descriptor in chunk.Descriptors)
                {
                    DecodeOne(level, chunk, descriptor, starts, digest, paired);
                }
            }

            Digests[level.Directory.Code] = Convert.ToHexStringLower(digest.GetHashAndReset());
        }

        private void DecodeOne(BosLevel level, BosWorldTextureChunk chunk, BosWorldTextureDescriptor descriptor,
            SortedSet<long> starts, IncrementalHash digest, bool paired)
        {
            _descriptors++;
            _flags10C += descriptor.Flags == 0x10C ? 1 : 0;
            _reservedZero += descriptor.ReservedBytesZero ? 1 : 0;
            _partial += descriptor.MissingBlocks > 0 ? 1 : 0;
            _blocks += descriptor.Blocks.Count;
            _omitted += descriptor.MissingBlocks;
            if (!BosWorldTextureCodec.TryDecode(chunk, descriptor, out var image, out var error))
            {
                Failures.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{level.Directory.Code} cell {chunk.CellNumber}: {error}"));
                return;
            }

            Decoded++;
            digest.AppendData(image.Indices);
            var palette = new byte[image.Palette.Length * 4];
            for (var i = 0; i < image.Palette.Length; i++)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(palette.AsSpan(4 * i), image.Palette[i]);
                MaxAlpha = Math.Max(MaxAlpha, (int)(image.Palette[i] >> 24));
            }

            digest.AppendData(palette);
            foreach (var block in descriptor.Blocks)
            {
                // The structure that follows the block's START: a bitstream reaching past it would overrun.
                var end = image.BlockEnds[block.Row * image.BlockColumns + block.Column];
                var gap = starts.GetViewBetween(block.Offset + 1L, long.MaxValue).Min - end;
                _overruns += gap < 0 ? 1 : 0;
                _gapTwo += gap == 2 ? 1 : 0;
                _gapFour += gap == 4 ? 1 : 0;
                _gapOther += gap >= 0 && gap != 2 && gap != 4 ? 1 : 0;
                _gapLargest = Math.Max(_gapLargest, gap);
            }

            if (paired && level.Platform == BosPlatform.Ps2)
            {
                Seams[0].Add(image, false);
                Seams[1].Add(image, true);
            }
        }

        /// <summary>Resolves every drawable element to its descriptor and counts how often each descriptor is named.</summary>
        private void Name(BosLevel level, BosWorldTexturePack pack)
        {
            var named = new Dictionary<(int Cell, int Index), int>();
            foreach (var element in level.World.Elements)
            {
                if (element.IsWater)
                {
                    continue;
                }

                if (element.TextureCell == 0)
                {
                    _untextured++;
                }
                else if (pack.TryFind(element, out var chunk, out var descriptor))
                {
                    _textured++;
                    var key = (chunk.CellNumber, descriptor.Index);
                    named[key] = named.GetValueOrDefault(key) + 1;
                }
                else
                {
                    _unresolved++;
                }
            }

            foreach (var chunk in pack.Chunks)
            {
                foreach (var descriptor in chunk.Descriptors)
                {
                    var count = named.GetValueOrDefault((chunk.CellNumber, descriptor.Index));
                    _namedOnce += count == 1 ? 1 : 0;
                    _namedNever += count == 0 ? 1 : 0;
                    _namedMore += count > 1 ? 1 : 0;
                }
            }
        }
    }

    /// <summary>The Xbox UV census of spec 7.4, exact integer arithmetic throughout.</summary>
    private sealed class UvCensus
    {
        private const int Full = 32767;
        private int _bounded;
        private int _boundedV;
        private int _elements;
        private int _nonPowerOfTwo;
        private int _reachesRealV;

        public int ReachesRealEdge { get; private set; }
        public int ReachesPaddedEdge { get; private set; }

        public void Add(BosLevel level, BosWorldTexturePack pack)
        {
            var world = level.World;
            var meshes = world.Payloads.MeshRecords.ToDictionary(m => m.Offset);
            var maxima = new Dictionary<int, (int U, int V)>();
            foreach (var element in world.Elements)
            {
                if (element.IsWater || !pack.TryFind(element, out _, out var descriptor))
                {
                    continue;
                }

                var mesh = meshes[(int)element.PayloadOffset];
                if (!maxima.TryGetValue(mesh.Offset, out var largest))
                {
                    largest = Maxima(world, mesh);
                    maxima[mesh.Offset] = largest;
                }

                var (u, v) = largest;
                _elements++;
                var w = descriptor.Width;
                var h = descriptor.Height;
                var paddedW = PowerOfTwo(w);
                var paddedH = PowerOfTwo(h);
                _boundedV += (long)v * paddedH <= (long)(h + 1) * Full ? 1 : 0;
                _reachesRealV += Math.Abs((long)v * paddedH - (long)h * Full) <= 2L * Full ? 1 : 0;
                if (paddedW == w)
                {
                    continue;
                }

                _nonPowerOfTwo++;
                _bounded += (long)u * paddedW <= (long)(w + 1) * Full ? 1 : 0;
                ReachesRealEdge += Math.Abs((long)u * paddedW - (long)w * Full) <= 2L * Full ? 1 : 0;
                ReachesPaddedEdge += Math.Abs((long)u * paddedW - (long)paddedW * Full) <= 2L * Full ? 1 : 0;
            }
        }

        public string Describe()
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"{_elements} textured elements; {_nonPowerOfTwo} of non-power-of-two width: u within one texel of the width on {_bounded}, reaching it within two on {ReachesRealEdge}, reaching the padded width within two on {ReachesPaddedEdge}; v within one texel of the height on {_boundedV}, reaching it within two on {_reachesRealV}");
        }

        private static int PowerOfTwo(int value)
        {
            var p = 1;
            while (p < value)
            {
                p <<= 1;
            }

            return p;
        }

        /// <summary>The largest u and v over a mesh's vertices: NORMSHORT2 at vertex +12 and +14 (spec 7.2).</summary>
        private static (int U, int V) Maxima(BosWorldFile world, BosXboxWorldMeshRecord mesh)
        {
            var bytes = world.Section.Span;
            var u = 0;
            var v = 0;
            for (var i = 0; i < mesh.VertexCount; i++)
            {
                var at = mesh.VertexBlockOffset + 4 + BosWorldPayloads.XboxVertexLength * i + 12;
                u = Math.Max(u, BinaryPrimitives.ReadInt16LittleEndian(bytes[at..]));
                v = Math.Max(v, BinaryPrimitives.ReadInt16LittleEndian(bytes[(at + 2)..]));
            }

            return (u, v);
        }
    }

    /// <summary>The paired-texture comparison of the cross-console check.</summary>
    private sealed class PairTally
    {
        public int Pairs { get; private set; }
        public int PalettesInLogicalOrder { get; private set; }
        public int PalettesInStoredOrder { get; private set; }
        public int AlphaEntriesMapped { get; private set; }
        public int ImagesIdentical { get; private set; }

        public void Add(BosWorldTextureImage ps2, BosWorldTextureImage xbox)
        {
            Pairs++;
            var logical = true;
            var stored = true;
            for (var i = 0; i < 256; i++)
            {
                var x = xbox.Palette[i] & 0xFFFFFF;
                logical &= x == (ps2.Palette[i] & 0xFFFFFF);
                stored &= x == (ps2.Palette[BosGsLayout.Csm1ClutIndex(i)] & 0xFFFFFF);
            }

            PalettesInLogicalOrder += logical ? 1 : 0;
            PalettesInStoredOrder += stored ? 1 : 0;
            if (logical)
            {
                for (var i = 0; i < 256; i++)
                {
                    var a = (int)(ps2.Palette[i] >> 24);
                    var expected = a == 0 ? 0 : 2 * a - 1;
                    AlphaEntriesMapped += (int)(xbox.Palette[i] >> 24) == expected ? 1 : 0;
                }
            }

            ImagesIdentical += ps2.Indices.AsSpan().SequenceEqual(xbox.Indices) ? 1 : 0;
        }
    }
}
