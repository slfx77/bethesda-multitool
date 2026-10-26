using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using BethesdaMultitool.Tests.Helpers;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Actor capture preserves successful output while distinguishing individual failures from unsafe native reuse.</summary>
public sealed class NpcNativeCaptureBatchTests
{
    /// <summary>Capture and filesystem failures affect their own actors without discarding earlier or later images.</summary>
    [Fact]
    public void IndividualCaptureAndOutputFailuresPreserveSuccessfulImages()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var collisionPath = Path.Combine(directory.Path, "Actor3.png");
        Directory.CreateDirectory(collisionPath);
        NpcAppearance[] actors =
        [
            new() { NpcFormId = 1, EditorId = "Actor1" },
            new() { NpcFormId = 2, EditorId = "Actor2" },
            new() { NpcFormId = 3, EditorId = "Actor3" },
            new() { NpcFormId = 4, EditorId = "Actor4" }
        ];
        var visited = new List<uint>();
        var rendered = 0;
        var skipped = 0;
        var failed = 0;

        NpcRenderPipeline.RenderCapturedNpcs(actors, Settings(directory.Path), actor =>
        {
            visited.Add(actor.NpcFormId);
            if (actor.NpcFormId == 2)
            {
                throw new InvalidDataException("Actor2 source geometry is malformed.");
            }

            return OnePixelSprite();
        }, () => true, ref rendered, ref skipped, ref failed, TestContext.Current.CancellationToken);

        Assert.Equal(new uint[] { 1, 2, 3, 4 }, visited);
        Assert.Equal(2, rendered);
        Assert.Equal(0, skipped);
        Assert.Equal(2, failed);
        AssertOutputPixel(directory.Path, "Actor1.png");
        AssertOutputPixel(directory.Path, "Actor4.png");
        Assert.False(File.Exists(Path.Combine(directory.Path, "Actor2.png")));
        Assert.False(File.Exists(collisionPath));
        Assert.True(Directory.Exists(collisionPath));
    }

    /// <summary>An unretired native failure propagates unchanged and prevents later actors from entering capture.</summary>
    [Fact]
    public void UnsafeNativeStateStopsBeforeTheNextActor()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        NpcAppearance[] actors =
        [
            new() { NpcFormId = 1, EditorId = "Actor1" },
            new() { NpcFormId = 2, EditorId = "Actor2" },
            new() { NpcFormId = 3, EditorId = "Actor3" }
        ];
        var sentinel = new InvalidOperationException("Actor2 native work has not retired.");
        var reusable = true;
        var visited = new List<uint>();
        var rendered = 0;
        var skipped = 0;
        var failed = 0;

        var exception = Assert.Throws<InvalidOperationException>(() =>
            NpcRenderPipeline.RenderCapturedNpcs(actors, Settings(directory.Path), actor =>
            {
                visited.Add(actor.NpcFormId);
                if (actor.NpcFormId == 2)
                {
                    reusable = false;
                    throw sentinel;
                }

                return OnePixelSprite();
            }, () => reusable, ref rendered, ref skipped, ref failed, TestContext.Current.CancellationToken));

        Assert.Same(sentinel, exception);
        Assert.Equal(new uint[] { 1, 2 }, visited);
        Assert.Equal(1, rendered);
        Assert.Equal(0, skipped);
        Assert.Equal(1, failed);
        AssertOutputPixel(directory.Path, "Actor1.png");
        Assert.False(File.Exists(Path.Combine(directory.Path, "Actor2.png")));
        Assert.False(File.Exists(Path.Combine(directory.Path, "Actor3.png")));
    }

    /// <summary>Creature source, null geometry and output failures preserve their siblings and existing output names.</summary>
    [Fact]
    public void CreatureFailuresAndMissingGeometryPreserveSuccessfulImages()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        Directory.CreateDirectory(Path.Combine(directory.Path, "Creature3.png"));
        var creatures = Enumerable.Range(1, 5).Select(index => ((uint)index, Creature(index))).ToArray();
        var visited = new List<uint>();
        var rendered = 0;
        var skipped = 0;
        var failed = 0;
        NpcCreatureRenderer.RenderCapturedCreatures(creatures, Settings(directory.Path), BethesdaGame.Oblivion,
            formId =>
            {
                visited.Add(formId);
                if (formId == 2)
                {
                    throw new InvalidDataException("Creature2 source is malformed.");
                }
                return formId == 4 ? null : OnePixelSprite();
            }, () => true, ref rendered, ref skipped, ref failed, TestContext.Current.CancellationToken);
        Assert.Equal(new uint[] { 1, 2, 3, 4, 5 }, visited);
        Assert.Equal(2, rendered);
        Assert.Equal(1, skipped);
        Assert.Equal(2, failed);
        AssertOutputPixel(directory.Path, "Creature1.png");
        AssertOutputPixel(directory.Path, "Creature5.png");
        Assert.False(File.Exists(Path.Combine(directory.Path, "Creature2.png")));
        Assert.False(File.Exists(Path.Combine(directory.Path, "Creature4.png")));
        Assert.True(Directory.Exists(Path.Combine(directory.Path, "Creature3.png")));
    }

    /// <summary>An unretired creature operation stops its batch before another creature can use the native owner.</summary>
    [Fact]
    public void UnsafeCreatureNativeStateStopsBeforeTheNextCreature()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var creatures = Enumerable.Range(1, 3).Select(index => ((uint)index, Creature(index))).ToArray();
        var sentinel = new InvalidOperationException("Creature2 native work has not retired.");
        var reusable = true;
        var visited = new List<uint>();
        var rendered = 0;
        var skipped = 0;
        var failed = 0;
        var exception = Assert.Throws<InvalidOperationException>(() =>
            NpcCreatureRenderer.RenderCapturedCreatures(creatures, Settings(directory.Path), BethesdaGame.FalloutNewVegas,
                formId =>
                {
                    visited.Add(formId);
                    if (formId == 2)
                    {
                        reusable = false;
                        throw sentinel;
                    }
                    return OnePixelSprite();
                }, () => reusable, ref rendered, ref skipped, ref failed, TestContext.Current.CancellationToken));
        Assert.Same(sentinel, exception);
        Assert.Equal(new uint[] { 1, 2 }, visited);
        Assert.Equal(1, rendered);
        Assert.Equal(0, skipped);
        Assert.Equal(1, failed);
        AssertOutputPixel(directory.Path, "Creature1.png");
        Assert.False(File.Exists(Path.Combine(directory.Path, "Creature3.png")));
    }

    /// <summary>Command cancellation during capture prevents publication and another actor without becoming a per-actor failure.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CommandCancellationStopsBeforeOutputAndNextActor(bool creature)
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        using var cancellation = new CancellationTokenSource();
        var visited = 0;
        var rendered = 0;
        var skipped = 0;
        var failed = 0;
        SpriteResult? Capture(uint formId)
        {
            Assert.Equal(1u, formId);
            visited++;
            cancellation.Cancel();
            return OnePixelSprite();
        }
        var exception = Assert.Throws<OperationCanceledException>(() =>
        {
            if (creature)
            {
                (uint, CreatureScanEntry)[] creatures = [(1, Creature(1)), (2, Creature(2))];
                NpcCreatureRenderer.RenderCapturedCreatures(creatures, Settings(directory.Path), BethesdaGame.Oblivion,
                    Capture, () => true, ref rendered, ref skipped, ref failed, cancellation.Token);
            }
            else
            {
                NpcAppearance[] actors = [new() { NpcFormId = 1 }, new() { NpcFormId = 2 }];
                NpcRenderPipeline.RenderCapturedNpcs(actors, Settings(directory.Path), actor => Capture(actor.NpcFormId),
                    () => true, ref rendered, ref skipped, ref failed, cancellation.Token);
            }
        });
        Assert.Equal(cancellation.Token, exception.CancellationToken);
        Assert.Equal(1, visited);
        Assert.Equal(0, rendered);
        Assert.Equal(0, skipped);
        Assert.Equal(0, failed);
        Assert.Empty(Directory.EnumerateFileSystemEntries(directory.Path));
    }

    private static CreatureScanEntry Creature(int index)
    {
        return new CreatureScanEntry($"Creature{index}", $"Creature {index}", null, null, null, null, 0);
    }

    /// <summary>Creates an output request without requiring plugin or archive access from the supplied capture delegate.</summary>
    /// <param name="outputDirectory">The existing destination for the actual PNG writes.</param>
    /// <returns>A native capture request with a one-pixel output size.</returns>
    private static NpcRenderSettings Settings(string outputDirectory)
    {
        return new NpcRenderSettings
        {
            MeshesBsaPath = "unused-meshes.bsa",
            EsmPath = "unused-plugin.esm",
            OutputDir = outputDirectory,
            SpriteSize = 1,
            ForceGpu = true
        };
    }

    /// <summary>Supplies an owned opaque pixel for the real PNG writer without invoking a renderer.</summary>
    /// <returns>A valid one-pixel RGBA sprite.</returns>
    private static SpriteResult OnePixelSprite()
    {
        return new SpriteResult
        {
            Pixels = [17, 61, 203, 255],
            Width = 1,
            Height = 1,
            BoundsWidth = 1,
            BoundsHeight = 1
        };
    }

    /// <summary>Decodes a successful output independently and checks its dimensions and literal RGBA value.</summary>
    /// <param name="directory">The destination containing the retained image.</param>
    /// <param name="fileName">The literal expected output filename.</param>
    private static void AssertOutputPixel(string directory, string fileName)
    {
        using var image = Image.Load<Rgba32>(Path.Combine(directory, fileName));
        Assert.Equal(1, image.Width);
        Assert.Equal(1, image.Height);
        Assert.Equal(new Rgba32(17, 61, 203, 255), image[0, 0]);
    }
}
