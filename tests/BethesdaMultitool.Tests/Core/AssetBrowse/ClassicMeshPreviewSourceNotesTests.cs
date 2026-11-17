using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Synthetic vectors for what the single-mesh preview SAYS beside what it draws: the object id it reads a
///     Daggerfall node under, the notes it carries when companions are absent or a palette is chosen for a mesh
///     that is not provably its own, and the <c>.3DC</c> admission through a frame stack written by the
///     independent test builder (never by the reader).
///     <para>
///         The trap the <c>.3DC</c> pair pins: the same bytes named <c>.3D</c> parse without error through the
///         static reader and give frame 1's points, not the keyframe. Both routes load; only one is the file.
///     </para>
/// </summary>
public sealed class ClassicMeshPreviewSourceNotesTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-mesh-notes-").FullName;

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    [Theory]
    [InlineData("44005", 44005u)]
    [InlineData("5090~3", 5090u)]
    [InlineData("0", 0u)]
    public void ANumberedNodeIsReadUnderItsOwnObjectId_LaterDuplicatesIncluded(string name, uint expected)
    {
        var notes = new List<string>();

        Assert.Equal(expected, ClassicMeshPreviewSource.DaggerfallObjectIdOf(name, notes));
        Assert.Empty(notes);
    }

    [Theory]
    [InlineData("7ARCH.3D")]
    [InlineData("044005")]
    [InlineData("44005~0")]
    public void AnUnnumberedNodeIsReadAsIdZero_AndSaysSo(string name)
    {
        var notes = new List<string>();

        Assert.Equal(0u, ClassicMeshPreviewSource.DaggerfallObjectIdOf(name, notes));
        var note = Assert.Single(notes);
        Assert.Contains("object id unknown", note, StringComparison.Ordinal);
        Assert.Contains(name, note, StringComparison.Ordinal);
        Assert.Contains("FALL.EXE's plane texture rule tests none", note, StringComparison.Ordinal);
        Assert.DoesNotContain("unfold", note, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCompanionAndPaletteNotesNameWhatTheyAreAbout()
    {
        var absent = ClassicMeshPreviewSource.DaggerfallCompanionsAbsentNote(_root);
        Assert.StartsWith("untextured", absent, StringComparison.Ordinal);
        Assert.Contains("ART_PAL.COL", absent, StringComparison.Ordinal);
        Assert.EndsWith(_root, absent, StringComparison.Ordinal);

        var choice = new RedguardPaletteChoice(Path.Combine(_root, "island.COL"), "island.COL, chosen by a rule");
        Assert.Equal("palette island.COL, chosen by a rule", ClassicMeshPreviewSource.PaletteNote(choice));
        Assert.Equal("island.COL", choice.FileName);

        Assert.StartsWith("untextured", ClassicMeshPreviewSource.NoInstallNote, StringComparison.Ordinal);
        Assert.StartsWith("untextured", ClassicMeshPreviewSource.RedguardNoInstallNote, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A two-frame WIDE stack of one triangle: wide, so that the same bytes also parse as a <c>.3D</c> (a
    ///     narrow stack's 6-byte deltas are too short for the static reader's 12-byte points). Frame 1 is the
    ///     keyframe moved by 1,000 units, so the two readings cannot coincide.
    /// </summary>
    private static byte[] BuildStack()
    {
        var builder = new Redguard3DcTestStackBuilder("v2.6", wide: true);
        var a = builder.AddPoint(0, 0, 0);
        var b = builder.AddPoint(256, 0, 0);
        var c = builder.AddPoint(0, 256, 0);
        builder.AddPlane(0x1234, [(a, (short)0, (short)0), (b, (short)16, (short)0), (c, (short)0, (short)16)]);
        builder.AddFrame([(1000, 1000, 1000), (1256, 1000, 1000), (1000, 1256, 1000)]);
        return builder.Build();
    }

    private static AssetNode RequireLeaf(AssetBrowseSession session, string name)
    {
        var node = session.Root.Children.FirstOrDefault(n =>
            n.Kind != AssetNodeKind.Folder && n.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(node);
        return node;
    }

    [Fact]
    public void AStackThatTilesIsAdmittedAtFrameZero_AndTheNotesSaySo()
    {
        var bytes = BuildStack();
        File.WriteAllBytes(Path.Combine(_root, "SYNTH.3DC"), bytes);
        File.WriteAllBytes(Path.Combine(_root, "SYNTH.3D"), bytes);

        using var session = AssetBrowseSession.OpenFolder(_root);
        var animated = RequireLeaf(session, "SYNTH.3DC");
        Assert.True(ClassicMeshPreviewSource.CanPreview(session, animated));

        var scene = ClassicMeshPreviewSource.TryLoad(session, animated, CancellationToken.None);
        Assert.NotNull(scene);
        // One classic model on a plain background: the purpose whose live clear is the viewer's navy.
        Assert.Equal(BethesdaViewerScenePurpose.ClassicMesh, scene.Purpose);
        var part = Assert.Single(scene.MeshParts);
        Assert.Null(part.Submesh.DiffuseTexturePath);
        Assert.Equal(0, scene.GeneratedTextures.Count);

        // No install around the file: drawn bare and saying so (RG-3DC: with an install it is textured), then the pose
        // note, frame 0 of 2 with the UV recovery's totals.
        var file = Redguard3DcFile.Parse(bytes, "SYNTH.3DC");
        Assert.Equal(new[] { ClassicMeshPreviewSource.RedguardNoInstallNote, file.PoseNote(0) }, scene.SourceNotes);
        Assert.StartsWith("frame 0 of 2; UVs: corner 0 from its slot", file.PoseNote(0), StringComparison.Ordinal);
        Assert.DoesNotContain("UVs undecoded", file.PoseNote(0), StringComparison.Ordinal);

        // The keyframe, in the viewer's basis: the triangle at the origin (native units over 256, then the
        // adapter's rotation), not frame 1's copy 1,000 units away. Compared as sets: the corner order the
        // decomposer keeps is its own business.
        var expected = Vertices([(0, 0, 0), (256, 0, 0), (0, 256, 0)]);
        Assert.Equal(expected, Vertices(part.Submesh.Positions));

        // ⛔ The trap: the same bytes named .3D are admitted by the static tag, parse without error with no install
        // around them (so the mesh says so), and give frame 1's points: a different shape from the same file.
        var misnamed = RequireLeaf(session, "SYNTH.3D");
        Assert.True(ClassicMeshPreviewSource.CanPreview(session, misnamed));
        var misread = ClassicMeshPreviewSource.TryLoad(session, misnamed, CancellationToken.None);
        Assert.NotNull(misread);
        Assert.Contains(ClassicMeshPreviewSource.NoInstallNote, misread.SourceNotes);
        Assert.NotEqual(expected, Vertices(Assert.Single(misread.MeshParts).Submesh.Positions));
    }

    /// <summary>Native int points as the viewer-space vertex set the adapter emits for them.</summary>
    private static SortedSet<string> Vertices(IEnumerable<(int X, int Y, int Z)> points)
    {
        var set = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (x, y, z) in points)
        {
            var viewer = XnGineViewerSceneAdapter.ToViewerSpace(new Vector3(x, y, z) / XnGineMesh.PointDivisor);
            set.Add(Describe(viewer.X, viewer.Y, viewer.Z));
        }

        return set;
    }

    /// <summary>A part's flat position array as a vertex set.</summary>
    private static SortedSet<string> Vertices(float[] positions)
    {
        var set = new SortedSet<string>(StringComparer.Ordinal);
        for (var i = 0; i + 2 < positions.Length; i += 3)
        {
            set.Add(Describe(positions[i], positions[i + 1], positions[i + 2]));
        }

        return set;
    }

    private static string Describe(float x, float y, float z)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{x:R},{y:R},{z:R}");
    }

    [Fact]
    public void AStackThatDoesNotTileIsRefused_NotParsedAsAStaticMesh()
    {
        var bytes = BuildStack();
        File.WriteAllBytes(Path.Combine(_root, "BROKEN.3DC"), bytes[..^4]);

        using var session = AssetBrowseSession.OpenFolder(_root);
        var node = RequireLeaf(session, "BROKEN.3DC");

        Assert.False(ClassicMeshPreviewSource.CanPreview(session, node));
        Assert.Null(ClassicMeshPreviewSource.TryLoad(session, node, CancellationToken.None));
    }
}
