using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the zero pad a PS2 <c>.tex</c> section may carry after its declared payload
///     (<see cref="BosTexture.MaximumTrailingPadLength" />), over the staged build trees of both discs. Every figure was
///     measured beforehand by TestOutput/bos-texture-trailing-pad-20261012/scratch/scripts/census_rules.py, a Python port of
///     the clump container, the header gates, the GIF walk and the GS decode written from BMT's own readers, which
///     reproduces every figure HEAD's tests pin for the exact sections (2,876 textures, 2,414 fully covered, 6,326
///     uploads, 2,137 coverage-flag alphas; cross-console 858 / 838 / 590 / 20) before the pad rule changes them.
/// </summary>
/// <remarks>
///     The two fly-swarm sections are what S9 found untextured: BAR.CLP #CCA91BA3 (flies01) and #E8C8EA5F (flyswarm, seven
///     level clumps), 1,616 bytes whose header declares 1,552 (+6 = 89 qwords), then 64 zero bytes. Their pixel oracles are
///     outside BosTexture: the RGBA SHA-256 of the Python decode, and the Xbox twin's P8 RGB, which the Python census found
///     byte-identical.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosTextureRetailTests
{
    /// <summary>
    ///     The longest section the probe can claim at all: a full u16 qword count, the header and the largest pad. Longer
    ///     sections (world sections, streamed texture packs, voice banks) are never read whole here.
    /// </summary>
    private const long LongestClaimable =
        BosTexture.HeaderLength + ushort.MaxValue * 16L + BosTexture.MaximumTrailingPadLength;

    /// <summary>SHA-256 of the fly-swarm image's BosTexture.Rgba, from the independent Python decode (both tags, one content).</summary>
    private const string FlySwarmRgbaSha256 = "52a5cdbe198303f957fcf9a4c29def42680d873962e215bff6f73edcdd847e0e";

    private static string RequirePs2Build()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var build = RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build();
        Assert.SkipWhen(build is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel PS2 build tree"));
        Assert.SkipWhen(!Directory.Exists(Path.Combine(build, "DATA")),
            RealAssetPaths.SkipMessage("the PS2 build's DATA tree"));
        return build;
    }

    private static string RequireXboxResx()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var extracted = RealAssetPaths.Consoles.BrotherhoodOfSteelXboxExtracted();
        Assert.SkipWhen(extracted is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel Xbox tree"));
        var resx = Path.Combine(extracted, "resx");
        Assert.SkipWhen(!Directory.Exists(resx), RealAssetPaths.SkipMessage("the Xbox disc's resx tree"));
        return resx;
    }

    /// <summary>Reads one section of a clump by its tag.</summary>
    private static byte[] ReadSection(string path, uint tag)
    {
        using var stream = File.OpenRead(path);
        var clump = BosClumpFile.Open(stream, Path.GetFileName(path));
        Assert.True(clump.TryFind(tag, out var section),
            string.Create(CultureInfo.InvariantCulture, $"{path} holds no section #{tag:X8}"));
        return BosClumpFile.ReadSection(stream, section);
    }

    /// <summary>
    ///     BosTexture's header gates without the length relation, written here rather than borrowed: a size of at least
    ///     0x90, 0 &lt; width, height &lt;= 2048, <c>+0x10 == 0x80</c>, <c>+0x1C == 0</c>; the declared length is
    ///     <c>+6 × 16 + 0x80</c>.
    /// </summary>
    private static bool IsHeaderShaped(ReadOnlySpan<byte> bytes, out int declared)
    {
        declared = 0;
        if (bytes.Length < 0x90)
        {
            return false;
        }

        var width = BinaryPrimitives.ReadUInt16LittleEndian(bytes);
        var height = BinaryPrimitives.ReadUInt16LittleEndian(bytes[2..]);
        if (width is 0 or > 2048 || height is 0 or > 2048 ||
            BinaryPrimitives.ReadUInt32LittleEndian(bytes[0x10..]) != 0x80 ||
            BinaryPrimitives.ReadUInt32LittleEndian(bytes[0x1c..]) != 0)
        {
            return false;
        }

        declared = BinaryPrimitives.ReadUInt16LittleEndian(bytes[6..]) * 16 + 0x80;
        return true;
    }

    /// <summary>
    ///     ⚑ The two fly-swarm textures decode through their 64-byte zero pad: 10 × 10, the CLUT and one 8 × 6 PSMCT32
    ///     pixel transfer (the rows a 10 × 10 PSMT8 image needs of one 8 × 8 block, whose last two rows are the pad), fully
    ///     covered, a coverage-flag alpha, the RGBA the Python decode hashed, and the Xbox twin's RGB texel for texel.
    /// </summary>
    [Fact]
    public void TheFlySwarmTexturesDecodeThroughTheirZeroPadToTheXboxTwinsPixels()
    {
        var build = RequirePs2Build();
        var resx = RequireXboxResx();
        (string Ps2, string Xbox, uint Tag)[] cases =
        [
            ("DATA/C1/BAR/BAR.CLP", "c1/BAR/BAR.clp", 0xCCA91BA3),
            ("DATA/C1/CRB_1B/CRB_1B.CLP", "c1/CRB_1b/CRB_1b.clp", 0xE8C8EA5F)
        ];

        foreach (var (ps2Path, xboxPath, tag) in cases)
        {
            var name = string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(ps2Path)}#{tag:X8}");
            var bytes = ReadSection(Path.Combine(build, ps2Path), tag);
            Assert.Equal(1616, bytes.Length);
            Assert.Equal(89, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(6)));
            Assert.False(bytes.AsSpan(1552).ContainsAnyExcept((byte)0));
            Assert.True(BosTexture.IsTexture(bytes));

            var texture = BosTexture.Parse(bytes, name);
            Assert.Equal((10, 10), (texture.Width, texture.Height));
            Assert.Equal(64, texture.TrailingPadLength);
            Assert.Equal(2, texture.Uploads.Count);
            Assert.Equal((16, 16), (texture.Uploads[0].Width, texture.Uploads[0].Height));
            Assert.Equal((8, 6), (texture.Uploads[1].Width, texture.Uploads[1].Height));
            Assert.True(texture.IsFullyCovered);
            Assert.True(texture.AlphaIsFlag);
            Assert.Equal(FlySwarmRgbaSha256, Convert.ToHexStringLower(SHA256.HashData(texture.Rgba)));

            var twin = BosXboxTexture.Parse(ReadSection(Path.Combine(resx, xboxPath), tag), name);
            Assert.Equal((10, 10), (twin.Width, twin.Height));
            for (var texel = 0; texel < 100; texel++)
            {
                for (var channel = 0; channel < 3; channel++)
                {
                    Assert.Equal(twin.Rgba[texel * 4 + channel], texture.Rgba[texel * 4 + channel]);
                }
            }
        }
    }

    /// <summary>
    ///     ⚑ The PS2 disc's texture census under the pad rule, with its controls (census_rules.py, 2026-10-12): 21,092
    ///     sections in 227 clumps; 2,985 header-shaped sections, 109 of them LONGER than declared, every one 1,616 bytes
    ///     with a zero tail; the probe claims 2,983 (2,876 exact, 107 padded: 64 bytes on 8, 96 on 97, 224 on 2) and
    ///     every claim parses. ⚠ The near miss: the two longer sections it refuses are SFX.CLP #2B6F780D and #65389D9E,
    ///     whose declared payload is one empty A+D packet and whose tail is 1,472 zero bytes; a rule taking any tail would
    ///     claim them and then fail to parse them. ⛔ Type control: no claim is a VAGp sound or an Xbox texture.
    /// </summary>
    [Fact]
    public void ThePs2DiscsTextureCensusMatchesTheMeasuredFigures()
    {
        var build = RequirePs2Build();
        var failures = new List<string>();
        var clumps = 0;
        var sections = 0;
        var headerShaped = 0;
        var longer = new List<(string Name, int Size, bool ZeroTail)>();
        var claims = 0;
        var exact = 0;
        var pads = new SortedDictionary<int, int>();
        var refusedLonger = new List<string>();
        var claimedSounds = 0;
        var claimedXboxTextures = 0;
        foreach (var path in Directory.EnumerateFiles(Path.Combine(build, "DATA"), "*.CLP", SearchOption.AllDirectories)
                     .Order(StringComparer.OrdinalIgnoreCase))
        {
            using var stream = File.OpenRead(path);
            if (!BosClumpFile.TryOpen(stream, Path.GetFileName(path), out var clump, out var openError))
            {
                failures.Add(openError);
                continue;
            }

            clumps++;
            foreach (var section in clump.Sections)
            {
                sections++;
                if (section.Size > LongestClaimable)
                {
                    continue;
                }

                var bytes = BosClumpFile.ReadSection(stream, section);
                var name = string.Create(CultureInfo.InvariantCulture,
                    $"{Path.GetFileName(path).ToUpperInvariant()}#{section.Tag:X8}");
                var shaped = IsHeaderShaped(bytes, out var declared);
                headerShaped += shaped ? 1 : 0;
                var isLonger = shaped && declared < bytes.Length;
                if (isLonger)
                {
                    longer.Add((name, bytes.Length, !bytes.AsSpan(declared).ContainsAnyExcept((byte)0)));
                }

                if (!BosTexture.IsTexture(bytes))
                {
                    if (isLonger)
                    {
                        refusedLonger.Add(name);
                    }

                    continue;
                }

                claims++;
                claimedSounds += bytes.AsSpan().StartsWith("VAGp"u8) ? 1 : 0;
                claimedXboxTextures += BosXboxTexture.IsTexture(bytes) ? 1 : 0;
                if (!BosTexture.TryParse(bytes, name, out var texture, out var parseError))
                {
                    failures.Add(parseError);
                    continue;
                }

                if (texture.TrailingPadLength == 0)
                {
                    exact++;
                }
                else
                {
                    pads[texture.TrailingPadLength] = pads.GetValueOrDefault(texture.TrailingPadLength) + 1;
                }
            }
        }

        Assert.Empty(failures);
        Assert.Equal((227, 21_092), (clumps, sections));
        Assert.Equal(2_985, headerShaped);
        Assert.Equal(109, longer.Count);
        Assert.All(longer, entry => Assert.Equal((1616, true), (entry.Size, entry.ZeroTail)));

        Assert.Equal((2_983, 2_876), (claims, exact));
        Assert.Equal("64: 8, 96: 97, 224: 2",
            string.Join(", ", pads.Select(pair => string.Create(CultureInfo.InvariantCulture, $"{pair.Key}: {pair.Value}"))));

        // The near miss, by name: both are header-shaped, 1,616 bytes, all-zero tails of 1,472 bytes, and not textures.
        Assert.Equal(["SFX.CLP#2B6F780D", "SFX.CLP#65389D9E"], refusedLonger.Order(StringComparer.Ordinal).ToList());

        Assert.Equal((0, 0), (claimedSounds, claimedXboxTextures));
    }

    /// <summary>
    ///     ⛔ The pad rule reaches no Xbox section: over the Xbox disc's 21,905 sections in 230 clumps (movies.clp, an empty
    ///     file, does not open) the PS2 probe claims none, as under the exact rule, and every section BosXboxTexture claims
    ///     (3,686) stays unclaimed by it. So the platform detection that asks both probes (BosLevelLocator) cannot change.
    /// </summary>
    [Fact]
    public void ThePs2ProbeClaimsNoXboxSection()
    {
        var resx = RequireXboxResx();
        var clumps = 0;
        var sections = 0;
        var xboxTextures = 0;
        var ps2Claims = new List<string>();
        foreach (var path in Directory.EnumerateFiles(resx, "*.clp", SearchOption.AllDirectories)
                     .Order(StringComparer.OrdinalIgnoreCase))
        {
            using var stream = File.OpenRead(path);
            if (!BosClumpFile.TryOpen(stream, Path.GetFileName(path), out var clump, out _))
            {
                continue;
            }

            clumps++;
            foreach (var section in clump.Sections)
            {
                sections++;
                if (section.Size > LongestClaimable)
                {
                    continue;
                }

                var bytes = BosClumpFile.ReadSection(stream, section);
                xboxTextures += BosXboxTexture.IsTexture(bytes) ? 1 : 0;
                if (BosTexture.IsTexture(bytes))
                {
                    ps2Claims.Add(string.Create(CultureInfo.InvariantCulture,
                        $"{Path.GetFileName(path)}#{section.Tag:X8}"));
                }
            }
        }

        Assert.Equal((230, 21_905), (clumps, sections));
        Assert.Equal(3_686, xboxTextures);
        Assert.Empty(ps2Claims);
    }
}
