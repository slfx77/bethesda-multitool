using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Modeling.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;
using static BethesdaMultitool.Tests.Core.Worlds.OblivionPsp.OblivionPspPlacedObjectsTestData;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     An Oblivion PSP character's hierarchy, skin, clips and first state, and the scene they move, on a synthetic
///     character of three bones: A at (0, 1, 0), and below it B at (0, 3, 0) and C at (3, 1, 0).
/// </summary>
public sealed class OblivionPspActorMotionTests
{
    private const string Hero = "Hero/0000.clump";

    /// <summary>The vertex that hangs from B alone: one unit to its right.</summary>
    private static readonly Vector3 Hand = new(1, 3, 0);

    private static readonly Vector3[] Positions = [Hand, new(0, 0, 0), new(0, 1, 1), new(4, 1, 0)];
    private static readonly Vector3[] Binds = [new(0, 1, 0), new(0, 3, 0), new(3, 1, 0)];
    private static readonly int[] NodeFlags = [0, 3, 1];
    private static readonly int[] StoredParents = [-1, 0, 0];
    private static readonly int[] StoredIds = [10, 11, 12];
    private static readonly float[] Weights = [1, 0, 0, 0, 0.5f, 0.5f, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0];
    private static readonly byte[] Bones = [1, 9, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0];

    /// <summary>A quarter turn about Z.</summary>
    private static readonly Quaternion Quarter = new(0, 0, MathF.Sqrt(0.5f), MathF.Sqrt(0.5f));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>B and C are both below A: B's flags keep and return to it. Without them C would be below B.</summary>
    [Fact]
    public void Skeleton_ReadsParentsFromThePushAndPopFlags()
    {
        var skeleton = OblivionPspSkeleton.TryRead(Read(HeroClump(NodeFlags)), out var error);

        Assert.Null(error);
        Assert.NotNull(skeleton);
        Assert.Equal(StoredParents, skeleton.Nodes.Select(static node => node.Parent));
        Assert.Equal(StoredIds, skeleton.Nodes.Select(static node => node.Id));
        Assert.Equal(new Vector3(0, 2, 0), skeleton.Nodes[1].Local.Translation);
        Assert.Null(OblivionPspSkeleton.TryRead(Read(HeroClump([0, 0, 1])), out var other));
        Assert.Contains("another parent", other, StringComparison.Ordinal);
    }

    /// <summary>The stored fourth column is no part of a bone's matrix, and a bone of no weight is not checked.</summary>
    [Fact]
    public void Skin_SetsTheFourthColumn()
    {
        var skin = OblivionPspSkin.TryRead(Read(HeroClump(NodeFlags)).Geometries[0], out var error);

        Assert.Null(error);
        Assert.NotNull(skin);
        Assert.Equal(Matrix4x4.CreateTranslation(0, -3, 0), skin.InverseBinds[1]);
        Assert.Equal(1, skin.Bones[0]);
        Assert.Equal(0, skin.Bones[1]);
    }

    /// <summary>Weights that do not sum to 1, a weighted bone past the count and a cut plugin are refused.</summary>
    [Fact]
    public void Skin_RefusesMalformedData()
    {
        float[] light = [.. Weights];
        light[0] = 0.5f;
        byte[] outside = [.. Bones];
        outside[0] = 3;

        Assert.Contains("sum to", SkinError(Skin(Bones, light)), StringComparison.Ordinal);
        Assert.Contains("on bone 3 of 3", SkinError(Skin(outside, Weights)), StringComparison.Ordinal);
        Assert.Contains("do not hold", SkinError(Skin(Bones, Weights)[..^4]), StringComparison.Ordinal);
    }

    /// <summary>A later key joins the track its byte offset leads to, whatever its place in the list.</summary>
    [Fact]
    public void Clip_FollowsThePreviousFrameLinks()
    {
        var bytes = Clip(2, Key(0, new(1, 0, 0), 0), Key(0, new(2, 0, 0), 0), Key(1, new(3, 0, 0), 36),
            Key(2, new(4, 0, 0), 0), Key(2, new(5, 0, 0), 72));

        var clip = OblivionPspClip.TryRead(bytes, out var error);

        Assert.Null(error);
        Assert.NotNull(clip);
        Assert.Equal(2f, clip.Duration);
        Assert.Equal(2, clip.Tracks.Count);
        Assert.Equal([1f, 4f], clip.Tracks[0].Select(static key => key.Translation.X));
        Assert.Equal([2f, 3f, 5f], clip.Tracks[1].Select(static key => key.Translation.X));
    }

    /// <summary>A link that is no earlier frame, a size that does not fit and another scheme are refused.</summary>
    [Fact]
    public void Clip_RefusesMalformedData()
    {
        var good = Clip(1, Key(0, default, 0), Key(1, default, 0));
        byte[] scheme = [.. good];
        scheme[16] = 2;

        Assert.NotNull(OblivionPspClip.TryRead(good, out _));
        Assert.Null(OblivionPspClip.TryRead(Clip(1, Key(0, default, 0), Key(1, default, 36)), out _));
        Assert.Null(OblivionPspClip.TryRead(Clip(1, Key(0, default, 0), Key(1, default, 4)), out _));
        Assert.Null(OblivionPspClip.TryRead(good.AsSpan(0, good.Length - 4), out _));
        Assert.Null(OblivionPspClip.TryRead(scheme, out _));
        Assert.Null(OblivionPspClip.TryRead([1, 2, 3, 4], out _));
    }

    /// <summary>
    ///     The scene starts with the clip of the first state though it is stored second, its own member's clip wins over
    ///     the set's of the same name, and a clip of two nodes is left out. Turned a quarter about Z as stored, the hand
    ///     goes from B's right to above it: stored (0, 4, 0), the viewer's (0, 0, 4). The conjugate would put it at (0, 0, 2).
    ///     A character is turned half around to face the camera, so the hand's stored right is the viewer's left.
    /// </summary>
    [Fact]
    public async Task Scene_IsPosedByTheClipOfTheFirstState()
    {
        using var install = Install();
        await using var source = OblivionPspMemberSource.Open(install.Root, Table(install));

        var scene = OblivionPspActorPreviewSource.Compose(source, "A",
            new OblivionPspActorModel(Hero, null, null, null, null) { Member = "Hero", AnimationMember = "Set" }, Token);

        Assert.Equal(["Turn.anm", "Still.anm", "Extra.anm"], scene.AnimationClips.Select(static clip => clip.Name));
        Assert.Contains("starts with Turn.anm, the clip of its first state, Idle1", scene.SourceNotes);
        Assert.Contains("1 clip is made for another skeleton and left out", scene.SourceNotes);
        Assert.DoesNotContain("drawn in the pose it is stored in", scene.SourceNotes);
        Assert.All(OblivionPspSkinPose.Positions(scene, null, 0f),
            static vertex => AssertNear(vertex.Stored, vertex.Posed));
        AssertNear(new Vector3(0, 0, 4), HandAt(scene, scene.AnimationClips[0], 0f));
        AssertNear(new Vector3(-1, 0, 3), HandAt(scene, scene.AnimationClips[1], 0f));
    }

    /// <summary>With no state list the first clip with Idle in its name starts, and the scene says who chose it.</summary>
    [Fact]
    public async Task Scene_StatesItsOwnChoiceOfClip()
    {
        using var install = Install();
        await using var source = OblivionPspMemberSource.Open(install.Root, Table(install));

        var scene = OblivionPspActorPreviewSource.Compose(source, "A",
            new OblivionPspActorModel(Hero, null, null, null, null) { AnimationMember = "Idles" }, Token);

        Assert.Equal(["CombatIdle.anm", "Walk.anm"], scene.AnimationClips.Select(static clip => clip.Name));
        Assert.Contains("starts with CombatIdle.anm, this tool's choice: it has no state list", scene.SourceNotes);
    }

    /// <summary>A character without clips is drawn as stored, with no skeleton, and says so.</summary>
    [Fact]
    public async Task Scene_WithoutClips_IsDrawnAsStored()
    {
        using var install = Install();
        await using var source = OblivionPspMemberSource.Open(install.Root, Table(install));

        var scene = OblivionPspActorPreviewSource.Compose(source, "A",
            new OblivionPspActorModel(Hero, null, null, null, null), Token);

        Assert.Empty(scene.AnimationClips);
        Assert.Single(scene.Nodes);
        Assert.All(scene.MeshParts, static part => Assert.Null(part.Skin));
        Assert.Contains("drawn in the pose it is stored in", scene.SourceNotes);
    }

    /// <summary>A model's document carries the skin, so that an exported model can be posed.</summary>
    [Fact]
    public async Task Document_CarriesTheSkin()
    {
        using var install = Install();
        await using var source = OblivionPspMemberSource.Open(install.Root, Table(install));

        var document = source.BuildModel(Hero, Token, false).Document;

        var skin = Assert.Single(document.Skins);
        Assert.Equal(["bone 10", "bone 11", "bone 12"],
            skin.JointNodeIndices.Select(joint => document.Nodes[joint].Name));
        Assert.Single(document.Nodes, static node => node.SkinIndex == 0 && node.MeshIndex is not null);
        Assert.All(document.Meshes.SelectMany(static mesh => mesh.Primitives),
            static primitive => Assert.NotNull(primitive.SkinInfluences));
    }

    private static Vector3 HandAt(BethesdaViewerScene scene, BethesdaViewerAnimationClip clip, float time)
    {
        return OblivionPspSkinPose.Positions(scene, clip, time)
            .First(static vertex => Vector3.Distance(vertex.Stored, new Vector3(-1, 0, 3)) < 0.001f).Posed;
    }

    private static void AssertNear(Vector3 expected, Vector3 actual)
    {
        Assert.True(Vector3.Distance(expected, actual) < 0.001f, $"Expected {expected}, got {actual}.");
    }

    private static OblivionPspWorldTestData.Install Install()
    {
        var hero = Concat(
            Resource("Hero", Id(1), "rwID_CLUMP", "h.dff", HeroClump(NodeFlags)),
            Resource("Still.anm", Id(2), "rwID_HANIMANIMATION", "s.anm", Pose(Quaternion.Identity)),
            Resource("Turn.anm", Id(3), "rwID_HANIMANIMATION", "t.anm", Pose(Quarter)),
            Resource("Pair.anm", Id(4), "rwID_HANIMANIMATION", "p.anm",
                Clip(1, Key(0, default, 0), Key(0, default, 0), Key(1, default, 0), Key(1, default, 36))),
            Resource(string.Empty, Id(5), "rwID_STATETRANSITION", "h.stt", States("Idle1", "TURN.anm")));
        var set = Concat(
            Resource("turn.ANM", Id(6), "rwID_HANIMANIMATION", "t.anm", Pose(Quaternion.Identity)),
            Resource("Extra.anm", Id(7), "rwID_HANIMANIMATION", "e.anm", Pose(Quaternion.Identity)));
        var idles = Concat(
            Resource("Walk.anm", Id(8), "rwID_HANIMANIMATION", "w.anm", Pose(Quaternion.Identity)),
            Resource("CombatIdle.anm", Id(9), "rwID_HANIMANIMATION", "c.anm", Pose(Quaternion.Identity)));
        var install = new OblivionPspWorldTestData.Install();
        install.Write("PSP_GAME/PARAM.SFO", [0x00, 0x50, 0x53, 0x46]);
        install.Write("PSP_GAME/USRDIR/GR.ARC", Pack(("Hero", hero), ("Set", set), ("Idles", idles)));
        return install;
    }

    private static OblivionPspPersistentStreamTable Table(OblivionPspWorldTestData.Install install)
    {
        var archive = OblivionPspArchive.Parse(Path.Combine(install.Root, "PSP_GAME", "USRDIR", "GR.ARC"));
        return new OblivionPspPersistentStreamTable(
        [
            new OblivionPspPersistentStreamList("test", archive.DirectorySha256, [], "PSP_GAME/SYSDIR/EBOOT.BIN", "test",
                "the actor motion tests")
        ]);
    }

    private static Guid Id(int number) => new(number, 0x0A0C, 0x0001, 0, 0, 0, 0, 0, 0, 0, 0);

    private static RwClump Read(byte[] clump)
    {
        var read = RwClumpReader.TryRead(clump, out var error);
        Assert.True(read is not null, error);
        return read;
    }

    private static string SkinError(byte[] skin)
    {
        Assert.Null(OblivionPspSkin.TryRead(Read(HeroClump(NodeFlags, skin)).Geometries[0], out var error));
        return error!;
    }

    private static byte[] HeroClump(int[] nodeFlags, byte[]? skin = null)
    {
        Frame[] frames =
        [
            new(Matrix4x4.Identity, -1), new(Matrix4x4.CreateTranslation(Binds[0]), 0),
            new(Matrix4x4.CreateTranslation(0, 2, 0), 1), new(Matrix4x4.CreateTranslation(3, 0, 0), 1),
            new(Matrix4x4.Identity, 0)
        ];
        var hierarchy = new List<int> { 0x100, StoredIds[0], StoredIds.Length, 0, 36 };
        for (var node = 0; node < StoredIds.Length; node++)
        {
            hierarchy.AddRange([StoredIds[node], node, nodeFlags[node]]);
        }

        var geometry = Geometry(QuadFlags, Positions, UpNormals, ClumpMaterial(0xFFFFFFFF, null),
            Chunk(0x116, skin ?? Skin(Bones, Weights)));
        return Clump(frames, [geometry], [new Atom(4, 0, [])], StoredAtomicFlags, [], Plugin(0x11E, [.. hierarchy]),
            Plugin(0x11E, 0x100, StoredIds[1], 0), Plugin(0x11E, 0x100, StoredIds[2], 0));
    }

    private static byte[] Skin(byte[] bones, float[] weights)
    {
        var parts = new List<byte[]> { new byte[] { 3, 1, 2, 0, 1 }, bones };
        parts.AddRange(weights.Select(F32));
        foreach (var bind in Binds)
        {
            // The words in the fourth column are no part of the matrix.
            parts.AddRange([V3(Vector3.UnitX), U32(0xDEADBEEF), V3(Vector3.UnitY), U32(3), V3(Vector3.UnitZ), U32(7),
                V3(-bind), F32(5)]);
        }

        parts.Add(new byte[12]);
        return Concat([.. parts]);
    }

    /// <summary>A clip of one second that holds the hero as stored, B turned.</summary>
    private static byte[] Pose(Quaternion turn)
    {
        Vector3[] places = [new(0, 1, 0), new(0, 2, 0), new(3, 0, 0)];
        var keys = new List<byte[]>();
        foreach (var time in new[] { 0f, 1f })
        {
            for (var node = 0; node < places.Length; node++)
            {
                keys.Add(Key(time, places[node], time > 0 ? node * 36 : 0, node == 1 ? turn : Quaternion.Identity));
            }
        }

        return Clip(1, [.. keys]);
    }

    private static byte[] Clip(float duration, params byte[][] keys)
    {
        return Chunk(0x1B, Concat(U32(0x100), U32(1), I32(keys.Length), U32(0), F32(duration), Concat(keys)));
    }

    private static byte[] Key(float time, Vector3 place, int previous, Quaternion? turn = null)
    {
        var q = turn ?? Quaternion.Identity;
        return Concat(F32(time), F32(q.X), F32(q.Y), F32(q.Z), F32(q.W), V3(place), I32(previous));
    }

    private static byte[] States(string state, string clip)
    {
        var bytes = new byte[0x80];
        U32(0xC01).CopyTo(bytes, 0);
        U32(0x74).CopyTo(bytes, 4);
        "ANIM"u8.CopyTo(bytes.AsSpan(0x14));
        U32(1).CopyTo(bytes, 0x1C);
        Encoding.Latin1.GetBytes(state).CopyTo(bytes, 0x24);
        Encoding.Latin1.GetBytes(clip).CopyTo(bytes, 0x50);
        return bytes;
    }
}
