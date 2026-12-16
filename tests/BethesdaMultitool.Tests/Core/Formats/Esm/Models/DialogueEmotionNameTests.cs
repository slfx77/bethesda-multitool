using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Models;

/// <summary>
///     The names of a response's emotion as each game's editor lists them: the string tables of Geck.exe and of
///     Skyrim's CreationKit.exe, which differ in the last entry alone.
/// </summary>
public sealed class DialogueEmotionNameTests
{
    private static readonly string[] NewVegas =
        ["Neutral", "Anger", "Disgust", "Fear", "Sad", "Happy", "Surprise", "Pained"];

    private static readonly string[] Skyrim =
        ["Neutral", "Anger", "Disgust", "Fear", "Sad", "Happy", "Surprise", "Puzzled"];

    [Fact]
    public void EachGame_NamesItsOwnEmotions()
    {
        Assert.Equal(NewVegas, Names(null));
        Assert.Equal(Skyrim, Names(BethesdaGame.Skyrim));
    }

    private static string[] Names(BethesdaGame? game) =>
        [.. Enumerable.Range(0, 8).Select(type => new DialogueResponse
        {
            EmotionType = (uint)type,
            EmotionGame = game
        }.EmotionName)];
}
