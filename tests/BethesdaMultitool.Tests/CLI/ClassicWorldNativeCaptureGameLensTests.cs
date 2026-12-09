using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     <c>render classic-world --game-lens</c>'s checks (<see cref="ClassicWorldNativeCaptureSelection.ApplyGameLens" />),
///     which the Windows capture calls before any scene loads: a strength of 0 sets nothing; a strength above 0 and at most
///     1 sets Stormhold's or Dawnstar's game depth scale on the source (its floor and ceiling sets stay on: lens doors,
///     design d20 3.7); any other strength, and the lens beside <c>--no-fog</c>, are refused before the source is
///     touched.
/// </summary>
public sealed class ClassicWorldNativeCaptureGameLensTests
{
    /// <summary>
    ///     0 leaves a Stormhold source as it was; 1 and 0.5 set the scale at that strength, and the source hides neither
    ///     the floor nor the ceiling (lens doors since design d20 3.7). Controls that must fail: a strength of 0 that sets
    ///     the scale; a valid strength that sets nothing or another strength; the lens hiding the floor or ceiling (the
    ///     rule before P3).
    /// </summary>
    /// <param name="strength">The --game-lens strength.</param>
    /// <param name="set">Whether the scale is set.</param>
    [Theory]
    [InlineData(0.0, false)]
    [InlineData(1.0, true)]
    [InlineData(0.5, true)]
    public async Task AValidStrength_SetsTheScaleOnAStormholdSource(double strength, bool set)
    {
        var folder = Directory.CreateTempSubdirectory("bmt-game-lens-");
        try
        {
            await using var source = ClassicWorldAdapters.TryOpen(GameProfiles.For(BethesdaGame.Stormhold),
                folder.FullName, 1);
            Assert.NotNull(source);

            ClassicWorldNativeCaptureSelection.ApplyGameLens(Options(strength, false), source);

            Assert.Equal(set ? strength : 0, source.TravelsGameLens);
            Assert.DoesNotContain("scene.terrain", source.HiddenLayerSets);
            Assert.DoesNotContain("scene.ceilings", source.HiddenLayerSets);
        }
        finally
        {
            folder.Delete(true);
        }
    }

    /// <summary>
    ///     A strength outside (0, 1] (below 0, above 1, not a number) and the lens beside --no-fog are refused with an
    ///     argument error naming the option, and the source is left as it was. Control that must fail: a check that lets
    ///     NaN through (NaN fails every comparison, so a check written as "below 0 or above 1" would admit it).
    /// </summary>
    /// <param name="strength">The --game-lens strength.</param>
    /// <param name="noFog">Whether --no-fog is given too.</param>
    /// <param name="message">The refusal's words.</param>
    [Theory]
    [InlineData(-0.5, false, "--game-lens is a strength above 0 and at most 1.")]
    [InlineData(1.5, false, "--game-lens is a strength above 0 and at most 1.")]
    [InlineData(double.NaN, false, "--game-lens is a strength above 0 and at most 1.")]
    [InlineData(1.0, true, "--game-lens draws through the fog's copy: drop --no-fog.")]
    public async Task AnInvalidRequest_IsRefusedBeforeTheSourceChanges(double strength, bool noFog, string message)
    {
        var folder = Directory.CreateTempSubdirectory("bmt-game-lens-");
        try
        {
            await using var source = ClassicWorldAdapters.TryOpen(GameProfiles.For(BethesdaGame.Stormhold),
                folder.FullName, 1);
            Assert.NotNull(source);

            var refusal = Assert.Throws<ArgumentException>(() =>
                ClassicWorldNativeCaptureSelection.ApplyGameLens(Options(strength, noFog), source));

            Assert.StartsWith(message, refusal.Message, StringComparison.Ordinal);
            Assert.Equal(0, source.TravelsGameLens);
        }
        finally
        {
            folder.Delete(true);
        }
    }

    /// <summary>
    ///     The lens beside --fill-view is refused with an argument error naming both options, and the source is left as
    ///     it was: the lens draws the game's 176 x 156 view in its own frame (unframed, the side art reads its black
    ///     beyond the game's columns; the review of November 30, 2026). Control that must fail: the same request
    ///     without --fill-view is accepted (<see cref="AValidStrength_SetsTheScaleOnAStormholdSource" />).
    /// </summary>
    [Fact]
    public async Task TheLensBesideFillView_IsRefusedBeforeTheSourceChanges()
    {
        var folder = Directory.CreateTempSubdirectory("bmt-game-lens-");
        try
        {
            await using var source = ClassicWorldAdapters.TryOpen(GameProfiles.For(BethesdaGame.Stormhold),
                folder.FullName, 1);
            Assert.NotNull(source);

            var refusal = Assert.Throws<ArgumentException>(() =>
                ClassicWorldNativeCaptureSelection.ApplyGameLens(Options(1.0, false, true), source));

            Assert.StartsWith("--game-lens draws the game's 176 x 156 view in its own frame: drop --fill-view.",
                refusal.Message, StringComparison.Ordinal);
            Assert.Equal(0, source.TravelsGameLens);
        }
        finally
        {
            folder.Delete(true);
        }
    }

    /// <summary>A capture request with a lens strength, a fog choice and a fill choice; nothing else is set.</summary>
    private static ClassicWorldNativeCaptureOptions Options(double strength, bool noFog, bool fillsView = false)
    {
        return new ClassicWorldNativeCaptureOptions("install", null, "travels/dungeon/2", "capture.png", false, null,
            null)
        {
            GameLens = strength,
            NoFog = noFog,
            FillsView = fillsView
        };
    }
}
