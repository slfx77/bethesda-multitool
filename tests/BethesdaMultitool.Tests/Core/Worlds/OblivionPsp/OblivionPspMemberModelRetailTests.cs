using System.Globalization;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Oblivion PSP member models (<see cref="OblivionPspMemberModel" />) over
///     the six dated builds' <c>GR.ARC</c>, against the PSP-CLUMP member census
///     (<c>TestOutput/mobile-20261111/PSP-CLUMP/measure/census-&lt;date&gt;.txt</c>, printed by the census tool built at
///     893bb1412 and run on real data; each pin names its line).
/// </summary>
/// <remarks>
///     <para>
///         "Not drawn" models are those no drawn or sky entity of a zone chooses (the census's rule: every model of a
///         member that is no zone, and a zone's models chosen only by data entities or by none). The holder index a test
///         passes as <c>elsewhere</c> is built here as the census built its own: every texture dictionary raster name of
///         every member that reads (its strictly read dictionaries, and a loose <c>NAME.txd</c> member's), the holders of a
///         name in ordinal order, the member itself left out.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionPspMemberModelRetailTests(ITestOutputHelper output)
{
    private const string NoOther = "no other entry holds it";

    private const string NotLoaded = ", which this model's context does not load (not used)";

    /// <summary>
    ///     Per build, every (member, model ordinal, texture name) of a model that is not drawn whose name binds nowhere in
    ///     its context, with the end of its text: census lines M2S and M2 (nowhere, otherEntryOnly) of each build:
    ///     0, 3, 1, 1, 1 and 5 names.
    /// </summary>
    private static readonly Dictionary<string, (string Key, string Holders)[]> NowhereNames =
        new(StringComparer.Ordinal)
        {
            // census-2006-6-9.txt: no M2S line; M2 nowhere=0 and otherEntryOnly=0 in every family.
            ["2006-6-9"] = [],
            // census-2006-11-21.txt M2S|2006-11-21|Weapons|28|dead_arrow1..3 (no holder); M2|...|persistent|nowhere=3.
            ["2006-11-21"] =
            [
                ("Weapons|28|dead_arrow1", NoOther),
                ("Weapons|28|dead_arrow2", NoOther),
                ("Weapons|28|dead_arrow3", NoOther)
            ],
            // census-2007-1-11.txt M2S|2007-1-11|Armour|7|misc2|CEnemyBehaviourLoot.NamedDrem.
            ["2007-1-11"] = [("Armour|7|misc2", "held by CEnemyBehaviourLoot.NamedDrem" + NotLoaded)],
            // census-2007-1-31.txt M2S|2007-1-31|Armour|7|misc2|CEnemyBehaviourLoot.NamedDrem.
            ["2007-1-31"] = [("Armour|7|misc2", "held by CEnemyBehaviourLoot.NamedDrem" + NotLoaded)],
            // census-2007-2-1.txt M2S|2007-2-1|Armour|7|misc2|CEnemyBehaviourLoot.NamedDrem.
            ["2007-2-1"] = [("Armour|7|misc2", "held by CEnemyBehaviourLoot.NamedDrem" + NotLoaded)],
            // census-2007-4-27.txt M2S lines 12 to 16: Goodies, Goodies2, Goodies3 resource 1 Cloth_Sack; Effects 18.
            ["2007-4-27"] =
            [
                ("CContainerBehaviour.Goodies|1|Cloth_Sack", "held by CContainerBehaviour.ClothSack" + NotLoaded),
                ("CContainerBehaviour.Goodies2|1|Cloth_Sack", "held by CContainerBehaviour.ClothSack" + NotLoaded),
                ("CContainerBehaviour.Goodies3|1|Cloth_Sack", "held by CContainerBehaviour.ClothSack" + NotLoaded),
                ("Effects|18|FX_Scroll_122", "held by Demo2_Rhalta_3, Demo3_Anticlere_1b" + NotLoaded),
                ("Effects|18|SFX_hotspark", "held by Demo2_Rhalta_3" + NotLoaded)
            ]
        };

    /// <summary>
    ///     Per build, the (persistent stream, names) whose first candidate in a chain over EVERY persistent stream is a
    ///     stream loaded after it: census lines M12, namesFirstBoundByLaterStream (2006-11-21 GlobalStream 41 and Heads 14;
    ///     2007-1-11, 2007-1-31 and 2007-2-1 Heads 4, Body2 9 and Armour 61; 0 in every stream of 2006-6-9 and 2007-4-27).
    /// </summary>
    private static readonly Dictionary<string, string> LaterStreamNames = new(StringComparer.Ordinal)
    {
        ["2006-6-9"] = string.Empty,
        ["2006-11-21"] = "GlobalStream=41;Heads=14",
        ["2007-1-11"] = "Armour=61;Body2=9;Heads=4",
        ["2007-1-31"] = "Armour=61;Body2=9;Heads=4",
        ["2007-2-1"] = "Armour=61;Body2=9;Heads=4",
        ["2007-4-27"] = string.Empty
    };

    /// <summary>Per build, the models served: census lines M1T, modelsTotal.</summary>
    private static readonly Dictionary<string, int> ModelsTotal = new(StringComparer.Ordinal)
    {
        ["2006-6-9"] = 56,
        ["2006-11-21"] = 449,
        ["2007-1-11"] = 481,
        ["2007-1-31"] = 510,
        ["2007-2-1"] = 510,
        ["2007-4-27"] = 147
    };

    /// <summary>Per build, the distinct (zone, resource) models a drawn or sky entity chooses, compared across the paths.</summary>
    private static readonly Dictionary<string, int> DrawnZoneModels = new(StringComparer.Ordinal)
    {
        // Measured by the first run (the Mobile clone, November 17, 2026: TestOutput/mobile-20261111/BUILDS/
        // test-031-retail-psp.log; that log lists failed cases only and none is of this class; the test asserts the
        // count); equal to census M1|<date>|zone|drawn clump + rws (rwsNoClump=0 there).
        ["2006-6-9"] = 14,
        // Measured, the first run; census-2006-11-21.txt M1|2006-11-21|zone|drawn clump=57 rws=110.
        ["2006-11-21"] = 167,
        // Measured, the first run; census-2007-1-11.txt M1|2007-1-11|zone|drawn clump=100 rws=152.
        ["2007-1-11"] = 252,
        // Measured, the first run; census-2007-1-31.txt M1|2007-1-31|zone|drawn clump=126 rws=155.
        ["2007-1-31"] = 281,
        // Measured, the first run; census-2007-2-1.txt M1|2007-2-1|zone|drawn clump=126 rws=155.
        ["2007-2-1"] = 281,
        // Measured, the first run; census-2007-4-27.txt M1|2007-4-27|zone|drawn clump=7 rws=11.
        ["2007-4-27"] = 18
    };

    /// <summary>
    ///     Every name of a model that is not drawn and binds nowhere in its context is reported Unresolved (a warning, never
    ///     Unbound), exactly the census's names by member, ordinal and name, each ending with the holders the census lists
    ///     (or "no other entry holds it"). Catches: the persistent context that searches every stream (it would bind a
    ///     name a later stream holds; the census shows none here, so the default tests carry that case); a holder bound
    ///     instead of reported; Unbound for a member model; a holder list in another order than the index gives.
    /// </summary>
    /// <param name="date">The build's date.</param>
    [Theory]
    [InlineData("2006-6-9")]
    [InlineData("2006-11-21")]
    [InlineData("2007-1-11")]
    [InlineData("2007-1-31")]
    [InlineData("2007-2-1")]
    [InlineData("2007-4-27")]
    public void NamesBoundNowhere_ArePinned(string date)
    {
        using var install = OpenRetail(date);
        var token = TestContext.Current.CancellationToken;
        var persistent = OblivionPspPersistentDictionaries.Read(install, OblivionPspPersistentStreamTable.Retail, token);
        var index = RasterIndex(install);
        var actual = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (entry, bytes, catalog) in Members(install))
        {
            HashSet<int> drawn = catalog.DeclaresZone ? DrawnResources(bytes) : [];
            var name = entry.Name;
            IReadOnlyList<string> Elsewhere(string texture) => index.TryGetValue(texture, out var holders)
                ? holders.Where(holder => !string.Equals(holder, name, StringComparison.Ordinal)).ToArray()
                : [];

            foreach (var model in catalog.Models)
            {
                if (drawn.Contains(model.Wrapper.BodyOffset))
                {
                    continue;
                }

                var read = OblivionPspMemberModel.Build(install, entry, bytes, catalog, model, persistent, Elsewhere,
                    token);
                var clump = OblivionPspPlacedObjectSet
                    .ReadClumpBytes(new OblivionPspModelChoice(model.ModelKind, model.Wrapper), bytes).Clump;
                Assert.NotNull(clump);
                foreach (var texture in TextureNames(clump))
                {
                    var resolution = read.Textures.Resolver.Resolve(texture);
                    Assert.NotEqual(OblivionPspTextureOutcome.Unbound, resolution.Outcome);
                    if (resolution.Outcome == OblivionPspTextureOutcome.Unresolved)
                    {
                        actual[string.Create(CultureInfo.InvariantCulture, $"{entry.Name}|{model.Ordinal}|{texture}")] =
                            resolution.Problem ?? string.Empty;
                    }
                }
            }
        }

        var expected = NowhereNames[date];
        Assert.Equal(expected.Select(static row => row.Key).Order(StringComparer.Ordinal), actual.Keys);
        foreach (var (key, holders) in expected)
        {
            Assert.EndsWith(holders, actual[key], StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     ADDENDUM section 5 point 2: for every zone model a drawn or sky entity chooses, the member context (family Zone)
    ///     builds the zone path's chain: each texture name binds the same raster of the same dictionary (role, entry,
    ///     dictionary and raster ordinals), decodes or fails alike, and a name the zone path leaves Unbound is Unresolved
    ///     in the member context and nothing else. Two constructions of one chain, not a census number: it asserts how many
    ///     models it compared (above 0) and writes how many misses it saw to the output. Where it sees no miss, the case
    ///     that discriminates a member context leaving out the loose dictionary or the persistent tail is the default
    ///     <c>OblivionPspMemberModelTests.ZoneMember_BindsAsTheZonePathDoes</c>. Catches: a member zone context built
    ///     another way than the zone path's (own, every persistent stream, the loose NAME.txd).
    /// </summary>
    /// <param name="date">The build's date.</param>
    [Theory]
    [InlineData("2006-6-9")]
    [InlineData("2006-11-21")]
    [InlineData("2007-1-11")]
    [InlineData("2007-1-31")]
    [InlineData("2007-2-1")]
    [InlineData("2007-4-27")]
    public async Task DrawnZoneModels_MissWhereTheZonePathLeavesUnbound(string date)
    {
        using var install = OpenRetail(date);
        var token = TestContext.Current.CancellationToken;
        var persistent = OblivionPspPersistentDictionaries.Read(install, OblivionPspPersistentStreamTable.Retail, token);
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var worlds = await source.LoadCatalogAsync(token);
        var compared = 0;
        var misses = 0;
        foreach (var world in worlds.Entries)
        {
            var geometry = await source.LoadGeometryAsync(world, token);
            Assert.NotNull(geometry);
            var entry = geometry.Zone.Entry;
            var bytes = install.Read(entry);
            var catalog = OblivionPspMemberCatalog.TryRead(entry.Name, bytes, out var error);
            Assert.True(catalog is not null, error);
            Assert.True(catalog.DeclaresZone, entry.Name);
            var done = new HashSet<int>();
            foreach (var placement in geometry.Objects.Placements.Concat(geometry.Objects.SkyDomes))
            {
                Assert.NotNull(placement.Clump);
                var model = Assert.Single(catalog.Models,
                    candidate => candidate.Wrapper.BodyOffset == placement.Model.Resource.BodyOffset);
                if (!done.Add(model.Ordinal))
                {
                    continue;
                }

                var read = OblivionPspMemberModel.Build(install, entry, bytes, catalog, model, persistent, null, token);
                Assert.Equal(OblivionPspMemberFamily.Zone, read.Textures.Family);
                var zone = Resolutions(placement.Atomics);
                var member = Resolutions(read.Atomics);
                Assert.Equal(zone.Select(static item => item.Name), member.Select(static item => item.Name));
                for (var item = 0; item < zone.Count; item++)
                {
                    var (name, expected) = zone[item];
                    var got = member[item].Resolution;
                    Assert.Equal(expected.Binding, got.Binding);
                    if (expected.Outcome == OblivionPspTextureOutcome.Unbound)
                    {
                        Assert.True(got.Outcome == OblivionPspTextureOutcome.Unresolved, entry.Name + " " + name);
                        misses++;
                    }
                    else
                    {
                        Assert.Equal(expected.Outcome, got.Outcome);
                    }
                }

                compared++;
            }
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{date}: {compared} drawn zone model(s) compared, {misses} name(s) the zone path leaves Unbound."));
        Assert.True(compared > 0);
        Assert.Equal(DrawnZoneModels[date], compared);
    }

    /// <summary>
    ///     A persistent stream's model binds through its own dictionaries stored before it and the streams loaded before
    ///     it: for every name whose first candidate in a chain over EVERY persistent stream is a later stream's, the
    ///     member's chain binds elsewhere (an own dictionary, or a stream loaded earlier), and those names number exactly
    ///     the census's per stream. Every persistent member reads in family PersistentStream at its load index. Catches:
    ///     the whole persistent tail for a persistent stream (design review F1: those names would bind the later stream).
    /// </summary>
    /// <param name="date">The build's date.</param>
    [Theory]
    [InlineData("2006-6-9")]
    [InlineData("2006-11-21")]
    [InlineData("2007-1-11")]
    [InlineData("2007-1-31")]
    [InlineData("2007-2-1")]
    [InlineData("2007-4-27")]
    public void PersistentContext_CountsAgainstAllStreams(string date)
    {
        using var install = OpenRetail(date);
        var token = TestContext.Current.CancellationToken;
        var persistent = OblivionPspPersistentDictionaries.Read(install, OblivionPspPersistentStreamTable.Retail, token);
        Assert.NotNull(persistent.List);
        var list = persistent.List;
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var (entry, bytes, catalog) in Members(install))
        {
            var k = IndexOf(list.LoadOrder, entry.Name);
            if (k < 0 || catalog.DeclaresZone)
            {
                continue;
            }

            var allStreams = OblivionPspTextureChain.For(entry.Name, [], persistent, null);
            foreach (var model in catalog.Models)
            {
                var read = OblivionPspMemberModel.Build(install, entry, bytes, catalog, model, persistent, null, token);
                Assert.Equal((OblivionPspMemberFamily.PersistentStream, k), (read.Textures.Family, read.Textures.LoadIndex));
                var clump = OblivionPspPlacedObjectSet
                    .ReadClumpBytes(new OblivionPspModelChoice(model.ModelKind, model.Wrapper), bytes).Clump;
                Assert.NotNull(clump);
                foreach (var name in TextureNames(clump))
                {
                    var all = allStreams.Candidates(name);
                    if (all.Count == 0 || all[0].Dictionary.Role != OblivionPspDictionaryRole.Persistent ||
                        all[0].Dictionary.StreamOrdinal <= k)
                    {
                        continue;
                    }

                    counts[entry.Name] = counts.GetValueOrDefault(entry.Name) + 1;
                    var ours = read.Textures.Chain.Candidates(name);
                    Assert.NotEmpty(ours);
                    var first = ours[0].Dictionary;
                    Assert.False(first.Role == OblivionPspDictionaryRole.Persistent && first.StreamOrdinal >= k,
                        entry.Name + " " + name + " binds " + first.Label);
                }
            }
        }

        Assert.Equal(LaterStreamNames[date],
            string.Join(";", counts.Select(static pair => pair.Key + "=" + pair.Value.ToString(CultureInfo.InvariantCulture))));
    }

    /// <summary>
    ///     2007-4-27 Weapons/0039.clump, the ebony arrow (RwClumpRetailTests.FixedEbonyArrowMatchesIndependentGeometryMaterialsAndChunkBoundaries:
    ///     one atomic, geometry flags 0x10037, 98 stored triangles, materials Ebony_Arrow01 and Ebony_Arrow02): family
    ///     PersistentStream at load index 4 (census-2007-4-27.txt M12|2007-4-27|Weapons|4); both names bound in Weapons' own
    ///     dictionary (role Zone, the stream's own, stored before the model); the emitted triangles are the 98 stored less
    ///     those with a repeated corner, counted here from the geometry (design review F19); one unlit row for its 1 atomic
    ///     (flags carry 0x20), which names the inventory paper doll; the note labeled Read for 2007-4-27 at load index 4 of
    ///     9. Catches: the stored count pinned for the emitted one; Weapons searched as a persistent stream after its own
    ///     model; the lit row missing; the old "(Assumed)" note head or the old unlit text in a read build.
    /// </summary>
    [Fact]
    public void TheEbonyArrow()
    {
        using var install = OpenRetail("2007-4-27");
        var token = TestContext.Current.CancellationToken;
        var persistent = OblivionPspPersistentDictionaries.Read(install, OblivionPspPersistentStreamTable.Retail, token);
        var entry = install.Archive.Find("Weapons");
        Assert.NotNull(entry);
        var bytes = install.Read(entry);
        var catalog = OblivionPspMemberCatalog.TryRead(entry.Name, bytes, out var error);
        Assert.True(catalog is not null, error);
        var model = Assert.Single(catalog.Models, static candidate => candidate.Ordinal == 39);
        Assert.Equal(OblivionPspMemberRole.Clump, model.Role);

        var read = OblivionPspMemberModel.Build(install, entry, bytes, catalog, model, persistent, null, token);

        Assert.Equal((OblivionPspMemberFamily.PersistentStream, 4), (read.Textures.Family, read.Textures.LoadIndex));
        var atomic = Assert.Single(read.Atomics);
        var triangles = atomic.Geometry.Geometry.Triangles;
        Assert.Equal(98, triangles.Length);
        var degenerate = triangles.Count(static triangle =>
            triangle.V0 == triangle.V1 || triangle.V1 == triangle.V2 || triangle.V0 == triangle.V2);
        var mesh = Assert.Single(read.Document.Meshes);
        Assert.Equal(98 - degenerate, mesh.Primitives.Sum(static primitive => primitive.Indices.Count) / 3);
        foreach (var material in atomic.Materials)
        {
            var texture = material.Texture;
            Assert.NotNull(texture);
            Assert.Equal(OblivionPspTextureOutcome.Bound, texture.Outcome);
            Assert.NotNull(texture.Binding);
            Assert.Equal((OblivionPspDictionaryRole.Zone, "Weapons"), (texture.Binding.Role, texture.Binding.EntryName));
        }

        var unlit = Assert.Single(read.Document.Diagnostics,
            static diagnostic => diagnostic.Code == OblivionPspMemberModel.UnlitCode);
        var unlitText = unlit.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
        Assert.Contains("its 1 atomic(s) whose geometry carries 0x20", unlitText, StringComparison.Ordinal);
        Assert.Contains("the inventory paper doll (CEnemyBehaviourLoot.PaperDoll", unlitText, StringComparison.Ordinal);
        Assert.StartsWith("Texture context (Read): model Weapons/0039.clump of the member Weapons, family " +
                          "PersistentStream. ", read.Textures.Note, StringComparison.Ordinal);
        Assert.Contains("(load index 4 of 9): a material binds once, at its stream read, through the dictionaries live " +
                        "then. Read in the 2007-4-27 program: ", read.Textures.Note, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Every model of every member that reads builds under the reader's bounds (the census maxima are below them:
    ///     census M8, 3,896 triangles and 688,448 bytes of admission at most), and the models number the census's
    ///     (census M1T, modelsTotal: 56, 449, 481, 510, 510, 147). Catches: a bound below a retail model; a model left out
    ///     or counted twice.
    /// </summary>
    /// <param name="date">The build's date.</param>
    [Theory]
    [InlineData("2006-6-9")]
    [InlineData("2006-11-21")]
    [InlineData("2007-1-11")]
    [InlineData("2007-1-31")]
    [InlineData("2007-2-1")]
    [InlineData("2007-4-27")]
    public void EveryModel_Builds(string date)
    {
        using var install = OpenRetail(date);
        var token = TestContext.Current.CancellationToken;
        var persistent = OblivionPspPersistentDictionaries.Read(install, OblivionPspPersistentStreamTable.Retail, token);
        var models = 0;
        foreach (var (entry, bytes, catalog) in Members(install))
        {
            foreach (var model in catalog.Models)
            {
                var read = OblivionPspMemberModel.Build(install, entry, bytes, catalog, model, persistent, null, token);
                Assert.Equal(OblivionPspMemberModel.FormatId, read.Document.SourceFormat);
                models++;
            }
        }

        Assert.Equal(ModelsTotal[date], models);
    }

    private static OblivionPspWorldInstall OpenRetail(string date)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild(date);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + date));
        return OblivionPspWorldInstall.Open(root);
    }

    /// <summary>
    ///     The members a model can come from, one entry's bytes at a time in pack record order: a RenderWare name, within
    ///     the catalog's bound, read by the catalog as an entry (not a loose dictionary).
    /// </summary>
    private static IEnumerable<(OblivionPspArchiveEntry Entry, byte[] Bytes, OblivionPspMemberCatalog Catalog)> Members(
        OblivionPspWorldInstall install)
    {
        foreach (var entry in install.Archive.Entries)
        {
            if (!OblivionPspMemberCatalog.IsRenderWareMemberName(entry.Name) ||
                entry.Size > OblivionPspMemberCatalog.MaximumEntryBytes)
            {
                continue;
            }

            var bytes = install.Read(entry);
            if (OblivionPspMemberCatalog.TryRead(entry.Name, bytes, out _) is { Shape: OblivionPspMemberShape.Entry } catalog)
            {
                yield return (entry, bytes, catalog);
            }
        }
    }

    /// <summary>Every raster name of the pack's dictionaries to the members holding it (see the type remarks).</summary>
    private static Dictionary<string, SortedSet<string>> RasterIndex(OblivionPspWorldInstall install)
    {
        var index = new Dictionary<string, SortedSet<string>>(OblivionPspTextureNameComparer.Instance);
        foreach (var entry in install.Archive.Entries)
        {
            if (entry.Size > OblivionPspMemberCatalog.MaximumEntryBytes)
            {
                continue;
            }

            if (entry.Name.EndsWith(OblivionPspWorldInstall.DictionaryExtension, StringComparison.OrdinalIgnoreCase))
            {
                var bytes = install.Read(entry);
                AddNames(index, entry.Name, OblivionPspWorldTextures.ReadLooseDictionary(install, entry, bytes, out _));
                continue;
            }

            if (!OblivionPspMemberCatalog.IsRenderWareMemberName(entry.Name))
            {
                continue;
            }

            var memberBytes = install.Read(entry);
            if (OblivionPspMemberCatalog.TryRead(entry.Name, memberBytes, out _) is not { } catalog)
            {
                continue;
            }

            foreach (var resource in catalog.TextureDictionaries)
            {
                AddNames(index, entry.Name,
                    OblivionPspWorldTextures.ReadDictionary(install, entry, memberBytes, resource.Wrapper, out _));
            }
        }

        return index;
    }

    private static void AddNames(Dictionary<string, SortedSet<string>> index, string holder,
        RwPspTextureDictionary? dictionary)
    {
        if (dictionary is null)
        {
            return;
        }

        foreach (var raster in dictionary.Rasters)
        {
            if (raster.ExactName is not { } name)
            {
                continue;
            }

            if (!index.TryGetValue(name, out var holders))
            {
                holders = new SortedSet<string>(StringComparer.Ordinal);
                index.Add(name, holders);
            }

            holders.Add(holder);
        }
    }

    /// <summary>The body offsets of a zone's resources that a drawn or sky entity chooses (the zone path's rule).</summary>
    private static HashSet<int> DrawnResources(byte[] bytes)
    {
        var content = OblivionPspEntryContent.TryRead(bytes, out var error);
        Assert.True(content is not null, error);
        var drawn = new HashSet<int>();
        foreach (var entity in content.Entities)
        {
            if (OblivionPspPlacementRules.ChooseModel(entity, content.FindResource) is not { } choice)
            {
                continue;
            }

            var role = OblivionPspPlacementRules.RoleOf(entity.ClassName);
            if (role is OblivionPspPlacementRole.Drawn or OblivionPspPlacementRole.SkyDome)
            {
                drawn.Add(choice.Resource.BodyOffset);
            }
        }

        return drawn;
    }

    /// <summary>
    ///     Each distinct texture name of placed atomics (folded as the game folds), in atomic and slot order, with its
    ///     resolution.
    /// </summary>
    private static List<(string Name, OblivionPspMaterialTexture Resolution)> Resolutions(
        IReadOnlyList<OblivionPspPlacedAtomic> atomics)
    {
        var seen = new HashSet<string>(OblivionPspTextureNameComparer.Instance);
        var result = new List<(string Name, OblivionPspMaterialTexture Resolution)>();
        foreach (var material in atomics.SelectMany(static atomic => atomic.Materials))
        {
            if (material.Material.Texture is { } texture && material.Texture is { } resolution && seen.Add(texture.Name))
            {
                result.Add((texture.Name, resolution));
            }
        }

        return result;
    }

    /// <summary>The distinct texture names of a clump's atomics' geometries, as the census lists them.</summary>
    private static List<string> TextureNames(RwClump clump)
    {
        var seen = new HashSet<string>(OblivionPspTextureNameComparer.Instance);
        var names = new List<string>();
        foreach (var atomic in clump.Atomics)
        {
            foreach (var material in clump.Geometries[atomic.GeometryIndex].Materials)
            {
                if (material.Texture is { } texture && seen.Add(texture.Name))
                {
                    names.Add(texture.Name);
                }
            }
        }

        return names;
    }

    private static int IndexOf(IReadOnlyList<string> loadOrder, string name)
    {
        for (var index = 0; index < loadOrder.Count; index++)
        {
            if (string.Equals(loadOrder[index], name, StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
        }

        return -1;
    }
}
