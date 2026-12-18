using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     Pins the A3 tile recipe to the Actors tab's PNG export with "Full Body" cleared and every other control at its
///     default, so a tile equals that export's sprite at the cell size (the A5 parity gate's comparison).
/// </summary>
public sealed class ActorThumbnailRecipeTests
{
    /// <summary>The native recipe retains the complete equipped actor and cannot reuse legacy CPU artwork.</summary>
    [Fact]
    public void NativeRecipeKeepsFullActorAndHasIndependentIdentity()
    {
        var native = ActorThumbnailRecipe.ActorsTabFullNative(96, 1.25);
        var legacy = ActorThumbnailRecipe.ActorsTabHead(96, 1.25);

        Assert.Equal("npc-browser-actor-portrait/bethesda-viewer-native", native.Renderer);
        Assert.Equal(22, native.Revision);
        Assert.Equal(22, ActorThumbnailRecipe.NativeFullActorRevision);
        // 22: every actor ends with the plain clamp (owner ruling of December 17, 2026); a revision-21 tile of any game
        // but Fallout 3, New Vegas or Skyrim was drawn through GammaAces.
        Assert.NotEqual(new ActorThumbnailRecipe(native.Renderer, 21, false, false, false,
            native.Azimuth, native.Elevation, 96, 1.25, null), native);
        // 21 (HAIRLINE): FO3/NV hair and eyebrows that blend take the engine's blend with their authored test; a
        // revision-20 tile drew them with alpha to coverage, whose ramp half-covered alpha-0 hairline texels. 21 also
        // redraws portraits composed before the armor pick of 70854ecbe (Red Lucy in her negligee), which raised none.
        Assert.NotEqual(new ActorThumbnailRecipe(native.Renderer, 20, false, false, false,
            native.Azimuth, native.Elevation, 96, 1.25, null), native);
        // 20 (NPC-FACE-2 D5, raised by that package alone): FO3/NV actors end with a plain clamp; a revision-19 tile
        // was drawn through GammaAces.
        Assert.NotEqual(new ActorThumbnailRecipe(native.Renderer, 19, false, false, false,
            native.Azimuth, native.Elevation, 96, 1.25, null), native);
        // 19: Morrowind NPCs are framed by head and shoulders; a revision-18 tile drew the whole standing figure.
        Assert.NotEqual(new ActorThumbnailRecipe(native.Renderer, 18, false, false, false,
            native.Azimuth, native.Elevation, 96, 1.25, null), native);
        // 18: Oblivion actors stand sheathed; a revision-17 tile drew the drawn stance.
        Assert.NotEqual(new ActorThumbnailRecipe(native.Renderer, 17, false, false, false,
            native.Azimuth, native.Elevation, 96, 1.25, null), native);
        Assert.NotEqual(new ActorThumbnailRecipe(native.Renderer, 14, false, false, false,
            native.Azimuth, native.Elevation, 96, 1.25, null), native);
        Assert.NotEqual(new ActorThumbnailRecipe(native.Renderer, 12, false, false, false,
            native.Azimuth, native.Elevation, 96, 1.25, null), native);
        Assert.NotEqual(new ActorThumbnailRecipe(native.Renderer, 11, false, false, false,
            native.Azimuth, native.Elevation, 96, 1.25, null), native);
        Assert.NotEqual(new ActorThumbnailRecipe(native.Renderer, 10, false, false, false,
            native.Azimuth, native.Elevation, 96, 1.25, null), native);
        Assert.NotEqual(new ActorThumbnailRecipe(native.Renderer, 8, false, false, false,
            native.Azimuth, native.Elevation, 96, 1.25, null), native);
        Assert.NotEqual(new ActorThumbnailRecipe(native.Renderer, 5, false, false, false,
            30f, 0f, 96, 1.25, null), native);
        Assert.NotEqual(new ActorThumbnailRecipe("npc-browser-full-actor/bethesda-viewer-native", 1,
            false, false, false, 0f, 0f, 96, 1.25, null), native);
        Assert.False(native.HeadOnly);
        Assert.False(native.NoEquip);
        Assert.False(native.NoWeapon);
        Assert.Equal(15f, native.Azimuth);
        Assert.Equal(0f, native.Elevation);
        Assert.Equal(96, native.CellPixels);
        Assert.Equal(1.25, native.DeviceScale);
        Assert.Null(native.PreviewPlayerLevel);
        Assert.NotEqual(legacy.Renderer, native.Renderer);
        Assert.NotEqual(legacy, native);
        Assert.Equal(native, ActorThumbnailRecipe.ActorsTabFullNative(96, 1.25));
    }

    /// <summary>Whole-body tiles have their own identity, so they never alias a portrait, and keep its revision and view.</summary>
    [Fact]
    public void WholeBodyRecipesStandApartFromThePortraits()
    {
        var portrait = ActorThumbnailRecipe.ActorsTabFullNative(96, 1);
        var whole = ActorThumbnailRecipe.ActorsTabWholeBodyNative(96);

        Assert.NotEqual(portrait, whole);
        Assert.Equal(portrait.Revision, whole.Revision);
        Assert.Equal(portrait.Azimuth, whole.Azimuth);
        Assert.Equal(portrait.CellPixels, whole.CellPixels);
        Assert.False(portrait.WholeBody);
        Assert.True(whole.WholeBody);
        Assert.NotEqual(ActorThumbnailRecipe.RedguardRestMesh(96), ActorThumbnailRecipe.RedguardWholeModel(96));
        Assert.False(ActorThumbnailRecipe.RedguardRestMesh(96).WholeBody);
        Assert.True(ActorThumbnailRecipe.RedguardWholeModel(96).WholeBody);
        Assert.Throws<ArgumentOutOfRangeException>(() => ActorThumbnailRecipe.ActorsTabWholeBodyNative(4097));
    }

    /// <summary>Native images cannot exceed the existing capture allocation bound.</summary>
    /// <param name="size">An invalid requested edge.</param>
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(4097)]
    [InlineData(int.MaxValue)]
    public void NativeRecipeRejectsOutOfRangeImageSize(int size)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ActorThumbnailRecipe.ActorsTabFullNative(size, 1));
    }

    /// <summary>Both native allocation endpoints remain available.</summary>
    /// <param name="size">An admitted endpoint.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(4096)]
    public void NativeRecipeAcceptsBoundedEndpoints(int size)
    {
        Assert.Equal(size, ActorThumbnailRecipe.ActorsTabFullNative(size, 1).CellPixels);
    }

    /// <summary>Head only, armor and weapon on, the front view at elevation 0 (90 and 0 degrees), the CPU producer.</summary>
    [Fact]
    public void ActorsTabHeadIsThePngExportWithFullBodyCleared()
    {
        var recipe = ActorThumbnailRecipe.ActorsTabHead(96, 1.25);
        var front = new CameraConfig { ElevationDeg = 0f, ElevationOverridden = true }.ResolveViews(90f)[0];

        Assert.Equal(ActorThumbnailRecipe.CpuSpriteRenderer, recipe.Renderer);
        Assert.Equal(ActorThumbnailRecipe.CpuSpriteRevision, recipe.Revision);
        // 3 (HAIRLINE): FO3/FNV hair and eyebrows that blend draw the engine's blend with their authored test; a
        // revision-2 tile drew them with the coverage dither. 3 also redraws tiles composed before the armor pick of
        // 70854ecbe, which raised none.
        Assert.Equal(3, recipe.Revision);
        Assert.NotEqual(new ActorThumbnailRecipe(recipe.Renderer, 2, true, false, false,
            recipe.Azimuth, recipe.Elevation, 96, 1.25, null), recipe);
        // 2: FO3/FNV hair and eyebrows layer their slot-2 LayerMap; a revision-1 tile drew the base map alone.
        Assert.NotEqual(new ActorThumbnailRecipe(recipe.Renderer, 1, true, false, false,
            recipe.Azimuth, recipe.Elevation, 96, 1.25, null), recipe);
        Assert.True(recipe.HeadOnly);
        Assert.False(recipe.NoEquip);
        Assert.False(recipe.NoWeapon);
        Assert.Equal(90f, recipe.Azimuth);
        Assert.Equal(0f, recipe.Elevation);
        Assert.Equal(front.Azimuth, recipe.Azimuth);
        Assert.Equal(front.Elevation, recipe.Elevation);
        Assert.Equal(96, recipe.CellPixels);
        Assert.Equal(1.25, recipe.DeviceScale);
        Assert.Null(recipe.PreviewPlayerLevel);
        Assert.Equal(recipe, ActorThumbnailRecipe.ActorsTabHead(96, 1.25));
    }

    /// <summary>A cell that is not positive cannot size a sprite.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-96)]
    public void ANonPositiveCellIsRejected(int cellPixels)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ActorThumbnailRecipe.ActorsTabHead(cellPixels, 1.0));
    }

    /// <summary>A display scale that is not positive and finite cannot place a tile.</summary>
    [Theory]
    [InlineData(0d)]
    [InlineData(-1d)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void AnInvalidDisplayScaleIsRejected(double deviceScale)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ActorThumbnailRecipe.ActorsTabHead(96, deviceScale));
    }

    /// <summary>A blank producer identity would let two producers' tiles alias.</summary>
    [Fact]
    public void ABlankRendererIsRejected()
    {
        Assert.Throws<ArgumentException>(() =>
            new ActorThumbnailRecipe(" ", 1, true, false, false, 90f, 0f, 96, 1.0, null));
    }
}
