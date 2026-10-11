using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     Pins the records half of an actor tile's persistent identity (plan slice A4): every record file is hashed in full
///     and in order, a change the stat identity cannot see (same length, same write time, different bytes) changes the
///     hash, and a memory dump, an unstated source, a changed file and an unreadable file are each refused with their
///     reason. Small temporary files stand in for the masters.
/// </summary>
public sealed class ActorSourceContentTests : IDisposable
{
    private static readonly DateTime Stamp = new(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "BMT-ActorSourceContent-" + Guid.NewGuid().ToString("N"));

    public ActorSourceContentTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    /// <summary>Every file is hashed in full, in the order given, against a hash computed here independently.</summary>
    [Fact]
    public void EveryFileIsHashedInFullAndInOrder()
    {
        byte[] masterBytes = [1, 2, 3, 4, 5];
        byte[] pluginBytes = [6, 7];
        var master = Write("FalloutNV.esm", masterBytes);
        var plugin = Write("Mod.esp", pluginBytes);

        var content = Compute(ActorThumbnailSourceKind.LoadOrder, out var refusal, master, plugin);

        Assert.Equal(ActorTileRefusal.None, refusal);
        Assert.NotNull(content);
        Assert.Equal(ActorThumbnailSourceKind.LoadOrder, content.Kind);
        Assert.Equal(new[] { master, plugin }, content.Files.Select(static file => file.FullPath));
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(masterBytes)), content.Files[0].Sha256);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(pluginBytes)), content.Files[1].Sha256);
        Assert.Equal(7, content.TotalBytes);
    }

    /// <summary>
    ///     The change a stat identity cannot see: the same length and the same write time with different bytes. Its hash
    ///     differs, so nothing stored for the old bytes can be served for the new ones.
    /// </summary>
    [Fact]
    public void BytesThatKeepTheLengthAndWriteTimeStillChangeTheHash()
    {
        var plugin = Write("Mod.esp", [1, 2, 3]);
        var before = Compute(ActorThumbnailSourceKind.Plugin, out _, plugin);
        Write("Mod.esp", [9, 9, 9]);
        var after = Compute(ActorThumbnailSourceKind.Plugin, out _, plugin);

        Assert.NotNull(before);
        Assert.NotNull(after);
        Assert.Equal(before.Files[0].Length, after.Files[0].Length);
        Assert.Equal(before.Files[0].LastWriteTicks, after.Files[0].LastWriteTicks);
        Assert.NotEqual(before.Files[0].Sha256, after.Files[0].Sha256);
    }

    /// <summary>A memory dump is refused before anything is read: a deleted dump is not even noticed.</summary>
    [Fact]
    public void AMemoryDumpIsRefusedWithoutReadingIt()
    {
        var dump = Write("Game.dmp", [1]);
        var companion = Write("FalloutNV.esm", [2]);
        var sources = ActorRecordSources.Capture(ActorThumbnailSourceKind.MemoryDump, [dump, companion]);
        File.Delete(dump);

        var content = ActorSourceContent.TryCompute(sources, TestContext.Current.CancellationToken, out var refusal);

        Assert.Null(content);
        Assert.Equal(ActorTileRefusal.MemoryDump, refusal);
    }

    /// <summary>A list that cannot be stated is refused without guessing.</summary>
    [Fact]
    public void AnUnstatedSourceIsRefused()
    {
        var master = Write("FalloutNV.esm", [1]);

        Assert.False(ActorRecordSources.Capture(ActorThumbnailSourceKind.Plugin, []).IsStated);
        Assert.False(ActorRecordSources.Capture(ActorThumbnailSourceKind.Plugin, [null]).IsStated);
        Assert.False(ActorRecordSources.Capture(ActorThumbnailSourceKind.Plugin, ["FalloutNV.esm"]).IsStated);
        Assert.False(ActorRecordSources.Capture(ActorThumbnailSourceKind.LoadOrder,
            [master, Path.Combine(_root, "Missing.esp")]).IsStated);
        var unstated = ActorRecordSources.Capture(ActorThumbnailSourceKind.Plugin, [null]);
        Assert.Null(ActorSourceContent.TryCompute(unstated, TestContext.Current.CancellationToken, out var refusal));
        Assert.Equal(ActorTileRefusal.SourceUnstated, refusal);
    }

    /// <summary>A file rewritten or deleted after the service was attached refuses the open.</summary>
    [Fact]
    public void AFileThatChangedSinceItWasStatedIsRefused()
    {
        var master = Write("FalloutNV.esm", [1, 2, 3]);
        var plugin = Write("Mod.esp", [4, 5]);
        var sources = ActorRecordSources.Capture(ActorThumbnailSourceKind.LoadOrder, [master, plugin]);

        Write("Mod.esp", [4, 5, 6]);
        Assert.Null(ActorSourceContent.TryCompute(sources, TestContext.Current.CancellationToken, out var resized));
        Assert.Equal(ActorTileRefusal.SourceChanged, resized);

        Write("Mod.esp", [4, 5]);
        File.SetLastWriteTimeUtc(plugin, Stamp.AddMinutes(1));
        Assert.Null(ActorSourceContent.TryCompute(sources, TestContext.Current.CancellationToken, out var touched));
        Assert.Equal(ActorTileRefusal.SourceChanged, touched);

        File.Delete(plugin);
        Assert.Null(ActorSourceContent.TryCompute(sources, TestContext.Current.CancellationToken, out var deleted));
        Assert.Equal(ActorTileRefusal.SourceChanged, deleted);
    }

    /// <summary>A file another process holds exclusively cannot be read in full, so the open is refused.</summary>
    [Fact]
    public void AnUnreadableFileIsRefused()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Exclusive file sharing is enforced only on Windows.");
        var plugin = Write("Mod.esp", [1, 2, 3]);
        var sources = ActorRecordSources.Capture(ActorThumbnailSourceKind.Plugin, [plugin]);

        using (new FileStream(plugin, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Null(ActorSourceContent.TryCompute(sources, TestContext.Current.CancellationToken,
                out var refusal));
            Assert.Equal(ActorTileRefusal.SourceUnreadable, refusal);
        }
    }

    /// <summary>A retired open stops hashing with the caller's token.</summary>
    [Fact]
    public void ARetiredOpenStopsHashing()
    {
        var plugin = Write("Mod.esp", [1, 2, 3]);
        var sources = ActorRecordSources.Capture(ActorThumbnailSourceKind.Plugin, [plugin]);
        using var retired = new CancellationTokenSource();
        retired.Cancel();

        var error = Assert.Throws<OperationCanceledException>(() =>
            ActorSourceContent.TryCompute(sources, retired.Token, out _));
        Assert.Equal(retired.Token, error.CancellationToken);
    }

    private static ActorSourceContent? Compute(ActorThumbnailSourceKind kind, out ActorTileRefusal refusal,
        params string[] files)
    {
        return ActorSourceContent.TryCompute(ActorRecordSources.Capture(kind, files),
            TestContext.Current.CancellationToken, out refusal);
    }

    private string Write(string name, byte[] bytes)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllBytes(path, bytes);
        File.SetLastWriteTimeUtc(path, Stamp);
        return path;
    }
}
