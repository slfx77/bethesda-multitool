using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using BethesdaMultitool.Core.Worlds.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Shadowkey;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Shadowkey script state on the retail application directory
///     (docs/formats/shadowkey-6r51-script-state-20261028.md), against figures derived OUTSIDE BMT: the binding verifier's
///     own readers and table (<c>TestOutput/shadowkey-script-state-20261027/verify/vsk.py</c>,
///     <c>verify/out/v05_census.txt</c>, <c>v05_placements.tsv</c>, <c>v06_arrivals.tsv</c>) through the design's
///     <c>design/pins.py</c> (the digests), <c>stage/pins_frames.py</c> (the frame keys, review D-8),
///     <c>review/design/eye_clearance.py</c> (the eye's sign, review D-11) and <c>stage/exit_frame_pins.py</c> (the exit
///     frame).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ShadowkeyScriptStateRetailTests
{
    /// <summary>
    ///     Per zone: the scene's instances (the zone geometry, every created resolved row and every drawn effect of the
    ///     level script's Init), its distinct model keys (the zone's, one per (slot, skin, frame) and one per billboard
    ///     key) and the SHA-256 over int32 little-endian (row, slot, skin, s16 scale, the Init's SetName id or -1) of every
    ///     created resolved row in <c>.ent</c> order (review D-13: the Init's id, not the state's default 14). The digest
    ///     covers the placements' script state only, so the effects do not move it.
    /// </summary>
    private static readonly (string Zone, int Instances, int Keys, string Digest)[] Zones =
    [
        ("azra", 281, 33, "3d14a63fd6a49b48e1b0297a779e52c77b3f03b196085fc13c167c34379315f2"),
        ("broken1", 277, 34, "6bf0eb0626f021095f614af3637e369116b45a453af7aea090386b842b622d12"),
        ("broken2", 161, 22, "20dcee9b610a8185ff5aa3bfb93171724e62ac5eee415f8ee1ec1622ba4b753f"),
        // Run confirms: 445 = 437 + 8 effect instances (m1.txt M1C|crypt1|1 to 8); 69 = 64 + 5 billboard keys, the five
        // distinct (hw, hh) of m4.txt M4|crypt1|1 to 8 at slot 181, blend 2. No measure file holds the totals.
        ("crypt1", 445, 69, "fb2fb4ee4353e2e4f8ecfe876178d08525c5150392e05c3f3add736573a6a839"),
        ("crypt2", 291, 27, "614010583ac830867800531a4e00b34989e5b4ad0e0975b333e552bad09edb7c"),
        ("crypt3", 128, 25, "b952eebb01b485a37a89dfa4d19dd75c8ef69f191bd1e4cda9f92f1e72a42225"),
        ("delfhide", 759, 52, "c6df39bac10d5abb97e2df55f3bb86b1758a09c5b8892d8250caa706aca840db"),
        ("drgnfld", 320, 26, "1f800e72747097e761e565dcfa5e5f19d04995a195d03d8ba6b4b690376c901c"),
        ("dstar_e", 714, 55, "25c55c4fea788bee8bd726d47ba2470745e2f739bd26d6d077dd65afc588201e"),
        ("dstar_w", 1044, 64, "2997929bc53462aa50ea1e511cc3aed84bd64efdced5a1f7d7434fd62380416e"),
        ("erthcave", 236, 23, "dbb175a1aea9560a78ddfcd7cf1b1b9348ca73319a108e90c8fe99cf0dad3002"),
        ("fearfrst", 220, 18, "af80598d264654e74e83196658ef89820a9adac5830708806e6c4723dd5240d9"),
        ("ffarena", 40, 11, "e5f6f06aa04afabcafc81bb4bc9a055a83dbe476fa15b3b03c0a9fc8c1c5e599"),
        ("ghstpass", 314, 24, "fa731167f647a802a751d7af0b305510c899181b0fb48b2d4e86d7452e271847"),
        ("glaciercrawl", 209, 23, "a0ef9d6147688518f70bc41eda556a0699a6bb71ade3a0bb1d3a6ad61262835b"),
        ("lakvan", 754, 46, "cb0214ee6daec8733c0d63846c99ae563d94236bc5f72bb2e33347a160aa35d2"),
        ("lothcav", 374, 26, "e50ac738e307f1c98a55881d8ad606e5e298546a8fa1aa433250f13374034985"),
        ("raiders", 1071, 50, "de91799188d2cad42e8d8ddeb93631646f49b48cb00f2c006aed7494e79d5b1a"),
        ("snowline", 107, 24, "f6e2d98aa313385ba5961c1d6e2b039e5e9973ee42988173c08128cfabb98856"),
        ("stouttp", 80, 17, "85384fadd9fe81d9fcfcb14d0b4694edb4cca1757eeabcca25fab4ea60ba910f"),
        // Run confirms: 425 = 420 + 5 effect instances (m1.txt M1C|twilite|1 to 5); 47 = 43 + 4 billboard keys, the four
        // distinct (hw, hh) of m4.txt M4|twilite|1 to 5 at slot 193, blend 2.
        ("twilite", 425, 47, "ee5fa8b490e46b6476d1f5d3d47bdcfbdfcdbcfbd66b582d69d4de9ce47f0e0f")
    ];

    /// <summary>The arrivals into each zone (R14).</summary>
    private static readonly (string Zone, int Count)[] ArrivalsPerZone =
    [
        ("azra", 5), ("broken1", 3), ("broken2", 2), ("crypt1", 2), ("crypt2", 2), ("crypt3", 1), ("delfhide", 1),
        ("drgnfld", 5), ("dstar_e", 1), ("dstar_w", 2), ("erthcave", 1), ("fearfrst", 3), ("ffarena", 1), ("ghstpass", 6),
        ("glaciercrawl", 1), ("lakvan", 2), ("lothcav", 1), ("raiders", 1), ("snowline", 5), ("stouttp", 3), ("twilite", 1)
    ];

    /// <summary>azra's five arrivals by source, in (source path ordinal, line) order, with their feet and yaw.</summary>
    private static readonly (string Source, int Line, int X, int Y, int Z, int Yaw)[] AzraArrivals =
    [
        ("crypt2.s", 192, 23_886, 4_506, -2_816, 15_445),
        ("delfhide.s", 125, 6_417, 27_963, -7_686, -9_108),
        ("erthcave.s", 100, 27_819, 25_008, -7_560, -32_263),
        ("ghstpass.s", 68, 15_834, 29_338, -7_682, 32_691),
        ("lothcav.s", 134, 15_416, 30_336, -7_664, 4_679)
    ];

    /// <summary>
    ///     The census (verify/out/v05_census.txt): 8,216 created rows, 2,443 loading a script (508 files), 5 naming the
    ///     absent teleporter.s; SetSkin on 1,384 rows, 904 nonzero, 0 past the record's skins; SetScale 122 literal (96
    ///     differing from the .ent), 35 not literal; SetModel on twilite rows 47 and 279, both the slot already drawn;
    ///     SetName on 1,849 rows, 172 ids, all below 4,082, and 594 loaded rows without one; ShowEntity(false) hiding lothcav
    ///     rows 46 and 190; one loaded script tolerated (crypt2\pedestal_entity.s).
    /// </summary>
    [Fact]
    public async Task TheCensus_MatchesTheVerifier()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var states = new List<(string Zone, ShadowkeyPlacementState State, ShadowkeyEntity Row, int? EntitySlot)>();
        foreach (var entry in catalog.Entries)
        {
            var map = await source.LoadMapAsync(entry, token);
            Assert.NotNull(map);
            for (var i = 0; i < map.State.Placements.Count; i++)
            {
                states.Add((map.Zone.Key, map.State.Placements[i], map.Zone.Placements[i],
                    map.Zone.Resolutions[i].Entity?.ModelIndex));
            }
        }

        var created = states.Where(static s => s.State.IsCreated).ToList();
        var loaded = created.Where(static s => s.State.ScriptStatus == ShadowkeyScriptStatus.Loaded).ToList();
        Assert.Equal(8_216, created.Count);
        Assert.Equal(2_443, loaded.Count);
        Assert.Equal(508, loaded.Select(static s => s.State.ScriptPath).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(5, created.Count(static s => s.State.ScriptStatus == ShadowkeyScriptStatus.Absent));
        Assert.All(created.Where(static s => s.State.ScriptStatus == ShadowkeyScriptStatus.Absent),
            static s => Assert.Equal("teleporter.s", s.State.ScriptPath));
        Assert.Equal(0, created.Count(static s => s.State.ScriptStatus == ShadowkeyScriptStatus.Unparsed));

        var skins = loaded.Where(static s => s.State.Init!.Skin is not null).ToList();
        Assert.Equal(1_384, skins.Count);
        Assert.Equal(904, skins.Count(static s => s.State.Init!.Skin != 0));
        Assert.Equal(0, skins.Count(static s => s.State.Skin != s.State.Init!.Skin));
        var scales = loaded.Where(static s => s.State.Init!.Scale is not null).ToList();
        Assert.Equal(122, scales.Count);
        Assert.Equal(96, scales.Count(static s => s.State.Init!.Scale != unchecked((short)s.Row.RawScale)));
        Assert.Equal(35, loaded.Count(static s => s.State.Init!.ScaleExpression is not null));
        var models = loaded.Where(static s => s.State.Init!.Model is not null).ToList();
        Assert.Equal(new[] { ("twilite", 47), ("twilite", 279) }, models.Select(static s => (s.Zone, s.State.Index)));
        Assert.All(models, static s => Assert.Equal(s.EntitySlot, s.State.Slot));
        var names = loaded.Where(static s => s.State.Init!.NameId is not null).ToList();
        Assert.Equal(1_849, names.Count);
        Assert.Equal(172, names.Select(static s => s.State.NameId).Distinct().Count());
        Assert.All(names, static s => Assert.NotNull(s.State.Name));
        Assert.Equal(594, loaded.Count - names.Count);
        Assert.Equal(new[] { ("lothcav", 46), ("lothcav", 190) },
            created.Where(static s => s.State.Hidden).Select(static s => (s.Zone, s.State.Index)));
    }

    /// <summary>
    ///     Every zone's scene: its instance count, its distinct model keys (delfhide's four Init PlayAnimation(8) rows add
    ///     the frame-116 keys of slots 22 and 23, review D-8; the ten PlayAnimation(0) rows start at frame 0; crypt1's 8
    ///     and twilite's 5 effects add one instance each and one key per distinct billboard) and the digest of its rows'
    ///     state; totals 8,250 instances and 716 keys. Every instance id is unique and the zone geometry first.
    /// </summary>
    [Fact]
    public async Task EveryZone_PlacesOneInstancePerCreatedRow_WithItsState()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        int instances = 0, keys = 0;
        foreach (var (zone, expectedInstances, expectedKeys, digest) in Zones)
        {
            Assert.True(catalog.TryGetEntry("shadowkey/zone/" + zone, out var entry), zone);
            var scene = await source.LoadSceneAsync(entry, token);
            Assert.NotNull(scene);
            var document = scene.Document;
            Assert.Equal(ShadowkeyWorldLegend.GeometryElement, document.Instances[0].Id);
            Assert.Equal((zone, expectedInstances), (zone, document.Instances.Count));
            Assert.Equal(document.Instances.Count, document.Instances.Select(static i => i.Id).Distinct().Count());
            Assert.Equal((zone, expectedKeys), (zone, document.Instances.Select(static i => i.ModelKey).Distinct().Count()));
            Assert.Equal(digest, Digest(scene.State));
            instances += document.Instances.Count;
            keys += expectedKeys;
        }

        // Run confirms: 8,250 = 8,237 + 13 effect instances (m1.txt M1T|...|initCreateEffectCalls=13); 716 = 707 + 5 + 4
        // billboard keys (m4.txt, the distinct (hw, hh) of crypt1 and twilite).
        Assert.Equal(8_250, instances);
        Assert.Equal(716, keys);
    }

    /// <summary>
    ///     The eye's sign (review D-11, review/design/eye_clearance.py): feet + 650 lies between the cell's highest floor
    ///     corner and its lowest ceiling corner for 42 of the 42 start rows and 47 of the 49 arrivals (the two whose eye
    ///     passes the ceiling are broken1.s:237 and broken1\to_bw2.s:13, feet 512 under a ceiling of 1,024); feet - 650
    ///     gives 2 and 1.
    /// </summary>
    [Fact]
    public async Task TheEye_StandsAboveTheFeet()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        int starts = 0, startsUp = 0, startsDown = 0, arrivals = 0, arrivalsUp = 0, arrivalsDown = 0;
        var misses = new List<string>();
        foreach (var entry in catalog.Entries)
        {
            var map = await source.LoadMapAsync(entry, token);
            Assert.NotNull(map);
            foreach (var row in map.Zone.Placements.Where(static row => row.EntityId == 1))
            {
                starts++;
                startsUp += Between(map.Zone, row.RawX, row.RawY, unchecked((short)row.RawZ) + 650) ? 1 : 0;
                startsDown += Between(map.Zone, row.RawX, row.RawY, unchecked((short)row.RawZ) - 650) ? 1 : 0;
            }

            foreach (var arrival in map.State.Arrivals)
            {
                arrivals++;
                if (Between(map.Zone, arrival.X, arrival.Y, arrival.Z + 650))
                {
                    arrivalsUp++;
                }
                else
                {
                    misses.Add(arrival.SourceScript + ":" + arrival.Line);
                }

                arrivalsDown += Between(map.Zone, arrival.X, arrival.Y, arrival.Z - 650) ? 1 : 0;
            }
        }

        Assert.Equal((42, 42, 2), (starts, startsUp, startsDown));
        Assert.Equal((49, 47, 1), (arrivals, arrivalsUp, arrivalsDown));
        Assert.Equal(new[] { @"broken1.s:237", @"broken1\to_bw2.s:13" }, misses.Order(StringComparer.Ordinal));
    }

    /// <summary>
    ///     The arrivals (R14): 49 into the 21 zones with the per-zone counts, 43 distinct (zone, pose), every one on an
    ///     open cell of its destination, 16 after a Level load and 33 after a receiver-less one (review D-2), pitch and roll
    ///     0 on all 49; azra's five by source with their feet and yaw.
    /// </summary>
    [Fact]
    public async Task TheArrivals_AreTheVerifiers()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var all = new List<(string Zone, ShadowkeyArrival Arrival, bool Open)>();
        foreach (var entry in catalog.Entries)
        {
            var map = await source.LoadMapAsync(entry, token);
            Assert.NotNull(map);
            var grid = map.Zone.Map!;
            foreach (var arrival in map.State.Arrivals)
            {
                var column = arrival.X >> 8;
                var row = arrival.Y >> 8;
                var open = column >= 0 && row >= 0 && column < grid.Width && row < grid.Height &&
                           !grid.IsBlocked(column, row);
                all.Add((map.Zone.Key, arrival, open));
            }
        }

        Assert.Equal(49, all.Count);
        Assert.Equal(ArrivalsPerZone, all.GroupBy(static a => a.Zone).Select(static g => (g.Key, g.Count()))
            .OrderBy(static g => g.Key, StringComparer.Ordinal));
        Assert.Equal(43, all.Select(static a => (a.Zone, a.Arrival.X, a.Arrival.Y, a.Arrival.Z, a.Arrival.Pitch,
            a.Arrival.Yaw, a.Arrival.Roll)).Distinct().Count());
        Assert.All(all, static a => Assert.True(a.Open, a.Arrival.SourceScript + ":" + a.Arrival.Line));
        Assert.Equal(16, all.Count(static a => a.Arrival.LoadReceiver == "Level"));
        Assert.Equal(33, all.Count(static a => a.Arrival.LoadReceiver.Length == 0));
        Assert.All(all, static a => Assert.Equal((0, 0), (a.Arrival.Pitch, a.Arrival.Roll)));
        Assert.Equal(AzraArrivals, all.Where(static a => a.Zone == "azra").Select(static a =>
            (a.Arrival.SourceScript, a.Arrival.Line, a.Arrival.X, a.Arrival.Y, (int)a.Arrival.Z, a.Arrival.Yaw)));
    }

    /// <summary>
    ///     The exits (R15, R16): the 256 trigger rectangles in the game's frame, none empty, none outside its grid; 62
    ///     (rectangle, load) pairs over 42 EnterZone loads that set an arrival, 41 labels exact and one only without case
    ///     (lothcav's "exit" against its row "Exit"); over the 47 arrivals whose source zone has an exit into the
    ///     destination, the arrival's exact point lies a median 1.58 tiles from that exit's rectangle area (34 within 3)
    ///     as the engine tests it, 91.87 (6 within 3) as the stored rows read inclusive and unflipped (the staging run's
    ///     metric, stage/exit_frame_pins.py). The verifier's confirmed control measures cell to nearest cell over the 46
    ///     arrivals its own matching pairs: 2.1 against 92.7 (verify/out/v09_exit_frame.txt); only the definition differs.
    /// </summary>
    [Fact]
    public async Task TheExits_FollowTheGamesFrame()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        int rectangles = 0, empty = 0, outside = 0, pairs = 0;
        var loads = new HashSet<(string Zone, int Line)>();
        var folded = new List<string>();
        var game = new List<double>();
        var former = new List<double>();
        var exits = new Dictionary<string, List<(string Destination, ShadowkeyTriggerZone Trigger)>>(StringComparer.Ordinal);
        var maps = new List<ShadowkeyWorldMapResult>();
        foreach (var entry in catalog.Entries)
        {
            var map = await source.LoadMapAsync(entry, token);
            Assert.NotNull(map);
            maps.Add(map);
            var grid = map.Zone.Map!;
            foreach (var trigger in map.Zone.Triggers)
            {
                rectangles++;
                if (ShadowkeyWorldFrame.TriggerBounds(trigger, grid.Height) is not { } box)
                {
                    empty++;
                    continue;
                }

                outside += box.X < 0 || box.Y < -256.0 * grid.Height || box.X + box.Width > 256.0 * grid.Width ||
                           box.Y + box.Height > 0
                    ? 1
                    : 0;
            }

            foreach (var exit in map.State.Exits)
            {
                pairs++;
                loads.Add((map.Zone.Key, exit.Load.Line));
                if (exit.Match == ShadowkeyLabelMatch.CaseFoldedOnly)
                {
                    folded.Add(map.Zone.Key + ":" + exit.Load.Line);
                }

                exits.TryAdd(map.Zone.Key, []);
                exits[map.Zone.Key].Add((ShadowkeyWorldIds.Key(exit.Load.Destination), map.Zone.Triggers[exit.TriggerIndex]));
            }
        }

        foreach (var map in maps)
        {
            var height = map.Zone.Map!.Height;
            foreach (var arrival in map.State.Arrivals)
            {
                var segment = arrival.SourceScript.Split('\\', '/')[0];
                var from = ShadowkeyWorldIds.Key(segment.EndsWith(".s", StringComparison.OrdinalIgnoreCase) ? segment[..^2] : segment);
                // The return exit: in the destination's own grid, the exit whose load names the source zone.
                var candidates = exits.GetValueOrDefault(map.Zone.Key)?.Where(e => e.Destination == from)
                    .Select(static e => e.Trigger).ToList() ?? new List<ShadowkeyTriggerZone>();
                if (candidates.Count == 0)
                {
                    continue;
                }

                double x = arrival.X / 256.0, y = arrival.Y / 256.0;
                game.Add(candidates.Min(t => Distance(x, y, t.X0, t.X1, height - t.Y1, height - t.Y0)));
                former.Add(candidates.Min(t => Distance(x, y, t.X0, t.X1 + 1, t.Y0, t.Y1 + 1)));
            }
        }

        Assert.Equal((256, 0, 0), (rectangles, empty, outside));
        Assert.Equal(62, pairs);
        Assert.Equal(42, loads.Count);
        Assert.Equal(new[] { "lothcav:133" }, folded);
        Assert.Equal(47, game.Count);
        Assert.InRange(Median(game), 1.58, 1.59);
        Assert.Equal(34, game.Count(static d => d <= 3));
        Assert.InRange(Median(former), 91.86, 91.88);
        Assert.Equal(6, former.Count(static d => d <= 3));
    }

    /// <summary>
    ///     The labels (owner card 2026-10-28, choice 5): over every zone's placement markers, the 1,849 rows whose Init calls
    ///     SetName (the census's predicate, <see cref="TheCensus_MatchesTheVerifier" />) read "&lt;in-game name&gt;
    ///     (&lt;script stem&gt;)", or the name alone when the stem repeats it ignoring case (or is empty), whenever the id is
    ///     not 14 ("Unnamed") and the name is not empty; the others (SetName(14), an empty name) do not start with their
    ///     name and " (". The expected text is built here with this test's own split (<see cref="SplitScript" />), never
    ///     through ShadowkeyWorldMarkers, so a fault the helper and the assertion share cannot pass. The other figures are
    ///     printed, not pinned (Open until run): rows showing both names, an equal stem, an empty stem, SetName(14), an
    ///     empty name; in-game names two or more such rows of one zone share (groups, rows) and how many of those rows
    ///     still share their whole label with another marker of the zone; the stems two folders of one zone hold, and
    ///     the stems spelled in two cases.
    /// </summary>
    [Fact]
    public async Task TheLabels_NameTheScriptBesideTheInGameName()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        int named = 0, both = 0, equal = 0, emptyStem = 0, others = 0, defaultName = 0, emptyName = 0;
        int sharedGroups = 0, sharedRows = 0, stillShared = 0, folderStems = 0, caseVariants = 0;
        foreach (var entry in catalog.Entries)
        {
            var map = await source.LoadMapAsync(entry, token);
            Assert.NotNull(map);
            var markers = map.Document.Layers
                .Single(static layer => layer.Id == ShadowkeyWorldMapBuilder.PlacementsLayerId).Markers;
            Assert.Equal(map.Zone.Placements.Count, markers.Count);
            var labelCounts = markers.GroupBy(static item => item.Label, StringComparer.Ordinal)
                .ToDictionary(static labels => labels.Key, static labels => labels.Count(), StringComparer.Ordinal);
            var shown = new List<(string Name, string Label, string Stem, string Folder)>();
            for (var i = 0; i < map.State.Placements.Count; i++)
            {
                var state = map.State.Placements[i];
                if (!state.IsNamed)
                {
                    continue;
                }

                var marker = markers[i];
                Assert.Equal(ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.PlacementFamily, i), marker.Id);
                named++;
                var name = state.Name ?? string.Empty;
                var (folder, stem) = SplitScript(map.Zone.Placements[i].Script);
                if (state.NameId != ShadowkeyPlacementState.DefaultNameId && name.Length > 0)
                {
                    var alone = stem.Length == 0 || string.Equals(stem, name, StringComparison.OrdinalIgnoreCase);
                    Assert.Equal(alone ? name : name + " (" + stem + ")", marker.Label);
                    shown.Add((name, marker.Label, stem, folder));
                    if (stem.Length == 0)
                    {
                        emptyStem++;
                    }
                    else if (alone)
                    {
                        equal++;
                    }
                    else
                    {
                        both++;
                    }

                    continue;
                }

                others++;
                defaultName += state.NameId == ShadowkeyPlacementState.DefaultNameId ? 1 : 0;
                emptyName += name.Length == 0 ? 1 : 0;
                if (name.Length > 0)
                {
                    Assert.False(marker.Label.StartsWith(name + " (", StringComparison.Ordinal), marker.Label);
                }
            }

            foreach (var group in shown.GroupBy(static row => row.Name, StringComparer.Ordinal)
                         .Where(static rows => rows.Count() > 1))
            {
                sharedGroups++;
                sharedRows += group.Count();
                stillShared += group.Count(row => labelCounts[row.Label] > 1);
            }

            foreach (var group in shown.Where(static row => row.Stem.Length > 0)
                         .GroupBy(static row => row.Stem, StringComparer.OrdinalIgnoreCase))
            {
                folderStems += group.Select(static row => row.Folder).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1
                    ? 1
                    : 0;
                caseVariants += group.Select(static row => row.Stem).Distinct(StringComparer.Ordinal).Count() > 1 ? 1 : 0;
            }
        }

        Assert.Equal(1_849, named);
        Assert.Equal(named, both + equal + emptyStem + others);
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"SetName rows {named}: both names {both}, equal stem {equal}, empty stem {emptyStem}, SetName(14) " +
            $"{defaultName}, empty name {emptyName}; shared in-game names {sharedGroups} groups, {sharedRows} rows, " +
            $"{stillShared} still sharing the whole label; stems in two folders {folderStems}, stems in two cases " +
            $"{caseVariants}"));
    }

    /// <summary>The state digest of a zone (see <see cref="Zones" />).</summary>
    private static string Digest(ShadowkeyWorldZoneState state)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> record = stackalloc byte[20];
        foreach (var placement in state.Placements.Where(static p => p.IsComposed))
        {
            BinaryPrimitives.WriteInt32LittleEndian(record, placement.Index);
            BinaryPrimitives.WriteInt32LittleEndian(record[4..], placement.Slot!.Value);
            BinaryPrimitives.WriteInt32LittleEndian(record[8..], placement.Skin);
            BinaryPrimitives.WriteInt32LittleEndian(record[12..], placement.RawScale);
            BinaryPrimitives.WriteInt32LittleEndian(record[16..], placement.Init?.NameId is { } id ? id : -1);
            hash.AppendData(record);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>
    ///     This test's own split of a script field (never <see cref="ShadowkeyWorldMarkers.ScriptStem" />): the folder
    ///     through its last <c>\</c> or <c>/</c>, and the rest without <c>.s</c> in either case when more than two
    ///     characters remain, not case-folded.
    /// </summary>
    private static (string Folder, string Stem) SplitScript(string field)
    {
        var start = 0;
        for (var i = 0; i < field.Length; i++)
        {
            if (field[i] == '\\' || field[i] == '/')
            {
                start = i + 1;
            }
        }

        var stem = field[start..];
        if (stem.Length > 2 && stem[^2] == '.' && (stem[^1] == 's' || stem[^1] == 'S'))
        {
            stem = stem[..^2];
        }

        return (field[..start], stem);
    }

    /// <summary>Whether a height lies between the cell's highest floor corner and its lowest ceiling corner.</summary>
    private static bool Between(ShadowkeyWorldZone zone, int x, int y, int height)
    {
        var grid = zone.Map!;
        var column = x >> 8;
        var row = y >> 8;
        if (column < 0 || row < 0 || column >= grid.Width || row >= grid.Height || grid.IsBlocked(column, row))
        {
            return false;
        }

        var prototype = zone.Prototypes!.Records[grid.Cell(column, row).PrototypeIndex];
        return prototype.FloorCorners.Max() <= height && height <= prototype.CeilingCorners.Min();
    }

    /// <summary>The distance in tiles from (x, row) to the rectangle [x0, x1] x [r0, r1].</summary>
    private static double Distance(double x, double y, double x0, double x1, double r0, double r1)
    {
        var dx = Math.Max(Math.Max(x0 - x, 0), x - x1);
        var dy = Math.Max(Math.Max(r0 - y, 0), y - r1);
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static double Median(List<double> values)
    {
        var sorted = values.Order().ToList();
        var middle = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }

    private static ShadowkeyWorldSource OpenRetail()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.ShadowkeyRoot();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Shadowkey"));
        return ShadowkeyWorldSource.Open(root);
    }
}
