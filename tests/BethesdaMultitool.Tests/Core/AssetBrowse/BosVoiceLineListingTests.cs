using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     A Brotherhood of Steel level's voice lines as entries of its streamed clump: <c>SYN_T.CLP</c> with a
///     <c>.vat</c> section, and the line directory in the <c>SYN.CLP</c> beside it. Both clumps come from
///     <see cref="BosClumpFixture" />.
/// </summary>
public sealed class BosVoiceLineListingTests : IDisposable
{
    private const int Unit = 2048;

    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "bmt-bos-voices-" + Guid.NewGuid().ToString("N"));

    public BosVoiceLineListingTests()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        Directory.Delete(_directory, true);
    }

    /// <summary>
    ///     The sections keep their places and the lines follow, each with its own bytes: a repeated name takes the
    ///     ordinal before its extension, and an entry the directory gives no bytes is listed empty.
    /// </summary>
    [Fact]
    public void AStreamedClumpListsTheLinesItsNeighborNames()
    {
        var (path, bank) = Write([
            ("Ruby_02.vag", 0), ("Ruby_02.anm", Unit), ("ruby_02.VAG", 2 * Unit), ("Vidya_01.vag", 3 * Unit)
        ]);

        using var reader = ArchiveReader.Open(path);
        var entries = reader.ListFiles();

        Assert.Equal([
            BosClumpBackend.TagName(BosAssetHash.Compute("syn.vat")), "voices/Ruby_02.vag", "voices/Ruby_02.anm",
            "voices/ruby_02~1.VAG", "voices/Vidya_01.vag"
        ], entries.Select(static entry => entry.FullPath));
        Assert.Equal([3L * Unit, Unit, Unit, Unit, 0], entries.Select(static entry => entry.Size));
        Assert.Equal(("voices", "ruby_02~1.VAG", ".vag"),
            (entries[3].FolderPath, entries[3].Name, entries[3].Extension));
        Assert.Equal(bank, reader.Extract(entries[0]));
        Assert.Equal(bank[..Unit], reader.Extract(entries[1]));
        Assert.Equal(bank[(2 * Unit)..], reader.Extract(entries[3]));
        Assert.Empty(reader.Extract(entries[4]));
    }

    /// <summary>In the Assets tree a line is audio and plays; the face animation and an empty line are not.</summary>
    [Fact]
    public void ALinePlaysInTheAssetsTree()
    {
        var token = TestContext.Current.CancellationToken;
        var (path, _) = Write([
            ("Ruby_02.vag", 0), ("Ruby_02.anm", Unit), ("Ruby_03.vag", 2 * Unit), ("Vidya_01.vag", 3 * Unit)
        ]);
        using var session = AssetBrowseSession.OpenArchive(path, sniffContent: true, cancellationToken: token);
        var lines = Assert.Single(session.Root.Children, static child => child.Name == "voices").Children
            .ToDictionary(static node => node.Name, StringComparer.Ordinal);

        Assert.Equal((true, true, false, false), (AssetAudioSource.CanPlay(lines["Ruby_02.vag"]),
            AssetAudioSource.CanPlay(lines["Ruby_03.vag"]), AssetAudioSource.CanPlay(lines["Ruby_02.anm"]),
            AssetAudioSource.CanPlay(lines["Vidya_01.vag"])));
        var played = Assert.NotNull(AssetAudioSource.TryLoad(session, lines["Ruby_03.vag"], token));
        Assert.Equal((23977, 1, 5 * 28), (played.SampleRate, played.Channels, played.FrameCount));
    }

    /// <summary>
    ///     Near misses: with no clump beside it, with one whose directory ends elsewhere, or under another name, the
    ///     streamed clump lists its section alone.
    /// </summary>
    [Fact]
    public void WithoutItsDirectoryTheClumpListsTheSectionAlone()
    {
        var (path, _) = Write([("Ruby_02.vag", 0)]);
        var renamed = Path.Combine(_directory, "SYN.OTHER.CLP");
        File.Copy(path, renamed);
        Assert.Equal((2, 1), (Count(path), Count(renamed)));

        File.WriteAllBytes(Path.Combine(_directory, "SYN.CLP"), Resident([("Ruby_02.vag", 0)], 2 * Unit));
        Assert.Equal(1, Count(path));

        File.Delete(Path.Combine(_directory, "SYN.CLP"));
        Assert.Equal(1, Count(path));

        static int Count(string clump)
        {
            using var reader = ArchiveReader.Open(clump);
            return reader.ListFiles().Count;
        }
    }

    /// <summary>Writes the pair: three units of bank, lines of 3 and 5 blocks in the first and third.</summary>
    private (string Path, byte[] Bank) Write((string Name, int Offset)[] lines)
    {
        var bank = new byte[3 * Unit];
        Line(3).CopyTo(bank, 0);
        bank.AsSpan(Unit, Unit).Fill(0xEE);
        Line(5).CopyTo(bank, 2 * Unit);
        var path = Path.Combine(_directory, "SYN_T.CLP");
        File.WriteAllBytes(path, BosClumpFixture.Build(BosClumpFile.StreamedPageLength,
            [new BosClumpFixture.Entry(BosAssetHash.Compute("syn.vat"), bank)], "syn.vat"));
        File.WriteAllBytes(Path.Combine(_directory, "SYN.CLP"), Resident(lines, bank.Length));
        return (path, bank);
    }

    private static byte[] Resident((string Name, int Offset)[] lines, int end)
    {
        var directory = new byte[(lines.Length + 1) * BosVoiceBank.RecordLength];
        for (var i = 0; i < lines.Length; i++)
        {
            var record = directory.AsSpan(i * BosVoiceBank.RecordLength, BosVoiceBank.RecordLength);
            Encoding.ASCII.GetBytes(lines[i].Name).CopyTo(record);
            BinaryPrimitives.WriteInt32LittleEndian(record[64..], lines[i].Offset);
        }

        BinaryPrimitives.WriteInt32LittleEndian(directory.AsSpan(directory.Length - 4), end);
        return BosClumpFixture.Build(BosClumpFile.ResidentPageLength,
            [new BosClumpFixture.Entry(0x1234u, new byte[40]), new BosClumpFixture.Entry(0x67030D49u, directory)]);
    }

    private static byte[] Line(int audible)
    {
        var line = new byte[Unit];
        for (var block = 0; block < audible; block++)
        {
            BosPs2SoundFixture.Block(2).CopyTo(line, block * 16);
        }

        BosPs2SoundFixture.Block(0, 7).CopyTo(line, audible * 16);
        return line;
    }
}
