using BethesdaMultitool.Core.Formats.Papyrus;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Papyrus;

/// <summary>
///     VMAD-DECODE: the path a script name takes in a game's Data mount (our rule, measured on the installs:
///     VMAD-PAPYRUS design D11). Fallout 76 installs client copies under Scripts\Client.
/// </summary>
public sealed class PapyrusScriptLocatorTests
{
    [Theory]
    [InlineData(BethesdaGame.Skyrim, "QF_X", @"Scripts\QF_X.pex")]
    [InlineData(BethesdaGame.Fallout4, "Fragments:Quests:QF_Y", @"Scripts\Fragments\Quests\QF_Y.pex")]
    [InlineData(BethesdaGame.Fallout76, "Fragments:Quests:QF_Y", @"Scripts\Client\Fragments\Quests\QF_Y.pex")]
    [InlineData(BethesdaGame.Starfield, "Fragments:Quests:QF_Y", @"Scripts\Fragments\Quests\QF_Y.pex")]
    public void A_script_name_maps_to_its_compiled_file(BethesdaGame game, string scriptName, string expected)
    {
        ArgumentNullException.ThrowIfNull(scriptName);
        ArgumentNullException.ThrowIfNull(expected);

        // Near misses: the namespace separator kept as ':' and Fallout 76 looked up without Client.
        Assert.Equal(expected, PapyrusScriptLocator.CandidatePath(game, scriptName));
    }

    [Fact]
    public void A_game_without_Papyrus_has_no_path()
    {
        Assert.Null(PapyrusScriptLocator.CandidatePath(BethesdaGame.FalloutNewVegas, "QF_X"));
        Assert.Null(PapyrusScriptLocator.CandidatePath(BethesdaGame.Morrowind, "QF_X"));
    }
}
