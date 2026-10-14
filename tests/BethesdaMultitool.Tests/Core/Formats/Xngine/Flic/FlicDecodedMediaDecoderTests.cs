using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Media.Playback;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Xngine.Flic;

/// <summary>Checks exact independent pixels/times and ownership for the bounded FLC adapter, without native playback.</summary>
public sealed class FlicDecodedMediaDecoderTests
{
    /// <summary>Each hold and palette-only block occupies time; the CEL prefix and loop-back occupy none.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PixelsHoldsPalettesAndClockRemainExact(bool celPrefix)
    {
        var input = FlicMediaFixture.Create(prefix: celPrefix);
        var before = input.ToArray();
        await using var decoder = new FlicDecodedMediaDecoder(input, "same-label.CEL", "source:entry:video:0",
            cancellationToken: TestContext.Current.CancellationToken);
        byte[][] expected =
        [
            [7, 248, 21, 255, 7, 248, 21, 255],
            [7, 248, 21, 255, 7, 248, 21, 255],
            [97, 40, 10, 255, 97, 40, 10, 255],
            [98, 40, 10, 255, 99, 40, 10, 255]
        ];
        for (var index = 0; index < expected.Length; index++)
        {
            var frame = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken));
            Assert.Equal(expected[index], frame.Image.Pixels.ToArray());
            Assert.Equal(index * 1_420_000L, frame.Timestamp.Ticks);
            Assert.Equal(1_420_000L, frame.Duration.Ticks);
        }
        Assert.Null(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken));
        Assert.Null(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken));
        Assert.Equal(TimeSpan.FromTicks(5_680_000), decoder.Description.Duration);
        Assert.Equal(DecodedMediaSeekKind.Indexed, decoder.Description.SeekKind);
        var track = Assert.Single(decoder.Description.Tracks);
        Assert.Equal("source:entry:video:0", track.Id);
        Assert.Equal(DecodedMediaKind.Video, track.Kind);
        Assert.Null(track.Video!.PixelAspect);
        Assert.Equal((500, 71), track.Video.NominalFrameRate);
        Assert.Null(track.Platform);
        Assert.Equal(before, input);
    }

    /// <summary>Large unsigned delays remain exact, without converting through floating-point seconds or signed integers.</summary>
    [Theory]
    [InlineData(uint.MaxValue, 200, 858_993_459)]
    [InlineData(4_294_967_291u, 0, 0)]
    public async Task UnsignedMillisecondHeaderKeepsExactTicks(uint milliseconds, int numerator, int denominator)
    {
        await using var decoder = new FlicDecodedMediaDecoder(FlicMediaFixture.Create(milliseconds), "slow.flc", "slow",
            cancellationToken: TestContext.Current.CancellationToken);
        var ticks = (long)milliseconds * TimeSpan.TicksPerMillisecond;
        (int, int)? expectedRate = denominator == 0 ? null : (numerator, denominator);
        Assert.Equal(expectedRate, Assert.Single(decoder.Description.Tracks).Video!.NominalFrameRate);
        Assert.Equal(TimeSpan.FromTicks(ticks * 4), decoder.Description.Duration);
        var seek = await decoder.SeekAsync(new DecodedMediaSeekRequest(TimeSpan.FromTicks(ticks * 3 + 1), decoder.Selection),
            TestContext.Current.CancellationToken);
        Assert.Equal(TimeSpan.FromTicks(ticks * 3), seek.Position);
        var frame = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken));
        Assert.Equal(ticks * 3, frame.Timestamp.Ticks);
        Assert.Equal(ticks, frame.Duration.Ticks);
    }

    /// <summary>Seeking floors to an actual display boundary, preserves palette preroll, reaches EOF, and replays frame zero at timestamp zero.</summary>
    [Fact]
    public async Task IndexedSeekEndAndReplayPreservePaletteState()
    {
        await using var decoder = new FlicDecodedMediaDecoder(FlicMediaFixture.Create(), "a.flc", "entry",
            cancellationToken: TestContext.Current.CancellationToken);
        var actual = await decoder.SeekAsync(new DecodedMediaSeekRequest(TimeSpan.FromMilliseconds(300), decoder.Selection),
            TestContext.Current.CancellationToken);
        Assert.Equal(TimeSpan.FromMilliseconds(284), actual.Position);
        Assert.Equal(new byte[] { 97, 40, 10, 255, 97, 40, 10, 255 },
            (await decoder.ReadVideoAsync(TestContext.Current.CancellationToken))!.Image.Pixels.ToArray());
        actual = await decoder.SeekAsync(new DecodedMediaSeekRequest(TimeSpan.MaxValue, decoder.Selection),
            TestContext.Current.CancellationToken);
        Assert.Equal(decoder.Description.Duration, actual.Position);
        Assert.Null(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken));
        await decoder.SeekAsync(new DecodedMediaSeekRequest(TimeSpan.Zero, decoder.Selection), TestContext.Current.CancellationToken);
        // A re-presentation seeks the session back to its origin after EOF and expects frame 0 at timestamp 0.
        var replayed = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken));
        Assert.Equal(TimeSpan.Zero, replayed.Timestamp);
        Assert.Equal(new byte[] { 7, 248, 21, 255, 7, 248, 21, 255 }, replayed.Image.Pixels.ToArray());
    }

    /// <summary>Preparation detaches pixels/palettes; absent audio neither writes PCM nor consumes a video slot.</summary>
    [Fact]
    public async Task DetachedInputAndAbsentAudioDoNotAlterVideo()
    {
        var input = FlicMediaFixture.Create();
        await using var decoder = new FlicDecodedMediaDecoder(input, "label.flc", "occurrence",
            cancellationToken: TestContext.Current.CancellationToken);
        Array.Fill(input, (byte)0);
        float[] pcm = [4, 5, 6];
        var audio = await decoder.ReadAudioAsync(pcm, TestContext.Current.CancellationToken);
        Assert.Equal(0, audio.FrameCount);
        Assert.Equal(new float[] { 4, 5, 6 }, pcm);
        var frame = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken));
        Assert.Equal(TimeSpan.Zero, frame.Timestamp);
        Assert.Equal((byte)7, frame.Image.Pixels.Span[0]);
    }

    /// <summary>Preallocation limits charge encoded bytes, canvas, declared/actual blocks and every decoded payload.</summary>
    [Theory]
    [InlineData("encoded")]
    [InlineData("canvas")]
    [InlineData("declared")]
    [InlineData("actual")]
    [InlineData("decoded")]
    public void LimitsRejectBeforeUnboundedMaterialization(string limit)
    {
        var limits = limit switch
        {
            "encoded" => new FlicDecodeLimits { MaximumEncodedBytes = 128 },
            "canvas" => new FlicDecodeLimits { MaximumCanvasPixels = 1 },
            "declared" => new FlicDecodeLimits { MaximumFrameBlocks = 4 },
            "actual" => new FlicDecodeLimits { MaximumFrameBlocks = 2 },
            _ => new FlicDecodeLimits { MaximumDecodedBytes = 1040 }
        };
        var input = FlicMediaFixture.Create(declaredFrames: limit == "actual" ? 1 : 4);
        Assert.Throws<NotSupportedException>(() => new FlicDecodedMediaDecoder(input, "bounded.flc", "one", limits,
            cancellationToken: TestContext.Current.CancellationToken));
    }

    /// <summary>The new strict profile declines unknown semantics while the existing permissive parser remains available.</summary>
    /// <remarks>"partial-first" opens with a palette chunk that writes entry 7 alone: the legacy route paints the
    /// other entries black, an assumption the file does not support, so the strict profile declines it.</remarks>
    [Theory]
    [InlineData("speed")]
    [InlineData("unknown")]
    [InlineData("partial-first")]
    [InlineData("frame-extension")]
    [InlineData("frame-extension-tail")]
    public void StrictProfileDeclinesWithoutChangingLegacyRoute(string kind)
    {
        var input = FlicMediaFixture.Create(speed: kind == "speed" ? 0u : 142u,
            extraChunk: kind == "unknown" ? (ushort)99 : (ushort)18,
            frameExtension: kind == "frame-extension" ? (ushort)10 : (ushort)0,
            firstPalette: kind == "partial-first" ? new byte[] { 1, 0, 7, 1, 1, 2, 3, 0 } : null);
        if (kind == "frame-extension-tail")
        {
            input[143] = 1;
        }
        Assert.Equal(4, FlicFile.Parse(input, "legacy.flc").Frames.Count);
        Assert.Throws<NotSupportedException>(() => new FlicDecodedMediaDecoder(input, "strict.flc", "one",
            cancellationToken: TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     A word-padded partial update in the shape of the NCAA demo's LOGO1.FLC (one packet, skip 7 and count 1,
    ///     then a pad byte to an even chunk) decodes on the strict route too: entry 7 changes and every entry it
    ///     skips keeps its color, so the delta's indices 8 and 9 still show the first palette's colors.
    /// </summary>
    [Fact]
    public async Task PaddedPartialPaletteUpdateRewritesOnlyItsEntries()
    {
        var input = FlicMediaFixture.Create(paletteUpdate: [1, 0, 7, 1, 1, 2, 3, 0xEE]);
        await using var decoder = new FlicDecodedMediaDecoder(input, "logo.flc", "one",
            cancellationToken: TestContext.Current.CancellationToken);
        byte[][] expected =
        [
            [7, 248, 21, 255, 7, 248, 21, 255],
            [7, 248, 21, 255, 7, 248, 21, 255],
            [1, 2, 3, 255, 1, 2, 3, 255],
            [8, 247, 24, 255, 9, 246, 27, 255]
        ];
        foreach (var pixels in expected)
        {
            var frame = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken));
            Assert.Equal(pixels, frame.Image.Pixels.ToArray());
        }
        Assert.Null(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     A whole-palette packet that skips one entry would write an entry 256. The whole-palette reader ignored the
    ///     skip and the strict profile declined it as unsupported; both routes now refuse it as malformed.
    /// </summary>
    [Fact]
    public void PalettePacketPastEntry255IsRefusedByBothRoutes()
    {
        var input = FlicMediaFixture.Create(partialPalette: true);
        Assert.Throws<InvalidDataException>(() => FlicFile.Parse(input, "legacy.flc"));
        Assert.Throws<InvalidDataException>(() => new FlicDecodedMediaDecoder(input, "strict.flc", "one",
            cancellationToken: TestContext.Current.CancellationToken));
    }

    /// <summary>Header mismatch and a chunk crossing its own frame cannot silently steal bytes from the next frame.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MalformedFrameBoundariesAndCountsAreRejected(bool crossFrame)
    {
        var input = FlicMediaFixture.Create(declaredFrames: crossFrame ? 4 : 3);
        if (crossFrame)
        {
            var firstChunkLength = BinaryPrimitives.ReadUInt32LittleEndian(input.AsSpan(144));
            BinaryPrimitives.WriteUInt32LittleEndian(input.AsSpan(144), firstChunkLength + 30);
        }
        Assert.Throws<InvalidDataException>(() => new FlicDecodedMediaDecoder(input, "bad.flc", "one",
            cancellationToken: TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     The strict decoder rejects clipped runs, missing delta controls and every delta line past the canvas that
    ///     the old reader tolerated. A last-pixel word does not move its row, so nothing makes room for a line on row
    ///     <c>height</c> or later: one row past, two rows past, a pair past the row's end after a last-pixel word,
    ///     and a pair past the row's end inside the canvas are all refused.
    /// </summary>
    [Theory]
    [InlineData("run")]
    [InlineData("delta-width")]
    [InlineData("delta-control")]
    [InlineData("empty-row-overrun")]
    [InlineData("skip-to-end")]
    [InlineData("row-past")]
    [InlineData("two-rows-past")]
    [InlineData("last-pixel-column-overrun")]
    public void MalformedPacketsCannotBeSilentlyClipped(string kind)
    {
        var input = kind switch
        {
            "run" => FlicMediaFixture.Create(firstRun: [1, 3, 7]),
            "delta-width" => FlicMediaFixture.Create(deltaBody: [1, 0, 1, 0, 1, 1, 8, 9]),
            "empty-row-overrun" => FlicMediaFixture.Create(deltaBody: [2, 0, 0, 0, 0, 0]),
            "skip-to-end" => FlicMediaFixture.Create(deltaBody: [1, 0, 255, 255, 0, 0]),
            "row-past" => FlicMediaFixture.Create(deltaBody: [2, 0, 1, 0, 0, 1, 8, 9, 1, 0, 0, 1, 5, 6]),
            "two-rows-past" => FlicMediaFixture.Create(
                deltaBody: [3, 0, 1, 0, 0, 1, 8, 9, 1, 0, 0, 1, 5, 6, 1, 0, 0, 1, 3, 4]),
            "last-pixel-column-overrun" => FlicMediaFixture.Create(deltaBody: [1, 0, 9, 128, 1, 0, 1, 1, 8, 9]),
            _ => FlicMediaFixture.Create(deltaBody: [1, 0])
        };
        Assert.Equal(4, FlicFile.Parse(input, "legacy.flc").Frames.Count);
        Assert.Throws<InvalidDataException>(() => new FlicDecodedMediaDecoder(input, "bad.flc", "one",
            cancellationToken: TestContext.Current.CancellationToken));
    }

    /// <summary>The final-pixel control on the last row, then an empty packet count: the pixel lands and the row stays.</summary>
    [Fact]
    public async Task FinalPixelControlPreservesItsValidTerminalBoundary()
    {
        await using var decoder = new FlicDecodedMediaDecoder(
            FlicMediaFixture.Create(deltaBody: [1, 0, 9, 128, 0, 0]), "last-pixel.flc", "one",
            cancellationToken: TestContext.Current.CancellationToken);
        await decoder.SeekAsync(new DecodedMediaSeekRequest(TimeSpan.FromMilliseconds(426), decoder.Selection),
            TestContext.Current.CancellationToken);
        var frame = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken));
        Assert.Equal(new byte[] { 97, 40, 10, 255, 99, 40, 10, 255 }, frame.Image.Pixels.ToArray());
    }

    /// <summary>
    ///     The final-pixel control leaves its row in place, so the packet count after it writes that same row, as the
    ///     Delta-V demo's player reads it (D.EXE, 18D1:0989), and both routes agree. Advancing the row moved this pair
    ///     past the one-row canvas: the legacy route dropped it (frame 3 kept indices 7 and 9) and this route refused.
    /// </summary>
    [Fact]
    public async Task FinalPixelControlKeepsItsRowForThePacketsAfterIt()
    {
        var input = FlicMediaFixture.Create(deltaBody: [1, 0, 9, 128, 1, 0, 0, 1, 8, 9]);
        Assert.Equal([8, 9], FlicFile.Parse(input, "legacy.flc").Frames[3].Image.Indices);
        await using var decoder = new FlicDecodedMediaDecoder(input, "last-pixel-row.flc", "one",
            cancellationToken: TestContext.Current.CancellationToken);
        await decoder.SeekAsync(new DecodedMediaSeekRequest(TimeSpan.FromMilliseconds(426), decoder.Selection),
            TestContext.Current.CancellationToken);
        var frame = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken));
        Assert.Equal(new byte[] { 98, 40, 10, 255, 99, 40, 10, 255 }, frame.Image.Pixels.ToArray());
    }

    /// <summary>
    ///     The adapter draws with the playback its caller chooses, and the format by default: one repeat packet of the pair
    ///     (8, 9) from canvas offset 0 shows 8 9 as the format reads it and 8 8 as Arena's player fills it (ACD.EXE
    ///     0000:77CE: from an even offset an odd pair count ends with the pair's first value).
    /// </summary>
    [Fact]
    public async Task PlaybackChoosesHowARepeatedPairIsFilled()
    {
        var input = FlicMediaFixture.Create(deltaBody: [1, 0, 1, 0, 0, 0xFF, 8, 9]);
        byte[] format = [98, 40, 10, 255, 99, 40, 10, 255];
        byte[] arena = [98, 40, 10, 255, 98, 40, 10, 255];

        await using (var byDefault = new FlicDecodedMediaDecoder(input, "pair.flc", "one",
                         cancellationToken: TestContext.Current.CancellationToken))
        {
            Assert.Equal(format, await DeltaFrameAsync(byDefault));
        }

        await using (var asFormat = new FlicDecodedMediaDecoder(input, "pair.flc", "one", playback: FlicPlayback.Format,
                         cancellationToken: TestContext.Current.CancellationToken))
        {
            Assert.Equal(format, await DeltaFrameAsync(asFormat));
        }

        await using var asArena = new FlicDecodedMediaDecoder(input, "pair.flc", "one", playback: FlicPlayback.ArenaAcd,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(arena, await DeltaFrameAsync(asArena));
    }

    /// <summary>Reads display frame 3, the fixture's delta frame, at its 426 ms timestamp.</summary>
    private static async Task<byte[]> DeltaFrameAsync(FlicDecodedMediaDecoder decoder)
    {
        await decoder.SeekAsync(new DecodedMediaSeekRequest(TimeSpan.FromMilliseconds(426), decoder.Selection),
            TestContext.Current.CancellationToken);
        var frame = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken));
        return frame.Image.Pixels.ToArray();
    }

    /// <summary>An extra ordinary picture cannot be discarded merely because it follows the declared display count.</summary>
    [Fact]
    public void RingMustRestoreFirstIndicesAndPalette()
    {
        var input = FlicMediaFixture.Create(ringIndex: 8);
        Assert.Equal(4, FlicFile.Parse(input, "legacy.flc").Frames.Count);
        Assert.Throws<NotSupportedException>(() => new FlicDecodedMediaDecoder(input, "not-a-ring.flc", "one",
            cancellationToken: TestContext.Current.CancellationToken));
    }

    /// <summary>Pre-canceled preparation leaves its owner with the caller; canceled read/seek do not consume slots.</summary>
    [Fact]
    public async Task CancellationPreservesCursorAndConstructorOwnership()
    {
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        var owner = new InputOwner();
        var input = FlicMediaFixture.Create();
        Assert.Throws<OperationCanceledException>(() => new FlicDecodedMediaDecoder(input, "cancel.flc", "one",
            retainedInput: owner, cancellationToken: canceled.Token));
        Assert.Equal(0, owner.Calls);
        await using var decoder = new FlicDecodedMediaDecoder(input, "cancel.flc", "one",
            retainedInput: owner, cancellationToken: TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
        {
            var canceledRead = decoder.ReadVideoAsync(canceled.Token);
            return canceledRead.AsTask();
        });
        await Assert.ThrowsAsync<OperationCanceledException>(() => decoder.SeekAsync(
            new DecodedMediaSeekRequest(TimeSpan.MaxValue, decoder.Selection), canceled.Token).AsTask());
        var firstRead = decoder.ReadVideoAsync(TestContext.Current.CancellationToken);
        Assert.Equal(TimeSpan.Zero, (await firstRead)!.Timestamp);
    }

    /// <summary>Pending retirement rejects calls and reuses its one task until the exact input owner finishes.</summary>
    [Fact]
    public async Task InputRetirementIsAwaitedOnceBeforeCompletion()
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var owner = new InputOwner(completion.Task);
        var decoder = new FlicDecodedMediaDecoder(FlicMediaFixture.Create(), "a.flc", "one", retainedInput: owner,
            cancellationToken: TestContext.Current.CancellationToken);
        var retirementRequest = decoder.DisposeAsync();
        var retirement = retirementRequest.AsTask();
        Assert.False(retirement.IsCompleted);
        var repeatedRequest = decoder.DisposeAsync();
        Assert.Same(retirement, repeatedRequest.AsTask());
        Assert.Equal(1, owner.Calls);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => decoder.ReadVideoAsync(TestContext.Current.CancellationToken).AsTask());
        completion.SetResult();
        await retirement;
        var completedRequest = decoder.DisposeAsync();
        await completedRequest;
        Assert.Equal(1, owner.Calls);
    }

    /// <summary>A failed source retirement remains the same original failure and never retries cleanup implicitly.</summary>
    [Fact]
    public async Task FailedInputRetirementRemainsFailedWithoutRetry()
    {
        var failure = new IOException("retained input failure");
        var owner = new InputOwner(Task.FromException(failure));
        var decoder = new FlicDecodedMediaDecoder(FlicMediaFixture.Create(), "a.flc", "one", retainedInput: owner,
            cancellationToken: TestContext.Current.CancellationToken);
        var retirementRequest = decoder.DisposeAsync();
        var retirement = retirementRequest.AsTask();
        Assert.Same(failure, await Assert.ThrowsAsync<IOException>(() => retirement));
        var repeatedRequest = decoder.DisposeAsync();
        Assert.Same(retirement, repeatedRequest.AsTask());
        Assert.Equal(1, owner.Calls);
    }

    /// <summary>Shared copies the borrowed conversion buffer and keeps the input alive until retained samples are released.</summary>
    [Fact]
    public async Task SharedSessionOwnsSamplesAndDelaysInputRetirement()
    {
        var owner = new InputOwner();
        var decoder = new FlicDecodedMediaDecoder(FlicMediaFixture.Create(), "a.flc", "one", retainedInput: owner,
            cancellationToken: TestContext.Current.CancellationToken);
        var session = new DecodedMediaSession(decoder);
        var first = Assert.IsType<DecodedVideoSample>(await session.ReadVideoAsync(TestContext.Current.CancellationToken));
        await session.SeekAsync(new DecodedMediaSeekRequest(TimeSpan.FromMilliseconds(426), session.Selection),
            TestContext.Current.CancellationToken);
        var last = Assert.IsType<DecodedVideoSample>(await session.ReadVideoAsync(TestContext.Current.CancellationToken));
        Assert.Equal(new byte[] { 7, 248, 21, 255, 7, 248, 21, 255 }, first.Image.Pixels.ToArray());
        Assert.Equal(new byte[] { 98, 40, 10, 255, 99, 40, 10, 255 }, last.Image.Pixels.ToArray());
        var retirement = session.DisposeAsync().AsTask();
        Assert.False(retirement.IsCompleted);
        Assert.Equal(0, owner.Calls);
        await first.DisposeAsync();
        await last.DisposeAsync();
        await retirement;
        Assert.Equal(1, owner.Calls);
    }

    /// <summary>Exposes one deterministic retained-input disposal boundary without file or timer dependencies.</summary>
    private sealed class InputOwner(Task? retirement = null) : IAsyncDisposable
    {
        /// <summary>The actual number of input-retirement invocations.</summary>
        internal int Calls { get; private set; }
        /// <inheritdoc />
        public ValueTask DisposeAsync()
        {
            Calls++;
            return new ValueTask(retirement ?? Task.CompletedTask);
        }
    }
}
