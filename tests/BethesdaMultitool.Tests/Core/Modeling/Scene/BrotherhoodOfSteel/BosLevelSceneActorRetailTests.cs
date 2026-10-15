using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the placed actors (BoS level plan, slices S9b and S9c) on both discs, posed
///     at frame 0 of their rest animation since S9c. Every figure was measured beforehand by the S9c package's census
///     (TestOutput/bos-s9c-posed-actors-20261013/scratch/scripts: census_posed.py, census_s9c.py; S9b's
///     census_actor_facing.py run on the posed geometry), a Python port of the S9b and S9c rules over the retail data
///     using BMT's own S2, S5 and S8 mirrors and the verifier's .anm parser, never reading back from the code under test;
///     the spawned-weapon figures (bmt.bos.level.actor-weapon/3) by the weapons RE's independent verifier
///     (TestOutput/bos-weapons-re-20261014-verify/out/summary_ps2.txt and summary_xbox.txt, its own readers). Reads are
///     inspection reads (no pixel decoded), which build the same nodes and bindings.
/// </summary>
/// <remarks>
///     <para>
///         The containment control (S9's): a placed actor's drawn vertices in the level frame, their bounding box inside the
///         union of every element's stored box widened by 0.5 on every axis. ⛔ Rival: the model unit read as the stored
///         integer / 4 instead of / 16. ⚠ It is blind to rotation (V-OBJ).
///     </para>
///     <para>
///         The yaw control, PS2 only (the placement lists and world positions are the same on the Xbox): actors do not
///         coincide with world vertices, as S9's objects do, and a floor contact control cannot see the sign either (the
///         soles of a bind pose stand on the axis: 229 placements favour the code and 191 the flip on 1,968, S9b
///         census_actors.py), so the drawn heading is scored by the open space it faces. From the actor's mid height
///         (the position's z plus the scale times the middle of its drawn z range) five horizontal rays at -20, -10, 0, 10
///         and 20 degrees about the heading, the image of model -y, stop at the first world triangle (every drawn
///         element's, in the level frame) or at 600 units; the score is their mean free distance. A rival heading is
///         scored only where it differs from the code's by 22.5 degrees or more, and a placement counts for the side that
///         sees more than 1 unit further. Authored actors face into rooms and corridors, so the right heading must win
///         clearly; it is an authoring-intent control, which the code wins against every rival.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosLevelSceneActorRetailTests
{
    private const string Ps2Bar = "DATA/C1/BAR/BAR.DDF";

    private const string XboxBar = "resx/c1/BAR/BAR.ddf";

    private const double Slack = 0.5;

    private const double Range = 600.0;

    private const double Cell = 128.0;

    /// <summary>
    ///     The later spawned weapons drawn, by level (upper case): the left hands of the 24 dual setups, the same on both
    ///     consoles (bos-weapons-re-20261014-verify W4).
    /// </summary>
    private const string DualSetupLevels = "CRB_1A 1, CRB_1B 1, LAB_BA 1, MILL_2 4, MILL_3 11, MILL_4 5, MILL_B 1";

    /// <summary>
    ///     The later spawned weapons drawn, by weapon hash, hardpoint and bone: NPC_jane's cw_dual_deagle_matron_L,
    ///     creature_raider_lieutnt_dualpistol's left pistol and creature_mutant_general_gatling's cw_attis_plasmacannon_L.
    /// </summary>
    private const string DualSetupWeapons =
        "0x0297FBAB hardpoint 1 bone 34 x3, 0x62A366AF hardpoint 1 bone 16 x20, 0x94E1DC72 hardpoint 1 bone 25 x1";

    private static readonly double[] Fan = [-20.0, -10.0, 0.0, 10.0, 20.0];

    /// <summary>
    ///     ⚑ PS2 BAR: 34 actor placements, all placed and all posed, through 13 documents (two meshes rest in two animations
    ///     each) of 27,637 kept triangles and 25,240 vertices, none untextured; 14 carry a scale jitter and 1 a record scale
    ///     other than 1; all 34 inside the element extent; 8 drawn weapons, every one a stance weapon (BAR has no
    ///     dual-wielder). ⛔ Control: the model unit read as / 4 leaves 0 inside.
    /// </summary>
    [Fact]
    public async Task Ps2Bar_PlacesItsActorsPosedWithTheirWeapons()
    {
        var build = RequirePs2Build();
        var census = new ActorCensus();
        census.Add((await ReadAsync(build, Ps2Bar)).Document, "BAR");

        Assert.Equal("Placed 34", census.Outcomes());
        Assert.Equal("Posed 34", census.Poses());
        Assert.Equal((13, 27637L, 25240L, 0), (census.Documents, census.Triangles, census.Vertices, census.Untextured));
        Assert.Equal((34, 14, 1), (census.Skeletons, census.Jittered, census.Scaled));
        Assert.Equal((34, 0), (census.Inside, census.InsideQuarterUnit));
        Assert.Equal(8, census.WeaponOutcomes.GetValueOrDefault("Drawn"));
        Assert.Equal(8, census.StanceWeaponOutcomes.GetValueOrDefault("Drawn"));
        Assert.Empty(census.LaterDrawnByLevel);
    }

    /// <summary>
    ///     ⚑ Every PS2 level: 2,568 actor placements, all placed (none meshless or refused) and all posed at frame 0 of
    ///     their rest animation (2,545 on slot 0, 23 on slot 55; set 1 on the 2 GARDEN NPC_chingtsun placements), through
    ///     356 documents (summed per level; S9b's bind pose took 300) of 630,581 kept triangles and 620,826 vertices, none
    ///     untextured; the skeleton flag 0x200 on all 2,568, a scale jitter on 1,665 (drawn at the base scale), a record
    ///     scale other than 1 on 985; at most 142 actors in one level (DCKS_3). Every spawned weapon
    ///     (bmt.bos.level.actor-weapon/3; 4,039 over 2,364 actors, "none" counting the 204 actors that spawn none): 1,047
    ///     drawn, 5 on an empty hardpoint (CRB_2 creature_raider_torch_hammer), 2,987 without a mesh. The stance weapons
    ///     alone keep S9c's figures, 1,023 / 5 / 1,336 / 204, which is what drawing only the first weapon (the rival R1)
    ///     would give; the 24 later ones drawn are the left hands of the dual setups, each on hardpoint 1: NPC_jane's
    ///     0x0297FBAB on bone 34 (CRB_1A, CRB_1B, MILL_B), creature_raider_lieutnt_dualpistol's 0x62A366AF on bone 16
    ///     (MILL_2 4, MILL_3 11, MILL_4 5) and creature_mutant_general_gatling's 0x94E1DC72 on bone 25 (LAB_BA).
    ///     Containment: 2,542 of 2,568 inside (S9b's bind pose: 2,531). ⛔ Control: / 4 leaves 1,169. The yaw, on the posed
    ///     geometry: the code's heading sees more open space than the sign flip's on 1,219 of the 1,968 placements the flip
    ///     turns (the flip on 682), than no quarter turn's on 1,696 of 2,568 (781) and than the half turn's on 1,637 of
    ///     2,568 (837); each pinned within 2 percent (float32 transforms against the census's doubles), and each rival must
    ///     lose by 400.
    /// </summary>
    [Fact]
    public async Task EveryPs2Level_PlacesTheCensusActorsPosedAndFacingByTheCodeAngle()
    {
        var build = RequirePs2Build();
        var census = new ActorCensus { Facing = true };
        foreach (var level in new BosLevelLocator(build).Levels)
        {
            census.Add((await ReadAsync(build, level.DataFilePath)).Document, level.Code);
        }

        Assert.Equal("Placed 2568", census.Outcomes());
        Assert.Equal("Posed 2568", census.Poses());
        Assert.Equal("0: 2545, 55: 23", census.RestSlots());
        Assert.Equal(2, census.SetOne);
        Assert.Equal((356, 630581L, 620826L, 0), (census.Documents, census.Triangles, census.Vertices, census.Untextured));
        Assert.Equal((2568, 1665, 985, 142), (census.Skeletons, census.Jittered, census.Scaled, census.MostPlaced));
        Assert.Equal("Drawn 1047, EmptyHardpoint 5, Meshless 2987, none 204", census.Weapons());
        Assert.Equal("Drawn 1023, EmptyHardpoint 5, Meshless 1336, none 204", census.StanceWeapons());
        Assert.Equal(DualSetupLevels, census.LaterDrawn());
        Assert.Equal(DualSetupWeapons, census.LaterDrawnWeapons());
        Assert.Equal((2542, 1169), (census.Inside, census.InsideQuarterUnit));
        AssertFacing(census.Facings["flip"], 1968, 1219, 682);
        AssertFacing(census.Facings["no quarter turn"], 2568, 1696, 781);
        AssertFacing(census.Facings["half turn"], 2568, 1637, 837);
    }

    /// <summary>
    ///     ⚑ Every Xbox level (53 worlds; LAB_2b refused as before, its 67 actors with it): 2,501 actor placements, all
    ///     placed and all posed (the palette in double, bones through the +0x24 table or the +0x64 rebinding), through 343
    ///     documents of 616,985 kept triangles and 473,492 vertices (one per vertex-buffer entry a drawn segment uses), none
    ///     untextured; the skeleton flag on all 2,501, a jitter on 1,659, a scale other than 1 on 983. Every spawned weapon
    ///     (the Xbox table at +0xA5 x 16, bos-xbox-hardpoints-re-20261013, CERTAIN in its verification; every spawned one
    ///     since bmt.bos.level.actor-weapon/3): 1,045 drawn, the same 5 CRB_2 torch hammers on an empty entry, 2,948
    ///     without a mesh, 158 actors with none; the stance weapons alone 1,021 / 5 / 1,317 / 158 (each the PS2 twin's
    ///     placement, mesh, entry and bone), and the same 24 left hands as on the PS2, by level, weapon, entry and bone.
    ///     Containment 2,475 of 2,501. ⛔ Control: / 4 leaves 1,165.
    /// </summary>
    [Fact]
    public async Task EveryXboxLevel_PlacesTheCensusActors()
    {
        var root = RequireXboxTree();
        var census = new ActorCensus();
        var refused = new List<string>();
        foreach (var level in new BosLevelLocator(root).Levels)
        {
            try
            {
                census.Add((await ReadAsync(root, level.DataFilePath)).Document, level.Code);
            }
            catch (NotSupportedException)
            {
                refused.Add(level.Code);
            }
        }

        Assert.Equal(["LAB_2b"], refused);
        Assert.Equal("Placed 2501", census.Outcomes());
        Assert.Equal("Posed 2501", census.Poses());
        Assert.Equal("0: 2478, 55: 23", census.RestSlots());
        Assert.Equal((343, 616985L, 473492L, 0), (census.Documents, census.Triangles, census.Vertices, census.Untextured));
        Assert.Equal((2501, 1659, 983), (census.Skeletons, census.Jittered, census.Scaled));
        Assert.Equal("Drawn 1045, EmptyHardpoint 5, Meshless 2948, none 158", census.Weapons());
        Assert.Equal("Drawn 1021, EmptyHardpoint 5, Meshless 1317, none 158", census.StanceWeapons());
        Assert.Equal(DualSetupLevels, census.LaterDrawn());
        Assert.Equal(DualSetupWeapons, census.LaterDrawnWeapons());
        Assert.Equal((2475, 1165), (census.Inside, census.InsideQuarterUnit));
    }

    /// <summary>
    ///     ⚑ The Xbox BAR places the same 34 actors as the PS2 BAR (the placement lists are byte-identical, spec 14.5), all
    ///     posed: 13 documents of 27,637 kept triangles (the twins' triangles) and 19,638 vertices (the tuple counts the
    ///     actors' documents only, so the weapon documents leave it unchanged); all 34 inside, / 4 none; 8 drawn weapons,
    ///     every one a stance weapon, as on the PS2 (bos-xbox-hardpoints-re-20261013, CERTAIN in its verification).
    /// </summary>
    [Fact]
    public async Task XboxBar_PlacesItsActors()
    {
        var root = RequireXboxTree();
        var census = new ActorCensus();
        census.Add((await ReadAsync(root, XboxBar)).Document, "BAR");

        Assert.Equal("Placed 34", census.Outcomes());
        Assert.Equal("Posed 34", census.Poses());
        Assert.Equal((13, 27637L, 19638L, 0), (census.Documents, census.Triangles, census.Vertices, census.Untextured));
        Assert.Equal((34, 0), (census.Inside, census.InsideQuarterUnit));
        Assert.Equal(8, census.WeaponOutcomes.GetValueOrDefault("Drawn"));
        Assert.Equal(8, census.StanceWeaponOutcomes.GetValueOrDefault("Drawn"));
        Assert.Empty(census.LaterDrawnByLevel);
    }

    private static void AssertFacing((int Turned, int Code, int Rival) facing, int turned, int code, int rival)
    {
        Assert.Equal(turned, facing.Turned);
        Assert.InRange(facing.Code, code - code / 50, code + code / 50);
        Assert.InRange(facing.Rival, rival - rival / 50, rival + rival / 50);
        Assert.True(facing.Code - facing.Rival >= 400,
            string.Create(CultureInfo.InvariantCulture, $"code {facing.Code}, rival {facing.Rival}"));
    }

    private static async Task<ModelReadResult> ReadAsync(string root, string path)
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = new FolderAssetSource(root);
        await using var levels = BethesdaSceneWorkflow.OpenLevelCompanions(null);
        var full = Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
        var item = new ModelSourceItem(source,
            new AssetEntry(new AssetReference(source.Id, path), new FileInfo(full).Length, Provenance: full));
        await using var stream = await item.OpenReadAsync(token);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = new ModelReadContext(item, stream, cache, ModelNativeDetail.Metadata,
                companionResolver: levels.ResolveAsync, purpose: ModelReadPurpose.Inspection);
            var result = new BosLevelSceneModelReader().Read(item, context, token);
            SceneValidation.ValidateStructure(result.Document, token);
            return result;
        }
        finally
        {
            await cache.DisposeAsync();
        }
    }

    private static string RequirePs2Build()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var build = RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build();
        Assert.SkipWhen(build is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel PS2 build tree"));
        Assert.SkipWhen(!Directory.Exists(Path.Combine(build, "DATA")),
            RealAssetPaths.SkipMessage("the PS2 build's DATA tree"));
        return build;
    }

    private static string RequireXboxTree()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var extracted = RealAssetPaths.Consoles.BrotherhoodOfSteelXboxExtracted();
        Assert.SkipWhen(extracted is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel Xbox tree"));
        Assert.SkipWhen(!Directory.Exists(Path.Combine(extracted, "resx")),
            RealAssetPaths.SkipMessage("the Xbox disc's resx tree"));
        return extracted;
    }

    /// <summary>The sums over every level read, over the class-0 placements and the documents they place.</summary>
    private sealed class ActorCensus
    {
        private readonly SortedDictionary<string, int> _laterDrawnWeapons = new(StringComparer.Ordinal);
        private readonly SortedDictionary<string, int> _outcomes = new(StringComparer.Ordinal);
        private readonly SortedDictionary<string, int> _poses = new(StringComparer.Ordinal);
        private readonly SortedDictionary<int, int> _slots = [];

        /// <summary>Whether to run the PS2 facing control (it ray-casts against every world triangle of a level).</summary>
        public bool Facing { get; init; }

        public int Documents { get; private set; }

        public long Triangles { get; private set; }

        public long Vertices { get; private set; }

        public int Untextured { get; private set; }

        public int Skeletons { get; private set; }

        public int Jittered { get; private set; }

        public int Scaled { get; private set; }

        public int MostPlaced { get; private set; }

        public int Inside { get; private set; }

        public int InsideQuarterUnit { get; private set; }

        /// <summary>The placed actors resting in set 1.</summary>
        public int SetOne { get; private set; }

        /// <summary>
        ///     Every spawned weapon by outcome, the stance weapon's columns and each <c>laterWeapons</c> entry, and "none"
        ///     once per placed actor that spawns no weapon.
        /// </summary>
        public SortedDictionary<string, int> WeaponOutcomes { get; } = new(StringComparer.Ordinal);

        /// <summary>The placed actors' stance weapons alone by outcome ("none" when no weapon names a record).</summary>
        public SortedDictionary<string, int> StanceWeaponOutcomes { get; } = new(StringComparer.Ordinal);

        /// <summary>The later spawned weapons drawn, by level code (upper case).</summary>
        public SortedDictionary<string, int> LaterDrawnByLevel { get; } = new(StringComparer.Ordinal);

        /// <summary>Per rival: placements it turns, placements where the code sees more open space, and where it does.</summary>
        public Dictionary<string, (int Turned, int Code, int Rival)> Facings { get; } = new(StringComparer.Ordinal)
        {
            ["flip"] = (0, 0, 0),
            ["no quarter turn"] = (0, 0, 0),
            ["half turn"] = (0, 0, 0)
        };

        public void Add(ModelDocument document, string level)
        {
            var parents = Parents(document);
            var objectRows = Rows(document, BosLevelSceneObjectNativeState.ObjectsKind).ToList();
            var columns = objectRows[0]["columns"]!.AsArray().Select(static column => column!.GetValue<string>()).ToList();
            var laterColumns = objectRows[0]["laterWeaponColumns"]!.AsArray()
                .Select(static column => column!.GetValue<string>()).ToList();
            var actors = objectRows
                .SelectMany(static row => row["objects"]!.AsArray()).Select(static entry => entry!.AsArray())
                .Where(static entry => entry[2]!.GetValue<long>() == 0).ToList();
            var placedDocuments = actors.Where(static entry => entry[5]!.GetValue<string>() == "Placed")
                .Select(static entry => entry[7]!.GetValue<int>()).ToHashSet();
            var documents = Rows(document, BosLevelSceneObjectNativeState.DocumentsKind)
                .SelectMany(static row => row["documents"]!.AsArray()).Select(static entry => entry!.AsArray())
                .Where(entry => entry[2]!.GetValue<string>() == "Placed" &&
                                placedDocuments.Contains(entry[0]!.GetValue<int>())).ToList();
            Documents += documents.Count;
            Triangles += documents.Sum(static entry => entry[11]!.GetValue<long>());
            Vertices += documents.Sum(static entry => entry[12]!.GetValue<long>());
            var untexturedDocuments = documents.Where(static entry => entry[28] is null)
                .Select(static entry => entry[0]!.GetValue<int>()).ToHashSet();
            var (lo, hi) = Extent(document);
            var caster = Facing && actors.Count > 0 ? new RayCaster(WorldTriangles(document, parents)) : null;
            var placed = 0;
            foreach (var entry in actors)
            {
                var outcome = entry[5]!.GetValue<string>();
                _outcomes[outcome] = _outcomes.GetValueOrDefault(outcome) + 1;
                if (outcome != "Placed")
                {
                    continue;
                }

                placed++;
                CountPose(entry, columns);
                CountWeapons(entry, columns, laterColumns, level.ToUpperInvariant());
                Untextured += untexturedDocuments.Contains(entry[7]!.GetValue<int>()) ? 1 : 0;
                var flags = ulong.Parse(entry[14]!.GetValue<string>().AsSpan(2), NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture);
                Skeletons += (flags & 0x200) != 0 ? 1 : 0;
                var scale = entry[12]!.GetValue<float>();
#pragma warning disable S1244 // The record scale and jitter are stored values, compared as stored.
                Jittered += entry[13]!.GetValue<float>() != 0f ? 1 : 0;
                Scaled += scale != 1f ? 1 : 0;
#pragma warning restore S1244
                var helper = entry[6]!.GetValue<int>();
                var root = Assert.Single(document.Nodes[helper].Children);
                var matrix = WorldMatrix(document, parents, root);
                var model = document.Meshes[document.Nodes[root].MeshIndex!.Value].Primitives
                    .SelectMany(static primitive => primitive.Vertices).Select(static vertex => vertex.Position)
                    .Distinct().ToList();
                Inside += Contained(model.Select(position => Transform(matrix, position)), lo, hi) ? 1 : 0;
                InsideQuarterUnit += Contained(model.Select(position => Transform(matrix, position * 4f)), lo, hi) ? 1 : 0;
                if (caster is not null)
                {
                    Face(caster, entry, scale, model);
                }
            }

            MostPlaced = Math.Max(MostPlaced, placed);
        }

        public string Outcomes()
        {
            return string.Join(", ", _outcomes.Select(static pair => string.Create(CultureInfo.InvariantCulture,
                $"{pair.Key} {pair.Value}")));
        }

        public string Poses()
        {
            return string.Join(", ", _poses.Select(static pair => string.Create(CultureInfo.InvariantCulture,
                $"{pair.Key} {pair.Value}")));
        }

        public string RestSlots()
        {
            return string.Join(", ", _slots.Select(static pair => string.Create(CultureInfo.InvariantCulture,
                $"{pair.Key}: {pair.Value}")));
        }

        public string Weapons()
        {
            return Join(WeaponOutcomes);
        }

        public string StanceWeapons()
        {
            return Join(StanceWeaponOutcomes);
        }

        public string LaterDrawn()
        {
            return Join(LaterDrawnByLevel);
        }

        public string LaterDrawnWeapons()
        {
            return string.Join(", ", _laterDrawnWeapons.Select(static pair => string.Create(CultureInfo.InvariantCulture,
                $"{pair.Key} x{pair.Value}")));
        }

        private static string Join(SortedDictionary<string, int> counts)
        {
            return string.Join(", ", counts.Select(static pair => string.Create(CultureInfo.InvariantCulture,
                $"{pair.Key} {pair.Value}")));
        }

        /// <summary>One placed actor's pose, rest slot and set, read by column name (slice S9c).</summary>
        private void CountPose(JsonArray entry, List<string> columns)
        {
            JsonNode? Column(string name) => entry[columns.IndexOf(name)];
            var pose = Column("pose")!.GetValue<string>();
            _poses[pose] = _poses.GetValueOrDefault(pose) + 1;
            if (Column("slot") is { } slot)
            {
                var value = slot.GetValue<int>();
                _slots[value] = _slots.GetValueOrDefault(value) + 1;
            }

            SetOne += Column("set") is { } set && set.GetValue<int>() == 1 ? 1 : 0;
        }

        /// <summary>
        ///     One placed actor's spawned weapons (bmt.bos.level.actor-weapon/3): the stance weapon from the weapon columns
        ///     ("none" when it spawns none), then each later one from <c>laterWeapons</c>, read by column name.
        /// </summary>
        private void CountWeapons(JsonArray entry, List<string> columns, List<string> laterColumns, string level)
        {
            var stance = entry[columns.IndexOf("weaponOutcome")]?.GetValue<string>() ?? "none";
            WeaponOutcomes[stance] = WeaponOutcomes.GetValueOrDefault(stance) + 1;
            StanceWeaponOutcomes[stance] = StanceWeaponOutcomes.GetValueOrDefault(stance) + 1;
            if (entry[columns.IndexOf("laterWeapons")] is not JsonArray later)
            {
                return;
            }

            foreach (var item in later)
            {
                var weapon = item!.AsArray();
                var outcome = weapon[laterColumns.IndexOf("weaponOutcome")]!.GetValue<string>();
                WeaponOutcomes[outcome] = WeaponOutcomes.GetValueOrDefault(outcome) + 1;
                if (outcome != "Drawn")
                {
                    continue;
                }

                LaterDrawnByLevel[level] = LaterDrawnByLevel.GetValueOrDefault(level) + 1;
                var key = string.Create(CultureInfo.InvariantCulture,
                    $"{weapon[laterColumns.IndexOf("weapon")]!.GetValue<string>()} hardpoint " +
                    $"{weapon[laterColumns.IndexOf("hardpoint")]!.GetValue<int>()} bone " +
                    $"{weapon[laterColumns.IndexOf("hardpointBone")]!.GetValue<int>()}");
                _laterDrawnWeapons[key] = _laterDrawnWeapons.GetValueOrDefault(key) + 1;
            }
        }

        /// <summary>
        ///     The facing control of one placed actor (see the class remarks): its headings written out here, not taken
        ///     from the production matrix: code (cos a, sin a), flip (cos a, -sin a), no quarter turn (sin a, -cos a), half
        ///     turn (-cos a, -sin a), a = 2 pi angle / 65536.
        /// </summary>
        private void Face(RayCaster caster, JsonArray entry, float scale, List<Vector3> model)
        {
            var angle = entry[8]!.GetValue<int>();
            var position = entry[10]!.AsArray();
            var low = model.Min(static p => p.Z);
            var high = model.Max(static p => p.Z);
            var origin = (position[0]!.GetValue<double>(), position[1]!.GetValue<double>(),
                position[2]!.GetValue<double>() + scale * (low + high) / 2.0);
            var a = 2.0 * Math.PI * angle / 65536.0;
            var (sin, cos) = Math.SinCos(a);
            var code = (cos, sin);
            var free = MeanFree(caster, origin, code);
            foreach (var (name, rival) in new[]
                     {
                         ("flip", (cos, -sin)), ("no quarter turn", (sin, -cos)), ("half turn", (-cos, -sin))
                     })
            {
                if (AngleBetween(code, rival) < 22.5)
                {
                    continue;
                }

                var other = MeanFree(caster, origin, rival);
                var (turned, wins, losses) = Facings[name];
                Facings[name] = (turned + 1, wins + (free > other + 1.0 ? 1 : 0), losses + (other > free + 1.0 ? 1 : 0));
            }
        }

        private static double MeanFree(RayCaster caster, (double X, double Y, double Z) origin,
            (double X, double Y) heading)
        {
            var sum = 0.0;
            foreach (var degrees in Fan)
            {
                var (s, c) = Math.SinCos(degrees * Math.PI / 180.0);
                sum += caster.Free(origin, (heading.X * c - heading.Y * s, heading.X * s + heading.Y * c));
            }

            return sum / Fan.Length;
        }

        private static double AngleBetween((double X, double Y) a, (double X, double Y) b)
        {
            var dot = Math.Clamp(a.X * b.X + a.Y * b.Y, -1.0, 1.0);
            return Math.Acos(dot) * 180.0 / Math.PI;
        }

        /// <summary>Every drawn world element's triangles in the level frame, as nine doubles each.</summary>
        private static List<double[]> WorldTriangles(ModelDocument document, Dictionary<int, int> parents)
        {
            var triangles = new List<double[]>();
            for (var i = 0; i < document.Nodes.Count; i++)
            {
                var node = document.Nodes[i];
                if (!node.Name.StartsWith("element:", StringComparison.Ordinal) || node.MeshIndex is not { } mesh)
                {
                    continue;
                }

                var matrix = WorldMatrix(document, parents, i);
                foreach (var primitive in document.Meshes[mesh].Primitives)
                {
                    var corners = primitive.Vertices.Select(vertex => Transform(matrix, vertex.Position)).ToList();
                    for (var t = 0; t + 2 < primitive.Indices.Count; t += 3)
                    {
                        var (a, b, c) = (corners[primitive.Indices[t]], corners[primitive.Indices[t + 1]],
                            corners[primitive.Indices[t + 2]]);
                        triangles.Add([a.X, a.Y, a.Z, b.X, b.Y, b.Z, c.X, c.Y, c.Z]);
                    }
                }
            }

            return triangles;
        }

        /// <summary>The union of every element's stored box (the element rows' bounds, as stored floats).</summary>
        private static ((double X, double Y, double Z) Lo, (double X, double Y, double Z) Hi) Extent(ModelDocument document)
        {
            double[] lo = [double.MaxValue, double.MaxValue, double.MaxValue];
            double[] hi = [double.MinValue, double.MinValue, double.MinValue];
            foreach (var element in Rows(document, BosLevelSceneNativeState.ElementsKind)
                         .SelectMany(static row => row["elements"]!.AsArray()))
            {
                var min = element![12]!.AsArray();
                var max = element[13]!.AsArray();
                for (var k = 0; k < 3; k++)
                {
                    lo[k] = Math.Min(lo[k], min[k]!.GetValue<float>());
                    hi[k] = Math.Max(hi[k], max[k]!.GetValue<float>());
                }
            }

            return ((lo[0], lo[1], lo[2]), (hi[0], hi[1], hi[2]));
        }

        private static bool Contained(IEnumerable<(double X, double Y, double Z)> points,
            (double X, double Y, double Z) lo, (double X, double Y, double Z) hi)
        {
            return points.All(p => p.X >= lo.X - Slack && p.X <= hi.X + Slack && p.Y >= lo.Y - Slack &&
                                   p.Y <= hi.Y + Slack && p.Z >= lo.Z - Slack && p.Z <= hi.Z + Slack);
        }

        /// <summary>A row-vector transform evaluated in double from its float entries: M11 x + M21 y + M31 z + M41, ...</summary>
        private static (double X, double Y, double Z) Transform(Matrix4x4 m, Vector3 v)
        {
            double x = v.X, y = v.Y, z = v.Z;
            return ((double)m.M11 * x + (double)m.M21 * y + (double)m.M31 * z + m.M41,
                (double)m.M12 * x + (double)m.M22 * y + (double)m.M32 * z + m.M42,
                (double)m.M13 * x + (double)m.M23 * y + (double)m.M33 * z + m.M43);
        }

        private static Dictionary<int, int> Parents(ModelDocument document)
        {
            var parents = new Dictionary<int, int>();
            for (var i = 0; i < document.Nodes.Count; i++)
            {
                foreach (var child in document.Nodes[i].Children)
                {
                    parents[child] = i;
                }
            }

            return parents;
        }

        private static Matrix4x4 WorldMatrix(ModelDocument document, Dictionary<int, int> parents, int index)
        {
            var matrix = document.Nodes[index].LocalTransform;
            for (var at = index; parents.TryGetValue(at, out var parent); at = parent)
            {
                matrix *= document.Nodes[parent].LocalTransform;
            }

            return matrix;
        }

        private static IEnumerable<JsonObject> Rows(ModelDocument document, string kind)
        {
            return document.NativeStates.Where(row => row.Kind == kind)
                .Select(static row => JsonNode.Parse(row.PayloadJson)!.AsObject());
        }
    }

    /// <summary>
    ///     World triangles bucketed into 128-unit columns; a horizontal ray's free distance is the nearest
    ///     Moller-Trumbore hit among the triangles of the columns its 600-unit segment's box covers, or 600.
    /// </summary>
    private sealed class RayCaster
    {
        private readonly Dictionary<(long X, long Y), List<int>> _cells = new();
        private readonly List<double[]> _triangles;

        public RayCaster(List<double[]> triangles)
        {
            _triangles = triangles;
            for (var i = 0; i < triangles.Count; i++)
            {
                var t = triangles[i];
                var x0 = (long)Math.Floor(Math.Min(t[0], Math.Min(t[3], t[6])) / Cell);
                var x1 = (long)Math.Floor(Math.Max(t[0], Math.Max(t[3], t[6])) / Cell);
                var y0 = (long)Math.Floor(Math.Min(t[1], Math.Min(t[4], t[7])) / Cell);
                var y1 = (long)Math.Floor(Math.Max(t[1], Math.Max(t[4], t[7])) / Cell);
                for (var cx = x0; cx <= x1; cx++)
                {
                    for (var cy = y0; cy <= y1; cy++)
                    {
                        if (!_cells.TryGetValue((cx, cy), out var list))
                        {
                            list = [];
                            _cells.Add((cx, cy), list);
                        }

                        list.Add(i);
                    }
                }
            }
        }

        public double Free((double X, double Y, double Z) o, (double X, double Y) d)
        {
            var endX = o.X + d.X * Range;
            var endY = o.Y + d.Y * Range;
            var seen = new HashSet<int>();
            var best = Range;
            var firstX = (long)Math.Floor(Math.Min(o.X, endX) / Cell);
            var lastX = (long)Math.Floor(Math.Max(o.X, endX) / Cell);
            var firstY = (long)Math.Floor(Math.Min(o.Y, endY) / Cell);
            var lastY = (long)Math.Floor(Math.Max(o.Y, endY) / Cell);
            for (var cx = firstX; cx <= lastX; cx++)
            {
                for (var cy = firstY; cy <= lastY; cy++)
                {
                    if (!_cells.TryGetValue((cx, cy), out var list))
                    {
                        continue;
                    }

                    foreach (var index in list)
                    {
                        if (seen.Add(index) && Hit(_triangles[index], o, d) is { } distance && distance < best)
                        {
                            best = distance;
                        }
                    }
                }
            }

            return best;
        }

        /// <summary>The ray's distance to the triangle (direction (dx, dy, 0), unit length), or null.</summary>
        private static double? Hit(double[] t, (double X, double Y, double Z) o, (double X, double Y) d)
        {
            double e1x = t[3] - t[0], e1y = t[4] - t[1], e1z = t[5] - t[2];
            double e2x = t[6] - t[0], e2y = t[7] - t[1], e2z = t[8] - t[2];
            // p = d x e2, with d = (dx, dy, 0).
            double px = d.Y * e2z, py = -d.X * e2z, pz = d.X * e2y - d.Y * e2x;
            var det = e1x * px + e1y * py + e1z * pz;
            if (Math.Abs(det) <= 1e-9)
            {
                return null;
            }

            var inv = 1.0 / det;
            double sx = o.X - t[0], sy = o.Y - t[1], sz = o.Z - t[2];
            var u = (sx * px + sy * py + sz * pz) * inv;
            if (u < 0.0 || u > 1.0)
            {
                return null;
            }

            // q = s x e1.
            double qx = sy * e1z - sz * e1y, qy = sz * e1x - sx * e1z, qz = sx * e1y - sy * e1x;
            var v = (d.X * qx + d.Y * qy) * inv;
            if (v < 0.0 || u + v > 1.0)
            {
                return null;
            }

            var distance = (e2x * qx + e2y * qy + e2z * qz) * inv;
            return distance > 1e-6 && distance < Range ? distance : null;
        }
    }
}
