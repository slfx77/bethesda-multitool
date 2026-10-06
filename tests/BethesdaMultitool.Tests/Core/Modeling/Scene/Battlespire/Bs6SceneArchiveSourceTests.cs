using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;

/// <summary>Primary archive payloads are bounded before stream consumers run, and source ownership stays exact.</summary>
public sealed class Bs6SceneArchiveSourceTests
{
    /// <summary>A three-byte primary entry cannot expand beyond the caller's bound before probing or estimation.</summary>
    [Fact]
    public async Task PrimaryCompressedEntry_RejectsExpansion_AndAcceptsExactLimit()
    {
        using var fixture = new ClassicContainerFixture();
        var archive = new byte[25];
        BinaryPrimitives.WriteUInt16LittleEndian(archive, 1);
        BinaryPrimitives.WriteUInt16LittleEndian(archive.AsSpan(2), 0x0100);
        archive[6] = 15;
        Encoding.ASCII.GetBytes("LEVEL.BS6", archive.AsSpan(7, 12));
        BinaryPrimitives.WriteUInt16LittleEndian(archive.AsSpan(19), 0x0100);
        BinaryPrimitives.WriteInt32LittleEndian(archive.AsSpan(21), 3);
        var path = fixture.WriteLoose("BS6.BSA", archive);
        await using (var small = new SceneArchiveSource(path, 17))
        {
            await Assert.ThrowsAsync<InvalidDataException>(async () =>
            {
                await using var unexpected = await small.OpenReadAsync(new AssetReference(small.Id, "LEVEL.BS6"),
                    TestContext.Current.CancellationToken);
            });
        }

        await using var exact = new SceneArchiveSource(path, 18);
        var reference = new AssetReference(exact.Id, "LEVEL.BS6");
        Assert.True(exact.TryGetContainerFacts(reference)!.IsCompressed);
        await using var stream = await exact.OpenReadAsync(reference, TestContext.Current.CancellationToken);
        using var bytes = new MemoryStream();
        await stream.CopyToAsync(bytes, TestContext.Current.CancellationToken);
        Assert.Equal(Enumerable.Repeat((byte)32, 18), bytes.ToArray());
    }

    /// <summary>Foreign references and unknown occurrence tokens fail instead of silently resolving by path.</summary>
    [Fact]
    public async Task ReferencesAndCancellation_AreCheckedBeforeReading()
    {
        using var fixture = new ClassicContainerFixture();
        var path = fixture.WriteNamedBsa(("LEVEL.BS6", new byte[] { 7 }, false));
        await using var source = new SceneArchiveSource(path);
        foreach (var reference in new[]
                 {
                     new AssetReference("foreign", "LEVEL.BS6"),
                     new AssetReference(source.Id, "LEVEL.BS6", "unknown")
                 })
        {
            await Assert.ThrowsAsync<ArgumentException>(async () =>
            {
                await using var unexpected = await source.OpenReadAsync(reference, TestContext.Current.CancellationToken);
            });
            Assert.Throws<ArgumentException>(() => source.TryGetContainerFacts(reference));
        }

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(async () =>
        {
            await using var unexpected = await source.OpenReadAsync(new AssetReference(source.Id, "missing"),
                cancellation.Token);
        });
        await using var accepted = await source.OpenReadAsync(new AssetReference(source.Id, "LEVEL.BS6"),
            TestContext.Current.CancellationToken);
        Assert.Equal(7, accepted.ReadByte());
    }

    /// <summary>Disposal releases archive handles, is idempotent, and refuses later reads from the retired opening.</summary>
    [Fact]
    public async Task Dispose_ReleasesArchiveAndRejectsRetiredReferences()
    {
        using var fixture = new ClassicContainerFixture();
        var path = fixture.WriteNamedBsa(("LEVEL.BS6", new byte[] { 7 }, false));
        var source = new SceneArchiveSource(path);
        var reference = new AssetReference(source.Id, "LEVEL.BS6");
        await source.DisposeAsync();
        await source.DisposeAsync();
        await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
        {
            await using var unexpected = await source.OpenReadAsync(reference, TestContext.Current.CancellationToken);
        });
        Assert.Throws<ObjectDisposedException>(() => source.TryGetContainerFacts(reference));
        using var exclusive = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
        Assert.True(exclusive.Length > 0);
    }
}
