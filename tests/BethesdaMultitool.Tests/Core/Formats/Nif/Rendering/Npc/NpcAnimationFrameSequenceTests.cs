using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using BethesdaMultitool.Tests.Helpers;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Headless frame publication preserves ordered pixels, explicit timing and completed output across failures.</summary>
public sealed class NpcAnimationFrameSequenceTests
{
    private static readonly string[] ExpectedFrameFileNames =
        ["frame000000.png", "frame000001.png", "frame000002.png", "frame000003.png"];
    private static readonly string[] ExpectedCompleteTimeline =
    [
        "Frame,ElapsedSeconds,DeltaSeconds",
        "0,0,0",
        "1,0.10000000149011612,0.1",
        "2,0.30000000447034836,0.2",
        "3,0.30000000447034836,0"
    ];
    private static readonly string[] ExpectedInitialFrameTimeline = ["Frame,ElapsedSeconds,DeltaSeconds", "0,0,0"];

    /// <summary>Equal actor names remain distinct and every saved frame retains its literal RGBA pixel and ordered delta.</summary>
    [Fact]
    public void CompleteSequencesWriteOrderedPngsAndFloatDeltaTimeline()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        NpcAppearance[] actors =
        [
            new() { NpcFormId = 1, EditorId = "Actor" },
            new() { NpcFormId = 2, EditorId = "Actor" }
        ];
        var rendered = 0;
        var skipped = 0;
        var failed = 0;

        NpcRenderPipeline.RenderCapturedNpcSequences(actors, Settings(directory.Path, [0.1f, 0.2f, 0f]),
            (actor, emit) =>
            {
                for (var frame = 0; frame < 4; frame++)
                {
                    emit(frame, Pixel((byte)(actor.NpcFormId * 10 + frame)));
                }
                return true;
            }, () => true, ref rendered, ref skipped, ref failed, TestContext.Current.CancellationToken);

        Assert.Equal(2, rendered);
        Assert.Equal(0, skipped);
        Assert.Equal(0, failed);
        foreach (var actor in actors)
        {
            var sequence = Path.Combine(directory.Path, $"Actor-{actor.NpcFormId:X8}-animation");
            Assert.Equal(ExpectedFrameFileNames,
                Directory.GetFiles(sequence, "*.png").Select(Path.GetFileName).Order(StringComparer.Ordinal));
            for (var frame = 0; frame < 4; frame++)
            {
                AssertPixel(Path.Combine(sequence, $"frame{frame:D6}.png"), (byte)(actor.NpcFormId * 10 + frame));
            }
            Assert.Equal(ExpectedCompleteTimeline, File.ReadAllLines(Path.Combine(sequence, "timeline.csv")));
        }
    }

    /// <summary>An actor failure preserves its completed frame and does not discard successful earlier or later sequences.</summary>
    [Fact]
    public void CaptureFailurePreservesPartialFramesAndOtherActors()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var visited = new List<uint>();
        var rendered = 0;
        var skipped = 0;
        var failed = 0;

        NpcRenderPipeline.RenderCapturedNpcSequences(Actors(), Settings(directory.Path), (actor, emit) =>
        {
            visited.Add(actor.NpcFormId);
            emit(0, Pixel(17));
            if (actor.NpcFormId == 2)
            {
                throw new InvalidDataException("The next actor frame cannot be composed.");
            }
            emit(1, Pixel(29));
            return true;
        }, () => true, ref rendered, ref skipped, ref failed, TestContext.Current.CancellationToken);

        Assert.Equal(new uint[] { 1, 2, 3 }, visited);
        Assert.Equal(2, rendered);
        Assert.Equal(0, skipped);
        Assert.Equal(1, failed);
        AssertPixel(FramePath(directory.Path, 1, 1), 29);
        AssertPixel(FramePath(directory.Path, 2, 0), 17);
        AssertPixel(FramePath(directory.Path, 3, 1), 29);
        Assert.False(File.Exists(FramePath(directory.Path, 2, 1)));
        Assert.Equal(ExpectedInitialFrameTimeline,
            File.ReadAllLines(Path.Combine(SequencePath(directory.Path, 2), "timeline.csv")));
    }

    /// <summary>Cancellation preserves a completed frame, propagates the command token and prevents the next actor.</summary>
    [Fact]
    public void CancellationPreservesCompletedFrameAndStopsTheBatch()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var visited = new List<uint>();
        var rendered = 0;
        var skipped = 0;
        var failed = 0;

        var exception = Assert.Throws<OperationCanceledException>(() =>
            NpcRenderPipeline.RenderCapturedNpcSequences(Actors(), Settings(directory.Path), (actor, emit) =>
            {
                visited.Add(actor.NpcFormId);
                emit(0, Pixel(17));
                cancellation.Cancel();
                emit(1, Pixel(29));
                return true;
            }, () => true, ref rendered, ref skipped, ref failed, cancellation.Token));

        Assert.Equal(cancellation.Token, exception.CancellationToken);
        Assert.Equal(new uint[] { 1 }, visited);
        Assert.Equal(0, rendered);
        Assert.Equal(0, skipped);
        Assert.Equal(0, failed);
        AssertPixel(FramePath(directory.Path, 1, 0), 17);
        Assert.False(File.Exists(FramePath(directory.Path, 1, 1)));
        Assert.False(Directory.Exists(SequencePath(directory.Path, 2)));
        Assert.Equal(ExpectedInitialFrameTimeline,
            File.ReadAllLines(Path.Combine(SequencePath(directory.Path, 1), "timeline.csv")));
    }

    /// <summary>Existing nonempty destinations remain byte-for-byte intact while an empty destination is admitted.</summary>
    /// <param name="fileCollision">Whether the sequence directory name itself is occupied by a file.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OutputCollisionPreservesExistingContentAndContinues(bool fileCollision)
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var collision = SequencePath(directory.Path, 1);
        var sentinel = collision;
        if (!fileCollision)
        {
            Directory.CreateDirectory(collision);
            sentinel = Path.Combine(collision, "frame000000.png");
        }
        byte[] original = [7, 43, 101, 211];
        File.WriteAllBytes(sentinel, original);
        Directory.CreateDirectory(SequencePath(directory.Path, 2));
        var visited = new List<uint>();
        var rendered = 0;
        var skipped = 0;
        var failed = 0;

        NpcRenderPipeline.RenderCapturedNpcSequences(Actors(), Settings(directory.Path), (actor, emit) =>
        {
            visited.Add(actor.NpcFormId);
            emit(0, Pixel(17));
            emit(1, Pixel(29));
            return true;
        }, () => true, ref rendered, ref skipped, ref failed, TestContext.Current.CancellationToken);

        Assert.Equal(new uint[] { 2, 3 }, visited);
        Assert.Equal(original, File.ReadAllBytes(sentinel));
        Assert.Equal(2, rendered);
        Assert.Equal(0, skipped);
        Assert.Equal(1, failed);
        AssertPixel(FramePath(directory.Path, 2, 1), 29);
        AssertPixel(FramePath(directory.Path, 3, 1), 29);
    }

    /// <summary>Out-of-order, excess and malformed frames fail their sequence without overwriting a prior valid frame.</summary>
    /// <param name="fault">The independently malformed frame index or buffer.</param>
    [Theory]
    [InlineData("negative-index")]
    [InlineData("missing-zero")]
    [InlineData("duplicate-index")]
    [InlineData("skipped-index")]
    [InlineData("extra-frame")]
    [InlineData("short-buffer")]
    [InlineData("long-buffer")]
    [InlineData("wrong-size")]
    [InlineData("zero-size")]
    public void InvalidFramesCannotCompleteASequence(string fault)
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var rendered = 0;
        var skipped = 0;
        var failed = 0;

        NpcRenderPipeline.RenderCapturedNpcSequences([Actors()[0]], Settings(directory.Path), (_, emit) =>
        {
            if (fault == "negative-index")
            {
                emit(-1, Pixel(99));
            }
            else if (fault == "missing-zero")
            {
                emit(1, Pixel(99));
            }
            else
            {
                emit(0, Pixel(17));
                switch (fault)
                {
                    case "duplicate-index":
                        emit(0, Pixel(99));
                        break;
                    case "skipped-index":
                        emit(2, Pixel(99));
                        break;
                    case "extra-frame":
                        emit(1, Pixel(29));
                        emit(2, Pixel(99));
                        break;
                    default:
                        var width = fault switch
                        {
                            "wrong-size" => 2,
                            "zero-size" => 0,
                            _ => 1
                        };
                        var bytes = fault switch
                        {
                            "short-buffer" => 3,
                            "long-buffer" => 5,
                            _ => width * 4
                        };
                        emit(1, new SpriteResult
                        {
                            Pixels = new byte[bytes],
                            Width = width,
                            Height = 1,
                            BoundsWidth = 1,
                            BoundsHeight = 1
                        });
                        break;
                }
            }
            return true;
        }, () => true, ref rendered, ref skipped, ref failed, TestContext.Current.CancellationToken);

        Assert.Equal(0, rendered);
        Assert.Equal(0, skipped);
        Assert.Equal(1, failed);
        if (fault is "negative-index" or "missing-zero")
        {
            Assert.Empty(Directory.GetFiles(SequencePath(directory.Path, 1), "*.png"));
        }
        else
        {
            AssertPixel(FramePath(directory.Path, 1, 0), 17);
            if (fault == "extra-frame")
            {
                AssertPixel(FramePath(directory.Path, 1, 1), 29);
            }
            else
            {
                Assert.False(File.Exists(FramePath(directory.Path, 1, 1)));
            }
        }
        Assert.False(File.Exists(FramePath(directory.Path, 1, 2)));
    }

    /// <summary>A successful capture result requires every promised frame; no geometry is a skip only before any output.</summary>
    /// <param name="hasGeometry">The capture's geometry result.</param>
    /// <param name="emittedFrames">The number of initial frames delivered before capture returns.</param>
    /// <param name="expectedSkipped">Whether the result qualifies as a no-geometry skip.</param>
    [Theory]
    [InlineData(true, 0, 0)]
    [InlineData(true, 1, 0)]
    [InlineData(false, 0, 1)]
    [InlineData(false, 1, 0)]
    public void MissingFramesAndNoGeometryHaveDistinctResults(bool hasGeometry, int emittedFrames, int expectedSkipped)
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var rendered = 0;
        var skipped = 0;
        var failed = 0;

        NpcRenderPipeline.RenderCapturedNpcSequences([Actors()[0]], Settings(directory.Path), (_, emit) =>
        {
            if (emittedFrames != 0)
            {
                emit(0, Pixel(17));
            }
            return hasGeometry;
        }, () => true, ref rendered, ref skipped, ref failed, TestContext.Current.CancellationToken);

        Assert.Equal(0, rendered);
        Assert.Equal(expectedSkipped, skipped);
        Assert.Equal(1 - expectedSkipped, failed);
        Assert.Equal(emittedFrames, Directory.GetFiles(SequencePath(directory.Path, 1), "*.png").Length);
        if (emittedFrames != 0)
        {
            AssertPixel(FramePath(directory.Path, 1, 0), 17);
        }
    }

    /// <summary>An unretired native failure retains completed output and propagates before another actor can capture.</summary>
    [Fact]
    public void UnsafeNativeStateStopsLaterActorsAndPreservesEarlierFrames()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var sentinel = new InvalidOperationException("Native frame submission has not retired.");
        var reusable = true;
        var visited = new List<uint>();
        var rendered = 0;
        var skipped = 0;
        var failed = 0;

        var exception = Assert.Throws<InvalidOperationException>(() =>
            NpcRenderPipeline.RenderCapturedNpcSequences(Actors(), Settings(directory.Path), (actor, emit) =>
            {
                visited.Add(actor.NpcFormId);
                emit(0, Pixel(17));
                if (actor.NpcFormId == 2)
                {
                    reusable = false;
                    throw sentinel;
                }
                emit(1, Pixel(29));
                return true;
            }, () => reusable, ref rendered, ref skipped, ref failed, TestContext.Current.CancellationToken));

        Assert.Same(sentinel, exception);
        Assert.Equal(new uint[] { 1, 2 }, visited);
        Assert.Equal(1, rendered);
        Assert.Equal(0, skipped);
        Assert.Equal(1, failed);
        AssertPixel(FramePath(directory.Path, 1, 1), 29);
        AssertPixel(FramePath(directory.Path, 2, 0), 17);
        Assert.False(File.Exists(FramePath(directory.Path, 2, 1)));
        Assert.False(Directory.Exists(SequencePath(directory.Path, 3)));
    }

    /// <summary>Provides three distinct synthetic actors without loading a plugin.</summary>
    private static NpcAppearance[] Actors() =>
    [
        new() { NpcFormId = 1, EditorId = "Actor1" },
        new() { NpcFormId = 2, EditorId = "Actor2" },
        new() { NpcFormId = 3, EditorId = "Actor3" }
    ];

    /// <summary>Creates a one-pixel native sequence request with caller-authored elapsed deltas.</summary>
    private static NpcRenderSettings Settings(string outputDirectory, float[]? steps = null) => new()
    {
        MeshesBsaPath = "unused-meshes.bsa",
        EsmPath = "unused-plugin.esm",
        OutputDir = outputDirectory,
        SpriteSize = 1,
        ForceGpu = true,
        Portrait = true,
        AnimationFrames = true,
        AnimationSteps = steps ?? [0.25f]
    };

    /// <summary>Provides one literal RGBA pixel with a distinctive frame-dependent red component.</summary>
    private static SpriteResult Pixel(byte red) => new()
    {
        Pixels = [red, 61, 203, 127],
        Width = 1,
        Height = 1,
        BoundsWidth = 1,
        BoundsHeight = 1
    };

    /// <summary>Names the expected actor-specific sequence without sharing the production name builder.</summary>
    private static string SequencePath(string outputDirectory, uint actor) =>
        Path.Combine(outputDirectory, $"Actor{actor}-{actor:X8}-animation");

    /// <summary>Names one zero-based frame in a synthetic actor's sequence.</summary>
    private static string FramePath(string outputDirectory, uint actor, int frame) =>
        Path.Combine(SequencePath(outputDirectory, actor), $"frame{frame:D6}.png");

    /// <summary>Independently decodes a real PNG and checks its dimensions and original RGBA pixel.</summary>
    private static void AssertPixel(string path, byte red)
    {
        using var image = Image.Load<Rgba32>(path);
        Assert.Equal(1, image.Width);
        Assert.Equal(1, image.Height);
        Assert.Equal(new Rgba32(red, 61, 203, 127), image[0, 0]);
    }
}
