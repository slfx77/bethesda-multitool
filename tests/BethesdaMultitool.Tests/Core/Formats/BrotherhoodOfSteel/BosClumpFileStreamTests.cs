using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     The stream path of <see cref="BosClumpFile" /> (implementation plan S0): opening a clump from a seekable stream
///     reads only the header, the candidate hash tables and page 0, and must equal the span parse of the same bytes; a
///     section is then read by its offset. A level's <c>_T</c> clump reaches 37 MB, so the stream path is what lets a
///     level load read its texture pack and nothing else.
/// </summary>
public sealed class BosClumpFileStreamTests
{
    private const string ClumpName = "BAR_T.CLP";

    private static readonly BosClumpFixture.Entry[] BarSections =
    [
        new(BosAssetHash.Compute("bar.hsh"), Enumerable.Range(0, 100).Select(i => (byte)i).ToArray()),
        new(BosAssetHash.Compute("bar.tex"), Enumerable.Range(0, 2 * 4096 + 1).Select(i => (byte)(i * 7)).ToArray()),
        new(BosAssetHash.Compute("bar.vat"), [1, 2, 3, 4, 5])
    ];

    [Theory]
    [InlineData(4096)]
    [InlineData(256)]
    public void Open_FromAStreamEqualsTheSpanParse(int unit)
    {
        // ⚑ The two paths share one validation, so every property must agree, the strings included (page 0 holds
        // them), and every section read by offset must equal the span slice.
        var bytes = BosClumpFixture.Build(unit, BarSections, "bar.vat\0_assets/levels/BAR/BAR.vat");
        var parsed = BosClumpFile.Parse(bytes, ClumpName);
        using var stream = new MemoryStream(bytes, false);

        var opened = BosClumpFile.Open(stream, ClumpName);

        Assert.Equal(parsed.PageLength, opened.PageLength);
        Assert.Equal(parsed.PageCount, opened.PageCount);
        Assert.Equal(parsed.Crc, opened.Crc);
        Assert.Equal(parsed.DeclaredCount, opened.DeclaredCount);
        Assert.Equal(parsed.SlotCount, opened.SlotCount);
        Assert.Equal(parsed.TableOffset, opened.TableOffset);
        Assert.Equal(parsed.Misplaced, opened.Misplaced);
        Assert.Equal(["bar.vat", "_assets/levels/BAR/BAR.vat"], opened.Strings);
        Assert.Equal(parsed.Strings, opened.Strings);
        Assert.Equal(parsed.Sections, opened.Sections);
        foreach (var section in opened.Sections)
        {
            Assert.Equal(BosClumpFile.Read(bytes, section).ToArray(), BosClumpFile.ReadSection(stream, section));
        }
    }

    [Fact]
    public void TryOpen_RefusesATableWhoseBytesChangedUnderTheCrc()
    {
        // The CRC gate is the one that settles the page unit; a stream that skipped it would accept this table.
        var bytes = BosClumpFixture.Build(256, BarSections);
        var good = BosClumpFile.Parse(bytes, "OK.CLP");
        bytes[good.TableOffset + 13] ^= 0x01;
        using var stream = new MemoryStream(bytes, false);

        Assert.False(BosClumpFile.TryOpen(stream, "BAD.CLP", out _, out var streamError));
        Assert.False(BosClumpFile.TryParse(bytes, "BAD.CLP", out _, out var spanError));

        Assert.Contains("CRC-32", streamError, StringComparison.Ordinal);
        Assert.Equal(spanError, streamError);
    }

    [Theory]
    [InlineData(4096)]
    [InlineData(256)]
    public void TryOpen_ReadsOnlyTheHeaderTheCandidateTablesAndPageZero(int unit)
    {
        // ⚑ Every read must fall inside page 0 (the header and the authoring strings) or inside one of the two
        // candidate tables, at pageCount x 4096 and pageCount x 256. The 8 KiB bar.tex payload is never touched.
        var bytes = BosClumpFixture.Build(unit, BarSections);
        var clump = BosClumpFile.Parse(bytes, ClumpName);
        using var stream = new RecordingStream(bytes);

        Assert.True(BosClumpFile.TryOpen(stream, ClumpName, out _, out var error), error);

        var allowed = new List<(long Start, long End)> { (0, unit) };
        foreach (var candidate in new[] { 4096L, 256L })
        {
            var at = clump.PageCount * candidate;
            allowed.Add((at, at + clump.TableLength));
        }

        Assert.NotEmpty(stream.Reads);
        Assert.All(stream.Reads, read => Assert.Contains(allowed,
            range => read.Offset >= range.Start && read.Offset + read.Count <= range.End));

        // Control: the payload of bar.tex lies outside every allowed range, so a reader that touched it would fail.
        var tex = clump.Sections.Single(s => s.Tag == BosAssetHash.Compute("bar.tex"));
        Assert.DoesNotContain(allowed, range => tex.Offset + tex.Size <= range.End && tex.Offset >= range.Start);
    }

    [Fact]
    public void TryOpen_RefusesASectionCountWhoseTableCannotFit()
    {
        // ⚠ A count near int.MaxValue overflowed SlotCountFor's 32-bit arithmetic into a negative value whose
        // shift loop never ends. The count must be refused before the slot count is computed, on both paths.
        var bytes = new byte[4096];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, BosClumpFile.Magic);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), 1);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(16), int.MaxValue);
        using var stream = new MemoryStream(bytes, false);

        Assert.False(BosClumpFile.TryParse(bytes, "HUGE.CLP", out _, out var spanError));
        Assert.False(BosClumpFile.TryOpen(stream, "HUGE.CLP", out _, out var streamError));

        Assert.Contains("more table than", spanError, StringComparison.Ordinal);
        Assert.Equal(spanError, streamError);
    }

    [Fact]
    public void TryOpen_RefusesAStreamShorterThanTheHeaderWithTheSpanMessage()
    {
        var bytes = new byte[BosClumpFile.HeaderLength - 1];
        using var stream = new MemoryStream(bytes, false);

        Assert.False(BosClumpFile.TryOpen(stream, "SHORT.CLP", out _, out var streamError));
        Assert.False(BosClumpFile.TryParse(bytes, "SHORT.CLP", out _, out var spanError));

        Assert.Equal(spanError, streamError);
        Assert.Contains("shorter than", streamError, StringComparison.Ordinal);
    }

    [Fact]
    public void TryOpen_RequiresASeekableStream()
    {
        var bytes = BosClumpFixture.Build(4096, BarSections);
        using var stream = new NonSeekableStream(bytes);

        Assert.Throws<ArgumentException>(() => BosClumpFile.TryOpen(stream, ClumpName, out _, out _));
    }

    [Fact]
    public void ReadSection_RefusesASectionPastTheStream()
    {
        var bytes = BosClumpFixture.Build(4096, BarSections);
        using var stream = new MemoryStream(bytes, false);
        var clump = BosClumpFile.Open(stream, ClumpName);
        var last = clump.Sections[^1];

        Assert.Throws<InvalidDataException>(() =>
            BosClumpFile.ReadSection(stream, last with { Offset = bytes.Length - 2 }));
    }

    /// <summary>A read-only stream over bytes that records the offset and length of every read.</summary>
    private sealed class RecordingStream(byte[] bytes) : Stream
    {
        private readonly MemoryStream _inner = new(bytes, false);

        public List<(long Offset, int Count)> Reads { get; } = [];

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => _inner.Length;

        public override long Position
        {
            get => _inner.Position;
            set => _inner.Position = value;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            var at = _inner.Position;
            var read = _inner.Read(buffer);
            if (read > 0)
            {
                Reads.Add((at, read));
            }

            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            return _inner.Seek(offset, origin);
        }

        public override void Flush()
        {
            // Read-only.
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    /// <summary>A readable stream that cannot seek.</summary>
    private sealed class NonSeekableStream(byte[] bytes) : Stream
    {
        private readonly MemoryStream _inner = new(bytes, false);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return _inner.Read(buffer, offset, count);
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void Flush()
        {
            // Read-only.
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
