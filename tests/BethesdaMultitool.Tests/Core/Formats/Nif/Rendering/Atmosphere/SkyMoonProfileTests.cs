using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

/// <summary>
///     Locks the per-game moon contract that drives the v3 sky billboards. Each Bethesda engine draws a
///     different number of moons from different assets (verified against the retail archives), so the
///     viewer resolves the moon from <see cref="SkyMoonProfile.ForGame" /> rather than a shared constant:
///     Morrowind/Oblivion/Skyrim draw two moons (Masser + Secunda), Fallout 3 / New Vegas / 4 / 76 one,
///     Starfield/Unknown none.
/// </summary>
public sealed class SkyMoonProfileTests
{
    [Theory]
    [InlineData(BethesdaGame.Morrowind, 2)]
    [InlineData(BethesdaGame.Oblivion, 2)]
    [InlineData(BethesdaGame.Skyrim, 2)]
    [InlineData(BethesdaGame.Fallout3, 1)]
    [InlineData(BethesdaGame.FalloutNewVegas, 1)]
    [InlineData(BethesdaGame.Fallout4, 1)]
    [InlineData(BethesdaGame.Fallout76, 1)]
    [InlineData(BethesdaGame.Starfield, 0)]
    [InlineData(BethesdaGame.Unknown, 0)]
    public void ForGame_HasExpectedMoonCount(BethesdaGame game, int expectedMoons)
    {
        var profile = SkyMoonProfile.ForGame(game);

        Assert.Equal(expectedMoons, profile.MoonCount);
        Assert.Equal(expectedMoons >= 1, profile.HasMoon);
        Assert.Equal(expectedMoons >= 2, profile.HasSecondMoon);
    }

    [Theory]
    [InlineData(BethesdaGame.Morrowind)]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.Skyrim)]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Fallout76)]
    public void ForGame_MoonGames_HavePrimaryTextureAndPositiveSize(BethesdaGame game)
    {
        var profile = SkyMoonProfile.ForGame(game);

        Assert.NotEmpty(profile.PrimaryTextureCandidates);
        Assert.All(profile.PrimaryTextureCandidates,
            p => Assert.EndsWith(".dds", p, StringComparison.OrdinalIgnoreCase));
        Assert.True(profile.PrimaryHalfSizeFraction > 0f,
            $"{game} primary moon must have a positive size, got {profile.PrimaryHalfSizeFraction}");
    }

    [Theory]
    [InlineData(BethesdaGame.Morrowind)]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.Skyrim)]
    public void ForGame_TwoMoonGames_HaveSecondaryTextureAndSize(BethesdaGame game)
    {
        var profile = SkyMoonProfile.ForGame(game);

        Assert.NotEmpty(profile.SecondaryTextureCandidates);
        Assert.True(profile.SecondaryHalfSizeFraction > 0f);
        // Secunda is the smaller second moon in every two-moon TES game.
        Assert.True(profile.SecondaryHalfSizeFraction < profile.PrimaryHalfSizeFraction,
            $"{game} Secunda should be smaller than Masser");
    }

    [Theory]
    [InlineData(0, "full")]
    [InlineData(1.9, "full")]
    [InlineData(2, "three_wan")]
    [InlineData(5, "half_wan")]
    [InlineData(8, "one_wan")]
    [InlineData(11, "new")]
    [InlineData(14, "one_wax")]
    [InlineData(17, "half_wax")]
    [InlineData(20, "three_wax")]
    [InlineData(23, "full")]
    [InlineData(24, "full")]
    public void Morrowind_day_selects_the_same_authored_phase_for_both_moons(double day, string token)
    {
        var profile = SkyMoonProfile.ForGame(BethesdaGame.Morrowind);
        Assert.Equal($@"textures\tx_masser_{token}.dds", profile.PhaseTexturePath(false, profile.PhaseIndex(day, 1)));
        Assert.Equal($@"textures\tx_secunda_{token}.dds",
            profile.PhaseTexturePath(true, profile.PhaseIndex(day, 1, secondary: true)));
    }

    [Fact]
    public void ForGame_Morrowind_UsesTes3AssetPaths()
    {
        // Morrowind moons live at textures\tx_*_full.dds (verified in Morrowind.bsa), not the Creation
        // textures\sky\ slot the later games share.
        var profile = SkyMoonProfile.ForGame(BethesdaGame.Morrowind);

        Assert.Contains(profile.PrimaryTextureCandidates,
            p => p.Contains("tx_masser", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(profile.SecondaryTextureCandidates,
            p => p.Contains("tx_secunda", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Oblivion draws its moons SRC_ALPHA / ONE (NiAlphaProperty 0x200D; OB-SKYHDR C22), so the all-zero new-moon
    ///     stubs draw and add nothing: no phase is hidden, and a MoonShadow disc sits behind each moon (C23, C24). Near
    ///     miss: Fallout 3 / New Vegas still hide their black masser_new phase (4) and draw no shadow.
    /// </summary>
    [Theory]
    [InlineData(0d)]
    [InlineData(1d)]
    [InlineData(2d)]
    [InlineData(24d)]
    public void ForGame_OblivionDrawsNewMoonAdditively(double gameDay)
    {
        var profile = SkyMoonProfile.ForGame(BethesdaGame.Oblivion);
        var phase = MoonSky.PhaseIndex(gameDay, MoonSky.MorrowindPhaseLengthDays);

        Assert.Equal(0, phase);
        Assert.Null(profile.HiddenPhaseIndex);
        Assert.Equal(SkyMoonBlend.Additive, profile.MoonBlend);
        Assert.True(profile.DrawsMoonShadow);
        Assert.Equal(@"textures\sky\moonshadow.dds", profile.MoonShadowTexturePath);
        Assert.Equal(@"textures\sky\masser_new.dds", profile.PhaseTexturePath(false, phase));
        Assert.Equal(@"textures\sky\secunda_new.dds", profile.PhaseTexturePath(true, phase));

        var fallout = SkyMoonProfile.ForGame(BethesdaGame.FalloutNewVegas);
        Assert.Equal(4, fallout.HiddenPhaseIndex);
        Assert.False(fallout.DrawsMoonShadow);
    }

    /// <summary>Only Oblivion draws the shadow disc (C23, C24); every other game's shadow path is null.</summary>
    [Fact]
    public void MoonShadow_IsOblivionOnly()
    {
        var games = Enum.GetValues<BethesdaGame>()
            .Where(game => SkyMoonProfile.ForGame(game).DrawsMoonShadow)
            .ToArray();

        Assert.Equal([BethesdaGame.Oblivion], games);
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Fallout76)]
    public void ForGame_FalloutCreation_DrawsTheSecundaSlot(BethesdaGame game)
    {
        // FO4/FO76 ship both leftover Skyrim moon sets, but the engine's single moon is the SECUNDA
        // artwork — the small white-gray disc (in-game FO4 screenshot matched Secunda_full.DDS);
        // Masser is the red-brown unused half of the pair. The GMST size read must follow the slot.
        var profile = SkyMoonProfile.ForGame(game);

        Assert.Contains(profile.PrimaryTextureCandidates,
            p => p.Contains("secunda", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(profile.PrimaryTextureCandidates,
            p => p.Contains("masser", StringComparison.OrdinalIgnoreCase));
        Assert.True(profile.PrimaryUsesSecundaSize, $"{game} moon size must come from iSecundaSize");
        Assert.Equal(@"textures\sky\secunda_full.dds", profile.PhaseTexturePath(false, game == BethesdaGame.Fallout4 ? 0 : 4));
    }

    [Fact]
    public void None_DrawsNoMoon()
    {
        Assert.Equal(0, SkyMoonProfile.None.MoonCount);
        Assert.False(SkyMoonProfile.None.HasMoon);
    }

    [Theory]
    [InlineData(BethesdaGame.Oblivion, 100, 800f, 0.1953125f)]
    [InlineData(BethesdaGame.Oblivion, 40, null, 0.078125f)]
    [InlineData(BethesdaGame.Fallout3, 85, 800f, 0.166015625f)]
    [InlineData(BethesdaGame.FalloutNewVegas, 85, null, 0.166015625f)]
    [InlineData(BethesdaGame.FalloutNewVegas, 85, 1234f, 0.166015625f)]
    [InlineData(BethesdaGame.Skyrim, 90, 400f, 0.17578125f)]
    [InlineData(BethesdaGame.Skyrim, 40, 400f, 0.078125f)]
    public void HalfSizeFractionFromGmst_RotatedArmUsesRecovered512UnitTranslation(
        BethesdaGame game, int size, float? unrelatedSunRadius, float expected)
    {
        var fraction = SkyMoonProfile.ForGame(game)
            .HalfSizeFractionFromGmst(size, unrelatedSunRadius);

        Assert.NotNull(fraction);
        Assert.Equal(expected, fraction.Value, 7);
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Fallout76)]
    public void HalfSizeFractionFromGmst_CreationTriangleRetainsAuthoredPathRadius(BethesdaGame game)
    {
        var fraction = SkyMoonProfile.ForGame(game).HalfSizeFractionFromGmst(75, 600f);

        Assert.NotNull(fraction);
        Assert.Equal(0.125f, fraction.Value, 7);
    }

    [Theory]
    [InlineData(null, 400f)]
    [InlineData(90, null)]
    [InlineData(90, 0f)]
    public void HalfSizeFractionFromGmst_CreationTriangleMissingOrInvalidRadius_ReturnsNull(
        int? size, float? radius)
    {
        Assert.Null(SkyMoonProfile.ForGame(BethesdaGame.Fallout4)
            .HalfSizeFractionFromGmst(size, radius));
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout4, 0.10881882f)]
    [InlineData(BethesdaGame.Fallout3, 0.25f)]
    [InlineData(BethesdaGame.FalloutNewVegas, 0.25f)]
    public void DiscAlphaIsEvaluatedBeforeVisibility(BethesdaGame game, float expected)
    {
        var profile = SkyMoonProfile.ForGame(game);
        var color = profile.CompositeMoonTexel(Vector3.Zero, new Vector4(1f, 1f, 1f, 0.5f), Vector3.One, 0.5f);
        Assert.Equal(expected, color.X, 6);
    }

    [Theory]
    [InlineData(3.75, "full")]
    [InlineData(4.0, "three_wan")]
    [InlineData(16.0, "new")]
    [InlineData(28.0, "three_wax")]
    public void Fallout4SelectsSecundaByWholeDays(double day, string phase)
    {
        var profile = SkyMoonProfile.ForGame(BethesdaGame.Fallout4);
        Assert.Equal($@"textures\sky\secunda_{phase}.dds", profile.PhaseTexturePath(false, profile.PhaseIndex(day, 4)));
    }

    [Theory]
    [InlineData(6f, 1f)]
    [InlineData(6.3625f, 0.5f)]
    [InlineData(12f, 0f)]
    [InlineData(19.6375f, 0.5f)]
    [InlineData(20f, 1f)]
    public void Fallout4DiscFadeUsesClimateAndSecundaSettings(float hour, float expected)
    {
        var climate = new AtmosphereState.ClimateTiming(6f, 8f, 18f, 20f);
        Assert.Equal(expected, SkyMoonProfile.Fallout4DiscFade(hour, climate, 0.15f, 5f, 10f), 4);
    }

    [Theory]
    [InlineData(0, "full")]
    [InlineData(1, "three_wan")]
    [InlineData(2, "half_wan")]
    [InlineData(3, "one_wan")]
    [InlineData(4, "new")]
    [InlineData(5, "one_wax")]
    [InlineData(6, "half_wax")]
    [InlineData(7, "three_wax")]
    public void SkyrimUsesTheSameOrderedPhaseForBothMoons(int phase, string asset)
    {
        var profile = SkyMoonProfile.ForGame(BethesdaGame.Skyrim);
        Assert.Equal(0, profile.SecondaryPhaseOffsetDays);
        Assert.Equal($@"textures\sky\masser_{asset}.dds", profile.PhaseTexturePath(false, phase));
        Assert.Equal($@"textures\sky\secunda_{asset}.dds", profile.PhaseTexturePath(true, phase));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SkyrimHidesAnUnreadablePhaseEvenWhenTheFullMoonIsAvailable(bool secondary)
    {
        var profile = SkyMoonProfile.ForGame(BethesdaGame.Skyrim);
        var selected = profile.PhaseTexturePath(secondary, 1);
        var descriptorRequests = 0;
        uint? Resolve(string path)
        {
            Assert.Equal(selected, path);
            descriptorRequests++;
            return 27u;
        }

        Assert.Equal(uint.MaxValue, profile.ResolvePhaseTextureIndex(secondary, 1, 17u, uint.MaxValue,
            _ => null, Resolve));
        Assert.Equal(0, descriptorRequests);
        Assert.Equal(27u, profile.ResolvePhaseTextureIndex(secondary, 1, 17u, uint.MaxValue,
            path => path == selected ? 512 : null, Resolve));
        Assert.Equal(1, descriptorRequests);
    }

    [Fact]
    public void ForGame_RotatedArmFallbackSizesMatchRetailQuadToArmRatios()
    {
        var fallout = SkyMoonProfile.ForGame(BethesdaGame.FalloutNewVegas);
        var skyrim = SkyMoonProfile.ForGame(BethesdaGame.Skyrim);

        var oblivion = SkyMoonProfile.ForGame(BethesdaGame.Oblivion);
        Assert.Equal(94f / 512f, oblivion.PrimaryHalfSizeFraction, 7);
        Assert.Equal(40f / 512f, oblivion.SecondaryHalfSizeFraction, 7);
        Assert.Equal(85f / 512f, fallout.PrimaryHalfSizeFraction, 7);
        Assert.Equal(90f / 512f, skyrim.PrimaryHalfSizeFraction, 7);
        Assert.Equal(40f / 512f, skyrim.SecondaryHalfSizeFraction, 7);
    }

    [Fact]
    public void HalfSizeFractionFromGmst_RotatedArmStillRequiresAuthoredQuadSize()
    {
        Assert.Null(SkyMoonProfile.ForGame(BethesdaGame.FalloutNewVegas)
            .HalfSizeFractionFromGmst(null, null));
    }

    /// <summary>Fallout 3 / New Vegas (FNV-SKYFX A4, A9, A10) and Oblivion (OB-SKYHDR C22) draw their moons SRC_ALPHA / ONE.</summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3, SkyMoonBlend.Additive)]
    [InlineData(BethesdaGame.FalloutNewVegas, SkyMoonBlend.Additive)]
    [InlineData(BethesdaGame.Morrowind, SkyMoonBlend.Additive)] // phase shape has NiAlphaProperty 0x200D
    [InlineData(BethesdaGame.Oblivion, SkyMoonBlend.Additive)] // NiAlphaProperty 0x200D, OB-SKYHDR C22
    [InlineData(BethesdaGame.Skyrim, SkyMoonBlend.Additive)]
    [InlineData(BethesdaGame.Fallout4, SkyMoonBlend.Additive)]
    [InlineData(BethesdaGame.Fallout76, SkyMoonBlend.AlphaComposite)]
    public void ForGame_SelectsTheMoonBlend(BethesdaGame game, SkyMoonBlend expected)
    {
        Assert.Equal(expected, SkyMoonProfile.ForGame(game).MoonBlend);
    }

    /// <summary>
    ///     The FO3/FNV moon texel adds rgb x alpha x visibility to the sky (R-M1, R-M2). Texel (200, 180, 160, 64) / 255
    ///     over the night sky (5, 8, 18) / 255 at visibility 1 gives (55.20, 53.18, 58.16) / 255, from the verified
    ///     model; every near miss misses by more than one code on at least one channel.
    /// </summary>
    [Fact]
    public void FalloutMoonPass_AddsTexelTimesAlphaTimesVisibility()
    {
        var fallout = SkyMoonProfile.ForGame(BethesdaGame.FalloutNewVegas);
        var sky = new Vector3(5f, 8f, 18f) / 255f;
        var texel = new Vector4(200f, 180f, 160f, 64f) / 255f;
        var rgb = new Vector3(texel.X, texel.Y, texel.Z);
        var a = texel.W;

        var drawn = fallout.CompositeMoonTexel(sky, texel, Vector3.One, 1f);
        AssertClose(new Vector3(55.196f, 53.176f, 58.157f) / 255f, drawn, 1e-4f);

        // INV_SRC_ALPHA, the 2.2 exponent, a = visibility only, and a = texel only while fading at 2/3.
        AssertMisses(drawn, (sky * (1f - a)) + (rgb * a));
        AssertMisses(drawn, sky + (rgb * MathF.Pow(a, 2.2f)));
        AssertMisses(drawn, sky + rgb);
        var fading = fallout.CompositeMoonTexel(sky, texel, Vector3.One, 2f / 3f);
        AssertClose(sky + (rgb * a * (2f / 3f)), fading, 1e-6f);
        AssertMisses(fading, sky + (rgb * a));

        // Oblivion adds as Fallout does (OB-SKYHDR C22); the games that keep the alpha composite blend over the sky
        // (unread).
        var oblivion = SkyMoonProfile.ForGame(BethesdaGame.Oblivion).CompositeMoonTexel(sky, texel, Vector3.One, 1f);
        AssertClose(sky + (rgb * a), oblivion, 1e-6f);
        var skyrim = SkyMoonProfile.ForGame(BethesdaGame.Skyrim).CompositeMoonTexel(sky, texel, Vector3.One, 1f);
        AssertClose(new Vector3(55.196f, 53.176f, 58.157f) / 255f, skyrim, 1e-4f);
    }

    /// <summary>
    ///     The shipped masters' fade GMSTs (35 / 20, FNV-SKYFX A2) give the engine's visibility table (A6): culled at
    ///     19:00, 2/3 at 20:00 and 04:00, fully drawn at 03:00. Near miss: the executable's 55 / 45 defaults give 03:00
    ///     no moon, the refuted claim. The masters' values themselves are pinned by FalloutMoonRetailTests.
    /// </summary>
    [Theory]
    [InlineData(19f, 0f)]
    [InlineData(20f, 2f / 3f)]
    [InlineData(3f, 1f)]
    [InlineData(4f, 2f / 3f)]
    public void ShippedFadeGmsts_GiveTheEngineVisibilityTable(float hour, float expected)
    {
        var profile = SkyMoonProfile.ForGame(BethesdaGame.FalloutNewVegas);

        Assert.Equal(expected, profile.RotatedArmDiscFade(false, hour, 0f, 0.25f, 35f, 20f), 4);
        Assert.Equal(0f, profile.RotatedArmDiscFade(false, 3f, 0f, 0.25f, 55f, 45f), 4);
        Assert.Equal(85f / 512f, profile.HalfSizeFractionFromGmst(85, null)!.Value, 7);
    }

    private static void AssertClose(Vector3 expected, Vector3 actual, float tolerance)
    {
        var difference = Vector3.Abs(expected - actual);
        Assert.True(MathF.Max(difference.X, MathF.Max(difference.Y, difference.Z)) <= tolerance,
            $"Expected {expected}, got {actual}.");
    }

    private static void AssertMisses(Vector3 drawn, Vector3 nearMiss)
    {
        var difference = Vector3.Abs(drawn - nearMiss) * 255f;
        Assert.True(MathF.Max(difference.X, MathF.Max(difference.Y, difference.Z)) > 1f,
            $"The near miss {nearMiss} is within one code of {drawn}.");
    }
}