using System.IO.Compression;
using System.Text;
using BethesdaMultitool.Core.Formats.InstallShield;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.InstallShield;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Vfs;

public sealed class InstallerPluginSourceTests : IDisposable
{
    private static readonly byte[] LooseTexture = [5];
    private static readonly byte[] TribunalTexture = [8];
    private static readonly byte[] ArchivedTexture = [2, 2];

    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("bmt-disc-plugin-");

    [Fact]
    public void WinningDescriptorReopensIndependentlyAndIsBoundToItsSelectedHeader()
    {
        using var first = new MorrowindInstallerFixture();
        using var second = new MorrowindInstallerFixture();
        var header = first.Write(("Data Files/Morrowind.esm", "TES3first"u8.ToArray()),
            ("Data Files/Morrowind.esm", "TES3winner"u8.ToArray()), ("_InstallShield/Morrowind.esm", [0]),
            ("Data Files/subdir/editor.esp", [0]));
        var elsewhere = second.Write(("Data Files/Morrowind.esm", "TES3other"u8.ToArray()));
        var volume = Path.ChangeExtension(header, ".cab");
        var winner = Assert.Single(InstallerPluginSource.Discover(volume));
        Assert.Equal(1, winner.DescriptorIndex);
        Assert.Equal("Data Files/Morrowind.esm", winner.EntryPath);
        Assert.Equal("Morrowind.esm", Path.GetFileName(winner.Identity));
        Assert.Equal(volume, Assert.Single(winner.VolumePaths));
        Assert.Equal(winner, Assert.Single(InstallerPluginSource.Discover(Path.GetDirectoryName(header)!)));
        Assert.NotEqual(winner.Identity, Assert.Single(InstallerPluginSource.Discover(elsewhere)).Identity);

        using (var left = winner.OpenRead())
        using (var right = winner.OpenRead())
        {
            Assert.True(left.CanSeek);
            left.Position = 4;
            Assert.Equal((int)'w', left.ReadByte());
            left.Dispose();
            Assert.Equal(0, right.Position);
            var bytes = new byte[right.Length];
            right.ReadExactly(bytes);
            Assert.Equal("TES3winner"u8.ToArray(), bytes);
        }
        using (var exclusive = File.Open(volume, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.True(exclusive.Length > 0);
        }
        first.Write(("Data Files/Morrowind.esm", "TES3replacement"u8.ToArray()));
        Assert.Throws<InvalidDataException>(() => winner.OpenRead());
        Assert.Throws<InvalidDataException>(() => winner.OpenAssets());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SplitSiblingCanInflateOneBsaMemberAcrossVolumesWithoutWritingToTheDisc(bool rawDeflate)
    {
        var header = WriteSplitSet(rawDeflate);
        var before = Snapshot();
        var source = Assert.Single(InstallerPluginSource.Discover(header));
        Assert.Equal(2, source.VolumePaths.Count);
        using (var assets = source.OpenAssets())
        {
            Assert.Null(assets.TryReadAllBytesBounded("meshes/actor.nif", 999));
            var read = Assert.IsType<GameFileReadResult>(assets.TryReadAllBytesBounded("meshes/actor.nif", 1_000));
            Assert.Equal(Enumerable.Repeat((byte)0x5a, 1_000).ToArray(), read.Data);
            Assert.True(Assert.IsType<MorrowindInstallerFileSystem>(assets).HasUnknownDecodedLength(read.Entry));
            Assert.InRange(read.Entry.Size, 5L, 999L); // BSA metadata carries stored length; the read carries expanded bytes.
            Assert.EndsWith("data1.hdr!Data/Actors.bsa", read.Entry.Source, StringComparison.Ordinal);
            Assert.False(assets.Exists("outside.esp"));
        }
        Assert.Equal(before, Snapshot());
    }

    [Theory]
    [InlineData(InstallerVolumeFailure.Missing)]
    [InlineData(InstallerVolumeFailure.Truncated)]
    [InlineData(InstallerVolumeFailure.Replaced)]
    public void LiveSiblingViewReopensVolumeForEveryPayloadAndCanReadRestoredMedia(InstallerVolumeFailure expected)
    {
        var header = WriteSplitSet();
        using var assets = Assert.Single(InstallerPluginSource.Discover(header)).OpenAssets();
        Assert.Equal(1_000, assets.TryReadAllBytes("meshes/actor.nif")!.Length);
        var volume = Path.Combine(_directory.FullName, "data2.cab");
        var saved = Path.Combine(_directory.FullName, "saved-volume");
        File.Move(volume, saved);
        if (expected == InstallerVolumeFailure.Truncated)
        {
            File.WriteAllBytes(volume, new byte[5]);
        }
        else if (expected == InstallerVolumeFailure.Replaced)
        {
            File.Copy(saved, volume);
            File.SetLastWriteTimeUtc(volume, File.GetLastWriteTimeUtc(saved).AddMinutes(-10));
        }
        var failure = Assert.Throws<InstallerVolumeException>(() => assets.TryReadAllBytes("meshes/actor.nif"));
        Assert.Equal(expected, failure.Failure);
        Assert.Equal(volume, failure.VolumePath);
        File.Move(saved, volume, overwrite: true);
        Assert.Equal(Enumerable.Repeat((byte)0x5a, 1_000).ToArray(), assets.TryReadAllBytes("meshes/actor.nif"));
    }

    [Fact]
    public void LiveLooseReadReopensItsCabinetAndNamesRemovedMedia()
    {
        using var fixture = new MorrowindInstallerFixture();
        var header = fixture.Write(("Data Files/Morrowind.esm", "TES3"u8.ToArray()),
            ("Data Files/textures/a.dds", [5]));
        using var assets = Assert.Single(InstallerPluginSource.Discover(header)).OpenAssets();
        Assert.Equal(LooseTexture, assets.TryReadAllBytes("textures/a.dds"));
        var volume = Path.ChangeExtension(header, ".cab");
        File.Delete(volume);
        var failure = Assert.Throws<InstallerVolumeException>(() => assets.TryReadAllBytes("textures/a.dds"));
        Assert.Equal(InstallerVolumeFailure.Missing, failure.Failure);
        Assert.Equal(volume, failure.VolumePath);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingOrShortSplitSiblingIdentifiesTheSecondVolume(bool truncate)
    {
        var header = WriteSplitSet();
        var source = Assert.Single(InstallerPluginSource.Discover(header));
        var volume = Path.Combine(_directory.FullName, "data2.cab");
        if (truncate)
        {
            // Keep both volume headers intact. Its declared continuation extends past this file.
            using var writer = File.OpenWrite(volume);
            writer.SetLength(512);
        }
        else
        {
            File.Delete(volume);
        }
        using var master = source.OpenRead();
        Assert.Equal((int)'T', master.ReadByte());
        using var assets = source.OpenAssets();
        var error = Assert.Throws<InstallerVolumeException>(() => assets.TryReadAllBytes("meshes/actor.nif"));
        Assert.Equal(2, error.VolumeNumber);
        Assert.Equal(volume, error.VolumePath);
        Assert.Equal(truncate ? InstallerVolumeFailure.Truncated : InstallerVolumeFailure.Missing, error.Failure);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingOrShortMasterVolumeIsTypedAndReleasesAllHandles(bool truncate)
    {
        using var fixture = new MorrowindInstallerFixture();
        var header = fixture.Write(("Data Files/Morrowind.esm", "TES3test"u8.ToArray()));
        var source = Assert.Single(InstallerPluginSource.Discover(header));
        var cabinet = Path.ChangeExtension(header, ".cab");
        if (truncate)
        {
            using var writer = File.OpenWrite(cabinet);
            writer.SetLength(5);
        }
        else
        {
            File.Delete(cabinet);
            var incomplete = Assert.Single(InstallerPluginSource.Discover(header));
            Assert.Equal(source.EntryPath, incomplete.EntryPath);
            Assert.NotEqual(source.Identity, incomplete.Identity);
        }
        var error = Assert.Throws<InstallerVolumeException>(() => source.OpenRead());
        Assert.Equal(1, error.VolumeNumber);
        Assert.Equal(cabinet, error.VolumePath);
        Assert.Equal(truncate ? InstallerVolumeFailure.Truncated : InstallerVolumeFailure.Missing, error.Failure);
        if (truncate)
        {
            Assert.Throws<InstallerVolumeException>(() => InstallerPluginSource.Discover(cabinet));
            using var exclusive = File.Open(cabinet, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            Assert.Equal(5, exclusive.Length);
        }
    }

    [Fact]
    public void SelectedAssetsHonorSupersededBsaAndKeepCorruptionVisible()
    {
        using var fixture = new MorrowindInstallerFixture();
        var header = fixture.Write(("Data Files/Morrowind.esm", "TES3"u8.ToArray()),
            ("Data Files/Morrowind.bsa", MorrowindInstallerFixture.Archive(("textures/a.dds", [7]))),
            ("Data Files/Morrowind.bsa", [0, 0, 0, 0]),
            ("Data Files/Tribunal.bsa", MorrowindInstallerFixture.Archive(("textures/a.dds", [8]))));
        using var strict = Assert.Single(InstallerPluginSource.Discover(header)).OpenAssets();
        var error = Assert.Throws<InvalidDataException>(() => strict.TryReadAllBytes("textures/a.dds"));
        Assert.Contains("Data Files/Morrowind.bsa", error.Message, StringComparison.Ordinal);
        using var browser = GameFileSystem.OpenArchive(header);
        Assert.Equal(TribunalTexture, browser.TryReadAllBytes("textures/a.dds"));
    }

    [Fact]
    public void StrictBoundsNeverReadASmallerShadowedCopy()
    {
        using var fixture = new MorrowindInstallerFixture();
        var header = fixture.Write(("Data Files/Morrowind.esm", "TES3"u8.ToArray()),
            ("Data Files/textures/loose.dds", [9, 9]),
            ("Data Files/Morrowind.bsa", MorrowindInstallerFixture.Archive(
                ("textures/loose.dds", [1]), ("textures/archived.dds", [2, 2]))),
            ("Data Files/Tribunal.bsa", MorrowindInstallerFixture.Archive(("textures/archived.dds", [3]))));
        using var assets = Assert.Single(InstallerPluginSource.Discover(header)).OpenAssets();
        Assert.Null(assets.TryReadAllBytesBounded("textures/loose.dds", 1));
        Assert.Null(assets.TryReadAllBytesBounded("textures/archived.dds", 1));
        Assert.Equal(ArchivedTexture, assets.TryReadAllBytes("textures/archived.dds"));
    }

    private string WriteSplitSet(bool rawDeflate = false)
    {
        var fixture = new InstallShieldSetFixture { Version = 0x01009500 };
        fixture.Groups.Add(("Data", @"<TARGETDIR>\Data", 0, 1));
        fixture.Groups.Add(("Setup", "<WINDIR>", 2, 2));
        var master = "TES4plugin"u8.ToArray();
        var bsa = OblivionBsa(rawDeflate);
        var stored = InstallShieldSetFixture.Chunked(InstallShieldSetFixture.StoredDeflateChunk(bsa));
        fixture.Files.Add(new FixtureFile("Oblivion.esm", 0, 0, master.Length, master.Length, 512, 1,
            InstallShieldSetFixture.Md5Of(master)));
        fixture.Files.Add(new FixtureFile("Actors.bsa", 0, 5, bsa.Length, stored.Length, 512 + master.Length, 1,
            InstallShieldSetFixture.Md5Of(bsa)));
        fixture.Files.Add(new FixtureFile("outside.esp", 0, 0, 1, 1, 512, 1,
            InstallShieldSetFixture.Md5Of([(byte)'T'])));
        // The first u16 chunk length itself straddles the two volumes.
        fixture.Volumes.Add(new FixtureVolume([.. master, stored[0]], 0, 1, 512, master.Length, master.Length,
            512 + master.Length, bsa.Length, 1));
        fixture.Volumes.Add(new FixtureVolume(stored[1..], 1, 1, 512, bsa.Length, stored.Length - 1, 0, 0, 0));
        return fixture.Write(_directory.FullName);
    }

    private static byte[] OblivionBsa(bool rawDeflate)
    {
        var folder = "meshes\0"u8.ToArray();
        var name = "actor.nif\0"u8.ToArray();
        var payload = Enumerable.Repeat((byte)0x5a, 1_000).ToArray();
        using var compressed = new MemoryStream();
        using (Stream encoder = rawDeflate
                   ? new DeflateStream(compressed, CompressionLevel.Optimal, leaveOpen: true)
                   : new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            encoder.Write(payload);
        }
        using var result = new MemoryStream();
        using var writer = new BinaryWriter(result, Encoding.ASCII, leaveOpen: true);
        writer.Write("BSA\0"u8);
        writer.Write(103u);
        writer.Write(36u);
        writer.Write(0x787u); // Actual PC Oblivion mesh archive flags, including bit 0x80.
        writer.Write(1u);
        writer.Write(1u);
        writer.Write((uint)folder.Length);
        writer.Write((uint)name.Length);
        writer.Write(0u);
        writer.Write(0ul);
        writer.Write(1u);
        writer.Write((uint)(52 + name.Length));
        writer.Write((byte)folder.Length);
        writer.Write(folder);
        writer.Write(0ul);
        writer.Write((uint)(4 + compressed.Length));
        writer.Write((uint)(writer.BaseStream.Position + 4 + name.Length));
        writer.Write(name);
        writer.Write((uint)payload.Length);
        writer.Write(compressed.ToArray());
        return result.ToArray();
    }

    private (string Name, long Length, DateTime Changed)[] Snapshot() =>
        _directory.GetFiles("*", SearchOption.AllDirectories).OrderBy(file => file.FullName, StringComparer.Ordinal)
            .Select(file => (file.FullName, file.Length, file.LastWriteTimeUtc)).ToArray();

    public void Dispose() => _directory.Delete(recursive: true);
}
