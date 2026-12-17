using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Nif.Materials.StarfieldCdbFixture;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Materials;

/// <summary>What a placed Starfield decal takes from its material.</summary>
public sealed class StarfieldDecalMaterialTests
{
    private const string Path = @"materials\decals\dirt.mat";
    private const string Settings = "BSMaterial::DecalSettingsComponent";

    [Fact]
    public void AnObjectTakesWhatItLeavesOpenFromItsParent()
    {
        var settings = new StarfieldDecalSettings();
        settings.Set(2, Concat(U32(0), [1], F32(0.25f), U32(0x207), [0, 1]), false);
        settings.Set(1, Concat(U32(0), U16(0), [1], U16(1), F32(0.75f), U16(4), [1], U16(0xFFFF)), true);

        var found = settings.Resolve(1, static id => id == 1 ? 2u : 0u);

        Assert.Equal(0.75f, found.Opacity);
        Assert.Equal(0x207u, found.WriteMask);
        Assert.Equal(new StarfieldDecalSettings.Fields(), settings.Resolve(3, static _ => 0u));
    }

    [Fact]
    public void TheOpacityHasATextureAndAPlaceOfItsOwn()
    {
        var fixture = new StarfieldCdbFixture();
        var root = Dirt(fixture, threshold: 0.4f, mask: 0x207);

        var decal = fixture.Parse(false).ResolveDecal(Path);

        Assert.NotEqual(0u, root);
        Assert.NotNull(decal);
        Assert.EndsWith("dirt_opacity.dds", decal.OpacityTexturePath, StringComparison.Ordinal);
        Assert.Equal(new Vector2(3f, 2f), decal.OpacityUv.Scale);
        Assert.Equal(Vector2.One, decal.SurfaceUv.Scale);
        Assert.Equal(0.5f, decal.Opacity);
        Assert.Equal(0.4f, decal.Threshold);
    }

    [Fact]
    public void ADecalThatOnlyChangesTheShineIsLeftOut()
    {
        var fixture = new StarfieldCdbFixture();
        Dirt(fixture, threshold: 0f, mask: 0x330);

        Assert.Null(fixture.Parse(false).ResolveDecal(Path));
    }

    [Fact]
    public void AMissingColorTextureIsBlack()
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.Object(LayeredMaterialsRoot, Path);
        fixture.AddLayer(root, 0, colorPath: false);

        var color = fixture.Parse(false).ResolveDecal(Path)?.Color;

        Assert.Equal(
            new StarfieldMaterialColorRenderState(StarfieldMaterialColorRenderMode.ConstantLerp, Vector4.UnitW), color);
    }

    [Fact]
    public void AnUnknownMaterialHasNoDecal()
    {
        Assert.Null(new StarfieldCdbFixture().Parse(false).ResolveDecal(Path));
    }

    private static uint Dirt(StarfieldCdbFixture fixture, float threshold, uint mask)
    {
        var root = fixture.AddRoot(Path, 1);
        var stream = fixture.Object(UvStreamsRoot);
        fixture.Add(new Component(stream, 0, "BSMaterial::Scale", Concat(F32(3f), F32(2f)), []));
        fixture.Add(StringValue(
            fixture.TextureSets[(root, 0)], "BSMaterial::MRTextureFile", @"Data\Textures\Test\dirt_opacity.dds", 2));
        fixture.Add(new Component(root, 0, "BSMaterial::AlphaSettingsComponent", Concat(
            [1], F32(threshold), Str("MATERIAL_LAYER_0"), Str("Linear"), [0], [0], Str("Red"), U32(stream),
            F32(0f), F32(0.05f), F32(0.5f), F32(0f), [0]), []));
        fixture.Add(new Component(root, 0, Settings, Concat([1], F32(0.5f), U32(mask), [0, 1]), []));
        return root;
    }
}
