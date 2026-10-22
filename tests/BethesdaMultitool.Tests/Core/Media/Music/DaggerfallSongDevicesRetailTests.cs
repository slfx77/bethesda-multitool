using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Media.Music;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Music;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>), V-DEV of TestOutput/quiet-music-investigation-20261020/DESIGN.md section 4: the
///     song tables <see cref="DaggerfallSongDevices" /> carries are the ones in FALL.EXE, read out of both builds by
///     content (TestOutput/music-s2-gm-renderer-20261021, receipts/scripts/song_tables.py, whose output for both builds
///     is under receipts/out). A Linear Executable stores a data pointer as its target's offset within the target object
///     (an off32 fixup adds the base at load time), and every .hmi name lives in the last object, so table A and table B
///     are the runs of consecutive dwords there that each point at a .hmi name, and a code pair is a dword in the code
///     object pointing at one with another 9 bytes later. MIDI.BSA's songs are then classified: every one but 21.HMI.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallSongDevicesRetailTests
{
    private const string FallExe107Sha256 = "0c89487dc2e08f5a811c548d509d873fc7c868c6ab5b191cdca087ccff4c1bea";
    private const string FallExeCd10Sha256 = "ee37d9e5ab6fdf052b6968c52e03e4149bbfe51a199613fb5e837f48cb062b53";

    /// <summary>
    ///     Both builds hold the carried tables at the carried addresses: 130 .hmi names (exactly the songs named), table A
    ///     (122 slots) and table B (20) as the only pointer runs, and the eight code pairs. Table A's halves are pinned by
    ///     the data, not chosen: at its split, slot 61, no song sits in both halves; at 60, 10.HMI does, at 62 FM_DNGN1.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FallExe_HoldsTheCarriedSongTables(bool cd)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = cd ? RealAssetPaths.Classics.DaggerfallCdFallExe() : RealAssetPaths.Classics.DaggerfallFallExe();
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(cd ? "Daggerfall 1.0 CD FALL.EXE" : "Daggerfall 1.07 FALL.EXE"));
        var exe = File.ReadAllBytes(path);

        Assert.Equal(cd ? FallExeCd10Sha256 : FallExe107Sha256, Convert.ToHexStringLower(SHA256.HashData(exe)));
        var objects = Objects(exe);
        Assert.Equal((3, 0x10000u, cd ? 0x160000u : 0x170000u), (objects.Count, objects[0].Base, objects[^1].Base));
        var names = HmiNames(objects[^1].Bytes);
        Assert.Equal(DaggerfallSongDevices.Songs.Keys.Order(StringComparer.Ordinal),
            names.Values.Order(StringComparer.Ordinal));

        var runs = Runs(objects[^1], names);
        Assert.Equal(2, runs.Count);
        Assert.Equal(cd ? DaggerfallSongDevices.TableACd10 : DaggerfallSongDevices.TableA107, runs[0].Address);
        Assert.Equal(DaggerfallSongDevices.TableA, runs[0].Names);
        Assert.Equal(cd ? DaggerfallSongDevices.TableBCd10 : DaggerfallSongDevices.TableB107, runs[1].Address);
        Assert.Equal(DaggerfallSongDevices.TableB, runs[1].Names);
        Assert.Equal(DaggerfallSongDevices.CodePairs.Select(p => (cd ? p.AddressCd10 : p.Address107, p.GeneralMidi, p.Fm)),
            CodePairs(objects[0], names));

        Assert.Empty(InBothHalves(runs[0].Names, DaggerfallSongDevices.TableAFmStart));
        Assert.Equal("10.HMI", Assert.Single(InBothHalves(runs[0].Names, 60)));
        Assert.Equal("FM_DNGN1.HMI", Assert.Single(InBothHalves(runs[0].Names, 62)));
    }

    /// <summary>
    ///     MIDI.BSA's 131 songs: 71 General MIDI, 59 FM, and 21.HMI, which FALL.EXE names nowhere; the read part (table A)
    ///     and the inferred part (table B and the code pairs) reported apart, 55 + 45 and 16 + 14.
    /// </summary>
    [Fact]
    public void MidiBsa_EverySongButOneIsClassified()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("Daggerfall (ARENA2)"));
        var path = Path.Combine(arena2, "MIDI.BSA");
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage("MIDI.BSA"));
        using var archive = ArchiveReader.Open(path);

        var songs = archive.ListFiles().Select(static e => DaggerfallSongDevices.Classify(e.Name)).ToList();

        Assert.Equal(131, songs.Count);
        Assert.Equal("21.HMI", Assert.Single(songs, static s => s.Class == DaggerfallSongDeviceClass.Unclassified).Song);
        Assert.Equal((55, 16, 45, 14), (
            songs.Count(static s => s is { Class: DaggerfallSongDeviceClass.GeneralMidi, Evidence: DaggerfallSongEvidence.Read }),
            songs.Count(static s => s is { Class: DaggerfallSongDeviceClass.GeneralMidi, Evidence: DaggerfallSongEvidence.Inferred }),
            songs.Count(static s => s is { Class: DaggerfallSongDeviceClass.Fm, Evidence: DaggerfallSongEvidence.Read }),
            songs.Count(static s => s is { Class: DaggerfallSongDeviceClass.Fm, Evidence: DaggerfallSongEvidence.Inferred })));
        Assert.All(songs, static s => Assert.True(HmiFile.IsHmiFileName(s.Song)));
    }

    /// <summary>The songs a split of table A at <paramref name="split" /> would put in both halves.</summary>
    private static List<string> InBothHalves(IReadOnlyList<string> table, int split)
    {
        return
        [
            .. table.Select((song, slot) => (Song: song, Fm: slot >= split))
                .GroupBy(static p => p.Song, StringComparer.Ordinal)
                .Where(static g => g.Select(static p => p.Fm).Distinct().Count() == 2)
                .Select(static g => g.Key)
        ];
    }

    /// <summary>One object of a Linear Executable, its pages laid out from its base.</summary>
    private sealed record LeObject(uint Base, byte[] Bytes);

    /// <summary>
    ///     The objects of a Linear Executable: the LE header at the offset the MZ header names (+0x3C); its object table
    ///     (+0x40, +0x44 entries of 24 bytes: virtual size, base, flags, first page, page count) and page map (+0x48: a
    ///     24-bit page number high byte first, then flags) over the data pages (+0x80, from the file's start; pages of
    ///     +0x28 bytes, the file's last page +0x2C bytes, +0x14 pages in all).
    /// </summary>
    private static List<LeObject> Objects(byte[] exe)
    {
        var header = BinaryPrimitives.ReadInt32LittleEndian(exe.AsSpan(0x3C));
        Assert.Equal("LE", Encoding.ASCII.GetString(exe, header, 2));
        var pageCount = Field(0x14);
        var pageSize = Field(0x28);
        var lastPageBytes = Field(0x2C);
        var objectTable = Field(0x40);
        var objectCount = Field(0x44);
        var pageMap = Field(0x48);
        var dataPages = Field(0x80);
        var objects = new List<LeObject>();
        for (var i = 0; i < objectCount; i++)
        {
            var entry = exe.AsSpan(header + objectTable + (24 * i), 24);
            var virtualSize = BinaryPrimitives.ReadInt32LittleEndian(entry);
            var firstPage = BinaryPrimitives.ReadInt32LittleEndian(entry[12..]);
            var pages = BinaryPrimitives.ReadInt32LittleEndian(entry[16..]);
            var bytes = new byte[Math.Max(virtualSize, pages * pageSize)];
            for (var k = 0; k < pages; k++)
            {
                var map = exe.AsSpan(header + pageMap + (4 * (firstPage - 1 + k)), 3);
                var page = (map[0] << 16) | (map[1] << 8) | map[2];
                var length = firstPage + k == pageCount ? lastPageBytes : pageSize;
                exe.AsSpan(dataPages + ((page - 1) * pageSize), length).CopyTo(bytes.AsSpan(k * pageSize));
            }

            objects.Add(new LeObject(BinaryPrimitives.ReadUInt32LittleEndian(entry[4..]), bytes));
        }

        return objects;

        int Field(int offset)
        {
            return BinaryPrimitives.ReadInt32LittleEndian(exe.AsSpan(header + offset));
        }
    }

    /// <summary>Every NUL-terminated name ending in .HMI (any case) in an object: its offset there, and the name upper case.</summary>
    private static Dictionary<uint, string> HmiNames(byte[] bytes)
    {
        var names = new Dictionary<uint, string>();
        for (var dot = 1; dot + 5 <= bytes.Length; dot++)
        {
            if (bytes[dot] != (byte)'.' || bytes[dot + 4] != 0 ||
                !Encoding.ASCII.GetString(bytes, dot, 4).Equals(".hmi", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var start = dot;
            while (start > 0 && bytes[start - 1] is >= 0x21 and < 0x7F)
            {
                start--;
            }

            names[(uint)start] = Encoding.ASCII.GetString(bytes, start, dot + 4 - start).ToUpperInvariant();
        }

        return names;
    }

    /// <summary>The runs of two or more consecutive aligned dwords that each point at a .hmi name, with their addresses.</summary>
    private static List<(uint Address, List<string> Names)> Runs(LeObject data, Dictionary<uint, string> names)
    {
        var runs = new List<(uint Address, List<string> Names)>();
        var current = new List<string>();
        uint start = 0;
        for (var offset = 0; offset + 4 <= data.Bytes.Length; offset += 4)
        {
            if (names.TryGetValue(BinaryPrimitives.ReadUInt32LittleEndian(data.Bytes.AsSpan(offset)), out var name))
            {
                if (current.Count == 0)
                {
                    start = data.Base + (uint)offset;
                }

                current.Add(name);
                continue;
            }

            if (current.Count > 1)
            {
                runs.Add((start, current));
            }

            current = [];
        }

        if (current.Count > 1)
        {
            runs.Add((start, current));
        }

        return runs;
    }

    /// <summary>Every dword of the code object that points at a .hmi name with another 9 bytes later, at its address.</summary>
    private static List<(uint Address, string GeneralMidi, string Fm)> CodePairs(LeObject code, Dictionary<uint, string> names)
    {
        var pairs = new List<(uint Address, string GeneralMidi, string Fm)>();
        for (var offset = 0; offset + 13 <= code.Bytes.Length; offset++)
        {
            if (names.TryGetValue(BinaryPrimitives.ReadUInt32LittleEndian(code.Bytes.AsSpan(offset)), out var first) &&
                names.TryGetValue(BinaryPrimitives.ReadUInt32LittleEndian(code.Bytes.AsSpan(offset + 9)), out var second))
            {
                pairs.Add((code.Base + (uint)offset, first, second));
            }
        }

        return pairs;
    }
}
