using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Worlds.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Shadowkey;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the effects the retail level scripts create at load, against the census
///     printed by the tree's own readers over the retail install (TestOutput/mobile-20261111/SK-BILLBOARDS/measure,
///     m1.txt to m4.txt; each pin names its file and line key) and the second reader's table of crypt1's eight columns
///     (TestOutput/matrix-plan-20261116/SK-BILLBOARDS-RE/verify/VERIFY.md section 1).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ShadowkeyBillboardRetailTests
{
    /// <summary>The words before the floor in the "Height above the floor" row.</summary>
    private const string FloorWords = "the floor here is ";

    /// <summary>The zones whose list leaves out slots 181 to 204 (m3.txt <c>M3|azra</c>, <c>M3|ghstpass</c>, <c>M3|snowline</c>).</summary>
    private static readonly string[] ShortListZones = ["azra", "ghstpass", "snowline"];

    /// <summary>The two zones whose level script creates effects (m1.txt <c>M1C</c> lines; m7.txt <c>M7|CreateEffect|calls=13|files=2</c>).</summary>
    private static readonly string[] EffectZones = ["crypt1", "twilite"];

    /// <summary>
    ///     The 13 calls in source order, as zone|ordinal (1-based)|line|the ten arguments: m1.txt <c>M1C|crypt1|1</c> to
    ///     <c>M1C|crypt1|8</c> and <c>M1C|twilite|1</c> to <c>M1C|twilite|5</c> (every one <c>receiver=Level|conditional=n|
    ///     argc=10|kinds=IIIIIIIIII</c>); crypt1's (x, y, z, kx, ky) also VERIFY.md section 1.
    /// </summary>
    private static readonly string[] Calls =
    [
        "crypt1|1|60|181,192,1,26600,21239,-1152,128,0,512,40",
        "crypt1|2|61|181,192,1,26609,19456,-1152,128,0,300,64",
        "crypt1|3|62|181,192,1,21742,21236,-1152,128,0,256,32",
        "crypt1|4|63|181,192,1,21762,19702,-1152,128,0,512,64",
        "crypt1|5|65|181,192,1,8697,17638,-768,128,0,300,64",
        "crypt1|6|66|181,192,1,6378,22053,-768,128,0,512,64",
        "crypt1|7|67|181,192,1,12801,22246,-400,128,0,300,40",
        "crypt1|8|68|181,192,1,10225,20465,0,128,0,256,32",
        "twilite|1|20|193,204,1,17290,18560,0,128,0,512,40",
        "twilite|2|21|193,204,1,15242,17018,0,128,0,300,64",
        "twilite|3|22|193,204,1,13696,17022,0,128,0,256,32",
        "twilite|4|23|193,204,1,15756,14716,0,128,0,512,64",
        "twilite|5|24|193,204,1,18304,15224,0,128,0,512,64"
    ];

    /// <summary>
    ///     Per call, zone|ordinal|column|row|floor|height above it|hw|hh|top: m4.txt <c>M4|crypt1|1</c> to
    ///     <c>M4|twilite|5</c> (<c>col</c>, <c>row</c>, <c>floorAtPoint</c>, <c>zMinusFloor</c>, <c>hw</c>, <c>hh</c>,
    ///     <c>top</c>; all 13 <c>blocked=n</c>). crypt1's sizes and tops are also VERIFY.md section 1; twilite's are the
    ///     census tool's arithmetic of the rule (VERIFY.md gives their range, 1,024 to 2,048 tall).
    /// </summary>
    private static readonly string[] Places =
    [
        "crypt1|1|103|82|-1152|0|512|640|128",
        "crypt1|2|103|76|-1152|0|300|1024|896",
        "crypt1|3|84|82|-1152|0|256|512|-128",
        "crypt1|4|85|76|-1152|0|512|1024|896",
        "crypt1|5|33|68|-768|0|300|1024|1280",
        "crypt1|6|24|86|-768|0|512|1024|1280",
        "crypt1|7|50|86|-768|368|300|640|880",
        "crypt1|8|39|79|0|0|256|512|1024",
        "twilite|1|67|72|0|0|512|640|1280",
        "twilite|2|59|66|0|0|300|1024|2048",
        "twilite|3|53|66|0|0|256|512|1024",
        "twilite|4|61|57|0|0|512|1024|2048",
        "twilite|5|71|59|0|0|512|1024|2048"
    ];

    /// <summary>
    ///     The 13 calls through the tree's script reader, in source order with their lines and ten literal arguments, all
    ///     Read; every one of the 21 level scripts present, parsed, with an Init (m1.txt, 21 <c>M1</c> lines
    ///     <c>script=present|parsed=y|...|init=y</c>; <c>M1T|zones=21|scripts=21|initCreateEffectCalls=13</c>); crypt1 8,
    ///     twilite 5, every other zone none, and no note.
    /// </summary>
    [Fact]
    public async Task TheLevelScripts_CreateThirteenEffects()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var actual = new List<string>();
        foreach (var entry in catalog.Entries)
        {
            var map = await source.LoadMapAsync(entry, token);
            Assert.NotNull(map);
            var effects = map.State.Effects;
            Assert.True(effects is { Script: not null, Unread: null, NoInit: false }, entry.Id);
            Assert.Empty(effects.Notes);
            foreach (var call in effects.Calls)
            {
                Assert.Equal(ShadowkeyEffectCallStatus.Read, call.Status);
                Assert.Equal(0, call.ExtraArguments);
                actual.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{map.Zone.Key}|{call.Ordinal + 1}|{call.Line}|{call.First},{call.Last},{call.Mode},{call.X}," +
                    $"{call.Y},{call.Z},{call.Rate},{call.Life},{call.FactorX},{call.FactorY}"));
            }
        }

        Assert.Equal(21, catalog.Entries.Count);
        Assert.Equal(Calls, actual);
    }

    /// <summary>
    ///     Every effect is drawn at its first frame: half blended (mode 1, level 0x80), immortal (life 0), 12 frames, tick
    ///     rate 1,920, its creation slot (181 in crypt1, 193 in twilite) a 16 x 64 sprite its zone lists (m2.txt
    ///     <c>M2|181|w=16|h=64</c>, <c>M2|193|w=16|h=64</c>; m3.txt <c>M3|crypt1|...|of181to192=12</c>,
    ///     <c>M3|twilite|...|of193to204=12</c>); its cell open, its height above the floor as ShadowkeyFloorQuery reads it,
    ///     its half extents and top as m4.txt holds them (0 above the floor twelve times, 368 for crypt1's seventh).
    /// </summary>
    [Fact]
    public async Task EveryEffect_IsDrawnAtTheReadSize()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var actual = new List<string>();
        foreach (var stem in EffectZones)
        {
            Assert.True(catalog.TryGetEntry("shadowkey/zone/" + stem, out var entry));
            var map = await source.LoadMapAsync(entry, token);
            Assert.NotNull(map);
            var presentation = ShadowkeyWorldInspection.MapPresentation(entry, map);
            var elements = presentation.ResolveElements();
            Assert.NotNull(elements);
            foreach (var billboard in map.State.Billboards)
            {
                Assert.Equal(ShadowkeyBillboardStatus.Drawn, billboard.Status);
                Assert.Equal((ShadowkeyBillboardBlend.Half, 0x80, true, 12, 1920, 16, 64),
                    (billboard.Blend, billboard.Level, billboard.Immortal, billboard.FrameCount, billboard.TickRate,
                        billboard.SpriteWidth, billboard.SpriteHeight));
                Assert.Equal(stem == "crypt1" ? 181 : 193, billboard.CreationSlot);
                var id = ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.EffectFamily, billboard.Call.Ordinal);
                Assert.True(elements.TryGetTarget(id, out var target));
                var rows = presentation.Describe!(target).Properties.ToDictionary(static p => p.Key, static p => p.Value);

                // "C, R (open)" gives C|R; "D (the floor here is F: ..." gives F|D.
                var cell = rows["Grid cell (column, row)"];
                Assert.EndsWith(" (open)", cell, StringComparison.Ordinal);
                var columnRow = cell[..cell.IndexOf(" (", StringComparison.Ordinal)]
                    .Replace(", ", "|", StringComparison.Ordinal);
                var height = rows["Height above the floor"];
                var above = height[..height.IndexOf(' ', StringComparison.Ordinal)];
                var floorText = height[(height.IndexOf(FloorWords, StringComparison.Ordinal) + FloorWords.Length)..];
                var floor = floorText[..floorText.IndexOf(':', StringComparison.Ordinal)];
                actual.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{stem}|{billboard.Call.Ordinal + 1}|{columnRow}|{floor}|{above}|{billboard.HalfWidth}|" +
                    $"{billboard.HalfHeight}|{billboard.Top}"));
            }
        }

        Assert.Equal(Places, actual);
    }

    /// <summary>
    ///     The size rule is not the linear one on the retail calls: the linear heights 2 x ((ky x 64) &gt;&gt; 8) are 16 to 32
    ///     units (VERIFY.md section 1), and none equals the read height (1,024 to 2,048 here).
    /// </summary>
    [Fact]
    public async Task TheSizeRule_IsNotLinear_OnTheRetailCalls()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var count = 0;
        foreach (var stem in EffectZones)
        {
            Assert.True(catalog.TryGetEntry("shadowkey/zone/" + stem, out var entry));
            var map = await source.LoadMapAsync(entry, token);
            Assert.NotNull(map);
            foreach (var billboard in map.State.Billboards)
            {
                var linear = 2 * ((billboard.Call.FactorY * billboard.SpriteHeight) >> 8);
                Assert.InRange(linear, 16, 32);
                Assert.InRange(billboard.Height, 1024, 2048);
                Assert.NotEqual(linear, billboard.Height);
                count++;
            }
        }

        Assert.Equal(13, count);
    }

    /// <summary>
    ///     The markers: category Effect counts 13 over the 21 maps, the layer exists on two, labeled "Effects at load",
    ///     and the labels name the frames ("Effect 1 (sprites 181 to 192)" to "Effect 8 ...", "Effect 1 (sprites 193 to
    ///     204)" to "Effect 5 ..."); every marker is enabled (all 13 drawn).
    /// </summary>
    [Fact]
    public async Task TheMaps_MarkTheThirteenEffects()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var effectMarkers = 0;
        var layers = new List<string>();
        foreach (var entry in catalog.Entries)
        {
            var map = await source.LoadMapAsync(entry, token);
            Assert.NotNull(map);
            effectMarkers += map.Document.Layers.SelectMany(static layer => layer.Markers)
                .Count(static marker => marker.CategoryIndex == ShadowkeyWorldLegend.Effect);
            var layer = map.Document.Layers.SingleOrDefault(static candidate =>
                candidate.Id == ShadowkeyWorldMapBuilder.EffectsLayerId);
            if (layer is null)
            {
                continue;
            }

            layers.Add(map.Zone.Key);
            Assert.Equal("Effects at load", layer.Label);
            var (first, last) = map.Zone.Key == "crypt1" ? (181, 192) : (193, 204);
            Assert.Equal(
                Enumerable.Range(1, layer.Markers.Count).Select(number => string.Create(CultureInfo.InvariantCulture,
                    $"Effect {number} (sprites {first} to {last})")),
                layer.Markers.Select(static marker => marker.Label));
            Assert.All(layer.Markers, static marker => Assert.Equal(MapMarkerStates.None, marker.Flags));
        }

        Assert.Equal(13, effectMarkers);
        Assert.Equal(EffectZones, layers);
    }

    /// <summary>
    ///     The sprite lists the zones keep (m3.txt, 21 zone lines): 18 zones list 215 slots holding all of 181 to 204;
    ///     azra, ghstpass and snowline list 191, none of 181 to 204.
    /// </summary>
    [Fact]
    public async Task TheSpriteLists_AreLoadLists()
    {
        await using var source = OpenRetail();
        var result = await source.LoadCatalogResultAsync(TestContext.Current.CancellationToken);

        Assert.Equal(21, result.Zones.Count);
        foreach (var (key, zone) in result.Zones)
        {
            var slots = zone.SpriteSlots;
            Assert.NotNull(slots);
            var effectSlots = slots.Count(static slot => slot is >= 181 and <= 204);
            if (ShortListZones.Contains(key, StringComparer.Ordinal))
            {
                Assert.Equal((191, 0), (slots.Count, effectSlots));
            }
            else
            {
                Assert.Equal((215, 24), (slots.Count, effectSlots));
            }
        }
    }

    /// <summary>
    ///     azra's level script has an Init and no Level.CreateEffect (m1.txt <c>M1|azra|...|init=y</c>, no
    ///     <c>M1C|azra</c>): its geometry row says so, and loading azra's map alone never reads global.spr; loading
    ///     crypt1's map then reads it (the control).
    /// </summary>
    [Fact]
    public async Task Azra_HasNoEffect_AndNeverReadsThePack()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("shadowkey/zone/azra", out var azra));

        var map = await source.LoadMapAsync(azra, token);
        Assert.NotNull(map);
        Assert.False(source.SpritePackRead);
        Assert.Empty(map.State.Billboards);
        var scene = await source.LoadSceneAsync(azra, token);
        Assert.NotNull(scene);
        var details = ShadowkeyWorldInspection.ScenePresentation(azra, scene)
            .DescribeElement!(ShadowkeyWorldLegend.GeometryElement);
        Assert.NotNull(details);
        var effects = Assert.Single(details.Properties, static property => property.Key == "Effects").Value;
        Assert.StartsWith("none: ", effects, StringComparison.Ordinal);
        Assert.Contains(" Init calls no Level.CreateEffect", effects, StringComparison.Ordinal);
        Assert.False(source.SpritePackRead);

        Assert.True(catalog.TryGetEntry("shadowkey/zone/crypt1", out var crypt1));
        Assert.NotNull(await source.LoadMapAsync(crypt1, token));
        Assert.True(source.SpritePackRead);
    }

    private static ShadowkeyWorldSource OpenRetail()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.ShadowkeyRoot();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Shadowkey"));
        return ShadowkeyWorldSource.Open(root);
    }
}
