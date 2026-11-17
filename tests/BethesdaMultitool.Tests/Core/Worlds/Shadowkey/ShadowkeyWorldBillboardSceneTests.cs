using System.Numerics;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using BethesdaMultitool.Core.Worlds.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Shadowkey;

/// <summary>
///     The effects of a level script's Init in the 3D scene of the synthetic application directory, over the install of
///     <see cref="ShadowkeyWorldEffectsTests" /> (the fixture install plus global.spr's 12 slots and an alpha.s whose Init
///     calls, from line 16, Level.CreateEffect(3, 5, 1, 384, 640, 64, 128, 0, 256, 40), drawn at 512 x 1,280; (1, 1, 1,
///     640, 128, 64, ...), slot 1 not listed; and (7, 7, 2, 128, 128, 0, ...), mode 2). Each test names the wrong
///     implementation it catches.
/// </summary>
public sealed class ShadowkeyWorldBillboardSceneTests
{
    /// <summary>The drawn effect's key: slot 3, half extents 256 and 640, blend 2 (half).</summary>
    private const string DrawnKey = "shadowkey/billboard/3/hw/256/hh/640/blend/2";

    /// <summary>Keys that are not the one spelling, or name nothing the pack draws.</summary>
    private static readonly string[] RefusedKeys =
    [
        "shadowkey/billboard/3/hw/0256/hh/640/blend/2", "shadowkey/billboard/3/hw/256/hh/640/blend/5",
        "shadowkey/billboard/3/hw/0/hh/640/blend/2", "shadowkey/billboard/3/hw/256/hh/640/blend/0",
        "shadowkey/billboard/5/hw/256/hh/640/blend/2", "shadowkey/billboard/99/hw/256/hh/640/blend/2",
        "shadowkey/billboard/3/hw/256/hh/640"
    ];

    /// <summary>
    ///     One more instance than the unchanged install: id family 5 ordinal 0, the key of slot 3 at 256 and 640, blend 2,
    ///     and the translation (384, 640, 64) with no rotation. Control: the door row, stored at the same z 64, is placed at
    ///     height 0 (the mesh drawer's 64-unit drop). Catches the mesh drop applied to an effect.
    /// </summary>
    [Fact]
    public async Task TheScene_PlacesOneInstancePerDrawnEffect()
    {
        using var install = ShadowkeyWorldEffectsTests.EffectsInstall(ShadowkeyWorldEffectsTests.DrawnCall,
            ShadowkeyWorldEffectsTests.UnlistedCall, ShadowkeyWorldEffectsTests.ModeTwoCall);
        using var plain = ShadowkeyWorldTestData.CreateInstall();
        await using var source = ShadowkeyWorldSource.Open(install.Root);
        await using var plainSource = ShadowkeyWorldSource.Open(plain.Root);

        var scene = await AlphaSceneAsync(source);
        var plainScene = await AlphaSceneAsync(plainSource);

        Assert.Equal(plainScene.Document.Instances.Count + 1, scene.Document.Instances.Count);
        var effect = Assert.Single(scene.Document.Instances, static instance =>
            instance.Id == ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.EffectFamily, 0));
        Assert.Equal(DrawnKey, effect.ModelKey);
        Assert.Equal(Matrix4x4.CreateTranslation(384, 640, 64), effect.Transform);
        Assert.Equal(effect.Id, scene.Document.Instances[^1].Id);
        var door = Assert.Single(scene.Document.Instances, static instance =>
            instance.Id == ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.PlacementFamily, 1));
        Assert.Equal(0f, door.Transform.Translation.Z);
    }

    /// <summary>
    ///     The not-resident call and the mode-2 call place no instance; the drawn one does. Catches a call the game does
    ///     not draw placed in 3D.
    /// </summary>
    [Fact]
    public async Task ANotDrawnEffect_HasNoInstance()
    {
        using var install = ShadowkeyWorldEffectsTests.EffectsInstall(ShadowkeyWorldEffectsTests.DrawnCall,
            ShadowkeyWorldEffectsTests.UnlistedCall, ShadowkeyWorldEffectsTests.ModeTwoCall);
        await using var source = ShadowkeyWorldSource.Open(install.Root);

        var scene = await AlphaSceneAsync(source);

        var ids = scene.Document.Instances.Select(static instance => instance.Id).ToList();
        Assert.Contains(ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.EffectFamily, 0), ids);
        Assert.DoesNotContain(ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.EffectFamily, 1), ids);
        Assert.DoesNotContain(ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.EffectFamily, 2), ids);
    }

    /// <summary>
    ///     The key loads its document through the content provider: one node carrying the declaration, two images, one
    ///     material named by the rule. Catches a key the provider does not route.
    /// </summary>
    [Fact]
    public async Task TheKey_LoadsItsDocument()
    {
        using var install = ShadowkeyWorldEffectsTests.EffectsInstall(ShadowkeyWorldEffectsTests.DrawnCall);
        await using var source = ShadowkeyWorldSource.Open(install.Root);
        var scene = await AlphaSceneAsync(source);

        var model = await scene.Document.Content!.LoadModelAsync(DrawnKey, TestContext.Current.CancellationToken);

        Assert.NotNull(model);
        var node = Assert.Single(model.Nodes);
        Assert.Same(ShadowkeyBillboardDocuments.Declaration, node.Billboard);
        Assert.Equal(2, model.Images.Count);
        Assert.Equal("shadowkey.effect/global.spr#3/blend/2", Assert.Single(model.Materials).Name);
        Assert.Same(model, await scene.Document.Content!.LoadModelAsync(DrawnKey, TestContext.Current.CancellationToken));
        // global.spr of the effect tests: 12 size words (48 bytes), then slots 0 to 2 of 548 bytes each (4 x 4), so
        // slot 3 (16 x 64: 516 + 64 x 20 = 1,796 bytes) starts at 48 + 3 x 548 = 1,692.
        var location = model.Images[0].Source?.Location;
        Assert.NotNull(location);
        Assert.Equal(1_692L, location.ByteOffset);
        Assert.Equal(1_796L, location.ByteLength);
        Assert.Equal("global.spr", location.AssetReference?.Path);
    }

    /// <summary>
    ///     A key in another spelling (a leading zero), with a blend outside 1 to 4, a half extent of 0, no blend part, an
    ///     empty slot (5) or a slot outside the pack (99) loads nothing. Control: the canonical key loads (previous test).
    ///     Catches a second spelling of one key and a document built for a slot the game does not draw.
    /// </summary>
    [Fact]
    public async Task AKeyInAnotherSpelling_IsRefused()
    {
        using var install = ShadowkeyWorldEffectsTests.EffectsInstall(ShadowkeyWorldEffectsTests.DrawnCall);
        await using var source = ShadowkeyWorldSource.Open(install.Root);
        var scene = await AlphaSceneAsync(source);
        var token = TestContext.Current.CancellationToken;

        foreach (var key in RefusedKeys)
        {
            Assert.Null(await scene.Document.Content!.LoadModelAsync(key, token));
        }

        Assert.NotNull(await scene.Document.Content!.LoadModelAsync(DrawnKey, token));
    }

    /// <summary>
    ///     The scene places no sprite: LoadSpriteAsync still returns null. Catches a WorldSceneBillboard path opened by
    ///     mistake (an effect is an instance whose model holds a billboard node).
    /// </summary>
    [Fact]
    public async Task LoadSpriteAsync_StillReturnsNull()
    {
        using var install = ShadowkeyWorldEffectsTests.EffectsInstall(ShadowkeyWorldEffectsTests.DrawnCall);
        await using var source = ShadowkeyWorldSource.Open(install.Root);
        var scene = await AlphaSceneAsync(source);

        Assert.Null(await scene.Document.Content!.LoadSpriteAsync(DrawnKey, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     The drawn effect's scene element is described: its marker label as the title, category "Effect", Drawn "yes",
    ///     the Blend row ending in how this view draws the mix, the 3D model key and "Not reproduced" equal to
    ///     EffectApproximations; a not-drawn effect has no scene element. Control: the not-drawn marker's Blend row in 2D
    ///     is the game's text alone. Catches the mix described as the game's, and the "drawn here" words given to an effect
    ///     the view does not draw.
    /// </summary>
    [Fact]
    public async Task TheSceneElement_IsDescribed()
    {
        using var install = ShadowkeyWorldEffectsTests.EffectsInstall(ShadowkeyWorldEffectsTests.DrawnCall,
            ShadowkeyWorldEffectsTests.UnlistedCall, ShadowkeyWorldEffectsTests.ModeTwoCall);
        await using var source = ShadowkeyWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("shadowkey/zone/alpha", out var entry));
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        var presentation = ShadowkeyWorldInspection.ScenePresentation(entry, scene);

        var details = presentation.DescribeElement!(ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.EffectFamily, 0));

        Assert.NotNull(details);
        Assert.Equal("Effect 1 (sprites 3 to 5)", details.DisplayName);
        Assert.Contains(Property("Category", ShadowkeyWorldInspection.EffectCategory), details.Properties);
        Assert.Contains(Property("Drawn", "yes"), details.Properties);
        Assert.Contains(Property("Blend", GameHalfBlend + "; drawn here as a 50% alpha blend in linear light, which is " +
                                          "brighter here than in the game"), details.Properties);
        Assert.Contains(Property("3D model", DrawnKey), details.Properties);
        Assert.Contains(Property("Not reproduced", ShadowkeyBillboardDocuments.EffectApproximations), details.Properties);
        Assert.Contains(Property("Element ID", "0x0500000000000000"), details.Properties);
        Assert.Null(presentation.DescribeElement(ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.EffectFamily, 1)));
        Assert.Null(presentation.DescribeElement(ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.EffectFamily, 3)));

        var map = await source.LoadMapAsync(entry, token);
        Assert.NotNull(map);
        var mapPresentation = ShadowkeyWorldInspection.MapPresentation(entry, map);
        var elements = mapPresentation.ResolveElements();
        Assert.NotNull(elements);
        Assert.True(elements.TryGetTarget(ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.EffectFamily, 1),
            out var target));
        Assert.Contains(Property("Blend", GameHalfBlend), mapPresentation.Describe!(target).Properties);
    }

    /// <summary>
    ///     Over every model key of the scene, loaded through the content provider, IsEffectMaterial is true for the one
    ///     material of the billboard document and false for every material of the zone geometry and of the placements'
    ///     models. Catches a terrain or mesh material that takes the effects' name rule.
    /// </summary>
    [Fact]
    public async Task OnlyTheEffectsModel_HoldsAnEffectMaterial()
    {
        using var install = ShadowkeyWorldEffectsTests.EffectsInstall(ShadowkeyWorldEffectsTests.DrawnCall);
        await using var source = ShadowkeyWorldSource.Open(install.Root);
        var scene = await AlphaSceneAsync(source);
        var token = TestContext.Current.CancellationToken;

        var keys = scene.Document.Instances.Select(static instance => instance.ModelKey).Distinct(StringComparer.Ordinal)
            .ToList();
        Assert.Contains(DrawnKey, keys);
        Assert.True(keys.Count > 2);
        foreach (var key in keys)
        {
            var model = await scene.Document.Content!.LoadModelAsync(key, token);
            Assert.NotNull(model);
            var effectMaterials = model.Materials.Count(ShadowkeyBillboardDocuments.IsEffectMaterial);
            Assert.Equal(key == DrawnKey ? 1 : 0, effectMaterials);
        }
    }

    /// <summary>
    ///     An Init whose one call stands at z 20,000: the scene's bounds reach its top, 20,000 + 1,280 + the 8,192 margin =
    ///     29,472. Control: the unchanged install's bounds end at 9,472 (the Raised prototype's 1,280 ceiling + 8,192).
    ///     Catches bounds that ignore the effects.
    /// </summary>
    [Fact]
    public async Task Bounds_HoldTheTop()
    {
        using var install = ShadowkeyWorldEffectsTests.EffectsInstall(
            "Level.CreateEffect(3, 5, 1, 384, 640, 20000, 128, 0, 256, 40);");
        using var plain = ShadowkeyWorldTestData.CreateInstall();
        await using var source = ShadowkeyWorldSource.Open(install.Root);
        await using var plainSource = ShadowkeyWorldSource.Open(plain.Root);

        var scene = await AlphaSceneAsync(source);
        var plainScene = await AlphaSceneAsync(plainSource);

        Assert.Equal(29_472f, scene.Document.Bounds.Maximum.Z);
        Assert.Equal(9_472f, plainScene.Document.Bounds.Maximum.Z);
    }

    /// <summary>
    ///     A mode-0 call beside the drawn one: its instance's key ends in blend/4, its document's one material is masked
    ///     at 0.5 with base color white (each row's first texel is left out, so the 3D form has holes), its scene
    ///     element's Blend row is the game's "opaque (mode 0)" alone, and the geometry's Effects row counts "2 are
    ///     separate instances" with the mix sentence (one of the two is blended). The mode-0 call alone gives "1 is a
    ///     separate instance" and no mix sentence. Catches a Blend material for an opaque effect, "drawn here" on an
    ///     opaque effect, a wrong plural and the mix sentence on a zone with no blended effect.
    /// </summary>
    [Fact]
    public async Task AnOpaqueEffect_IsMasked_AndBringsNoMixSentence()
    {
        const string opaqueCall = "Level.CreateEffect(3, 5, 0, 128, 640, 64, 128, 0, 256, 40);";
        const string opaqueKey = "shadowkey/billboard/3/hw/256/hh/640/blend/4";
        const string layer = " (click one to inspect it) in the layer 'Effects at load', each at its first frame; ";
        using var both = ShadowkeyWorldEffectsTests.EffectsInstall(ShadowkeyWorldEffectsTests.DrawnCall, opaqueCall);
        using var alone = ShadowkeyWorldEffectsTests.EffectsInstall(opaqueCall);
        await using var bothSource = ShadowkeyWorldSource.Open(both.Root);
        await using var aloneSource = ShadowkeyWorldSource.Open(alone.Root);
        var token = TestContext.Current.CancellationToken;
        var opaqueId = ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.EffectFamily, 1);

        var scene = await AlphaSceneAsync(bothSource);
        var opaque = Assert.Single(scene.Document.Instances, instance => instance.Id == opaqueId);
        Assert.Equal(opaqueKey, opaque.ModelKey);
        var model = await scene.Document.Content!.LoadModelAsync(opaqueKey, token);
        Assert.NotNull(model);
        var material = Assert.Single(model.Materials);
        Assert.Equal("shadowkey.effect/global.spr#3/blend/4", material.Name);
        Assert.Equal((SceneAlphaMode.Mask, 0.5f, Vector4.One),
            (material.AlphaMode, material.AlphaCutoff, material.BaseColor));
        Assert.Equal("opaque (mode 0)", await SceneRowAsync(bothSource, opaqueId, "Blend"));
        Assert.StartsWith("2 created at load by alpha.s Init (Level.CreateEffect): 2 shown as markers on the 2D map; " +
                          "2 are separate instances" + layer + ShadowkeyBillboardDocuments.MixApproximation + "; ",
            await SceneRowAsync(bothSource, ShadowkeyWorldLegend.GeometryElement, "Effects"),
            StringComparison.Ordinal);
        Assert.StartsWith("1 created at load by alpha.s Init (Level.CreateEffect): 1 shown as markers on the 2D map; " +
                          "1 is a separate instance" + layer + ShadowkeyWorldInspection.RuntimeBillboards,
            await SceneRowAsync(aloneSource, ShadowkeyWorldLegend.GeometryElement, "Effects"),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     A slot of 1,024 x 1,024 pixels (the bound) loads its document; one of 1,025 x 1,024 loads nothing. Both blobs
    ///     hold empty rows only (4,612 bytes each), so the refusal is by the header's size, before a pixel is decoded.
    ///     Catches a decode sized by an untrusted header.
    /// </summary>
    [Fact]
    public async Task ASpritePastTheBound_LoadsNoDocument()
    {
        using var install = ShadowkeyWorldTestData.CreateInstall();
        install.Write("global.spr", ShadowkeySpriteTestData.Pack(EmptySprite(1024, 1024), EmptySprite(1025, 1024)));
        await using var source = ShadowkeyWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        _ = await source.LoadCatalogAsync(token);

        Assert.Equal(1_048_576, ShadowkeyWorldSource.MaximumBillboardSpritePixels);
        Assert.NotNull(await source.Content.LoadModelAsync("shadowkey/billboard/0/hw/1/hh/1/blend/2", token));
        Assert.Null(await source.Content.LoadModelAsync("shadowkey/billboard/1/hw/1/hh/1/blend/2", token));
    }

    /// <summary>The game's words for the effects' blend (mode 1, level 128), the Blend row before any 3D words.</summary>
    private const string GameHalfBlend =
        "50% in the game (mode 1, level 128: (128 + 31) >> 6 = 2: half the sprite's color code plus half the code " +
        "behind it)";

    private static async Task<ShadowkeyWorldSceneResult> AlphaSceneAsync(ShadowkeyWorldSource source)
    {
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("shadowkey/zone/alpha", out var entry));
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        return scene;
    }

    /// <summary>One row of one scene element of alpha (the geometry's "Effects" row, an effect's "Blend" row).</summary>
    private static async Task<string> SceneRowAsync(ShadowkeyWorldSource source, ulong elementId, string row)
    {
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("shadowkey/zone/alpha", out var entry));
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        var details = ShadowkeyWorldInspection.ScenePresentation(entry, scene).DescribeElement!(elementId);
        Assert.NotNull(details);
        return Assert.Single(details.Properties, property => property.Key == row).Value;
    }

    /// <summary>A sprite blob of the given size whose rows are all empty.</summary>
    private static byte[] EmptySprite(int width, int height)
    {
        var rows = new (int X0, int X1, byte[] Indices)[height];
        for (var y = 0; y < height; y++)
        {
            rows[y] = (ShadowkeySpriteTestData.EmptyRowMarker, ShadowkeySpriteTestData.EmptyRowMarker,
                Array.Empty<byte>());
        }

        return ShadowkeySpriteTestData.Sprite(width, height, Array.Empty<ushort>(), rows);
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }
}
