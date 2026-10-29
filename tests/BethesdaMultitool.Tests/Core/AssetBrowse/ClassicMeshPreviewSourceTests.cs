using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Checks the Asset Browser's single-MESH preview route against the retail installs.
///     <para>
///         ⛔⛔
///         <b>
///             It used to gate on the <c>.3D</c> extension, and that rejected every Daggerfall
///             mesh.
///         </b>
///         <c>ARCH3D.BSA</c> is a NUMBER-record archive: all 10,251 entries are named by
///         object id (<c>44005</c>) and NOT ONE ends in <c>.3D</c>, so the Mesh Viewer had no route
///         to any of them — the same failure the level pane had with <c>.bs6</c>.
///     </para>
///     <para>
///         ⚑ Since 2026-10-09 the route is TEXTURED for every game whose art is decoded, and it decodes a
///         mesh the way <c>classic mesh export</c> does: a Daggerfall record with its OWN object id (the pane
///         used to parse every record as id 0, which unfolds UVs the export leaves alone on 120 retail
///         records), a <c>.ROB</c> segment through its archive at its index in its map's palette, a loose
///         <c>.3D</c> in the standalone palette, and a <c>.3DC</c> ADMITTED at frame 0. The
///         <c>.3DC</c> tests below used to pin the opposite ("point decoding is still an open item"), a reason
///         the reader had retired: 147 of 147 retail files tile. Since RG-3DC (2026-10-28) a <c>.3DC</c> is TEXTURED
///         too (its UVs recovered from the stored gradients), and the standalone palette is RG.EXE's startup palette
///         <c>3dart\REDGUARD.COL</c> first.
///     </para>
///     <para>
///         The record and segment chosen are pinned from a read-only Python census of the retail bytes
///         (2026-10-09): ARCH3D record 21818 (id above 905) carries two first-three-corner UV values that an
///         id-0 parse folds by 8,192, and names one texture, TEXTURE.031 record 1; ISLAND.ROB's
///         <c>GSWORD3A</c> is 15 quads and 10 triangles over five TEXTURE.500 records (21 to 25).
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class ClassicMeshPreviewSourceTests : IDisposable
{
    /// <summary>The ARCH3D record whose id-0 parse differs from its own-id parse (see the class remarks).</summary>
    private const string FoldingRecordName = "21818";

    private readonly string _scratch = Directory.CreateTempSubdirectory("bmt-mesh-preview-").FullName;

    public void Dispose()
    {
        Directory.Delete(_scratch, recursive: true);
    }

    private static string RequireArena2()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Daggerfall (ARENA2)"));
        return root;
    }

    private static string RequireArch3d()
    {
        var path = Path.Combine(RequireArena2(), DaggerfallArch3DFile.FileName);
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage(DaggerfallArch3DFile.FileName));
        return path;
    }

    private static string RequireRedguard()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Redguard"));
        return root;
    }

    private static string RequireRedguardArt()
    {
        var art = Path.Combine(RequireRedguard(), RedguardMeshLibrary.ArtDirectoryName);
        Assert.SkipWhen(!Directory.Exists(art), RealAssetPaths.SkipMessage(@"Redguard\3dart"));
        return art;
    }

    private static string RequireRedguardFile(string name)
    {
        var path = Directory.EnumerateFiles(RequireRedguardArt())
            .FirstOrDefault(p => Path.GetFileName(p).Equals(name, StringComparison.OrdinalIgnoreCase));
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(@"Redguard\3dart\" + name));
        return path;
    }

    private static AssetNode RequireNode(AssetBrowseSession session, string name)
    {
        var node = session.Root.Children.FirstOrDefault(n =>
            n.Kind != AssetNodeKind.Folder && n.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        Assert.SkipWhen(node is null, RealAssetPaths.SkipMessage(name));
        return node;
    }

    /// <summary>The viewer's UVs of every part, in part order, for an exact comparison.</summary>
    private static float[] PartUvs(BethesdaViewerScene scene)
    {
        return [.. scene.MeshParts.SelectMany(p => p.Submesh.UVs ?? [])];
    }

    /// <summary>
    ///     The UVs the GLB export writes for a decomposed mesh: each sub-mesh's texel UVs divided by its texture's
    ///     size (<paramref name="size" /> for every material, or 1 when untextured), skipping the degenerate
    ///     sub-meshes the viewer adapter drops.
    /// </summary>
    private static float[] ExportUvs(XnGineTriangleMesh decomposed, Func<int, int, (int Width, int Height)?> size)
    {
        var uvs = new List<float>();
        foreach (var subMesh in decomposed.SubMeshes)
        {
            if (subMesh.Vertices.Count == 0 || subMesh.Indices.Count < 3)
            {
                continue;
            }

            var texture = size(subMesh.TextureArchive, subMesh.TextureRecord);
            var scaleU = texture is { Width: > 0 } ? 1f / texture.Value.Width : 1f;
            var scaleV = texture is { Height: > 0 } ? 1f / texture.Value.Height : 1f;
            foreach (var vertex in subMesh.Vertices)
            {
                uvs.Add(vertex.TexelUv.X * scaleU);
                uvs.Add(vertex.TexelUv.Y * scaleV);
            }
        }

        return [.. uvs];
    }

    /// <summary>The viewer-space positions of every part, in part order.</summary>
    private static float[] PartPositions(BethesdaViewerScene scene)
    {
        return [.. scene.MeshParts.SelectMany(p => p.Submesh.Positions)];
    }

    /// <summary>The positions the viewer adapter emits for a decomposed mesh, skipping dropped sub-meshes.</summary>
    private static float[] AdaptedPositions(XnGineTriangleMesh decomposed)
    {
        var positions = new List<float>();
        foreach (var subMesh in decomposed.SubMeshes)
        {
            if (subMesh.Vertices.Count == 0 || subMesh.Indices.Count < 3)
            {
                continue;
            }

            foreach (var vertex in subMesh.Vertices)
            {
                var position = XnGineViewerSceneAdapter.ToViewerSpace(vertex.Position);
                positions.Add(position.X);
                positions.Add(position.Y);
                positions.Add(position.Z);
            }
        }

        return [.. positions];
    }

    private static void AssertEveryPartTextured(BethesdaViewerScene scene, string pathPrefix)
    {
        Assert.NotEmpty(scene.MeshParts);
        Assert.All(scene.MeshParts, part =>
        {
            Assert.False(string.IsNullOrEmpty(part.Submesh.DiffuseTexturePath), part.Name + " is untextured");
            Assert.StartsWith(pathPrefix, part.Submesh.DiffuseTexturePath, StringComparison.Ordinal);
            Assert.True(scene.TryGetGeneratedTexture(part.Submesh.DiffuseTexturePath, out _),
                part.Name + " names a texture the scene does not carry");
        });
    }

    [Fact]
    public void NumberedArch3dEntriesArePreviewableDespiteHavingNoExtension()
    {
        using var session = AssetBrowseSession.OpenArchive(RequireArch3d());
        var entries = session.Root.Children.Where(n => n.Kind != AssetNodeKind.Folder).Take(40).ToList();

        Assert.True(entries.Count > 10, $"expected many ARCH3D entries, saw {entries.Count}");

        // The regression: not one of these is named "*.3D".
        Assert.DoesNotContain(entries, n => n.Name.EndsWith(".3D", StringComparison.OrdinalIgnoreCase));
        Assert.All(entries, n => Assert.True(
            ClassicMeshPreviewSource.CanPreview(session, n), $"{n.Name} was not offered to the mesh viewer"));
    }

    [Fact]
    public void ANumberedEntryActuallyLoadsAsAScene()
    {
        using var session = AssetBrowseSession.OpenArchive(RequireArch3d());
        var loaded = 0;
        var parts = 0;

        foreach (var node in session.Root.Children.Where(n => n.Kind != AssetNodeKind.Folder).Take(12))
        {
            if (ClassicMeshPreviewSource.TryLoad(session, node, CancellationToken.None) is { } scene)
            {
                loaded++;
                parts += scene.MeshParts.Count;
            }
        }

        Assert.True(loaded > 0, "no ARCH3D mesh loaded into the viewer");
        Assert.True(parts > 0, $"{loaded} meshes loaded but hold no geometry");
    }

    [Fact]
    public void ADaggerfallRecordIsTexturedThroughArena2AndDecodedAsTheExportDecodesIt()
    {
        var archivePath = RequireArch3d();
        var arena2 = Path.GetDirectoryName(archivePath)!;
        using var session = AssetBrowseSession.OpenArchive(archivePath);
        var node = RequireNode(session, FoldingRecordName);

        var scene = ClassicMeshPreviewSource.TryLoad(session, node, CancellationToken.None);
        Assert.NotNull(scene);
        Assert.Empty(scene.SourceNotes);
        Assert.Equal(1, scene.GeneratedTextures.Count);
        Assert.True(scene.TryGetGeneratedTexture("daggerfall/texture/031/1", out var texture));
        AssertEveryPartTextured(scene, "daggerfall/texture/");

        // The export's decode of the same record: DaggerfallArch3DFile parses it with its OWN id, and the
        // GLB divides texel UVs by the TEXTURE.031 record's size. The pane must carry exactly that.
        var archive = DaggerfallArch3DFile.Open(archivePath);
        var index = archive.IndexOf(uint.Parse(FoldingRecordName, System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(index >= 0);
        var ownId = archive.Parse(index);
        Assert.Equal(0, ownId.UnfoldedUvValueCount);
        var exported = XnGineMeshDecomposer.Decompose(ownId);
        var sizes = new DaggerfallMeshTextureSource(arena2);
        (int Width, int Height)? SizeOf(int a, int r)
        {
            return sizes.ResolveDecoded(a, r) is { } decoded ? (decoded.Width, decoded.Height) : null;
        }

        Assert.Equal(ExportUvs(exported, SizeOf), PartUvs(scene));
        var recordSize = SizeOf(31, 1);
        Assert.NotNull(recordSize);
        Assert.Equal((texture!.Width, texture.Height), recordSize.Value);

        // ⛔ The control that discriminates: the route the pane took until 2026-10-09 parsed every record as id 0,
        // which folds two of this record's first-three-corner values by 8,192; its UVs are NOT the pane's.
        var idZero = XnGineMesh.Parse(archive.RecordBytes(index), 0);
        Assert.True(idZero.UnfoldedUvValueCount > 0, "record 21818 no longer discriminates: id 0 folds nothing");
        var folded = XnGineMeshDecomposer.Decompose(idZero);
        Assert.NotEqual(ExportUvs(folded, SizeOf), PartUvs(scene));

        // The second control: the same node through a directory holding no TEXTURE.nnn and no ART_PAL.COL is
        // bare, and says so, rather than textured from somewhere else.
        var bare = ClassicMeshPreviewSource.TryLoadFrom(session, node, _scratch, CancellationToken.None);
        Assert.NotNull(bare);
        Assert.Equal(0, bare.GeneratedTextures.Count);
        Assert.All(bare.MeshParts, part => Assert.Null(part.Submesh.DiffuseTexturePath));
        Assert.Contains(ClassicMeshPreviewSource.DaggerfallCompanionsAbsentNote(_scratch), bare.SourceNotes);
        Assert.Equal(PartUvs(scene).Length, PartUvs(bare).Length);
    }

    [Fact]
    public void ARobSegmentIsTexturedInItsMapsPaletteThroughTheExportsDecode()
    {
        var robPath = RequireRedguardFile("ISLAND.ROB");
        var dataRoot = RedguardLevelLoader.FindDataRoot(robPath);
        Assert.NotNull(dataRoot);

        using var session = AssetBrowseSession.OpenArchive(robPath);
        var node = RequireNode(session, "GSWORD3A.3D");
        Assert.True(ClassicMeshPreviewSource.CanPreview(session, node));

        var scene = ClassicMeshPreviewSource.TryLoad(session, node, CancellationToken.None);
        Assert.NotNull(scene);

        // The resolver's resolution count, pinned: five TEXTURE.500 records, all served from the software art
        // (the Steam build ships no fxart), and every part names one of them.
        Assert.Equal(5, scene.GeneratedTextures.Count);
        AssertEveryPartTextured(scene, "redguard/texture/500/");

        // The palette is the map's, through the archive rule: ISLAND is registered by WORLD.INI world 1, and the
        // origin names world 1's world_palette as WORLD.INI spells it (3DART\island.COL; the file is island.col).
        var palette = RedguardLevelLoader.ResolveArchivePalette(dataRoot, robPath);
        Assert.Equal("island.COL · WORLD.INI world 1 (ISLAND)", palette.Origin);
        Assert.Contains(ClassicMeshPreviewSource.PaletteNote(palette), scene.SourceNotes);
        Assert.DoesNotContain(scene.SourceNotes, note => note.StartsWith("untextured", StringComparison.Ordinal));

        // One decode path: the export parses the segment through the archive at its index and resolves each
        // material through the same resolver; the pane's UVs are the export's.
        using var archive = RedguardRobMeshArchive.Open(robPath);
        var index = archive.IndexOf("GSWORD3A");
        Assert.True(index >= 0);
        var exported = XnGineMeshDecomposer.Decompose(archive.Parse(index));
        var textures = RedguardLevelLoader.OpenTextures(dataRoot, palette);
        var resolved = exported.SubMeshes.Count(s => textures.Resolve(s.TextureArchive, s.TextureRecord) is not null);
        Assert.Equal(5, resolved);
        Assert.Equal(5, textures.SoftwareArtHits);
        Assert.Equal(0, textures.FxArtHits);
        Assert.Equal(ExportUvs(exported, textures.SizeOf), PartUvs(scene));
        Assert.Equal(AdaptedPositions(exported), PartPositions(scene));
    }

    [Fact]
    public void ALooseMeshTakesTheStandalonePaletteAndSaysSo()
    {
        var art = RequireRedguardArt();
        var loose = Directory.EnumerateFiles(art)
            .Where(p => p.EndsWith(".3D", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
        Assert.SkipWhen(loose is null, RealAssetPaths.SkipMessage(@"Redguard\3dart\*.3D"));

        using var session = AssetBrowseSession.OpenFolder(art);
        var node = RequireNode(session, Path.GetFileName(loose));
        var scene = ClassicMeshPreviewSource.TryLoad(session, node, CancellationToken.None);
        Assert.NotNull(scene);
        Assert.NotEmpty(scene.MeshParts);

        // The standalone rule, not the archive rule: a loose mesh belongs to no map, so the note names RG.EXE's startup
        // palette 3dart\REDGUARD.COL (RG-3DC C8, R7), never the archive rule's registering world ("WORLD.INI world N
        // (STEM)"). Near miss: the former first clause, world 0's 3DART\sunset.COL on retail.
        var note = Assert.Single(scene.SourceNotes, n => n.StartsWith("palette ", StringComparison.Ordinal));
        Assert.StartsWith("palette REDGUARD.COL · RG.EXE's startup palette", note, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("sunset.COL", note, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(" · WORLD.INI world ", note, StringComparison.Ordinal);
        Assert.Equal(ClassicMeshPreviewSource.PaletteNote(RedguardLevelLoader.ResolveStandalonePalette(
            RedguardLevelLoader.FindDataRoot(loose)!)), note);
    }

    [Fact]
    public void RedguardAnimatedMeshesArePreviewableInTheirKeyframePose()
    {
        // ⚠ .3DC opens with v2.6 exactly like a .3D, so what admits one is its frame stack tiling; all 147 retail
        // files do. Until 2026-10-09 these ten were pinned as refused.
        var art = RequireRedguardArt();
        using var session = AssetBrowseSession.OpenFolder(art);
        var animated = session.Root.Children
            .Where(n => n.Kind != AssetNodeKind.Folder
                        && n.Name.EndsWith(".3DC", StringComparison.OrdinalIgnoreCase))
            .Take(10)
            .ToList();

        Assert.True(animated.Count > 0, "no .3DC nodes found to check");
        Assert.All(animated, n => Assert.True(
            ClassicMeshPreviewSource.CanPreview(session, n),
            $"{n.Name} is a .3DC that tiles and must be offered to the mesh viewer"));
    }

    [Fact]
    public void AnAnimatedMeshShowsFrameZeroTexturedAndSaysSo()
    {
        // BWAGA001.3DC: the one placeholder a retail map places, narrow, 7 frames; its header +48 names 9,144
        // where frame 0's points start at 10,844, so the .3D misreading is a different shape. Since RG-3DC it is drawn
        // textured through the standalone palette (REDGUARD.COL), its UVs the recovered ones (owner call 7.3: frame 0).
        var path = RequireRedguardFile("BWAGA001.3DC");
        using var session = AssetBrowseSession.OpenFolder(Path.GetDirectoryName(path)!);
        var node = RequireNode(session, "BWAGA001.3DC");

        var scene = ClassicMeshPreviewSource.TryLoad(session, node, CancellationToken.None);
        Assert.NotNull(scene);
        Assert.True(scene.GeneratedTextures.Count > 0, "a textured .3DC binds its TEXTURE records");
        Assert.Contains(scene.MeshParts, part => part.Submesh.DiffuseTexturePath is not null);

        var file = Redguard3DcFile.Parse(File.ReadAllBytes(path), "BWAGA001.3DC");
        Assert.Contains(file.PoseNote(0), scene.SourceNotes);
        Assert.StartsWith("frame 0 of 7; UVs: corner 0 from its slot", file.PoseNote(0), StringComparison.Ordinal);
        Assert.DoesNotContain(scene.SourceNotes, n => n.Contains("drawn untextured", StringComparison.Ordinal));
        Assert.Contains(scene.SourceNotes, n => n.StartsWith("palette ", StringComparison.Ordinal));

        // Frame 0's point count, through the same decomposition the export writes, its positions and its UVs.
        var keyframe = XnGineMeshDecomposer.Decompose(file.KeyframeMesh);
        Assert.Equal(file.PointCount, file.KeyPose.Count);
        Assert.Equal(keyframe.VertexCount, scene.MeshParts.Sum(p => p.Submesh.Positions.Length / 3));
        Assert.Equal(AdaptedPositions(keyframe), PartPositions(scene));
        var dataRoot = RedguardLevelLoader.FindDataRoot(path)!;
        var textures = RedguardLevelLoader.OpenTextures(dataRoot, RedguardLevelLoader.ResolveStandalonePalette(dataRoot));
        Assert.Equal(ExportUvs(keyframe, textures.SizeOf), PartUvs(scene));

        // ⛔ The control: read as a .3D the same bytes parse without error and give frame 1's region, not the keyframe.
        var misread = XnGineMeshDecomposer.Decompose(XnGineMesh.Parse(File.ReadAllBytes(path), 0));
        Assert.NotEqual(AdaptedPositions(misread), PartPositions(scene));
    }

    [Fact]
    public void BattlespireMeshesAreTexturedExactlyAsBefore()
    {
        // The pin BattlespireTextureRetailTests.TheMeshPane_HandsTheViewerAnArchTextured carries, repeated here
        // because this route was reshaped around it: 7ARCH.3D, six textures, six parts, no note.
        BucketBTestGuard.SkipUnlessEnabled();
        var gameData = RealAssetPaths.Classics.Battlespire();
        Assert.SkipWhen(gameData is null, RealAssetPaths.SkipMessage("Battlespire"));
        var archivePath = Path.Combine(gameData, "3D.BSA");
        Assert.SkipWhen(!File.Exists(archivePath), RealAssetPaths.SkipMessage("3D.BSA"));

        using var session = AssetBrowseSession.OpenArchive(archivePath);
        var node = RequireNode(session, "7ARCH.3D");
        var scene = ClassicMeshPreviewSource.TryLoad(session, node, CancellationToken.None);

        Assert.NotNull(scene);
        Assert.Empty(scene.SourceNotes);
        Assert.Equal(6, scene.GeneratedTextures.Count);
        Assert.Equal(6, scene.MeshParts.Count);
        Assert.Equal(
            ["battlespire/bsi/alcv02", "battlespire/bsi/cell02", "battlespire/bsi/flor01", "battlespire/bsi/pilr06",
                "battlespire/bsi/wall35", "battlespire/bsi/wall87"],
            scene.MeshParts.Select(p => p.Submesh.DiffuseTexturePath!).Order(StringComparer.Ordinal));
    }
}
