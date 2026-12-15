using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): every line and every reply option of the Dialogue tab's view of the four Fallout
///     builds of Sample/Builds, against a reader that shares no code and no rules with the app. FO12-DIALOGUE-TEST
///     oracle/int_oracle.py (December 15, 2026) decodes each script's bytecode in a straight line, takes a call's
///     arguments from the spans before it, follows calls, option targets and stored procedure names from the handlers
///     each executable lists, and reads the message files itself; the older counts of these views were pinned with a
///     model of the app's own reader.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class FalloutDialogueScriptsRetailTests
{
    private const string Fallout1Cd = @"Builds\Fallout (1997-9-30, PC - Final)";
    private const string Fallout1Steam = @"Builds\Fallout (2023-6-13, Steam - Final)";
    private const string Fallout2Cd = @"Builds\Fallout 2 (1998-10-22, PC - Final)";
    private const string Fallout2Steam = @"Builds\Fallout 2 (2022-7-1, Steam - Final)";

    private static readonly IStringCatalog Strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

    /// <summary>
    ///     One row per reply, message and option call a script reaches: where it stands, its message list and number,
    ///     the Intelligence an option asks, the procedure it leads to, and the text the message file holds. A call
    ///     whose list or number the script computes counts as computed and compares by its place, gate and target.
    /// </summary>
    [Theory]
    [InlineData("fallout1-cd", 283, 5_728, 8_617, 379, 13_186,
        "41ab12b786ed4f41e0aeececc7d16c6afa0722287c8eaa54c27f6a631f6ff400")]
    [InlineData("fallout1-steam", 283, 5_731, 8_618, 380, 13_189,
        "89ea137171c02349c075c551b48a448aa765aca4b4d1abc5ec8aa46943fc082a")]
    [InlineData("fallout2-cd", 468, 10_667, 24_271, 2_101, 28_288,
        "60c320c14caedaeeec547a4b023a8a7706b14dc41ed078f67c2554c4fe77adbc")]
    [InlineData("fallout2-steam", 468, 10_657, 24_274, 2_115, 28_267,
        "b6dfe07de57e358ad0d1a250807136a7180d153cb16043500dc60474973dc993")]
    public void EveryLineAndOptionIsTheOneReadOutsideTheApp(
        string build, int scripts, int lines, int options, int computed, int texts, string digest)
    {
        var view = Read(build);
        var rows = view.Scripts.SelectMany(static script => Rows(script.Conversation))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

        var fields = rows.ConvertAll(static row => row.Split('\t'));
        Assert.Equal((scripts, lines, options), (view.Scripts.Count, fields.Count(static row => row[2] == "L"),
            fields.Count(static row => row[2] == "O")));
        Assert.Equal((computed, texts), (fields.Count(static row => row[3] == "?"),
            fields.Count(static row => row[7] != "-")));
        var joined = Encoding.UTF8.GetBytes(string.Join('\n', rows));
        Assert.Equal(digest, Convert.ToHexStringLower(SHA256.HashData(joined)));
    }

    /// <summary>The rows of one script, a call that several steps show once for each of them.</summary>
    private static IEnumerable<string> Rows(FalloutConversation conversation)
    {
        var stem = conversation.Stem.ToUpperInvariant();
        foreach (var row in conversation.Steps.Concat(conversation.ChoiceSteps).SelectMany(static step => step.Rows))
        {
            if (row is { Kind: FalloutStepRowKind.Line, Message: { } message, Offset: { } offset })
            {
                yield return Row(stem, offset, "L", message, "-", "-");
            }

            foreach (var option in row.Options)
            {
                var gate = option.IsIntelligenceOption ? Number(option.Intelligence) : "-";
                yield return Row(stem, option.Offset, "O", option.Message, gate, Number(option.Target));
            }
        }
    }

    private static string Row(string stem, int offset, string kind, FalloutMessageRef message, string gate,
        string target)
    {
        var constant = message is
        {
            Kind: FalloutMessageRefKind.Text or FalloutMessageRefKind.NoSuchMessage or FalloutMessageRefKind.Unlisted,
            List: not null, Numbers.Count: 1
        };
        var list = constant ? Number(message.List) : "?";
        var number = constant ? Number(message.Numbers[0]) : "?";
        return string.Join('\t', stem, offset.ToString("X", CultureInfo.InvariantCulture), kind, list, number, gate,
            target, constant ? Letters(message.Texts[0]) : "-");
    }

    /// <summary>The text's printable ASCII without blanks and line ends; a missing text is "-".</summary>
    private static string Letters(string? text)
    {
        if (text is null)
        {
            return "-";
        }

        var letters = string.Concat(text.Where(static letter => letter is > ' ' and < '\u007F'));
        return letters.Length > 0 ? letters : "(empty)";
    }

    private static string Number(int? value)
    {
        return value?.ToString(CultureInfo.InvariantCulture) ?? "?";
    }

    private static FalloutDialogueView Read(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var directory = RealAssetPaths.SampleDirectory(build switch
        {
            "fallout1-cd" => Fallout1Cd,
            "fallout1-steam" => Fallout1Steam,
            "fallout2-cd" => Fallout2Cd,
            _ => Fallout2Steam
        });
        Assert.SkipWhen(directory is null, RealAssetPaths.SkipMessage(build));
        Assert.True(FalloutScriptInstall.TryLocate(directory, out var game, out var root), directory);
        return FalloutDialogueView.Read(game, root, Strings, TestContext.Current.CancellationToken);
    }
}
