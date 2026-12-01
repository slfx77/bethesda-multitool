using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Ddx;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using T = BethesdaMultitool.Tests.Helpers.SyntheticOblivionXboxTexture;

namespace BethesdaMultitool.Tests.Core.Formats.Ddx;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Oblivion Xbox 360 texture reader on the staged 2006-2-13 final,
///     mounted as production mounts it (<see cref="GameFileSystem.OpenDataFolder" /> on its <c>data</c> folder, which
///     reads the six archives its Oblivion.ini lists), with the 2022-6-18 Steam build as the twin
///     (<see cref="BuildDataFixtures.OblivionPc" />). Every number was measured without BMT: the census by the
///     OB-X360-MEASURE investigation and its independent verifier (MEASURE.md, verify/VERIFY.md), the named pairs'
///     errors and their wrong readings by this package's measure/pins.py and the later levels' by measure/mips.py (both
///     under TestOutput/matrix-plan-20261116/OB-X360-XDDO, December 1, 2026), which decode with the verifier's Python
///     block decoders. A bound sits above the measured error and a floor below the measured wrong reading, so a reading
///     that leaves out the untile, or one level placed wrong, fails.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionXboxTextureRetailTests
{
    private const string TexturesArchive = "Oblivion - Textures.bsa";
    private const string PcArchive = "Oblivion - Textures - Compressed.bsa";

    /// <summary>
    ///     The textures archive holds 7,734 XDDO, 4,607 XDDC and 3 DDS entries; all 17,997 textures in them rebuild
    ///     with no refusal, by format 5,140 k_DXT4_5, 3,745 k_DXT2_3, 3,473 k_DXN, 3,441 k_DXT1, 1,748 k_DXT5A, 399
    ///     k_8, 50 k_8_8_8_8 and 1 k_5_6_5; the companions are 3,378 of kind 1, 1,748 of kind 6, 399 of kind 5 and 4
    ///     each of kinds 8 and 9; every set with kind 1 gives its normal map (1,748 composites, 53 with a half-size
    ///     kind 6), every set whose first name is the base (4,593) its base and every set with kind 5 its glow map.
    ///     Fails on one refusal or one count off.
    /// </summary>
    [Fact]
    public void EveryEntryWalksAndEveryTextureRebuilds()
    {
        using var files = OpenConsole();
        var magic = new Dictionary<string, int>(StringComparer.Ordinal);
        var formats = new Dictionary<int, int>();
        var kinds = new Dictionary<int, int>();
        var failures = new List<string>();
        int normals = 0, composites = 0, halfSize = 0, bases = 0, firstIsBase = 0, glows = 0;
        foreach (var entry in files.EnumerateFiles())
        {
            if (!Path.GetFileName(entry.Source).Equals(TexturesArchive, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var read = files.TryReadAllBytesBounded(entry.Path, BuildDataFixtureResolver.MaximumFixtureBytes);
            Assert.NotNull(read);
            var data = read.Data;
            var mark = Encoding.ASCII.GetString(data, 0, Math.Min(4, data.Length));
            magic[mark] = magic.GetValueOrDefault(mark) + 1;
            if (!OblivionXboxTextureContainer.IsContainer(data))
            {
                continue;
            }

            if (!OblivionXboxTextureContainer.TryReadParts(data, out _, out var parts, out var walk))
            {
                Note(failures, entry.Path + ": " + walk);
                continue;
            }

            foreach (var part in parts)
            {
                formats[part.Fetch.Format] = formats.GetValueOrDefault(part.Fetch.Format) + 1;
                if (part.Kind is { } kind)
                {
                    kinds[kind] = kinds.GetValueOrDefault(kind) + 1;
                }

                if (!OblivionXboxTextureContainer.TryRebuildPart(data, part, out _, out var refusal))
                {
                    Note(failures, $"{entry.Path} texture {part.Index}: {refusal}");
                }
            }

            if (!OblivionXboxTextureContainer.IsSet(data))
            {
                continue;
            }

            firstIsBase += parts[0].Suffix == string.Empty ? 1 : 0;
            bases += Rebuilds(data, OblivionXboxTextureMember.Base, failures, entry.Path,
                parts[0].Suffix == string.Empty);
            glows += Rebuilds(data, OblivionXboxTextureMember.GlowMap, failures, entry.Path,
                parts.Any(static part => part.Kind == OblivionXboxTextureContainer.GlowKind));
            var normal = parts.FirstOrDefault(static part => part.Kind == OblivionXboxTextureContainer.NormalKind);
            var alpha = parts.FirstOrDefault(static part => part.Kind == OblivionXboxTextureContainer.NormalAlphaKind);
            normals += Rebuilds(data, OblivionXboxTextureMember.NormalMap, failures, entry.Path,
                normal.Kind is not null);
            if (normal.Kind is not null && alpha.Kind is not null)
            {
                composites++;
                halfSize += alpha.Fetch.Width < normal.Fetch.Width ? 1 : 0;
            }
        }

        Assert.Empty(failures);
        Assert.Equal(7_734, magic.GetValueOrDefault("XDDO"));
        Assert.Equal(4_607, magic.GetValueOrDefault("XDDC"));
        Assert.Equal(3, magic.GetValueOrDefault("DDS "));
        Assert.Equal(12_344, magic.Values.Sum());
        Assert.Equal(17_997, formats.Values.Sum());
        Assert.Equal(
            new Dictionary<int, int>
            {
                [0x14] = 5_140,
                [0x13] = 3_745,
                [0x31] = 3_473,
                [0x12] = 3_441,
                [0x3B] = 1_748,
                [0x02] = 399,
                [0x06] = 50,
                [0x04] = 1
            }.OrderBy(static pair => pair.Key),
            formats.OrderBy(static pair => pair.Key));
        Assert.Equal(
            new Dictionary<int, int> { [1] = 3_378, [5] = 399, [6] = 1_748, [8] = 4, [9] = 4 }
                .OrderBy(static pair => pair.Key),
            kinds.OrderBy(static pair => pair.Key));
        Assert.Equal((3_378, 1_748, 53), (normals, composites, halfSize));
        Assert.Equal((4_593, 4_593), (firstIsBase, bases));
        Assert.Equal(399, glows);
    }

    /// <summary>
    ///     A texture asked for by its PC name (the name a model, a world or the record asks for) and found as the
    ///     reader's rules find it (its <c>.ddx</c> spelling, else
    ///     <see cref="OblivionXboxTextureNames.SetCandidates" />) decodes within the bound of the Steam twin's level of
    ///     the same size, over the compared channels (rgba; r for a glow map's gray; rg for a normal map's X and Y; a
    ///     for its alpha, kind 6). The same texture read in storage order (the untile left out) stays above the floor.
    ///     The XDDO pairs share most blocks with PC (error under 0.3), the XDDC diffuse sets were recompressed (about 1
    ///     to 2), and a DXN normal map cannot equal the PC's DXT one (565 against 8-bit channels: 5 to 7).
    /// </summary>
    [Theory]
    [InlineData(@"textures\menus50\alchemy\alchemy.dds", "rgba", 1.0, 40.0)]
    [InlineData(@"textures\menus50\book\birthsign_the lover.dds", "rgba", 1.0, 10.0)]
    [InlineData(@"textures\architecture\lowerclass\lowinterior\geypanel10.dds", "rgba", 1.0, 15.0)]
    [InlineData(@"textures\clutter\castleinterior\thronerugblue_red.dds", "rgba", 1.0, 8.0)]
    [InlineData(@"textures\creatures\wraith\wraith_lord.dds", "rgba", 1.0, 30.0)]
    [InlineData(@"textures\sky\secunda_full.dds", "rgba", 2.5, 25.0)]
    [InlineData(@"textures\obliviongate\akportal\akgate022_g.dds", "r", 1.0, 50.0)]
    [InlineData(@"textures\armor\arenalightblue\f\gauntlets_n.dds", "rg", 7.0, 12.0)]
    [InlineData(@"textures\armor\ebony\m\cuirass_n.dds", "rg", 8.5, 15.0)]
    [InlineData(@"textures\armor\ebony\m\cuirass_n.dds", "a", 2.5, 40.0)]
    [InlineData(@"textures\characters\orc\headorcm10_n.dds", "a", 1.0, 5.0)]
    public void NamedTextures_MatchTheirSteamTwins(string request, string channels, double bound, double floor)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var files = OpenConsole();
        var (container, member) = Find(files, request);
        var pc = ReadPc(request);
        Assert.True(OblivionXboxTextureContainer.TryRebuild(container, member, out var dds, out var refusal), refusal);
        var console = DdsTextureDecoder.Decode(dds);
        Assert.NotNull(console);
        var level = console.MipLevels[0];
        var twin = LevelOfSize(pc, level.Width, level.Height);

        var right = Mae(level.Pixels, twin, Channels(channels));
        var wrong = StorageOrderError(container, member, channels, level.Width, level.Height, twin);

        Assert.True(right < bound, $"{request} ({channels}): mean error {right:F2}, bound {bound}.");
        Assert.True(wrong > floor, $"{request} ({channels}): storage-order reading {wrong:F2}, floor {floor}.");
    }

    /// <summary>
    ///     The levels after the first, placed by the footprint rule (one surface each below the tail, the rest at their
    ///     tail offsets), match the Steam twin's levels of the same size; the same level read where level 0 starts
    ///     stays above the floor (measure/mips.txt: geypanel10 1.68 and 1.96 against 25.04 and 20.10, minotaur 1.29
    ///     against 23.23, akgate022's glow 0.28 against 69.84).
    /// </summary>
    [Theory]
    [InlineData(@"textures\architecture\lowerclass\lowinterior\geypanel10.dds", 1, "rgba", 3.0, 15.0)]
    [InlineData(@"textures\architecture\lowerclass\lowinterior\geypanel10.dds", 4, "rgba", 3.0, 12.0)]
    [InlineData(@"textures\creatures\minotaur\minotaur.dds", 3, "rgba", 3.0, 12.0)]
    [InlineData(@"textures\obliviongate\akportal\akgate022_g.dds", 2, "r", 1.0, 30.0)]
    public void LaterLevels_MatchTheirSteamTwins(string request, int index, string channels, double bound, double floor)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var files = OpenConsole();
        var (container, member) = Find(files, request);
        var pc = ReadPc(request);
        Assert.True(OblivionXboxTextureContainer.TryRebuild(container, member, out var dds, out var refusal), refusal);
        var console = DdsTextureDecoder.Decode(dds);
        Assert.NotNull(console);
        var level = console.MipLevels[index];
        var twin = LevelOfSize(pc, level.Width, level.Height);
        var part = PartOf(container, member, channels);

        var right = Mae(level.Pixels, twin, Channels(channels));
        var atStart = DdsTextureDecoder.Decode(TiledAtStart(container, part, dds, level.Width, level.Height));
        Assert.NotNull(atStart);
        var wrong = Mae(atStart.Pixels, twin, Channels(channels));

        Assert.True(right < bound, $"{request} level {index}: mean error {right:F2}, bound {bound}.");
        Assert.True(wrong > floor, $"{request} level {index}: read where level 0 starts {wrong:F2}, floor {floor}.");
    }

    /// <summary>
    ///     The CPU resolver behind models, actors and the world, over the console's textures archive, finds members the
    ///     archive holds under no name of their own: a normal map with kind 6 (512 x 256), a variant of a set with a
    ///     base (a horse coat), a variant of a set with none (a moon phase) and a glow map. Near miss: the archive
    ///     holds none of those names, nor their <c>.ddx</c> spellings.
    /// </summary>
    [Theory]
    [InlineData(@"textures\armor\ebony\m\cuirass_n.dds", @"textures\armor\ebony\m\cuirass.ddx", 512, 256)]
    [InlineData(@"textures\creatures\horse\horse_black.dds", @"textures\creatures\horse\horse.ddx", 0, 0)]
    [InlineData(@"textures\sky\secunda_full.dds", @"textures\sky\secunda.ddx", 256, 256)]
    [InlineData(@"textures\obliviongate\akportal\akgate022_g.dds", @"textures\obliviongate\akportal\akgate022.ddx",
        128, 128)]
    public void Resolver_FindsMembersByTheirPcNames(string request, string container, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(request);
        var build = Build();
        using var files = OpenConsole();
        using var resolver = new NifTextureResolver(Path.Combine(build, "data", "Textures", TexturesArchive));
        if (width == 0)
        {
            var set = files.TryReadAllBytesBounded(container, BuildDataFixtureResolver.MaximumFixtureBytes);
            Assert.NotNull(set);
            Assert.True(OblivionXboxTextureContainer.TryReadParts(set.Data, out _, out var parts, out _));
            var variant = parts.First(static part =>
                "_Black.dds".Equals(part.Suffix, StringComparison.OrdinalIgnoreCase));
            (width, height) = (variant.Fetch.Width, variant.Fetch.Height);
        }

        var texture = resolver.GetTexture(request);

        Assert.Null(files.TryStat(request));
        Assert.Null(files.TryStat(request[..^4] + ".ddx"));
        Assert.NotNull(files.TryStat(container));
        Assert.NotNull(texture);
        Assert.Equal((width, height), (texture.Width, texture.Height));
    }

    private static string Build()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var build = RealAssetPaths.Consoles.OblivionX360Build();
        Assert.SkipWhen(build is null, RealAssetPaths.SkipMessage("The Oblivion Xbox 360 build (2006-2-13)"));
        return Path.GetFullPath(build);
    }

    /// <summary>
    ///     The console's data folder, archives only, as production mounts it (the six its Oblivion.ini lists).
    /// </summary>
    private static LayeredGameFileSystem OpenConsole() =>
        GameFileSystem.OpenDataFolder(Path.Combine(Build(), "data"), includeLooseFiles: false);

    /// <summary>The Steam twin from its texture archive (the one OB-X360-MEASURE compared against).</summary>
    private static byte[] ReadPc(string request)
    {
        var fixture = BuildDataFixtures.Read(BuildDataFixtures.OblivionPcData + "/" + request.Replace('\\', '/'));
        Assert.Equal(PcArchive, Path.GetFileName(fixture.Source), ignoreCase: true);
        return fixture.Data;
    }

    /// <summary>
    ///     The container and member the reader's rules find for a PC name: its .ddx spelling, else a set's member.
    /// </summary>
    private static (byte[] Container, OblivionXboxTextureMember Member) Find(LayeredGameFileSystem files,
        string request)
    {
        var spelling = request[..^4] + ".ddx";
        if (files.TryReadAllBytesBounded(spelling, BuildDataFixtureResolver.MaximumFixtureBytes) is { } direct)
        {
            return (direct.Data, OblivionXboxTextureMember.Base);
        }

        foreach (var candidate in OblivionXboxTextureNames.SetCandidates(request))
        {
            var read = files.TryReadAllBytesBounded(candidate.ContainerPath,
                BuildDataFixtureResolver.MaximumFixtureBytes);
            if (read is not null && OblivionXboxTextureContainer.IsSet(read.Data) &&
                OblivionXboxTextureContainer.TryRebuild(read.Data, candidate.Member, out _, out _))
            {
                return (read.Data, candidate.Member);
            }
        }

        Assert.Fail($"No container in the console's archives answers to {request}.");
        throw new InvalidOperationException();
    }

    /// <summary>The stored texture a member reads its compared channels from (a normal map's kind 6 for "a").</summary>
    private static OblivionXboxTexturePart PartOf(byte[] container, OblivionXboxTextureMember member, string channels)
    {
        Assert.True(OblivionXboxTextureContainer.TryReadParts(container, out _, out var parts, out var walk), walk);
        return member.Role switch
        {
            OblivionXboxTextureRole.Normal => parts.First(part => part.Kind ==
                (channels == "a"
                    ? OblivionXboxTextureContainer.NormalAlphaKind
                    : OblivionXboxTextureContainer.NormalKind)),
            OblivionXboxTextureRole.Glow => parts.First(static part =>
                part.Kind == OblivionXboxTextureContainer.GlowKind),
            _ => parts.First(part => member.Suffix.Equals(part.Suffix, StringComparison.OrdinalIgnoreCase))
        };
    }

    /// <summary>
    ///     The error of the member's part read in storage order: its first level's elements from the payload's start,
    ///     the byte order undone, decoded as a DDS of the part's own format; kind 6 read for "a" is drawn at the normal
    ///     map's size by nearest texel.
    /// </summary>
    private static double StorageOrderError(byte[] container, OblivionXboxTextureMember member, string channels,
        int width, int height, byte[] twin)
    {
        var part = PartOf(container, member, channels);
        Assert.True(OblivionXboxTextureContainer.TryRebuildPart(container, part, out var partDds, out var refusal),
            refusal);
        var (unit, elementBytes) = ElementShape(partDds);
        var count = T.Elements(part.Fetch.Width, unit) * T.Elements(part.Fetch.Height, unit) * elementBytes;
        var bytes = container.AsSpan(part.PayloadOffset, count).ToArray();
        for (var at = 0; at < bytes.Length; at += elementBytes)
        {
            T.Order(bytes.AsSpan(at, elementBytes), part.Fetch.Endian);
        }

        var decoded = DdsTextureDecoder.Decode(
            [.. SingleLevelHeader(partDds, part.Fetch.Width, part.Fetch.Height), .. bytes]);
        Assert.NotNull(decoded);
        if (channels != "a")
        {
            return Mae(decoded.Pixels, twin, Channels(channels));
        }

        var scaled = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var source = (((y * decoded.Height / height) * decoded.Width) + (x * decoded.Width / width)) * 4;
                scaled[(((y * width) + x) * 4) + 3] = decoded.Pixels[source];
            }
        }

        return Mae(scaled, twin, [3]);
    }

    /// <summary>
    ///     A DDS of one level of the given size read where level 0 starts: elements at the Xenos tiled address on level
    ///     0's pitch from the payload's start, the byte order undone (measure/mips.py's "at offset 0" reading).
    /// </summary>
    private static byte[] TiledAtStart(byte[] container, OblivionXboxTexturePart part, byte[] rebuilt, int width,
        int height)
    {
        var (unit, elementBytes) = ElementShape(rebuilt);
        var columns = T.Elements(width, unit);
        var rows = T.Elements(height, unit);
        var pitch = (T.Elements(part.Fetch.Width, unit) + 31) / 32 * 32;
        var bytes = new byte[columns * rows * elementBytes];
        for (var y = 0; y < rows; y++)
        {
            for (var x = 0; x < columns; x++)
            {
                var source = part.PayloadOffset + (T.TiledIndex(x, y, pitch, elementBytes) * elementBytes);
                var target = bytes.AsSpan(((y * columns) + x) * elementBytes, elementBytes);
                container.AsSpan(source, elementBytes).CopyTo(target);
                T.Order(target, part.Fetch.Endian);
            }
        }

        return [.. SingleLevelHeader(rebuilt, width, height), .. bytes];
    }

    /// <summary>A rebuilt DDS's 128-byte header, restated for one level of the given size.</summary>
    private static byte[] SingleLevelHeader(byte[] dds, int width, int height)
    {
        var header = dds[..128];
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(12), (uint)height);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(16), (uint)width);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(28), 1);
        return header;
    }

    /// <summary>The element edge in texels and the element bytes a rebuilt DDS header names.</summary>
    private static (int Unit, int ElementBytes) ElementShape(byte[] dds)
    {
        if ((BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(80)) & 0x4) != 0)
        {
            return Encoding.ASCII.GetString(dds, 84, 4) is "DXT1" or "ATI1" ? (4, 8) : (4, 16);
        }

        return (1, (int)BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(88)) / 8);
    }

    /// <summary>The Steam twin's level whose size is the console level's, as RGBA.</summary>
    private static byte[] LevelOfSize(byte[] pc, int width, int height)
    {
        var decoded = DdsTextureDecoder.Decode(pc);
        Assert.NotNull(decoded);
        var level = decoded.MipLevels.FirstOrDefault(candidate =>
            candidate.Width == width && candidate.Height == height);
        Assert.NotNull(level);
        return level.Pixels;
    }

    private static int[] Channels(string channels) => channels switch
    {
        "rgba" => [0, 1, 2, 3],
        "rg" => [0, 1],
        "r" => [0],
        _ => [3]
    };

    /// <summary>
    ///     The mean absolute difference per compared channel on 0 to 255, the same channels on both sides.
    /// </summary>
    private static double Mae(byte[] console, byte[] twin, int[] channels)
    {
        Assert.Equal(twin.Length, console.Length);
        long sum = 0;
        for (var texel = 0; texel < console.Length; texel += 4)
        {
            foreach (var channel in channels)
            {
                sum += Math.Abs(console[texel + channel] - twin[texel + channel]);
            }
        }

        return (double)sum / (console.Length / 4 * channels.Length);
    }

    private static int Rebuilds(byte[] data, OblivionXboxTextureMember member, List<string> failures, string path,
        bool expected)
    {
        if (!expected)
        {
            return 0;
        }

        if (OblivionXboxTextureContainer.TryRebuild(data, member, out _, out var refusal))
        {
            return 1;
        }

        Note(failures, $"{path} {member.Role}: {refusal}");
        return 0;
    }

    private static void Note(List<string> failures, string failure)
    {
        if (failures.Count < 20)
        {
            failures.Add(failure);
        }
    }
}
