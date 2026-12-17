using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): every conversation of the Redguard builds, against our own walk in Python,
///     written from the decoded scripts without this code (TestOutput/matrix-plan-20261116/RG-TALK/oracle/talk.py):
///     each option with its condition, every line with its speaker, place and conditions, and every end.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class RedguardTalkRetailTests
{
    private const string Demo =
        @"Builds\The Elder Scrolls Adventures - Redguard (1998-11-25, PC - Demo)\Game\Common_Files";

    private const string Disc =
        @"Builds\The Elder Scrolls Adventures - Redguard (1998-7-24, PC - Final)\Disc 1 (Install)\extracted";

    private const string RetailDigest = "b8060c4a2d99b9c7a179da881ff6e4343ef288c767ae132519178eea543ee57a";
    private const string DemoDigest = "b11b885ac9b14e052c82ac769bec76e4cd089270ebcd7c8f9c73e97f185ee172";

    /// <summary>The Steam game and the CD of July 1998 hold the same conversations.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RetailConversations_AreFollowedAsTheReferenceWalkDoes(bool disc)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = disc ? RealAssetPaths.SampleDirectory(Disc) : RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Redguard"));

        AssertConversations(root, 150, 915, 6742, RetailDigest);
    }

    /// <summary>The demo's one map.</summary>
    [Fact]
    public void DemoConversations_AreFollowedAsTheReferenceWalkDoes()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(Demo);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Redguard demo"));

        AssertConversations(root, 46, 334, 3220, DemoDigest);
    }

    private static void AssertConversations(string root, int menus, int options, int rows, string digest)
    {
        var read = RedguardConversationReader.Read(root, out _, TestContext.Current.CancellationToken);
        var lines = read.SelectMany(static menu => menu.Choices.SelectMany(choice => Lines(menu, choice))).ToList();
        Assert.Equal((menus, options, rows),
            (read.Count, read.Sum(static menu => menu.Choices.Count), lines.Count));
        Assert.Equal(digest, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            string.Join('\n', lines)))));
    }

    private static IEnumerable<string> Lines(RedguardTalkMenu menu, RedguardTalkChoice choice)
    {
        var map = menu.Map.ToUpperInvariant();
        yield return string.Create(CultureInfo.InvariantCulture,
            $"{map} {menu.Actor} 0x{menu.Offset:X} {choice.Answer} {choice.Tag} [{choice.Condition}]");
        foreach (var line in choice.Lines)
        {
            var speaker = line.Player ? "player" : line.Speaker ?? "me";
            yield return string.Create(CultureInfo.InvariantCulture,
                $"  line | {line.Tag} | {speaker} | {line.Offset}{When(line.Conditions)}");
        }

        foreach (var end in choice.Ends)
        {
            yield return end.MenuOffset is { } offset
                ? string.Create(CultureInfo.InvariantCulture, $"  menu | {offset}{When(end.Conditions)}")
                : "  over" + When(end.Conditions);
        }
    }

    private static string When(IReadOnlyList<string> conditions)
    {
        return conditions.Count == 0 ? string.Empty : " when " + string.Join(" / ", conditions);
    }
}
