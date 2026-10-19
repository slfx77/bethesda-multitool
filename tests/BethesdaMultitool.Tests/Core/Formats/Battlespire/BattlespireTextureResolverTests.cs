using BethesdaMultitool.Core.Formats.Bsa.Index;
using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Dds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     The resolver over synthetic <c>BSI.BSA</c> files (XnGine name-record BSAs holding two-pixel BSI images): a key that
///     names an image yields its pixels through the CMAP; the stem finds its entry by GAME.EXE's rule, the FIRST entry in
///     file order whose upper-cased name starts with the stem and has <c>.BSI</c> after it (an earlier longer name shadows
///     the exact one, and each such prefix match is listed); a stem no entry matches draws GAME.EXE's white fill 0xFFFE
///     and is reported; and a color key, in the 0xFFFF and the 0xFFF0 form alike, yields a solid texture without
///     touching the archive.
/// </summary>
public sealed class BattlespireTextureResolverTests : IDisposable
{
    /// <summary>Image(10, 40) through the gray CMAP: index 10 is 6-bit 2, widened to 8; index 40 is 6-bit 10, widened to 40.</summary>
    private static readonly byte[] ExactPixels = [8, 8, 8, 255, 40, 40, 40, 255];

    /// <summary>Image(20, 60) through the gray CMAP: 6-bit 5 widened to 20, 6-bit 15 widened to 60.</summary>
    private static readonly byte[] PrefixPixels = [20, 20, 20, 255, 60, 60, 60, 255];

    /// <summary>x555(0xFFFE &gt;&gt; 1) = (31, 31, 31), bit-replicated to 255: GAME.EXE's unresolved-stem fill.</summary>
    private static readonly byte[] White = [255, 255, 255, 255];

    /// <summary>0x632A &gt;&gt; 1 = 0x3195: R 12, G 12, B 21, widened to 99, 99, 173.</summary>
    private static readonly byte[] Slate = [99, 99, 173, 255];

    private static readonly string[] Bok2 = ["bok2"];

    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "bmt-bsi-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    /// <summary>A BSI chunk: 4-byte tag, BIG-endian u32 length, payload.</summary>
    private static byte[] Chunk(string tag, params byte[] payload)
    {
        var header = new byte[8];
        Encoding.ASCII.GetBytes(tag.PadRight(4)).CopyTo(header, 0);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), (uint)payload.Length);
        return [.. header, .. payload];
    }

    /// <summary>A 2x1 image whose pixels are two palette indices, through a gray CMAP (entry i = 6-bit i/4).</summary>
    private static byte[] Image(byte first = 10, byte second = 40)
    {
        var header = new byte[26];
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(4), 2);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(6), 1);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(14), 1);

        var map = new byte[768];
        for (var i = 0; i < 256; i++)
        {
            map[i * 3] = map[i * 3 + 1] = map[i * 3 + 2] = (byte)(i / 4);
        }

        return [.. Chunk("BHDR", header), .. Chunk("CMAP", map), .. Chunk("DATA", first, second), .. Chunk("END ")];
    }

    /// <summary>An XnGine name-record BSA: u16 count, u16 0x0100, payloads, then 18-byte directory records, in the order given.</summary>
    private static byte[] Bsa(params (string Name, byte[] Payload)[] entries)
    {
        var file = new List<byte>();
        file.AddRange(BitConverter.GetBytes((ushort)entries.Length));
        file.AddRange(BitConverter.GetBytes((ushort)0x0100));
        foreach (var (_, payload) in entries)
        {
            file.AddRange(payload);
        }

        foreach (var (name, payload) in entries)
        {
            var record = new byte[18];
            Encoding.ASCII.GetBytes(name).CopyTo(record, 0);
            BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(14), payload.Length);
            file.AddRange(record);
        }

        return [.. file];
    }

    /// <summary>Writes <c>BSI.BSA</c> holding the entries, in that directory order, into a fresh folder under the root.</summary>
    private string WriteArchive(string folder, params (string Name, byte[] Payload)[] entries)
    {
        var directory = Path.Combine(_root, folder);
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(Path.Combine(directory, "BSI.BSA"), Bsa(entries));
        return directory;
    }

    /// <summary>The (archive, record) pair of a stem's key, split the way a sub-mesh carries it.</summary>
    private static (int Archive, int Record) KeyOf(string stem)
    {
        var key = BattlespireTextureName.Encode(stem);
        return ((int)(key >> 16), (int)(key & 0xFFFF));
    }

    private static void AssertSolid(byte[] expected, DecodedTexture? decoded)
    {
        Assert.NotNull(decoded);
        Assert.Equal((BattlespireTextureResolver.SolidColorTextureSize, BattlespireTextureResolver.SolidColorTextureSize),
            (decoded.Width, decoded.Height));
        Assert.All(Enumerable.Range(0, decoded.Pixels.Length / 4),
            i => Assert.Equal(expected, decoded.Pixels.AsSpan(i * 4, 4).ToArray()));
    }

    [Fact]
    public void ANamedKey_ResolvesToTheImagesPixelsThroughItsColourMap()
    {
        using var resolver = BattlespireTextureResolver.Open(ArchiveReader.Opener, WriteArchive("exact", ("WALL35.BSI", Image())));
        Assert.True(resolver.HasArchive);

        var decoded = resolver.ResolveDecoded(0xC4EB, 0xA5BD);
        Assert.NotNull(decoded);
        Assert.Equal((2, 1), (decoded.Width, decoded.Height));
        // Index 10 -> 6-bit 2 -> 8; index 40 -> 6-bit 10 -> 40; opaque.
        Assert.Equal(ExactPixels, decoded.Pixels);

        var png = resolver.Resolve(0xC4EB, 0xA5BD);
        Assert.NotNull(png);
        Assert.Equal(("wall35", 2, 1), (png.Name, png.Width, png.Height));
        Assert.Equal("battlespire/bsi/wall35", BattlespireTextureResolver.TexturePathFor(0xC4EB, 0xA5BD));
        Assert.Empty(resolver.MissingNames);

        var lookup = Assert.Single(resolver.Lookups);
        Assert.Equal(("wall35", "WALL35.BSI", BattlespireBsiMatch.Exact), (lookup.Stem, lookup.EntryName, lookup.Match));
        Assert.Same(lookup, resolver.Lookup(0xC4EB, 0xA5BD));
        Assert.Empty(resolver.PrefixMatches);
    }

    [Fact]
    public void AStem_TakesTheFirstEntryInFileOrder_SoAnEarlierLongerNameShadowsTheExactOne_AndIsListed()
    {
        var (archive, record) = KeyOf("strut0");
        using var resolver = BattlespireTextureResolver.Open(ArchiveReader.Opener, WriteArchive("shadowed",
            ("STRUT01.BSI", Image(20, 60)), ("STRUT0.BSI", Image())));

        Assert.Equal(PrefixPixels, resolver.ResolveDecoded(archive, record)!.Pixels);
        var lookup = Assert.Single(resolver.PrefixMatches);
        Assert.Equal(("strut0", "STRUT01.BSI", BattlespireBsiMatch.Prefix), (lookup.Stem, lookup.EntryName, lookup.Match));
        Assert.Contains("STRUT0*.BSI -> STRUT01.BSI (prefix", lookup.Describe(), StringComparison.Ordinal);
        Assert.Empty(resolver.MissingNames);

        // The material keeps the plane's stem: the GLB names it strut0 and the viewer path is the stem's.
        Assert.Equal("strut0", resolver.Resolve(archive, record)!.Name);
        Assert.Equal("battlespire/bsi/strut0", BattlespireTextureResolver.TexturePathFor(archive, record));

        // Control: with the exact name first in the directory, the exact name answers and nothing is a prefix match.
        using var exactFirst = BattlespireTextureResolver.Open(ArchiveReader.Opener, WriteArchive("exact-first",
            ("STRUT0.BSI", Image()), ("STRUT01.BSI", Image(20, 60))));
        Assert.Equal(ExactPixels, exactFirst.ResolveDecoded(archive, record)!.Pixels);
        Assert.Equal(BattlespireBsiMatch.Exact, exactFirst.Lookup(archive, record)!.Match);
        Assert.Empty(exactFirst.PrefixMatches);
    }

    [Fact]
    public void TheLookup_FoldsCase_AndNeedsDotBsiAfterTheStem()
    {
        // STRUT01.TXT starts with the stem but has no ".BSI" after it, so the lower-case strut02.bsi answers.
        var (archive, record) = KeyOf("strut0");
        using var resolver = BattlespireTextureResolver.Open(ArchiveReader.Opener, WriteArchive("folded",
            ("STRUT01.TXT", Image(20, 60)), ("strut02.bsi", Image())));

        Assert.Equal(ExactPixels, resolver.ResolveDecoded(archive, record)!.Pixels);
        var lookup = Assert.Single(resolver.Lookups);
        Assert.Equal(("strut02.bsi", BattlespireBsiMatch.Prefix), (lookup.EntryName, lookup.Match));

        // Control: with only the .TXT entry nothing matches, so the stem draws the white fill.
        using var textOnly = BattlespireTextureResolver.Open(ArchiveReader.Opener, WriteArchive("text-only", ("STRUT01.TXT", Image(20, 60))));
        AssertSolid(White, textOnly.ResolveDecoded(archive, record));
        Assert.Equal(BattlespireBsiMatch.Unresolved, textOnly.Lookup(archive, record)!.Match);
    }

    [Fact]
    public void ANameNoEntryMatches_DrawsGameExesWhiteFill_AndIsReportedOnce()
    {
        // bok2 = 0x46E09ABF: a legal name. BOK.BSI is shorter than the stem (the retail HAND.BSI against hand00), so no
        // entry matches BOK2*.BSI and GAME.EXE draws the plane as the solid fill word 0xFFFE.
        using var resolver = BattlespireTextureResolver.Open(ArchiveReader.Opener, WriteArchive("unresolved",
            ("WALL35.BSI", Image()), ("BOK.BSI", Image(20, 60))));

        AssertSolid(White, resolver.ResolveDecoded(0x46E0, 0x9ABF));
        var png = resolver.Resolve(0x46E0, 0x9ABF);
        Assert.NotNull(png);
        Assert.Equal(("bok2", BattlespireTextureResolver.SolidColorTextureSize), (png.Name, png.Width));
        Assert.Equal("battlespire/bsi/bok2", BattlespireTextureResolver.TexturePathFor(0x46E0, 0x9ABF));

        // Asked twice, reported once, with the rule that left it unresolved.
        resolver.ResolveDecoded(0x46E0, 0x9ABF);
        Assert.Equal(Bok2, resolver.MissingNames);
        var lookup = Assert.Single(resolver.Lookups);
        Assert.Equal(("bok2", BattlespireBsiMatch.Unresolved), (lookup.Stem, lookup.Match));
        Assert.Null(lookup.EntryName);
        Assert.Contains("BOK2*.BSI matches no BSI.BSA entry", lookup.Describe(), StringComparison.Ordinal);
        Assert.Contains("0xFFFE", lookup.Describe(), StringComparison.Ordinal);
        Assert.Empty(resolver.PrefixMatches);
    }

    [Fact]
    public void AColourKey_BecomesASolidTexture_EvenWithoutAnArchive()
    {
        using var resolver = BattlespireTextureResolver.Open(ArchiveReader.Opener, Path.Combine(_root, "nowhere"));
        Assert.False(resolver.HasArchive);

        AssertSolid(Slate, resolver.ResolveDecoded(0xFFFF, 0x632A));
        Assert.Equal("color_3195", resolver.Resolve(0xFFFF, 0x632A)!.Name);
        Assert.Equal("battlespire/color/3195", BattlespireTextureResolver.TexturePathFor(0xFFFF, 0x632A));
        Assert.Null(resolver.Lookup(0xFFFF, 0x632A));

        // Without the archive a NAMED key resolves to nothing (not the white fill: no directory said "no match"), and
        // nothing is reported or looked up.
        Assert.Null(resolver.Resolve(0xC4EB, 0xA5BD));
        Assert.Null(resolver.Lookup(0xC4EB, 0xA5BD));
        Assert.Empty(resolver.MissingNames);
        Assert.Empty(resolver.Lookups);
        Assert.Null(BattlespireTextureResolver.TexturePathFor(0xF423, 0xFFFF));
    }

    [Fact]
    public void TheFff0Form_IsASolidPlaneLikeFfff_AndNeverTouchesTheArchive()
    {
        // GAME.EXE binds high word 0xFFF0 down the same verbatim path as 0xFFFF in the hi-color mode retail runs.
        using var resolver = BattlespireTextureResolver.Open(ArchiveReader.Opener, WriteArchive("fff0", ("WALL35.BSI", Image())));

        AssertSolid(Slate, resolver.ResolveDecoded(0xFFF0, 0x632A));
        Assert.Equal("color_3195", resolver.Resolve(0xFFF0, 0x632A)!.Name);
        Assert.Equal("battlespire/color/3195", BattlespireTextureResolver.TexturePathFor(0xFFF0, 0x632A));
        Assert.Null(resolver.Lookup(0xFFF0, 0x632A));
        Assert.Empty(resolver.Lookups);
        Assert.Empty(resolver.MissingNames);
    }
}
