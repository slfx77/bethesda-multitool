using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Tests.Core.Worlds.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The actors of an install that has 3dfx art only, as the 1998 demo has: an empty ROB segment that stands for a
///     compiled <c>.3DC</c> of two frames, and a segment holding its own mesh.
/// </summary>
public sealed class RedguardFxActorMeshesTests
{
    private static readonly RedguardActorModel Actor = new("TEST", "AVIK", "actor", 1, null);

    /// <summary>
    ///     The rest frame is drawn, not frame 0, with the texture of the hardware set in the world's palette. The
    ///     compiled frame 1 moves every point by (-1, +2, 0), which is subtracted.
    /// </summary>
    [Fact]
    public void AnActorWithoutSoftwareArtIsDrawnFromThe3dfxBankAtItsRestFrame()
    {
        using var install = Install();
        var token = TestContext.Current.CancellationToken;

        var rest = RedguardActorPreviewSource.Load(install.Root, Actor, token);
        var first = RedguardActorPreviewSource.Load(install.Root, Actor with { Frame = 0 }, token);

        var part = Assert.Single(rest.MeshParts).Submesh;
        var origin = Assert.Single(first.MeshParts).Submesh;
        var moved = new Vector3(part.Positions[0], part.Positions[1], part.Positions[2]) -
                    new Vector3(origin.Positions[0], origin.Positions[1], origin.Positions[2]);
        Assert.Equal((1f, 2f), (MathF.Abs(moved.X), MathF.Max(MathF.Abs(moved.Y), MathF.Abs(moved.Z))));
        Assert.Equal("redguard/fxart/B61001", part.DiffuseTexturePath);
        Assert.True(rest.TryGetGeneratedTexture(part.DiffuseTexturePath!, out var texture));
        Assert.Equal((4, 2), (texture!.Width, texture.Height));
        Assert.Contains("TEST.ROB uses FXART test.COL from WORLD.INI world 1 (world_palette).", rest.SourceNotes);
    }

    /// <summary>A group plays the poses of both kinds of segment, each the still of its frame.</summary>
    [Fact]
    public void AGroupPlaysThePosesOfThe3dfxBank()
    {
        using var install = Install();
        var token = TestContext.Current.CancellationToken;
        var group = new RedguardActorGroupSequence(7, 3, [new(1, "wall", 0, 2), new(0, "ACTOR", 0, 0)], null);

        var scene = RedguardActorPreviewSource.LoadGroup(install.Root, Actor, group, 12, token);

        var frames = Assert.IsType<BethesdaViewerMeshFrameSequence>(Assert.Single(scene.AnimationClips).MeshFrames);
        Assert.Equal((1, 3), (scene.RestMeshPartCount!.Value, scene.MeshParts.Count));
        Assert.Equal([1, 2], new[] { frames.FrameAt(0f).FirstPart, frames.FrameAt(0.25f).FirstPart });
        (string Stem, int Frame)[] poses = [("actor", 1), ("wall", 0), ("actor", 0)];
        for (var i = 0; i < poses.Length; i++)
        {
            var still = RedguardActorPreviewSource.Load(install.Root,
                Actor with { Mesh = poses[i].Stem, Frame = poses[i].Frame }, token);
            Assert.Equal(Assert.Single(still.MeshParts).Submesh.Positions, scene.MeshParts[i].Submesh.Positions);
        }

        Assert.True(scene.TryGetGeneratedTexture("redguard/fxart/B61001", out _));
    }

    /// <summary>What is missing is said: the segment, its file, the frame, the size and the map's archive.</summary>
    [Fact]
    public void AMissingMeshFrameOrArchiveIsRefusedByName()
    {
        using var install = Install();
        var token = TestContext.Current.CancellationToken;

        Assert.Equal("No nobody segment in TEST.ROB.", Refusal<FileNotFoundException>(Actor with { Mesh = "nobody" }));
        Assert.Equal("TEST.ROB names GONE.3DC, which is not beside it.",
            Refusal<FileNotFoundException>(Actor with { Mesh = "gone" }));
        Assert.Equal("ACTOR.3DC has no frame 2: it holds 2.",
            Refusal<InvalidDataException>(Actor with { Frame = 2 }));
        Assert.Equal("WALL.3D has no frame 1: it holds 1.",
            Refusal<InvalidDataException>(Actor with { Mesh = "wall" }));
        Assert.Equal("BAD.3D is not a Redguard 3dfx mesh.",
            Refusal<InvalidDataException>(Actor with { Mesh = "bad", Frame = 0 }));
        Assert.Equal("NOWHERE.ROB is unavailable.", Refusal<FileNotFoundException>(Actor with { Map = "NOWHERE" }));

        using var meshes = new RedguardFxActorMeshes(Path.Combine(install.Root, "fxart", "TEST.ROB"), token);
        Assert.Throws<NotSupportedException>(() => meshes.Measure("actor", 1, remainingBytes: 1));
        Assert.Throws<NotSupportedException>(() => meshes.Measure("wall", 0, remainingBytes: 1));
        Assert.Throws<InvalidDataException>(() => meshes.Measure("actor", 2, remainingBytes: 1 << 20));
        var (bytes, elements) = meshes.Measure("actor", 1, remainingBytes: 1 << 20);
        Assert.Equal(new FileInfo(Path.Combine(install.Root, "fxart", "ACTOR.3DC")).Length, bytes);
        Assert.Equal(3 + 1 + 3, elements);

        string Refusal<T>(RedguardActorModel actor) where T : Exception =>
            Assert.Throws<T>(() => RedguardActorPreviewSource.Load(install.Root, actor, token)).Message;
    }

    /// <summary>An install with both banks keeps drawing its actors from the software one.</summary>
    [Fact]
    public void TheSoftwareBankWins()
    {
        using var install = new RedguardWorldTestData.Install();
        foreach (var (path, bytes) in RedguardSceneTestInstall.Standard().Files)
        {
            install.Write(path, bytes);
        }

        var token = TestContext.Current.CancellationToken;
        var expected = RedguardActorPreviewSource.Load(install.Root, Actor, token);
        install.Write("fxart/TEST.ROB",
            RedguardSceneTestData.Rob(("ACTOR", 0, Redguard3dfxMeshReaderTests.Mesh("v5.0"))));
        var actual = RedguardActorPreviewSource.Load(install.Root, Actor, token);

        Assert.Equal(expected.MeshParts.SelectMany(static part => part.Submesh.Positions),
            actual.MeshParts.SelectMany(static part => part.Submesh.Positions));
        Assert.Equal(expected.SourceNotes, actual.SourceNotes);
    }

    private static RedguardWorldTestData.Install Install()
    {
        var install = new RedguardWorldTestData.Install();
        install.Write("WORLD.INI", Encoding.ASCII.GetBytes(
            "[world]\r\nstart_world=1\r\nstart_marker=1\r\n" +
            "world_map[1]=maps\\TEST.RGM\r\nworld_palette[1]=3dart\\test.COL\r\n"));
        install.Write("fxart/TEST.ROB", RedguardSceneTestData.Rob(
            ("ACTOR", 512, Array.Empty<byte>()), ("GONE", 512, Array.Empty<byte>()),
            ("WALL", 0, Redguard3dfxMeshReaderTests.Mesh("v5.0")),
            ("BAD", 0, new byte[80])));
        install.Write("fxart/ACTOR.3DC",
            Redguard3dfxMeshReaderTests.Mesh("v5.0", frameCount: 2, flags: 1, compiled: true));
        install.Write("fxart/TEST.COL", XnGineTestTextureBuilder.Rgb768(static _ => (13, 17, 21)));
        install.Write("fxart/TEXBSI.161", RedguardTexBsiFileTests.Build(
            RedguardTexBsiFileTests.Still("B61001", 4, 2, 15)));
        return install;
    }
}
