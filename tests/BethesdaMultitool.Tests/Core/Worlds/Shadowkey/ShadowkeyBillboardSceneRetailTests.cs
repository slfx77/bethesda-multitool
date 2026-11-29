using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using BethesdaMultitool.Core.Worlds.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Shadowkey;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the effects at load in the 3D scenes of the retail application directory,
///     against the lane's census printed by the tree's own readers over the install
///     (<c>TestOutput/mobile-20261111/SK-BILLBOARDS/measure/</c>: m1.txt the calls, m2.txt the sprites, m4.txt the sizes).
///     Each pin names its file and line key; a number no file holds is marked FIRST-RUN and only printed.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ShadowkeyBillboardSceneRetailTests
{
    /// <summary>crypt1's eight calls' (x, y, z), arguments 4 to 6 of m1.txt <c>M1C|crypt1|1</c> to <c>8</c>.</summary>
    private static readonly Vector3[] Crypt1Places =
    [
        new(26600, 21239, -1152), new(26609, 19456, -1152), new(21742, 21236, -1152), new(21762, 19702, -1152),
        new(8697, 17638, -768), new(6378, 22053, -768), new(12801, 22246, -400), new(10225, 20465, 0)
    ];

    /// <summary>twilite's five calls' (x, y, z), m1.txt <c>M1C|twilite|1</c> to <c>5</c>.</summary>
    private static readonly Vector3[] TwilitePlaces =
    [
        new(17290, 18560, 0), new(15242, 17018, 0), new(13696, 17022, 0), new(15756, 14716, 0), new(18304, 15224, 0)
    ];

    /// <summary>
    ///     crypt1's distinct (hw, hh) in first-use order, from m4.txt <c>M4|crypt1|1</c> to <c>8</c> (<c>hw</c>, <c>hh</c>:
    ///     512/640, 300/1024, 256/512, 512/1024, then 300/1024, 512/1024 and 256/512 again, and 300/640).
    /// </summary>
    private static readonly (int Hw, int Hh)[] Crypt1Sizes =
        [(512, 640), (300, 1024), (256, 512), (512, 1024), (300, 640)];

    /// <summary>twilite's distinct (hw, hh) in first-use order, from m4.txt <c>M4|twilite|1</c> to <c>5</c>.</summary>
    private static readonly (int Hw, int Hh)[] TwiliteSizes = [(512, 640), (300, 1024), (256, 512), (512, 1024)];

    /// <summary>
    ///     The pixels the 3D form leaves out of slots 181 to 204, one per row with a stored pixel: m2.txt <c>M2|181</c> to
    ///     <c>M2|204</c>, <c>nonEmptyRows</c> (no row of the pack is a span of length 0 there: <c>M2T</c>'s
    ///     firstPixelsLeftOut equals its nonEmptyRows, 19,436).
    /// </summary>
    private static readonly int[] FrameSkips =
    [
        41, 43, 45, 54, 47, 48, 52, 63, 64, 59, 51, 51, 39, 42, 44, 53, 41, 46, 52, 62, 64, 35, 48, 49
    ];

    /// <summary>The slots no free palette index has: m2.txt <c>M2T|...|noFreeIndex=1,154</c>.</summary>
    private static readonly int[] NoFreeIndex = [1, 154];

    /// <summary>
    ///     The effect materials each zone declares for the display-encoded mix, one per distinct billboard key: crypt1's
    ///     five keys (Measured, the 037t level capture's receipt,
    ///     TestOutput/mobile-20261111/SK-BB-3D/captures-037t/crypt1-effect2-level.png.capture.json lines 1541, 1577, 1613,
    ///     1649 and 1685, all blend 2) and twilite's four (Inferred from m1.txt <c>M1C|twilite|1</c> to <c>5</c>, mode 1 at
    ///     level 128, and the four distinct sizes of m4.txt, <see cref="TwiliteSizes" />).
    /// </summary>
    private static readonly (string Stem, int Declared)[] DeclaredEffectMaterials = [("crypt1", 5), ("twilite", 4)];

    /// <summary>
    ///     crypt1 and twilite place one instance per effect: crypt1 8 (ids family 5 ordinals 0 to 7, each the translation
    ///     of its call's (x, y, z), m1.txt) and five distinct billboard keys at slot 181 and blend 2; twilite 5 and four
    ///     keys at slot 193 (the distinct (hw, hh) of m4.txt). Catches a flipped row, the mesh drop and an ordinal off by one.
    /// </summary>
    [Fact]
    public async Task TheEffectZones_PlaceOneInstancePerEffect()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        foreach (var (stem, slot, places, sizes) in EffectZones())
        {
            Assert.True(catalog.TryGetEntry("shadowkey/zone/" + stem, out var entry), stem);
            var scene = await source.LoadSceneAsync(entry, token);
            Assert.NotNull(scene);
            var effects = scene.Document.Instances.Where(static instance =>
                ShadowkeyWorldLegend.TryDecode(instance.Id, out var family, out _) &&
                family == ShadowkeyWorldLegend.EffectFamily).ToList();

            Assert.Equal(places.Length, effects.Count);
            for (var ordinal = 0; ordinal < places.Length; ordinal++)
            {
                Assert.Equal(ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.EffectFamily, ordinal), effects[ordinal].Id);
                Assert.Equal(Matrix4x4.CreateTranslation(places[ordinal]), effects[ordinal].Transform);
            }

            Assert.Equal(sizes.Select(size => Key(slot, size.Hw, size.Hh)),
                effects.Select(static effect => effect.ModelKey).Distinct(StringComparer.Ordinal));
        }
    }

    /// <summary>
    ///     Every billboard key of crypt1 and twilite loads one node carrying the declaration, two images, one Blend material
    ///     of base alpha 0.5 named "shadowkey.effect/global.spr#181/blend/2" (twilite: #193), and the quad of its half
    ///     extents about its bottom center (written here from the key's numbers). Catches a key whose document is sized by
    ///     another rule.
    /// </summary>
    [Fact]
    public async Task EachKey_LoadsItsBillboard()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        foreach (var (stem, slot, _, sizes) in EffectZones())
        {
            Assert.True(catalog.TryGetEntry("shadowkey/zone/" + stem, out var entry), stem);
            var scene = await source.LoadSceneAsync(entry, token);
            Assert.NotNull(scene);
            foreach (var (hw, hh) in sizes)
            {
                var model = await scene.Document.Content!.LoadModelAsync(Key(slot, hw, hh), token);
                Assert.NotNull(model);
                var node = Assert.Single(model.Nodes);
                Assert.Same(ShadowkeyBillboardDocuments.Declaration, node.Billboard);
                Assert.Equal(2, model.Images.Count);
                var material = Assert.Single(model.Materials);
                Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"shadowkey.effect/global.spr#{slot}/blend/2"),
                    material.Name);
                Assert.Equal((SceneAlphaMode.Blend, 0.5f), (material.AlphaMode, material.BaseColor.W));
                Vector3[] corners = [new(-hw, 0, 2 * hh), new(hw, 0, 2 * hh), new(hw, 0, 0), new(-hw, 0, 0)];
                Assert.Equal(corners, Assert.Single(Assert.Single(model.Meshes).Primitives).Vertices
                    .Select(static vertex => vertex.Position));
            }
        }
    }

    /// <summary>
    ///     Over every model key of crypt1's scene, IsEffectMaterial is true for exactly the five billboard documents'
    ///     materials (one each) and for no material of the zone geometry or of a placement's model. The count of the other
    ///     materials is not pinned. Catches a mesh or terrain material that takes the effects' name rule.
    /// </summary>
    [Fact]
    public async Task OnlyTheBillboards_HoldEffectMaterials()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("shadowkey/zone/crypt1", out var entry));
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);

        var total = 0;
        foreach (var key in scene.Document.Instances.Select(static instance => instance.ModelKey)
                     .Distinct(StringComparer.Ordinal))
        {
            var model = await scene.Document.Content!.LoadModelAsync(key, token);
            Assert.NotNull(model);
            var count = model.Materials.Count(ShadowkeyBillboardDocuments.IsEffectMaterial);
            var billboard = key.StartsWith(ShadowkeyWorldIds.BillboardPrefix, StringComparison.Ordinal);
            Assert.Equal(billboard ? 1 : 0, count);
            total += count;
        }

        Assert.Equal(5, total);
    }

    /// <summary>
    ///     azra (m1.txt: no <c>M1C|azra</c>) places no effect instance, and none of its models declares the layer set
    ///     shadowkey.zone.effects, so its Layers settings show no such switch. Catches effects or the set on every zone.
    /// </summary>
    [Fact]
    public async Task Azra_HasNoEffect_AndNoEffectsSet()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("shadowkey/zone/azra", out var entry));
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);

        Assert.DoesNotContain(scene.Document.Instances, static instance =>
            ShadowkeyWorldLegend.TryDecode(instance.Id, out var family, out _) &&
            family == ShadowkeyWorldLegend.EffectFamily);
        foreach (var key in scene.Document.Instances.Select(static instance => instance.ModelKey)
                     .Distinct(StringComparer.Ordinal))
        {
            var model = await scene.Document.Content!.LoadModelAsync(key, token);
            Assert.NotNull(model);
            Assert.DoesNotContain(model.LayerSets, static set => set.Id == ShadowkeyBillboardDocuments.LayerSetId);
        }
    }

    /// <summary>
    ///     The 3D form leaves out 41 pixels of slot 181 and 39 of slot 193, the counts of slots 181 to 204 of m2.txt, and
    ///     19,436 over the pack (<c>M2T|...|firstPixelsLeftOut=19436</c>); on every sprite the two RGBA forms differ at
    ///     exactly that many pixels (no first pixel is keyed: <c>firstPixelKeyed=0</c> on all 253 <c>M2</c> lines); no
    ///     index is free on slots 1 and 154 alone, where ToBillboardImage is null; the 24 effect frames encode indexed with
    ///     the free index 0 (<c>M2F|...|anyNoFreeIndex=n</c>, <c>freeIndex=0</c>). Catches the skip of a keyed pixel only,
    ///     and a count of rows instead of stored first pixels.
    /// </summary>
    [Fact]
    public void TheSkippedPixels_AreTheMeasuredCounts()
    {
        var pack = RetailPack();
        var total = 0;
        var noFree = new List<int>();
        for (var slot = 0; slot < pack.Count; slot++)
        {
            if (pack.GetSprite(slot) is not { } sprite)
            {
                continue;
            }

            var skipped = sprite.BillboardSkippedPixelCount;
            Assert.Equal(skipped, DifferingPixels(sprite.ToBlitRgba(), sprite.ToBillboardRgba()));
            total += skipped;
            if (sprite.ToBillboardImage() is null)
            {
                noFree.Add(slot);
            }
        }

        Assert.Equal(19_436, total);
        Assert.Equal(NoFreeIndex, noFree);
        Assert.Equal(FrameSkips,
            Enumerable.Range(181, 24).Select(slot => pack.GetSprite(slot)!.BillboardSkippedPixelCount));
        Assert.All(Enumerable.Range(181, 24),
            slot => Assert.Equal(0, pack.GetSprite(slot)!.ToBillboardImage()!.TransparentIndex));
    }

    /// <summary>
    ///     FIRST-RUN: the SHA-256 of ToBlitRgba and of ToBillboardRgba for slots 181 to 204 (48 digests) are printed, not
    ///     pinned; no file holds them yet (the lane's measure request M8). If they are pinned later, they are
    ///     regression pins of this test's own printed output, with no independent source. What is asserted now: 24
    ///     frames of 16 x 64, and on each the two digests differ (each frame has a row with a stored pixel, m2.txt
    ///     <c>nonEmptyRows</c> 35 to 64).
    /// </summary>
    [Fact]
    public void TheFrameDigests_ArePrinted()
    {
        var pack = RetailPack();
        var lines = new List<string>(24);
        for (var slot = 181; slot <= 204; slot++)
        {
            var sprite = pack.GetSprite(slot);
            Assert.NotNull(sprite);
            Assert.Equal((16, 64), (sprite.Width, sprite.Height));
            var blit = Convert.ToHexStringLower(SHA256.HashData(sprite.ToBlitRgba()));
            var billboard = Convert.ToHexStringLower(SHA256.HashData(sprite.ToBillboardRgba()));
            Assert.NotEqual(blit, billboard);
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"M8F|{slot}|blit={blit}|billboard={billboard}"));
        }

        Assert.Equal(24, lines.Count);
        foreach (var line in lines)
        {
            TestContext.Current.TestOutputHelper?.WriteLine(line);
        }
    }

    /// <summary>
    ///     crypt1 and twilite composed as render classic-world composes them, with a palette light publisher attached as
    ///     Explore &gt; Maps attaches one: each declares one effect material per distinct billboard key (the key is slot,
    ///     size and blend; each key is one document with one material, installed once per document), crypt1 5 and twilite
    ///     4 (<see cref="DeclaredEffectMaterials" />), none left out, none of them carrying a palette light program while
    ///     crypt1's composition holds 16 programmed materials (Measured: the same receipt's programmedMaterials, line
    ///     1745); each selection equals the effect materials over Shared's pose instances; with "Effects at load" hidden
    ///     neither declares a material and the clear stays black. Catches an effect material a palette light route would
    ///     cover (Shared refuses the scene), a declaration of a material no selected node reaches, and a count of effects
    ///     instead of documents (crypt1 has 8 effects).
    /// </summary>
    [Fact]
    public async Task Crypt1AndTwilite_DeclareTheirEffectMaterials_NoneProgrammed()
    {
        await using var source = OpenRetail();
        source.AttachPaletteLights(static _ => { });
        var token = TestContext.Current.CancellationToken;

        foreach (var (stem, declared) in DeclaredEffectMaterials)
        {
            var entryId = "shadowkey/zone/" + stem;
            var composed = await ShadowkeyDisplayBlendsTests.ComposeAsync(source, entryId,
                ShadowkeyDisplayBlendsTests.NoHiddenSets, false, token);
            var selection = ShadowkeyDisplayBlends.Select(composed, composed.DefaultSceneIndex);
            Assert.Equal((stem, declared), (stem, selection.Materials.Count));
            Assert.Empty(selection.NotDeclared);
            Assert.All(selection.Materials, ordinal => Assert.Null(composed.Materials[ordinal].Source?.PaletteLight));
            Assert.Equal(ShadowkeyDisplayBlendsTests.PoseMaterials(composed, composed.DefaultSceneIndex, token),
                selection.Materials);
            if (stem == "crypt1")
            {
                Assert.Equal(16, composed.Materials.Count(static material => material.Source?.PaletteLight is not null));
            }

            var hidden = await ShadowkeyDisplayBlendsTests.ComposeAsync(source, entryId,
                ShadowkeyDisplayBlendsTests.EffectsHidden, false, token);
            Assert.Empty(ShadowkeyDisplayBlends.Select(hidden, hidden.DefaultSceneIndex).Materials);
            Assert.Equal((Vector3?)Vector3.Zero, ShadowkeyDisplayBlends.FrameClear(hidden));
        }
    }

    /// <summary>The two zones with effects: their stem, creation slot, calls' places and distinct sizes.</summary>
    private static (string Stem, int Slot, Vector3[] Places, (int Hw, int Hh)[] Sizes)[] EffectZones()
    {
        return [("crypt1", 181, Crypt1Places, Crypt1Sizes), ("twilite", 193, TwilitePlaces, TwiliteSizes)];
    }

    /// <summary>This test's own spelling of a billboard key at blend 2 (never through ShadowkeyWorldIds).</summary>
    private static string Key(int slot, int hw, int hh)
    {
        return string.Create(CultureInfo.InvariantCulture, $"shadowkey/billboard/{slot}/hw/{hw}/hh/{hh}/blend/2");
    }

    /// <summary>The number of pixels whose four bytes differ.</summary>
    private static int DifferingPixels(byte[] first, byte[] second)
    {
        Assert.Equal(first.Length, second.Length);
        var count = 0;
        for (var at = 0; at < first.Length; at += 4)
        {
            if (!first.AsSpan(at, 4).SequenceEqual(second.AsSpan(at, 4)))
            {
                count++;
            }
        }

        return count;
    }

    private static ShadowkeySpritePack RetailPack()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.ShadowkeyRoot();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Shadowkey"));
        var bytes = ShadowkeyWorldInstall.Open(root).Read(ShadowkeyWorldInstall.SpritePackFileName);
        Assert.NotNull(bytes);
        return ShadowkeySpritePack.Parse(bytes, ShadowkeyWorldInstall.SpritePackFileName);
    }

    private static ShadowkeyWorldSource OpenRetail()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.ShadowkeyRoot();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Shadowkey"));
        return ShadowkeyWorldSource.Open(root);
    }
}
