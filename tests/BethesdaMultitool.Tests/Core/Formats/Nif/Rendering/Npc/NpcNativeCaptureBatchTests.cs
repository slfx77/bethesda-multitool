using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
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
        }, () => true, ref rendered, ref skipped, ref failed);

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
            }, () => reusable, ref rendered, ref skipped, ref failed));

        Assert.Same(sentinel, exception);
        Assert.Equal(new uint[] { 1, 2 }, visited);
        Assert.Equal(1, rendered);
        Assert.Equal(0, skipped);
        Assert.Equal(1, failed);
        AssertOutputPixel(directory.Path, "Actor1.png");
        Assert.False(File.Exists(Path.Combine(directory.Path, "Actor2.png")));
        Assert.False(File.Exists(Path.Combine(directory.Path, "Actor3.png")));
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
