using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks of the mesh-texture mapping on the retail install: every
///     plane key of every mesh source decodes to a BSI stem the archive holds under its exact name, to
///     a color, or to one of twelve legal names no entry carries exactly; two named meshes carry the
///     texture names a wall and a barrel should; L8's material census is pinned; and the GUI seams
///     hand the viewer textured scenes. This census is the codec's control and stays on exact names:
///     how GAME.EXE resolves those twelve (four by a longer name, the eight hand keys as a white fill)
///     is pinned by <see cref="BattlespireTextureLookupRetailTests" />.
///     <para>
///         The expected figures were measured OUTSIDE this code (a Python walk over the same files
///         with its own LZSS and base-40 implementations, 2026-09-08). A key that decodes to a
///         name the archive holds by chance has probability ~2,592 / 40^6 ≈ 6e-7, so the resolution
///         counts could not be reached by a wrong alphabet or radix — that is what would fail here.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class BattlespireTextureRetailTests
{
    /// <summary>
    ///     The twelve legal names retail meshes carry that no BSI.BSA entry carries EXACTLY. GAME.EXE's first-match lookup
    ///     still resolves keyhol, presto, strut0 and wwheel by a longer name and draws the eight hand keys white.
    /// </summary>
    private static readonly string[] AbsentNames =
    [
        "hand00", "hand01", "hand02", "hand03", "hand05", "hand07", "hand08", "hand09",
        "keyhol", "presto", "strut0", "wwheel"
    ];

    private static string RequireGameData()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Battlespire();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Battlespire (GAMEDATA)"));
        return root;
    }

    private static HashSet<string> BsiStems(string root)
    {
        var path = Path.Combine(root, "BSI.BSA");
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage("BSI.BSA"));
        using var archive = ArchiveReader.Open(path);
        return archive.ListFiles()
            .Where(e => e.Name.EndsWith(".BSI", StringComparison.OrdinalIgnoreCase))
            .Select(e => Path.GetFileNameWithoutExtension(e.Name).ToLowerInvariant())
            .ToHashSet(StringComparer.Ordinal);
    }

    private static IEnumerable<XnGineMesh> Meshes(string root, string source)
    {
        if (source == "loose")
        {
            foreach (var path in Directory.EnumerateFiles(root, "*.3D").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                yield return BattlespireMeshArchive.ParseLoose(File.ReadAllBytes(path), Path.GetFileName(path));
            }

            yield break;
        }

        var archivePath = Path.Combine(root, source);
        Assert.SkipWhen(!File.Exists(archivePath), RealAssetPaths.SkipMessage(source));
        using var archive = BattlespireMeshArchive.Open(archivePath);
        for (var i = 0; i < archive.Count; i++)
        {
            if (archive.TryParse(i, out var mesh, out _))
            {
                yield return mesh;
            }
        }
    }

    /// <summary>
    ///     Source, planes, planes naming an image BSI.BSA holds under its exact name, color planes,
    ///     planes naming no exact entry. Each source accounts for every one of its planes. (By
    ///     GAME.EXE's rule 272 of each archive's 344 resolve to a longer name; see
    ///     <see cref="BattlespireTextureLookupRetailTests" />.)
    /// </summary>
    [Theory]
    [InlineData("loose", 7_945, 7_807, 138, 0)]
    [InlineData("3D.BSA", 134_754, 133_477, 933, 344)]
    [InlineData("3D.BS6", 123_235, 122_323, 568, 344)]
    public void EveryPlaneKey_NamesAnImageOrAColour(string source, int expectedPlanes, int expectedResolved,
        int expectedColour, int expectedAbsent)
    {
        var root = RequireGameData();
        var stems = BsiStems(root);

        var planes = 0;
        var resolved = 0;
        var colour = 0;
        var absent = new SortedSet<string>(StringComparer.Ordinal);
        var absentPlanes = 0;
        var undecodable = 0;
        foreach (var mesh in Meshes(root, source))
        {
            foreach (var plane in mesh.Planes)
            {
                planes++;
                var key = plane.TextureKey;
                Assert.Equal(key, BattlespireTextureResolver.Key(plane.TextureArchive, plane.TextureRecord));

                if (BattlespireTextureName.IsSolidColor(key))
                {
                    colour++;
                    // The colour word is a 15-bit colour shifted left once: bit 0 is never set.
                    Assert.Equal(0u, key & 1);
                    continue;
                }

                var name = BattlespireTextureName.Decode(key);
                if (name is null)
                {
                    undecodable++;
                    continue;
                }

                // Every decoded name re-encodes to its key: the codec is a bijection on this population.
                Assert.Equal(key, BattlespireTextureName.Encode(name));
                if (stems.Contains(name))
                {
                    resolved++;
                }
                else
                {
                    absent.Add(name);
                    absentPlanes++;
                }
            }
        }

        Assert.Equal(expectedPlanes, planes);
        Assert.Equal(expectedResolved, resolved);
        Assert.Equal(expectedColour, colour);
        Assert.Equal(expectedAbsent, absentPlanes);
        Assert.Equal(0, undecodable);
        if (expectedAbsent > 0)
        {
            Assert.Equal(AbsentNames, absent);
        }
        else
        {
            Assert.Empty(absent);
        }
    }

    [Fact]
    public void APinnedWallAndAPinnedBarrel_NameTheArtTheyShouldWear()
    {
        var root = RequireGameData();
        var archivePath = Path.Combine(root, "3D.BSA");
        Assert.SkipWhen(!File.Exists(archivePath), RealAssetPaths.SkipMessage("3D.BSA"));

        using var archive = BattlespireMeshArchive.Open(archivePath);
        using var textures = BattlespireTextureResolver.Open(ArchiveReader.Opener, root);

        // 7ARCH.3D is L8's arch: walls, a floor, a pillar, an alcove and a cell wall.
        var arch = archive.Parse(archive.IndexOf("7ARCH.3D"));
        Assert.Equal(["alcv02", "cell02", "flor01", "pilr06", "wall35", "wall87"], NamesOf(arch));

        // 7VOLC1.3D is one panel of L8's volcanic ring.
        var ring = archive.Parse(archive.IndexOf("7VOLC1.3D"));
        Assert.Equal(["volc00", "volc01"], NamesOf(ring));

        // The loose BAREL.3D is a barrel: barrel art plus wood.
        var barrel = BattlespireMeshArchive.ParseLoose(File.ReadAllBytes(Path.Combine(root, "BAREL.3D")), "BAREL.3D");
        Assert.Equal(["barl01", "wood01"], NamesOf(barrel));
        Assert.Contains(barrel.Planes, p => p.TextureKey == 0x44C50141u);

        // And every one of those names resolves to an image, named after its stem.
        foreach (var mesh in new[] { arch, ring, barrel })
        {
            foreach (var (a, r) in mesh.UniqueTextures)
            {
                var png = textures.Resolve(a, r);
                Assert.NotNull(png);
                Assert.Equal(BattlespireTextureResolver.NameOf(a, r), png.Name);
                Assert.True(png.Width > 0 && png.Height > 0);
            }
        }

        Assert.Empty(textures.MissingNames);
    }

    private static List<string> NamesOf(XnGineMesh mesh)
    {
        return mesh.Planes.Select(p => BattlespireTextureName.Decode(p.TextureKey))
            .OfType<string>().Distinct().Order(StringComparer.Ordinal).ToList();
    }

    [Fact]
    public void L8_CarriesSeventyTwoMaterials_AllOfWhichResolve()
    {
        var root = RequireGameData();
        var levels = Path.Combine(root, "BS6.BSA");
        Assert.SkipWhen(!File.Exists(levels), RealAssetPaths.SkipMessage("BS6.BSA"));

        using var levelArchive = ArchiveReader.Open(levels);
        var entry = levelArchive.ListFiles().Single(e => e.Name.Equals("L8.BS6", StringComparison.OrdinalIgnoreCase));
        var level = Bs6File.Parse(levelArchive.ReadFile(entry.FullPath)!, entry.Name);

        using var meshes = BattlespireMeshLibrary.Open(root);
        using var sprites = BattlespireFlatSpriteSource.Open(ArchiveReader.Opener, root);
        using var textures = BattlespireTextureResolver.Open(ArchiveReader.Opener, root);
        var assembly = Bs6SceneAssembler.Assemble(level, meshes.Resolve);
        var flats = Bs6SceneAssembler.AssembleFlats(level.Flats, sprites.SizeOf, sprites.Register);

        var meshMaterials = assembly.Instances
            .SelectMany(i => i.Mesh.SubMeshes)
            .Select(s => (s.TextureArchive, s.TextureRecord))
            .Distinct()
            .ToList();
        var flatMaterials = flats.Instances
            .SelectMany(i => i.Mesh.SubMeshes)
            .Select(s => (s.TextureArchive, s.TextureRecord))
            .Distinct()
            .ToList();

        // 65 distinct mesh texture keys, none of them a colour plane, plus 1 distinct flat sprite: of L8's 112 FLADs
        // GAME.EXE draws only the 17 flmw00 fires; the other 95 (monster1 54, restart 16, user 8, bstart 8, rstart 8,
        // start 1) are markers it never draws (Bs6FlatRules, 2026-10-07). Before, 7 sprites over all 112.
        Assert.Equal(65, meshMaterials.Count);
        Assert.Single(flatMaterials);
        Assert.DoesNotContain(meshMaterials, m => BattlespireTextureName.IsSolidColor(BattlespireTextureResolver.Key(m.TextureArchive, m.TextureRecord)));
        Assert.All(flatMaterials, m => Assert.Equal(Bs6FlatBillboard.FlatTextureArchive, m.TextureArchive));

        Assert.All(meshMaterials, m => Assert.NotNull(textures.Resolve(m.TextureArchive, m.TextureRecord)));
        Assert.All(flatMaterials, m => Assert.NotNull(sprites.Resolve(m.TextureArchive, m.TextureRecord)));
        Assert.Empty(textures.MissingNames);
        Assert.Equal(17, flats.Instances.Count);
        Assert.Equal(95, flats.Markers.Count);
        Assert.Equal(112, flats.Placed);
    }

    [Fact]
    public void TheLevelPane_HandsTheViewerL8Textured()
    {
        var root = RequireGameData();
        var levels = Path.Combine(root, "BS6.BSA");
        Assert.SkipWhen(!File.Exists(levels), RealAssetPaths.SkipMessage("BS6.BSA"));

        using var session = AssetBrowseSession.OpenArchive(levels);
        var node = session.Root.Children.Single(n => n.Name.Equals("L8.BS6", StringComparison.OrdinalIgnoreCase));
        var scene = ClassicLevelPreviewSource.TryLoad(session, node, CancellationToken.None);

        Assert.NotNull(scene);
        // 65 mesh textures + 1 flat sprite (flmw00; the markers are never drawn), registered as generated textures
        // under their lookup paths.
        Assert.Equal(66, scene.GeneratedTextures.Count);
        Assert.All(scene.MeshParts, part =>
        {
            Assert.False(string.IsNullOrEmpty(part.Submesh.DiffuseTexturePath), part.Name + " is untextured");
            Assert.True(scene.TryGetGeneratedTexture(part.Submesh.DiffuseTexturePath!, out _),
                part.Name + " names a texture the scene does not carry");
        });

        // The drawn flats ride along, so the pane shows what `classic level export` writes: 17 of L8's 112 FLADs.
        Assert.Equal(17, scene.MeshParts.Count(p => p.Name.StartsWith("flat_", StringComparison.Ordinal)));
    }

    [Fact]
    public void TheMeshPane_HandsTheViewerAnArchTextured()
    {
        var root = RequireGameData();
        var archivePath = Path.Combine(root, "3D.BSA");
        Assert.SkipWhen(!File.Exists(archivePath), RealAssetPaths.SkipMessage("3D.BSA"));

        using var session = AssetBrowseSession.OpenArchive(archivePath);
        var node = session.Root.Children.Single(n => n.Name.Equals("7ARCH.3D", StringComparison.OrdinalIgnoreCase));
        var scene = ClassicMeshPreviewSource.TryLoad(session, node, CancellationToken.None);

        Assert.NotNull(scene);
        Assert.Equal(6, scene.GeneratedTextures.Count);
        Assert.Equal(6, scene.MeshParts.Count);
        Assert.Equal(
            ["battlespire/bsi/alcv02", "battlespire/bsi/cell02", "battlespire/bsi/flor01", "battlespire/bsi/pilr06",
                "battlespire/bsi/wall35", "battlespire/bsi/wall87"],
            scene.MeshParts.Select(p => p.Submesh.DiffuseTexturePath!).Order(StringComparer.Ordinal));

        // UVs are normalised by the texture's own size: the largest |u| the viewer sees equals the
        // largest texel |u| the decomposer produced divided by the wall texture's width. Handing
        // texel units through unscaled (the earlier behaviour) is off by that width.
        using var archive = BattlespireMeshArchive.Open(archivePath);
        var decomposed = XnGineMeshDecomposer.Decompose(archive.Parse(archive.IndexOf("7ARCH.3D")));
        var wallKey = BattlespireTextureName.Encode("wall35");
        var wallSubMesh = decomposed.SubMeshes.Single(s => BattlespireTextureResolver.Key(s.TextureArchive, s.TextureRecord) == wallKey);
        var texelMaxU = wallSubMesh.Vertices.Max(v => MathF.Abs(v.TexelUv.X));
        Assert.True(texelMaxU > 1f, "the wall's texel UVs are expected to span whole texels");

        Assert.True(scene.TryGetGeneratedTexture("battlespire/bsi/wall35", out var wallTexture));
        var wall = scene.MeshParts.Single(p => p.Submesh.DiffuseTexturePath == "battlespire/bsi/wall35");
        var viewerMaxU = wall.Submesh.UVs!.Where((_, i) => i % 2 == 0).Max(MathF.Abs);
        Assert.Equal(texelMaxU / wallTexture!.Width, viewerMaxU, 4);
    }

    [Fact]
    public void TheMeshPane_FromTheInstallRootExploreOpens_HandsTheViewerTheSameArchTextured()
    {
        // ⛔ Explore opens the directory holding GAMEDATA, and the mesh pane read BSI.BSA from the PARENT of
        // every source path, which for an install root is the directory above the game, so a mesh opened from
        // Explore came out bare. It now reads GAMEDATA, the directory the archive route above reads.
        var gameData = RequireGameData();
        var installRoot = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(gameData));
        Assert.SkipWhen(installRoot is null, RealAssetPaths.SkipMessage("Battlespire (install root)"));

        using var session = AssetBrowseSession.TryOpenGameRoot(installRoot);
        Assert.NotNull(session);
        var node = FindNode(session.Root, "7ARCH.3D");
        Assert.NotNull(node);
        var scene = ClassicMeshPreviewSource.TryLoad(session, node, CancellationToken.None);

        Assert.NotNull(scene);
        Assert.Equal(6, scene.GeneratedTextures.Count);
        Assert.Equal(
            ["battlespire/bsi/alcv02", "battlespire/bsi/cell02", "battlespire/bsi/flor01", "battlespire/bsi/pilr06",
                "battlespire/bsi/wall35", "battlespire/bsi/wall87"],
            scene.MeshParts.Select(p => p.Submesh.DiffuseTexturePath!).Order(StringComparer.Ordinal));

        // The control: the directory the replaced rule read from holds no BSI.BSA.
        var above = Path.GetDirectoryName(installRoot);
        Assert.True(above is null || !File.Exists(Path.Combine(above, "BSI.BSA")),
            "the directory above the install holds a BSI.BSA, so this test no longer discriminates");
    }

    private static AssetNode? FindNode(AssetNode node, string name)
    {
        if (node.Kind != AssetNodeKind.Folder && node.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
        {
            return node;
        }

        foreach (var child in node.Children)
        {
            if (FindNode(child, name) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
