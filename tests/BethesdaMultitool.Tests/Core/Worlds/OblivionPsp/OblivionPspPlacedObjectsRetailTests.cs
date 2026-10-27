using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Oblivion PSP placed objects over the six dated builds' <c>GR.ARC</c>
///     zones, against figures measured outside the C# code.
/// </summary>
/// <remarks>
///     <para>
///         Sources: the placed-objects verifier (<c>TestOutput/oblivion-psp-placed-objects-re-20261016-verify</c>):
///         VERDICT.txt claim 4 (lines 71 to 87: hidden 0 / 0 / 0 / 22 / 22 / 40), claim 5 (lines 88 to 92: emitters), claim
///         6 (lines 93 to 95: drawn placements 56 / 956 / 1,394 / 1,426 / 1,426 / 108, CLUMP / RWS, atomics), claim 7 (lines
///         96 to 118: the transform), claim 13 (lines 149 to 156: the atomic lights and zone categories), claim 14 (lines 157
///         to 172: texture binding), claim 16 (lines 176 to 191: the draw classes) and its receipts
///         <c>out/d02_placements_hidden.txt</c>, <c>out/d11_drawclass_&lt;build&gt;.json</c>, <c>out/d13_lights.txt</c>,
///         <c>out/d17_textures.txt</c>. The lit atomics, the model additions and the Hub_4 and Hub_1 pins are this package's
///         own Python replica of the verdict's section 5 over the verifier's readers
///         (<c>TestOutput/psp-placed-objects-20261019/receipts/s13_model_pins.py</c>, <c>s10_transform_pin.py</c>,
///         <c>s07_hub1.py</c>, <c>s14_checks.py</c>, <c>s16_review_checks.py</c>), which reproduces the verifier's d02, d11,
///         d13 and d17 tables exactly.
///     </para>
///     <para>
///         "Lit" counts the non-emitter atomics the zone's lights reach, those of the placements hidden at load included
///         (they are drawn in the default-off editor set): 557 in 2007-1-31 holds the 22 hidden containers' atomics and 67
///         in 2007-4-27 the 40 hidden ones', so the game draws 535 and 27 lit atomics there (s16, also pinned).
///     </para>
///     <para>
///         The draw class keys are the verifier's d11 labels: "hidden" for every atomic of a placement hidden at load,
///         "emitter" for an 0xA07 index of 0 or more, else the 0xA06 class, prefixed "skinned / " for a skinned geometry.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionPspPlacedObjectsRetailTests
{
    private const string InPlaceNone = "in place CULLNONE";

    private const string InPlaceBack = "in place CULLBACK";

    private const string NoA06 = "no A06 (default callback)";

    private const string Alpha = "deferred alpha (b=1)";

    private const string Additive = "deferred additive (b=2)";

    private const string AdditiveGu = "deferred additive+GU (b=3)";

    private const string MaterialAlpha = "deferred table0 (material alpha)";

    private const string Emitter = "emitter";

    private const string Hidden = "hidden";

    private const string Skinned = "skinned / ";

    /// <summary>The expected figures per build (see the type remarks).</summary>
    private static readonly Dictionary<string, Expected> Builds = new(StringComparer.Ordinal)
    {
        ["2006-6-9"] = new Expected((56, 0, 56, 7, 49), (140, 6, 7, 7), (2, 0, 21, 0), (4, 0, 0), (0, 2, 0),
            Classes(("CLUMP|" + InPlaceNone, 7), ("RWS|" + Additive, 117), ("RWS|" + Alpha, 5), ("RWS|" + Emitter, 6),
                ("RWS|" + InPlaceBack, 1), ("RWS|" + InPlaceNone, 4))),
        ["2006-11-21"] = new Expected((956, 0, 956, 172, 784), (2_679, 264, 412, 412), (216, 8, 255, 12), (35, 68, 6),
            (6, 18, 37),
            Classes(("CLUMP|" + InPlaceBack, 10), ("CLUMP|" + InPlaceNone, 77), ("CLUMP|" + NoA06, 85),
                ("RWS|" + Additive, 1_790), ("RWS|" + AdditiveGu, 14), ("RWS|" + Alpha, 187),
                ("RWS|" + MaterialAlpha, 210), ("RWS|" + Emitter, 264), ("RWS|" + InPlaceBack, 6),
                ("RWS|" + InPlaceNone, 36))),
        ["2007-1-11"] = new Expected((1_394, 0, 1_394, 236, 1_158), (3_732, 128, 514, 514), (419, 0, 307, 15),
            (65, 83, 7), (7, 43, 21),
            Classes(("CLUMP|" + InPlaceBack, 3), ("CLUMP|" + InPlaceNone, 150), ("CLUMP|" + NoA06, 62),
                ("CLUMP|" + Skinned + InPlaceNone, 29), ("RWS|" + Additive, 2_892), ("RWS|" + AdditiveGu, 7),
                ("RWS|" + Alpha, 155), ("RWS|" + MaterialAlpha, 240), ("RWS|" + Emitter, 128),
                ("RWS|" + InPlaceBack, 14), ("RWS|" + InPlaceNone, 52))),
        ["2007-1-31"] = January31(),
        ["2007-2-1"] = January31(),
        ["2007-4-27"] = new Expected((148, 40, 108, 11, 97), (425, 12, 67, 27), (20, 0, 35, 0), (3, 0, 3), (3, 0, 0),
            Classes(("CLUMP|" + Hidden, 40), ("CLUMP|" + InPlaceNone, 8), ("CLUMP|" + NoA06, 3),
                ("RWS|" + Additive, 265), ("RWS|" + Alpha, 10), ("RWS|" + Emitter, 12), ("RWS|" + InPlaceNone, 87)))
    };

    /// <summary>
    ///     Every build's placed objects, read through the adapter's own path (geometry): every placed model reads (Hub_1's
    ///     nonfinite normals kept); the placements, those hidden at load and the drawn CLUMP / RWS split (claims 4 and 6);
    ///     the atomics, the emitters (claim 5) and the lit atomics with and without the hidden placements' ones (section
    ///     5.6; see the type remarks); every stored atomic flags word carrying rpATOMICRENDER (verifier d11: 5 on every
    ///     atomic); the texture keys, distinct (entry, resource, name), that bind through the zone's chain and those that
    ///     do not (claim 14, case-folded; a recognized pack's persistent streams included: 2006-11-21 binds 3 more RWS keys
    ///     to Effects, 2007-1-11 CharTestSix's 37 CLUMP keys to BipedArmour and 1 RWS key to Effects2, texture binding
    ///     design D5; 2007-1-31 and 2007-2-1 CharTestSix's 31 CLUMP keys to BipedArmour and 1 RWS key to Effects2, their
    ///     other 8 RWS keys held only by other zones, persistent-lists claims re-19 and re-20); the atomic lights by type
    ///     and the zone categories (claim 13); and the d11 draw class table (claim 16) exactly.
    /// </summary>
    /// <param name="date">The build's date.</param>
    [Theory]
    [InlineData("2006-6-9")]
    [InlineData("2006-11-21")]
    [InlineData("2007-1-11")]
    [InlineData("2007-1-31")]
    [InlineData("2007-2-1")]
    [InlineData("2007-4-27")]
    public async Task Build_PlacedObjects_MatchTheVerifier(string date)
    {
        var expected = Builds[date];
        await using var source = OpenRetail(date);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        int placements = 0, hidden = 0, drawnClump = 0, drawnRws = 0, atomics = 0, emitters = 0, lit = 0, litShown = 0;
        var unrendered = 0;
        var lights = new int[3];
        var categories = new int[3];
        var classes = new Dictionary<string, int>(StringComparer.Ordinal);
        var keys = new Dictionary<(string Entry, int Resource, string Name), (OblivionPspPlacedModelKind Kind, bool Own)>();
        foreach (var entry in catalog.Entries)
        {
            var geometry = await source.LoadGeometryAsync(entry, token);
            Assert.NotNull(geometry);
            CountLights(geometry.Lights, lights, categories);
            foreach (var placement in geometry.Objects.Placements)
            {
                Assert.Null(placement.Problem);
                Assert.NotNull(placement.Clump);
                placements++;
                hidden += placement.IsHidden ? 1 : 0;
                drawnClump += !placement.IsHidden && placement.Model.Kind == OblivionPspPlacedModelKind.Clump ? 1 : 0;
                drawnRws += !placement.IsHidden && placement.Model.Kind == OblivionPspPlacedModelKind.Rws ? 1 : 0;
                foreach (var atomic in placement.Atomics)
                {
                    atomics++;
                    emitters += atomic.DrawClass.DrawsMesh ? 0 : 1;
                    lit += atomic.DrawClass.DrawsMesh && atomic.Lighting.IsLit ? 1 : 0;
                    litShown += !placement.IsHidden && atomic.DrawClass.DrawsMesh && atomic.Lighting.IsLit ? 1 : 0;
                    unrendered += atomic.IsRendered ? 0 : 1;
                    var key = KindLabel(placement) + "|" + Key(placement, atomic);
                    classes[key] = classes.GetValueOrDefault(key) + 1;
                    foreach (var material in atomic.Materials.Where(static candidate =>
                                 candidate.Material.Texture is { Name.Length: > 0 }))
                    {
                        keys.TryAdd((geometry.Zone.EntryName, placement.Model.Resource.PayloadOffset,
                                material.Material.Texture!.Name),
                            (placement.Model.Kind, material.Texture?.Texture is not null));
                    }
                }
            }
        }

        Assert.Equal(expected.Placements, (placements, hidden, drawnClump + drawnRws, drawnClump, drawnRws));
        Assert.Equal(expected.Atomics, (atomics, emitters, lit, litShown));
        Assert.Equal(0, unrendered);
        Assert.Equal(expected.Textures, (Count(keys, OblivionPspPlacedModelKind.Clump, true),
            Count(keys, OblivionPspPlacedModelKind.Clump, false), Count(keys, OblivionPspPlacedModelKind.Rws, true),
            Count(keys, OblivionPspPlacedModelKind.Rws, false)));
        Assert.Equal(expected.Lights, (lights[0], lights[1], lights[2]));
        Assert.Equal(expected.Zones, (categories[0], categories[1], categories[2]));
        Assert.Equal(expected.DrawClasses.OrderBy(static pair => pair.Key, StringComparer.Ordinal),
            classes.OrderBy(static pair => pair.Key, StringComparer.Ordinal));
    }

    /// <summary>
    ///     Each build's sky domes against the census (<c>TestOutput/psp-sky-dome-20261026/census/sky_census.py</c>, over the
    ///     placed-objects verifier's own GR.ARC and RenderWare readers): domes 0 / 10 / 20 / 22 / 22 / 2, every one an RWS
    ///     with one CLUMP, atomics 0 / 65 / 157 / 169 / 169 / 2, none an emitter, none lit; and every model document carries
    ///     each dome as a sky root at the identity with one child per atomic.
    /// </summary>
    /// <param name="date">The build's date.</param>
    /// <param name="domes">The census's domes.</param>
    /// <param name="atomics">The census's dome atomics.</param>
    [Theory]
    [InlineData("2006-6-9", 0, 0)]
    [InlineData("2006-11-21", 10, 65)]
    [InlineData("2007-1-11", 20, 157)]
    [InlineData("2007-1-31", 22, 169)]
    [InlineData("2007-2-1", 22, 169)]
    [InlineData("2007-4-27", 2, 2)]
    public async Task Build_SkyDomes_MatchTheCensus(string date, int domes, int atomics)
    {
        await using var source = OpenRetail(date);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        int foundDomes = 0, foundAtomics = 0, lit = 0, emitters = 0, skyRoots = 0, skyChildren = 0;
        foreach (var entry in catalog.Entries)
        {
            var geometry = await source.LoadGeometryAsync(entry, token);
            Assert.NotNull(geometry);
            foreach (var dome in geometry.Objects.SkyDomes)
            {
                Assert.Null(dome.Problem);
                Assert.Equal(OblivionPspPlacedModelKind.Rws, dome.Model.Kind);
                Assert.Equal(Matrix4x4.Identity, dome.Placement);
                foundDomes++;
                foundAtomics += dome.Atomics.Count;
                lit += dome.Atomics.Count(static atomic => atomic.Lighting.IsLit);
                emitters += dome.Atomics.Count(static atomic => !atomic.DrawClass.DrawsMesh);
            }

            if (geometry.Objects.SkyDomes.Count == 0)
            {
                continue;
            }

            var model = await source.LoadModelAsync(entry.Id, token);
            Assert.NotNull(model);
            foreach (var root in model.Scenes[model.DefaultSceneIndex].RootNodeIndices)
            {
                var node = model.Nodes[root];
                if (node.Presentation?.IsSky != true)
                {
                    continue;
                }

                skyRoots++;
                Assert.Equal(Matrix4x4.Identity, node.LocalTransform);
                skyChildren += node.Children.Count;
            }
        }

        Assert.Equal((domes, atomics, 0, 0), (foundDomes, foundAtomics, lit, emitters));
        Assert.Equal((domes, atomics), (skyRoots, skyChildren));
    }

    /// <summary>
    ///     2007-1-31's 72 model documents carry the placed objects after the world: 1,448 placement roots, 3,686 atomic
    ///     nodes (3,814 atomics less 128 emitters), 44 nodes in the default-off editor set (the 22 hidden containers and
    ///     their one atomic each), one mesh per drawn atomic (3,686, 4,601 primitives, 173,276 triangles, none with a
    ///     repeated corner), 769 images beyond the world's 3,085 (738 before the persistent tail was read: CharTestSix's
    ///     armor adds 30 raster names and RhaltaOb_1's SFX_Blue_Flame 1, the persistent-lists design D01, which reproduced
    ///     the 738 as its control), and the native summary's counts (hidden 22, additive
    ///     2,923 + 8 = 2,931, lit 557 with the 22 hidden containers' atomics) and its approximated table-0 row (the 240
    ///     "deferred table0 (material alpha)" atomics of the verifier's d11, whose blend the flush inherits; VERDICT claim
    ///     16, lines 185 to 187). No placed model goes undrawn. The sky domes' subtrees are left out of these figures
    ///     (<see cref="Build_SkyDomes_MatchTheCensus" />).
    /// </summary>
    [Fact]
    public async Task January31_ModelsCarryThePlacedObjects()
    {
        await using var source = OpenRetail("2007-1-31");
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        long roots = 0, atomicNodes = 0, editor = 0, meshes = 0, primitives = 0, triangles = 0, placedImages = 0;
        long hidden = 0, additive = 0, lit = 0, inheritedBlend = 0;
        foreach (var entry in catalog.Entries)
        {
            var geometry = await source.LoadGeometryAsync(entry, token);
            var model = await source.LoadModelAsync(entry.Id, token);
            Assert.NotNull(geometry);
            Assert.NotNull(model);
            var sky = OblivionPspWorldModelParts.SkyNodes(model);
            var rootIndices = model.Scenes[model.DefaultSceneIndex].RootNodeIndices;
            var placementRoots = rootIndices.Count - 1 - rootIndices.Count(sky.Contains);
            roots += placementRoots;
            atomicNodes += model.Nodes.Count - 1 - placementRoots - sky.Count;
            editor += Assert.Single(model.LayerSets,
                static set => set.Id == OblivionPspWorldModelBuilder.EditorLayerSet).Members.Count;
            var placed = OblivionPspWorldModelParts.PlacedMeshes(model);
            meshes += placed.Length;
            var placedPrimitives = placed.SelectMany(static mesh => mesh.Primitives).ToArray();
            primitives += placedPrimitives.Length;
            triangles += placedPrimitives.Sum(static primitive => primitive.Indices.Count / 3);

            placedImages += OblivionPspWorldModelParts.PlacedImageCount(model, geometry.World.Materials.Count);
            Assert.DoesNotContain(model.Diagnostics,
                static diagnostic => diagnostic.Code == OblivionPspPlacedObjectModel.ModelUnreadCode);
            if (Summary(model) is { } summary)
            {
                hidden += (int)summary["counts"]!["hidden"]!;
                additive += (int)summary["counts"]!["additive"]!;
                lit += (int)summary["counts"]!["lit"]!;
                inheritedBlend += Approximated(summary, "blend/table0-inherited");
            }
        }

        Assert.Equal((1_448L, 3_686L, 44L), (roots, atomicNodes, editor));
        Assert.Equal((3_686L, 4_601L, 173_276L), (meshes, primitives, triangles));
        Assert.Equal(769L, placedImages);
        Assert.Equal((22L, 2_931L, 557L), (hidden, additive, lit));
        Assert.Equal(240L, inheritedBlend);
    }

    /// <summary>
    ///     Claim 7's rule on a translated root (2007-1-31 Hub_4, entity 14, a CContainerBehaviour whose clump root carries
    ///     (0, 0.446, -0.033)): vertex 0 of its atomic (frame 2 under frame 1) lands at (-44.867, 5.899, 43.143) under
    ///     [v, 1] x Lc x E; the rivals land elsewhere: the root kept (-44.834, 6.345, 43.143), the order swapped (-44.834,
    ///     5.899, 43.176), E transposed (-45.575, 5.899, 41.684). The document composes the same: the placement node at E,
    ///     its atomic node at Lc.
    /// </summary>
    [Fact]
    public async Task Hub4Container_StandsWhereTheGameDrawsIt()
    {
        await using var source = OpenRetail("2007-1-31");
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("oblivion-psp/zone/hub_4", out var entry));

        var geometry = await source.LoadGeometryAsync(entry, token);
        var model = await source.LoadModelAsync(entry.Id, token);

        Assert.NotNull(geometry);
        Assert.NotNull(model);
        var placement = Assert.Single(geometry.Objects.Placements, static candidate => candidate.Entity.Ordinal == 14);
        Assert.Equal("CContainerBehaviour", placement.Entity.ClassName);
        Assert.NotNull(placement.Clump);
        var root = placement.Clump.Frames[0].LocalTransform;
        var atomic = Assert.Single(placement.Atomics);
        Assert.Equal(2, atomic.Atomic.FrameIndex);
        var vertex = atomic.Geometry.Geometry.Positions[0];
        var lc = atomic.BelowRoot;
        var e = placement.Placement;
        AssertNear(new Vector3(-44.867251f, 5.899103f, 43.142856f), Vector3.Transform(vertex, atomic.World));
        AssertNear(new Vector3(-44.833892f, 6.345161f, 43.142857f), Vector3.Transform(vertex, lc * root * e));
        AssertNear(new Vector3(-44.833894f, 5.899103f, 43.176215f), Vector3.Transform(vertex, e * lc));
        AssertNear(new Vector3(-45.575078f, 5.899103f, 41.684026f), Vector3.Transform(vertex, lc * Transposed(e)));

        var placementNode = Assert.Single(model.Nodes, static node => node.Name == "CContainerBehaviour 14");
        var atomicNode = Assert.Single(model.Nodes, static node => node.Name == "CContainerBehaviour 14 atomic 0");
        Assert.Equal(e, placementNode.LocalTransform);
        Assert.Equal(lc, atomicNode.LocalTransform);
        AssertNear(new Vector3(-44.867251f, 5.899103f, 43.142856f),
            Vector3.Transform(vertex, atomicNode.LocalTransform * placementNode.LocalTransform));
    }

    /// <summary>
    ///     Hub_1's effect (2006-11-21 to 2007-2-1): the one placed clump the strict reader refuses ("Nonfinite geometry
    ///     normal."): its geometry 3 of 6 (flags 0x1001F: unlit) carries 5 NaN normals of 8; the placed path reads it with
    ///     the normals kept as stored, names them in the clump's diagnostics, and draws the atomic unlit.
    /// </summary>
    /// <param name="date">The build's date.</param>
    /// <param name="payloadOffset">The RWS resource's payload offset in Hub_1's entry.</param>
    [Theory]
    [InlineData("2006-11-21", 2_257_044)]
    [InlineData("2007-1-11", 1_903_940)]
    [InlineData("2007-1-31", 2_110_184)]
    [InlineData("2007-2-1", 2_110_184)]
    public async Task Hub1Effect_ReadsWithItsNonfiniteNormalsKept(string date, int payloadOffset)
    {
        await using var source = OpenRetail(date);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("oblivion-psp/zone/hub_1", out var entry));

        var geometry = await source.LoadGeometryAsync(entry, token);

        Assert.NotNull(geometry);
        var placement = Assert.Single(geometry.Objects.Placements, static candidate =>
            candidate.Clump?.Diagnostics.Any(static item => item.ChunkType == RwChunk.Geometry) == true);
        Assert.Null(placement.Problem);
        Assert.Equal(OblivionPspPlacedModelKind.Rws, placement.Model.Kind);
        Assert.Equal(payloadOffset, placement.Model.Resource.PayloadOffset);
        Assert.NotNull(placement.Clump);
        var diagnostic = Assert.Single(placement.Clump.Diagnostics,
            static candidate => candidate.ChunkType == RwChunk.Geometry);
        Assert.Equal("geometry[3]", diagnostic.Scope);
        Assert.Equal("5 of 8 normals carry a nonfinite component; kept as stored.", diagnostic.Reason);
        Assert.Null(RwClumpReader.TryRead(placement.Clump.Source.Span, out var error));
        Assert.Equal("Nonfinite geometry normal.", error);
        var atomic = Assert.Single(placement.Atomics, static candidate => candidate.Atomic.GeometryIndex == 3);
        Assert.Equal(0x1001Fu, atomic.Geometry.Geometry.Flags);
        Assert.False(atomic.Lighting.IsLit);
    }

    /// <summary>
    ///     Rhalta_2 (2007-1-31) after its world: 74 placements (none hidden), 164 atomics (no emitter), each with a node and
    ///     a mesh (206 primitives), 16 of them lit, and 18 images the world does not bind (82 in all).
    /// </summary>
    [Fact]
    public async Task Rhalta2_PlacedObjects()
    {
        await using var source = OpenRetail("2007-1-31");
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("oblivion-psp/zone/rhalta_2", out var entry));

        var geometry = await source.LoadGeometryAsync(entry, token);
        var model = await source.LoadModelAsync(entry.Id, token);

        Assert.NotNull(geometry);
        Assert.NotNull(model);
        var placements = geometry.Objects.Placements;
        Assert.Equal(74, placements.Count);
        Assert.DoesNotContain(placements, static placement => placement.IsHidden);
        var atomics = placements.SelectMany(static placement => placement.Atomics).ToArray();
        Assert.Equal(164, atomics.Length);
        Assert.All(atomics, static atomic => Assert.True(atomic.DrawClass.DrawsMesh));
        Assert.Equal(16, atomics.Count(static atomic => atomic.Lighting.IsLit));
        Assert.Equal(1 + 74 + 164, model.Nodes.Count);
        var placed = OblivionPspWorldModelParts.PlacedMeshes(model);
        Assert.Equal(164, placed.Length);
        Assert.Equal(206, placed.Sum(static mesh => mesh.Primitives.Count));
        Assert.Equal(82, model.Images.Count);
        Assert.Equal(64, OblivionPspWorldModelParts.WorldImageCount(model, geometry.World.Materials.Count));
    }

    /// <summary>
    ///     Placed names bind through the persistent tail as the game's find walks it (texture binding design D5, D8): the
    ///     newest persistent stream holding the name, and inside it the LAST stored raster. 2007-1-11 CharTestSix 'Hrud'
    ///     binds BipedArmour raster 39, 64 x 128 (near miss: the first stored 'hrud', raster 14, 128 x 64); 'boots' binds
    ///     BipedArmour raster 95, 64 x 64 (near misses: the older Armour 'boots' 64 x 128 and Body2 'Boots' 128 x 64);
    ///     RhaltaOb_1's SFX_Blue_Flame binds Effects2 raster 18 (2007-1-11) and Effects raster 16 (2006-11-21);
    ///     GlenpointOb_1's SFX_Flame_003 binds Effects raster 9, whose texel alpha is partial. 2007-1-31 and 2007-2-1 bind
    ///     the same way through their twelve streams (persistent-lists claim re-19, design D01 and D02): 'Hrud' BipedArmour
    ///     raster 39, 64 x 128, decode-identical to 2007-1-11's (near misses: 'hrud' raster 14, 128 x 64, first stored
    ///     first; Armour raster 52, oldest first), 'plece' raster 44, 128 x 32, and SFX_Blue_Flame Effects2 raster 18.
    ///     Assumed for placed objects: no class or UI stream loaded after the persistent ones holds the name.
    /// </summary>
    /// <param name="date">The build's date.</param>
    /// <param name="key">The zone's key.</param>
    /// <param name="name">The texture name a placed material gives.</param>
    /// <param name="stream">The persistent stream that binds it.</param>
    /// <param name="raster">The raster's ordinal in that stream's dictionary.</param>
    /// <param name="width">The raster's width.</param>
    /// <param name="height">The raster's height.</param>
    /// <param name="alpha">The texel alpha class, or empty when not pinned.</param>
    [Theory]
    [InlineData("2007-1-11", "chartestsix", "Hrud", "BipedArmour", 39, 64, 128, "Opaque")]
    [InlineData("2007-1-11", "chartestsix", "boots", "BipedArmour", 95, 64, 64, "Opaque")]
    [InlineData("2007-1-11", "rhaltaob_1", "SFX_Blue_Flame", "Effects2", 18, 64, 64, "")]
    [InlineData("2006-11-21", "rhaltaob_1", "SFX_Blue_Flame", "Effects", 16, 64, 64, "Opaque")]
    [InlineData("2006-11-21", "glenpointob_1", "SFX_Flame_003", "Effects", 9, 64, 64, "Partial")]
    [InlineData("2007-1-31", "chartestsix", "Hrud", "BipedArmour", 39, 64, 128, "Opaque")]
    [InlineData("2007-1-31", "chartestsix", "plece", "BipedArmour", 44, 128, 32, "")]
    [InlineData("2007-1-31", "rhaltaob_1", "SFX_Blue_Flame", "Effects2", 18, 64, 64, "")]
    [InlineData("2007-2-1", "chartestsix", "Hrud", "BipedArmour", 39, 64, 128, "Opaque")]
    [InlineData("2007-2-1", "rhaltaob_1", "SFX_Blue_Flame", "Effects2", 18, 64, 64, "")]
    public async Task PersistentChain_BindsPlacedNames(string date, string key, string name, string stream, int raster,
        int width, int height, string alpha)
    {
        await using var source = OpenRetail(date);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(OblivionPspWorldIds.ZonePrefix + key, out var entry), key);

        var geometry = await source.LoadGeometryAsync(entry, token);

        Assert.NotNull(geometry);
        var resolutions = geometry.Objects.Placements.SelectMany(static placement => placement.Atomics)
            .SelectMany(static atomic => atomic.Materials)
            .Where(material => material.Material.Texture is { } texture &&
                               OblivionPspTextureNameComparer.Instance.Equals(texture.Name, name))
            .Select(static material => material.Texture).OfType<OblivionPspMaterialTexture>().Distinct().ToArray();
        var resolution = Assert.Single(resolutions);
        Assert.Equal(OblivionPspTextureOutcome.Bound, resolution.Outcome);
        var binding = resolution.Binding;
        Assert.NotNull(binding);
        Assert.Equal((OblivionPspDictionaryRole.Persistent, stream, raster),
            (binding.Role, binding.EntryName, binding.RasterOrdinal));
        var texture = resolution.Texture;
        Assert.NotNull(texture);
        Assert.Equal((width, height), (texture.Width, texture.Height));
        if (alpha.Length > 0)
        {
            Assert.Equal(alpha, texture.Alpha.ToString());
        }

        Assert.Null(resolution.Warning);
    }

    /// <summary>
    ///     The placed summary's approximated <c>textures/persistent-binding</c> row counts the material slots of the drawn
    ///     atomics (placements and sky domes) bound to a persistent stream, in the zones whose placed names the tail binds,
    ///     and is absent everywhere else. Expected values: the persistent-lists staging check s01 (the design's D04 walker,
    ///     whose slot population is the row's). The committed builds 2006-11-21 and 2007-1-11 are the control (review R-07):
    ///     their tail binds through the committed chain, so a population mismatch between the walker and BMT fails there
    ///     too. In 2007-1-31 and 2007-2-1 CharTestSix's 31 tail keys (30 names, helmet_02 in two models) cover 32 slots,
    ///     RhaltaOb_1's one SFX_Blue_Flame key 10.
    /// </summary>
    /// <param name="date">The build's date.</param>
    /// <param name="zones">The zones with the row, by key.</param>
    /// <param name="slots">Each one's value.</param>
    [Theory]
    [InlineData("2006-11-21", new[] { "hub_7", "rhaltaob_1" }, new[] { 4, 10 })]
    [InlineData("2007-1-11", new[] { "chartestsix", "rhaltaob_1" }, new[] { 38, 10 })]
    [InlineData("2007-1-31", new[] { "chartestsix", "rhaltaob_1" }, new[] { 32, 10 })]
    [InlineData("2007-2-1", new[] { "chartestsix", "rhaltaob_1" }, new[] { 32, 10 })]
    public async Task PersistentChain_PlacedRowsCountTheTailSlots(string date, string[] zones, int[] slots)
    {
        await using var source = OpenRetail(date);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var found = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var entry in catalog.Entries)
        {
            var model = await source.LoadModelAsync(entry.Id, token);
            Assert.NotNull(model);
            var value = Summary(model) is { } summary ? Approximated(summary, "textures/persistent-binding") : 0;
            if (value > 0)
            {
                found[entry.Id[OblivionPspWorldIds.ZonePrefix.Length..]] = value;
            }
        }

        Assert.Equal(zones, found.Keys);
        Assert.Equal(slots, found.Values);
    }

    private static Expected January31()
    {
        return new Expected((1_448, 22, 1_426, 257, 1_169), (3_814, 128, 557, 535), (627, 0, 318, 8), (68, 86, 11),
            (11, 41, 20),
            Classes(("CLUMP|" + Hidden, 22), ("CLUMP|" + InPlaceBack, 3), ("CLUMP|" + InPlaceNone, 159),
                ("CLUMP|" + NoA06, 62), ("CLUMP|" + Skinned + Alpha, 2), ("CLUMP|" + Skinned + InPlaceNone, 39),
                ("RWS|" + Additive, 2_923), ("RWS|" + AdditiveGu, 8), ("RWS|" + Alpha, 163), ("RWS|" + MaterialAlpha, 240),
                ("RWS|" + Emitter, 128), ("RWS|" + InPlaceBack, 14), ("RWS|" + InPlaceNone, 51)));
    }

    private static Dictionary<string, int> Classes(params (string Key, int Count)[] counts)
    {
        return counts.ToDictionary(static pair => pair.Key, static pair => pair.Count, StringComparer.Ordinal);
    }

    /// <summary>The atomic lights by type (directional, point, ambient) and the zone's category (verifier d13).</summary>
    private static void CountLights(OblivionPspWorldLights lights, int[] byType, int[] categories)
    {
        foreach (var type in lights.AtomicLights.Select(static light => light.RenderWareType))
        {
            switch (type)
            {
                case OblivionPspLight.Directional:
                    byType[0]++;
                    break;
                case OblivionPspLight.Point:
                    byType[1]++;
                    break;
                case OblivionPspLight.Ambient:
                    byType[2]++;
                    break;
            }
        }

        if (lights.HasAtomicAmbient)
        {
            categories[0]++;
        }
        else if (lights.AtomicDirectionals.Count > 0)
        {
            categories[1]++;
        }
        else if (lights.AtomicLocals.Any(static light => light.RenderWareType == OblivionPspLight.Point))
        {
            categories[2]++;
        }
    }

    private static string KindLabel(OblivionPspPlacement placement)
    {
        return placement.Model.Kind == OblivionPspPlacedModelKind.Clump ? "CLUMP" : "RWS";
    }

    /// <summary>An atomic's verifier d11 label (see the type remarks).</summary>
    private static string Key(OblivionPspPlacement placement, OblivionPspPlacedAtomic atomic)
    {
        if (placement.IsHidden)
        {
            return Hidden;
        }

        var draw = atomic.DrawClass;
        if (draw.Kind == OblivionPspAtomicDrawKind.Emitter)
        {
            return Emitter;
        }

        var label = draw.Kind switch
        {
            OblivionPspAtomicDrawKind.DefaultCallback when atomic.Plugins.Draw is null => NoA06,
            OblivionPspAtomicDrawKind.InPlace when draw.Cull == OblivionPspAtomicCull.None => InPlaceNone,
            OblivionPspAtomicDrawKind.InPlace => InPlaceBack,
            OblivionPspAtomicDrawKind.Deferred when draw.Reason == OblivionPspDeferralReason.MaterialAlpha =>
                MaterialAlpha,
            OblivionPspAtomicDrawKind.Deferred when draw.BlendTable == OblivionPspAtomicDrawClass.AlphaTable => Alpha,
            OblivionPspAtomicDrawKind.Deferred when draw.BlendTable == OblivionPspAtomicDrawClass.AdditiveTable =>
                Additive,
            OblivionPspAtomicDrawKind.Deferred when draw.BlendTable == OblivionPspAtomicDrawClass.AdditiveThenGuTable =>
                AdditiveGu,
            _ => draw.ToString()
        };
        return atomic.IsSkinned ? Skinned + label : label;
    }

    private static int Count(
        Dictionary<(string Entry, int Resource, string Name), (OblivionPspPlacedModelKind Kind, bool Own)> keys,
        OblivionPspPlacedModelKind kind, bool own)
    {
        return keys.Values.Count(value => value.Kind == kind && value.Own == own);
    }

    private static JsonNode? Summary(ModelDocument model)
    {
        var row = model.NativeStates.SingleOrDefault(static state =>
            state.Kind == OblivionPspPlacedObjectNativeState.ObjectsKind);
        return row is null ? null : JsonNode.Parse(row.PayloadJson);
    }

    /// <summary>The value of a summary's approximated row, 0 when the row is absent (nothing to approximate).</summary>
    private static int Approximated(JsonNode summary, string field)
    {
        return summary["approximated"]!.AsArray()
            .Where(item => (string?)item!["field"] == field)
            .Sum(static item => (int)item!["value"]!);
    }

    private static Matrix4x4 Transposed(Matrix4x4 m)
    {
        var t = Matrix4x4.Transpose(m);
        return new Matrix4x4(t.M11, t.M12, t.M13, 0, t.M21, t.M22, t.M23, 0, t.M31, t.M32, t.M33, 0, m.M41, m.M42, m.M43,
            1);
    }

    private static void AssertNear(Vector3 expected, Vector3 actual)
    {
        Assert.True(Vector3.Distance(expected, actual) < 1e-3f, $"expected {expected}, got {actual}");
    }

    private static OblivionPspWorldSource OpenRetail(string date)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild(date);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + date));
        return OblivionPspWorldSource.Open(root);
    }

    /// <summary>One build's expected figures.</summary>
    /// <param name="Placements">Placements, hidden at load, drawn (claim 6), drawn CLUMP, drawn RWS.</param>
    /// <param name="Atomics">
    ///     Atomics, emitters, lit non-emitter atomics (the hidden placements' included), lit atomics the game draws (the
    ///     hidden placements' excluded).
    /// </param>
    /// <param name="Textures">Texture keys: CLUMP own, CLUMP not own, RWS own, RWS not own.</param>
    /// <param name="Lights">Atomic lights: directional, point, ambient.</param>
    /// <param name="Zones">Zones with an atomic ambient, with a directional and no ambient, with point lights only.</param>
    /// <param name="DrawClasses">The d11 draw class table.</param>
    private sealed record Expected(
        (int, int, int, int, int) Placements,
        (int, int, int, int) Atomics,
        (int, int, int, int) Textures,
        (int, int, int) Lights,
        (int, int, int) Zones,
        Dictionary<string, int> DrawClasses);
}
