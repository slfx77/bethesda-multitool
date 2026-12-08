using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Localization;
using Xunit;
using F = BethesdaMultitool.Tests.Core.Formats.VanBuren.VanBurenScriptFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.VanBuren;

/// <summary>
///     Speakers in the Van Buren Dialogue view show their resource.rht names without the stored number
///     (<c>07 Radian</c> as Radian; review update 141, the choice "Drop the number"), unless two speakers would then read
///     the same; editor ids keep the stored name. Near misses: the number kept, a name that is only digits emptied, two
///     speakers that become the same name.
/// </summary>
public sealed class VanBurenSpeakerNamesTests
{
    private static readonly IStringCatalog Strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

    private static VanBurenDialogueView View(params string[] names)
    {
        var records = new RecordCollection { Game = BethesdaGame.VanBuren };
        var table = VanBurenStringTable.Parse(VanBurenSyntheticInstall.StringTable(F.Strings), "English.stf");
        var sources = names.Select(static name => new VanBurenDialogueSource(name, F.ParsedConversation())).ToList();
        return VanBurenDialogueView.Build(sources, table, records, Strings, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("07 Radian", "Radian")]
    [InlineData("10 Sheriff", "Sheriff")]
    [InlineData("00 Corporal Armstrong", "Corporal Armstrong")]
    [InlineData("00_Testocles", "Testocles")]
    [InlineData("Fo3normaltalk", "Fo3normaltalk")]
    [InlineData("42", "42")]
    [InlineData("07 ", "07 ")]
    [InlineData("7Up", "7Up")]
    public void TheStoredNumberIsDropped(string stored, string shown)
    {
        Assert.Equal(shown, VanBurenSpeakerNames.WithoutNumber(stored));
    }

    /// <summary>A conversation with no template names its speaker Radian; the editor id stays 07 Radian.</summary>
    [Fact]
    public void TheViewShowsTheSpeakerWithoutTheNumber()
    {
        var view = View("07 Radian");
        var conversation = Assert.Single(view.Conversations);

        Assert.Equal("Radian", view.Names.GetDisplayName(conversation.SpeakerFormId));
        Assert.Equal("07 Radian", view.Names.GetEditorId(conversation.SpeakerFormId));
        Assert.Equal("07 Radian", conversation.Name);
    }

    /// <summary>Two speakers that would both read Radian keep their stored names.</summary>
    [Fact]
    public void SpeakersThatWouldReadTheSameKeepTheirStoredNames()
    {
        var view = View("07 Radian", "08 Radian");

        Assert.Equal(["07 Radian", "08 Radian"],
            view.Conversations.Select(conversation => view.Names.GetDisplayName(conversation.SpeakerFormId)));
    }
}
