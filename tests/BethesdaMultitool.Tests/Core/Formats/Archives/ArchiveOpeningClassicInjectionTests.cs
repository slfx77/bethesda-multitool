using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Archives;

/// <summary>Exercises the remaining classic reader capability paths against supplied archive contents.</summary>
public sealed class ArchiveOpeningClassicInjectionTests
{
    private static readonly byte[] FlatPixels = [8, 8, 8, 255, 40, 40, 40, 255];
    private static readonly byte[] PrefixPixels = [20, 20, 20, 255, 60, 60, 60, 255];

    [Fact]
    public void BattlespireFlatUsesInjectedPixelsAndRetiresItsArchive()
    {
        using var directory = new BsiDirectory(createAnchor: true);
        var backend = new PayloadBackend(("FLMW00.BSI", Image(10, 40)));
        var opener = new SuppliedOpener(backend);

        using (var source = BattlespireFlatSpriteSource.Open(opener, directory.Path))
        {
            Assert.Equal(directory.ArchivePath, Assert.Single(opener.Paths));
            Assert.Empty(backend.Extracted);
            var record = source.Register("flmw00");
            var decoded = source.ResolveDecoded(Bs6FlatBillboard.FlatTextureArchive, record);
            Assert.NotNull(decoded);
            Assert.Equal((2, 1), (decoded.Width, decoded.Height));
            Assert.Equal(FlatPixels, decoded.Pixels);
            var second = source.ResolveDecoded(Bs6FlatBillboard.FlatTextureArchive, record);
            Assert.NotNull(second);
            Assert.Equal(FlatPixels, second.Pixels);
            Assert.Equal("FLMW00.BSI", Assert.Single(backend.Extracted));
            Assert.Equal(0, backend.DisposeCalls);
        }

        Assert.Equal(1, backend.DisposeCalls);
    }

    [Fact]
    public void BattlespireTextureUsesInjectedDirectoryOrderAndCachesTheDecodedImage()
    {
        using var directory = new BsiDirectory(createAnchor: true);
        var backend = new PayloadBackend(("GOLD00.BSI", Image(20, 60)), ("GOLD.BSI", Image(10, 40)));
        var opener = new SuppliedOpener(backend);
        var key = BattlespireTextureName.Encode("gold");
        var archive = (int)(key >> 16);
        var record = (int)(key & 0xFFFF);

        using (var source = BattlespireTextureResolver.Open(opener, directory.Path))
        {
            Assert.True(source.HasArchive);
            Assert.Equal(directory.ArchivePath, Assert.Single(opener.Paths));
            Assert.Empty(backend.Extracted);
            var decoded = source.ResolveDecoded(archive, record);
            Assert.NotNull(decoded);
            Assert.Equal(PrefixPixels, decoded.Pixels);
            Assert.Same(decoded, source.ResolveDecoded(archive, record));
            Assert.Equal("GOLD00.BSI", Assert.Single(backend.Extracted));
            Assert.Single(source.PrefixMatches);
            Assert.Equal(0, backend.DisposeCalls);
        }

        Assert.Equal(1, backend.DisposeCalls);
    }

    [Fact]
    public void BattlespireMissingArchiveDoesNotInvokeEitherSuppliedOpener()
    {
        using var directory = new BsiDirectory(createAnchor: false);
        var backend = new PayloadBackend();
        var opener = new SuppliedOpener(backend);
        using (var flat = BattlespireFlatSpriteSource.Open(opener, directory.Path))
        using (var texture = BattlespireTextureResolver.Open(opener, directory.Path))
        {
            Assert.False(texture.HasArchive);
            Assert.Null(flat.ResolveDecoded(Bs6FlatBillboard.FlatTextureArchive, flat.Register("flmw00")));
            Assert.Empty(opener.Paths);
            Assert.Empty(backend.Extracted);
        }

        Assert.Equal(0, backend.DisposeCalls);
    }

    [Fact]
    public void DaggerfallReadsAllInjectedRegionsAndClosesArchiveBeforeReturning()
    {
        DaggerfallMapsFixture.Location[] location =
        [
            DaggerfallMapsFixture.Make("Injected Town", 26504, 36664, locationId: 50026)
        ];
        var files = new List<(string Name, byte[] Bytes)>();
        for (var region = 0; region < DaggerfallMapsFile.RegionCount; region++)
        {
            var suffix = region.ToString("D3", CultureInfo.InvariantCulture);
            files.Add(("mapnames." + suffix, region == 17 ? DaggerfallMapsFixture.Names(location) : []));
            files.Add(("maptable." + suffix, region == 17 ? DaggerfallMapsFixture.Table(location) : []));
            files.Add(("mappitem." + suffix, region == 17 ? DaggerfallMapsFixture.Exteriors(location) : []));
            files.Add(("mapditem." + suffix, region == 17 ? DaggerfallMapsFixture.Dungeons(location) : []));
        }

        var backend = new PayloadBackend([.. files]);
        var opener = new SuppliedOpener(backend);
        var maps = DaggerfallMapsFile.Open(opener, "injected-maps.bsa");

        Assert.Equal("injected-maps.bsa", Assert.Single(opener.Paths));
        Assert.Equal(1, backend.DisposeCalls);
        Assert.Equal(62, maps.Regions.Count);
        Assert.Equal(1, maps.LocationCount);
        var town = Assert.Single(maps.Regions[17].Locations);
        Assert.Equal("Injected Town", town.Name);
        Assert.Equal(50026, town.LocationId);
        Assert.Equal((207, 213), (town.MapPixelX, town.MapPixelY));
        Assert.Empty(maps.Regions[0].Locations);
        Assert.Empty(maps.Regions[61].Locations);
        Assert.Equal(248, backend.Extracted.Count);
        Assert.Equal(248, backend.Extracted.Distinct(StringComparer.Ordinal).Count());
    }

    // A two-pixel BSI with the established gray CMAP fixture; no HICL is present.
    private static byte[] Image(byte first, byte second)
    {
        var header = new byte[26];
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(4), 2);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(6), 1);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(14), 1);
        var palette = new byte[768];
        for (var index = 0; index < 256; index++)
        {
            palette[index * 3] = palette[index * 3 + 1] = palette[index * 3 + 2] = (byte)(index / 4);
        }

        return [.. Chunk("BHDR", header), .. Chunk("CMAP", palette), .. Chunk("DATA", [first, second]), .. Chunk("END ", [])];
    }

    private static byte[] Chunk(string tag, byte[] payload)
    {
        var result = new byte[8 + payload.Length];
        Encoding.ASCII.GetBytes(tag).CopyTo(result, 0);
        BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(4), (uint)payload.Length);
        payload.CopyTo(result, 8);
        return result;
    }

    private sealed class SuppliedOpener(PayloadBackend backend) : IArchiveOpener
    {
        public List<string> Paths { get; } = [];

        public ArchiveHandle Open(string path)
        {
            Paths.Add(path);
            return new ArchiveHandle(backend);
        }

        public ArchiveHandle? TryOpenInMemory(byte[] bytes, string name)
            => throw new InvalidOperationException("These readers must use the supplied physical opener.");
    }

    private sealed class PayloadBackend(params (string Name, byte[] Bytes)[] files) : IArchiveBackend
    {
        private readonly ArchiveEntry[] _entries = files.Select(file =>
            new ArchiveEntry(file.Name, string.Empty, file.Name, System.IO.Path.GetExtension(file.Name),
                file.Bytes.Length, 0, false, file.Bytes)).ToArray();

        public string FormatName => "Injected";
        public string PlatformLabel => "Synthetic";
        public int TotalFiles => _entries.Length;
        public List<string> Extracted { get; } = [];
        public int DisposeCalls { get; private set; }

        public IReadOnlyList<ArchiveEntry> ListFiles() => _entries;

        public byte[] Extract(ArchiveEntry entry)
        {
            Assert.Equal(0, DisposeCalls);
            Assert.Contains(entry, _entries);
            Extracted.Add(entry.FullPath);
            return files.Single(file => file.Name == entry.FullPath).Bytes;
        }

        public Stream OpenRead(ArchiveEntry entry)
            => throw new InvalidOperationException("These readers extract individual entries.");

        public void Dispose() => DisposeCalls++;
    }

    private sealed class BsiDirectory : IDisposable
    {
        public BsiDirectory(bool createAnchor)
        {
            Path = Directory.CreateTempSubdirectory("bmt-injected-bsi-").FullName;
            if (createAnchor)
            {
                using var file = new FileStream(ArchivePath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            }
        }

        public string Path { get; }
        public string ArchivePath => System.IO.Path.Combine(Path, "BSI.BSA");

        public void Dispose()
        {
            File.Delete(ArchivePath);
            Directory.Delete(Path);
        }
    }
}
