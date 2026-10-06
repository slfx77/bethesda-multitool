using System.Buffers;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Modeling.Nif;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>Deterministic cancellation after ordered-name traversal begins, without timers or production test hooks.</summary>
public sealed class NifMorphNameWalkCancellationTests
{
    /// <summary>Accessing the second borrowed name cancels synchronously after the first nonmatch was examined.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BorrowedSecondName_CancellationPreventsMatchPublicationAfterFirstNameWasWalked(bool cancel)
    {
        using var cancellation = new CancellationTokenSource();
        var visited = new List<int>();
        byte[] firstBytes = [0x42, 0x61, 0x73, 0x65];
        byte[] secondBytes = [0x4b, 0xe9, 0x79, 0x64];
        var originalFirst = (byte[])firstBytes.Clone();
        var originalSecond = (byte[])secondBytes.Clone();
        using var first = new ObservedMemory(firstBytes, () => visited.Add(0));
        using var second = new ObservedMemory(secondBytes, () =>
        {
            Assert.Equal(new[] { 0 }, visited);
            visited.Add(1);
            if (cancel)
            {
                cancellation.Cancel();
            }
        });
        var data = Data(NifMorphFrameNameView.FromInlineBytes(first.Bytes),
            NifMorphFrameNameView.FromInlineBytes(second.Bytes));
        var strings = new NifHeaderStringTable(0, 0, []);
        const int notPublished = -99;
        var published = notPublished;
        if (cancel)
        {
            var exception = Assert.Throws<OperationCanceledException>(() =>
            {
                published = NifModelAnimationMorphs.FrameIndex(data, strings, secondBytes, cancellation.Token);
            });
            Assert.Equal(cancellation.Token, exception.CancellationToken);
            Assert.Equal(notPublished, published);
        }
        else
        {
            published = NifModelAnimationMorphs.FrameIndex(data, strings, secondBytes, cancellation.Token);
            Assert.Equal(1, published);
        }
        Assert.Equal(new[] { 0, 1 }, visited);
        Assert.Equal(cancel, cancellation.IsCancellationRequested);
        Assert.Equal(originalFirst, firstBytes);
        Assert.Equal(originalSecond, secondBytes);
    }

    /// <summary>Entry cancellation cannot touch even the first borrowed name.</summary>
    [Fact]
    public void PreCanceledNameWalk_DoesNotAccessBorrowedStorageOrPublishIndex()
    {
        var accesses = 0;
        using var memory = new ObservedMemory("Base"u8.ToArray(), () => accesses++);
        var data = Data(NifMorphFrameNameView.FromInlineBytes(memory.Bytes));
        var token = new CancellationToken(canceled: true);
        var published = -99;
        var exception = Assert.Throws<OperationCanceledException>(() =>
        {
            published = NifModelAnimationMorphs.FrameIndex(data, new NifHeaderStringTable(0, 0, []), "Base"u8, token);
        });
        Assert.Equal(token, exception.CancellationToken);
        Assert.Equal(0, accesses);
        Assert.Equal(-99, published);
    }

    /// <summary>Inline and indexed domains both compare beyond 4096 bytes and retain exact non-ASCII suffixes.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LongSamePrefixNames_SelectFirstExactMatchInEitherStorageDomain(bool indexed)
    {
        var first = new byte[4097];
        Array.Fill(first, (byte)'a');
        first[^1] = 0xe8;
        var second = (byte[])first.Clone();
        second[^1] = 0xe9;
        var originalFirst = (byte[])first.Clone();
        var originalSecond = (byte[])second.Clone();
        var strings = indexed ? new NifHeaderStringTable(0, 4097, [first, second]) : new NifHeaderStringTable(0, 0, []);
        var data = indexed
            ? Data(NifMorphFrameNameView.FromHeaderIndex(0), NifMorphFrameNameView.FromHeaderIndex(1),
                NifMorphFrameNameView.FromHeaderIndex(1))
            : Data(NifMorphFrameNameView.FromInlineBytes(first), NifMorphFrameNameView.FromInlineBytes(second),
                NifMorphFrameNameView.FromInlineBytes(second));
        Assert.Equal(1, NifModelAnimationMorphs.FrameIndex(data, strings, second, TestContext.Current.CancellationToken));
        Assert.Equal(0, NifModelAnimationMorphs.FrameIndex(data, strings, first, TestContext.Current.CancellationToken));
        var missing = (byte[])second.Clone();
        missing[^1] = 0xea;
        Assert.Equal(-1, NifModelAnimationMorphs.FrameIndex(data, strings, missing, TestContext.Current.CancellationToken));
        Assert.Equal(originalFirst, first);
        Assert.Equal(originalSecond, second);
        Assert.All(data.FrameNames, name =>
        {
            Assert.Equal(indexed, name.HeaderIndex.HasValue);
            Assert.Equal(!indexed, name.InlineBytes.HasValue);
        });
    }

    /// <summary>Constructs only the lossless frame-name view; geometry and source decoding are tested separately.</summary>
    private static NifMorphDataView Data(params NifMorphFrameNameView[] names) => new((uint)names.Length, 0, 1, names, true);

    /// <summary>Borrowed managed storage with a synchronous access observer; no pin, thread, or clock is involved.</summary>
    private sealed class ObservedMemory(byte[] bytes, Action onAccess) : MemoryManager<byte>
    {
        private bool _disposed;

        /// <summary>Creates a memory handle without requesting its span or firing the observation point.</summary>
        public ReadOnlyMemory<byte> Bytes => CreateMemory(bytes.Length);

        /// <summary>Signals exactly when the production walk asks to compare the original name bytes.</summary>
        public override Span<byte> GetSpan()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            onAccess();
            return bytes;
        }

        /// <summary>Pinning is deliberately outside this managed-only test seam.</summary>
        public override MemoryHandle Pin(int elementIndex = 0) => throw new NotSupportedException();

        /// <summary>No pin was created.</summary>
        public override void Unpin()
        {
            // Pin always refuses; this managed-only seam never creates a pin to release.
        }

        /// <summary>Ends access to the borrowed storage without altering the owner array.</summary>
        protected override void Dispose(bool disposing) => _disposed = true;
    }
}
