using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) pins of Redguard's voice lines as Explore &gt; Data &gt; Records plays them
///     (<see cref="RedguardVoiceSource" />, RG-RTX-VOICE-GUI), on what only the real databases hold: the retail index
///     in reverse file order over 4,866 records, both depths and both rates, and the demo's SYSTEM.INI naming
///     ENGDEMO.RTX. The SHA-256 values are of the RIFF/WAV the record player hands the transport, measured
///     2026-11-20 by an independent bounded reader
///     (TestOutput/matrix-plan-20261116/RG-RTX-VOICE-GUI/tools/measure_rtx.py), which builds the 44-byte PCM header
///     itself; <c>audio decode -e &lt;tag&gt;</c> writes the same bytes.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class RedguardVoiceSourceRetailTests
{
    /// <summary>The 1998 demo's game folder in the staged build (not detected as an install: rg-demo-detect).</summary>
    private const string DemoFolder =
        @"Builds\The Elder Scrolls Adventures - Redguard (1998-11-25, PC - Demo)\Game\Common_Files";

    private static string Sha256(byte[] bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>
    ///     The Steam install through Explore's own opening: an 8-bit 11,025 Hz line (zbza, the LAST record in file
    ///     order and the FIRST index slot) and a 16-bit 22,050 Hz line (#bon, the first record), byte for byte; every
    ///     voiced RTXT record offers its tag and every text-only one none.
    /// </summary>
    [Fact]
    public void SteamVoiceLinesPlayFromTheirRecords()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Redguard"));
        var cancellationToken = TestContext.Current.CancellationToken;

        var records = new RecordCollection();
        RedguardTextRecordSource.Populate(root, records, cancellationToken);
        var tags = records.GenericRecords.Select(RedguardVoiceSource.TagOf).ToList();
        Assert.Equal((4866, 3933), (tags.Count, tags.Count(t => t is not null)));

        using var session = AssetBrowseSession.TryOpenGameRoot(root, cancellationToken: cancellationToken);
        Assert.NotNull(session);
        var jar = RedguardVoiceSource.Read(session.FileSystem, "zbza", cancellationToken);
        var bone = RedguardVoiceSource.Read(session.FileSystem, "#bon", cancellationToken);

        Assert.Equal(("ENGLISH.RTX", RedguardVoiceRefusal.None), (jar.Database, jar.Refusal));
        var jarAudio = Assert.NotNull(jar.Audio);
        Assert.Equal((11025, 8, 37164), (jarAudio.SampleRate, jarAudio.BitsPerSample, jarAudio.Riff.Length));
        Assert.Equal("ef970d7088e3ed94afa0cd9b82b40c3e9679c25e7d95ed88674e86917fb60c73", Sha256(jarAudio.Riff));
        Assert.Equal(3.367, jar.DurationSeconds, 3);

        var boneAudio = Assert.NotNull(bone.Audio);
        Assert.Equal((22050, 16, 96592), (boneAudio.SampleRate, boneAudio.BitsPerSample, boneAudio.Riff.Length));
        Assert.Equal("7671ed59725c7ba9dc2ae2c38d867d3bb7c0d4ff7789bccb40915cd7a041e9bf", Sha256(boneAudio.Riff));

        var torch = RedguardVoiceSource.Read(session.FileSystem, "xtor", cancellationToken);
        Assert.Equal(RedguardVoiceRefusal.NoVoicedLine, torch.Refusal);
    }

    /// <summary>
    ///     The one-record read agrees with the tiling read on every retail record: the entry (file-order number,
    ///     offsets, text, sound header) always, and the samples on every 97th record and the two pinned lines.
    /// </summary>
    [Fact]
    public void SteamReadLineAgreesWithTheTilingReadOnEveryRecord()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Redguard"));
        var path = Path.Combine(root, RedguardRtxFile.FileName);
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage("Redguard ENGLISH.RTX"));

        using var database = RedguardRtxFile.Open(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var compared = 0;
        foreach (var entry in database.Entries)
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            var line = RedguardRtxFile.ReadLine(stream, database.Name, entry.Tag);

            Assert.NotNull(line);
            Assert.Equal(entry, line.Entry);
            Assert.Equal(entry.Sound?.ByteLength ?? 0, line.Samples.Length);
            if (entry.IsVoiced && (entry.Index % 97 == 0 || entry.Tag is "zbza" or "#bon"))
            {
                Assert.Equal(database.ReadSamples(entry), line.Samples);
                compared++;
            }
        }

        Assert.True(compared >= 2, $"{compared} sample comparisons");
    }

    /// <summary>
    ///     The demo's line comes from the database its SYSTEM.INI names, ENGDEMO.RTX (172 voiced lines, all 8-bit
    ///     11,025 Hz): 3a0h byte for byte, while zbza, voiced on Steam, is text only there.
    /// </summary>
    [Fact]
    public void DemoVoiceLinesComeFromEngdemoRtx()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(DemoFolder);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage("Redguard demo"));
        var cancellationToken = TestContext.Current.CancellationToken;

        var records = new RecordCollection();
        RedguardTextRecordSource.Populate(folder, records, cancellationToken);
        Assert.Equal(172, records.GenericRecords.Count(r => RedguardVoiceSource.TagOf(r) is not null));

        using var fileSystem = new LooseFileSystem(folder);
        Assert.Equal("ENGDEMO.RTX", RedguardVoiceSource.DatabaseName(fileSystem));
        var line = RedguardVoiceSource.Read(fileSystem, "3a0h", cancellationToken);
        var audio = Assert.NotNull(line.Audio);
        Assert.Equal((11025, 8, 61810), (audio.SampleRate, audio.BitsPerSample, audio.Riff.Length));
        Assert.Equal("0d627b52c0c5fb22f8bfec3e046d9a903969202b0d0c5582dc19fd65b43e8a83", Sha256(audio.Riff));

        var jar = RedguardVoiceSource.Read(fileSystem, "zbza", cancellationToken);
        Assert.Equal(("ENGDEMO.RTX", RedguardVoiceRefusal.NoVoicedLine), (jar.Database, jar.Refusal));
    }
}
