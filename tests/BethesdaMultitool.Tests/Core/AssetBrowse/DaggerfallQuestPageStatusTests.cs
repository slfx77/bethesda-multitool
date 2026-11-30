using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     What a quest page says besides its quest: the status line from each half's own provenance, the links note, the
///     document for every preparation status and for a fault, the host and link messages, and the host controls'
///     captions, every one an authored English resource that formats with the arguments it is given and holds no em or
///     en dash.
/// </summary>
public sealed class DaggerfallQuestPageStatusTests
{
    private static readonly string[] HalfNames = ["Program (A.QBN)", "Text (A.QRC)"];

    private static readonly string[] HalfValues =
        [@"read from lower\ARENA2, 1,234 bytes", "not in this source (observed when the source was listed)"];

    private static readonly string[] QuestReturnSuffixes =
    [
        "AutomationProperties.HelpText", "Content", "[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name",
        "[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip"
    ];

    /// <summary>
    ///     Each status that produced no quest gets its own caption (the reason raw where it has one), a fact per half
    ///     naming what was read, and no reference. ⛔ Rival: one caption for every status.
    /// </summary>
    /// <param name="status">The preparation status.</param>
    /// <param name="caption">The English caption the page shows.</param>
    [Theory]
    [InlineData(DaggerfallQuestPreparationStatus.Unavailable, "This quest cannot be shown: why {0}")]
    [InlineData(DaggerfallQuestPreparationStatus.InvalidInput,
        "This file does not read as a quest within the page's limits: why {0}")]
    [InlineData(DaggerfallQuestPreparationStatus.Busy,
        "Two quest pages are still being read. Select the quest again in a moment.")]
    [InlineData(DaggerfallQuestPreparationStatus.CleanupRequired,
        "An earlier quest read could not release this source. Reload the source in Explore to retry.")]
    [InlineData(DaggerfallQuestPreparationStatus.Retired, "The source this quest belongs to is closing.")]
    internal void StatusDocument_NamesTheStatusAndEachHalf(DaggerfallQuestPreparationStatus status, string caption)
    {
        var catalog = new EnglishQuestCatalog();
        var preview = Preview(status, Component(DaggerfallQuestAvailability.Readable, @"ARENA2\A.QBN", "lower", 1234),
            Component(DaggerfallQuestAvailability.AbsentObserved, @"ARENA2\A.QRC", null, null));

        var document = DaggerfallQuestPageStatus.StatusDocument(preview, new object());

        Assert.Equal("A.QRC", document.Title.Resolve(catalog));
        Assert.Equal(caption, document.Caption!.Resolve(catalog));
        Assert.Equal(HalfNames, document.Facts.Select(fact => fact.Name.Resolve(catalog)));
        Assert.Equal(HalfValues, document.Facts.Select(fact => fact.Value.Resolve(catalog)));
        Assert.Equal("why {0}", document.Note!.Resolve(catalog));
        Assert.Empty(document.Links);
        Assert.Equal(0, document.Domain.TargetCount);
        Assert.Empty(catalog.Missing);
    }

    /// <summary>
    ///     The status line names where each half was actually read from, the program first, or that it was observed
    ///     absent. ⛔ Rival: the selected file's provenance for both halves.
    /// </summary>
    [Fact]
    public void StatusLine_UsesEachHalfsActualSource()
    {
        var catalog = new EnglishQuestCatalog();
        var both = Preview(DaggerfallQuestPreparationStatus.Prepared,
            Component(DaggerfallQuestAvailability.Readable, "A.QBN", "lower", 60),
            Component(DaggerfallQuestAvailability.Readable, "A.QRC", "upper", 40));
        var textAbsent = Preview(DaggerfallQuestPreparationStatus.Prepared,
            Component(DaggerfallQuestAvailability.Readable, "A.QBN", "lower", 60),
            Component(DaggerfallQuestAvailability.AbsentObserved, "A.QRC", null, null));
        var neither = Preview(DaggerfallQuestPreparationStatus.Prepared, null, null);

        Assert.Equal("A.QBN read from lower; A.QRC read from upper",
            DaggerfallQuestPageStatus.StatusLine(both)!.Resolve(catalog));
        Assert.Equal("A.QBN read from lower; A.QRC is not in this source (observed when the source was listed)",
            DaggerfallQuestPageStatus.StatusLine(textAbsent)!.Resolve(catalog));
        Assert.Null(DaggerfallQuestPageStatus.StatusLine(neither));
        Assert.Empty(catalog.Missing);
    }

    /// <summary>
    ///     The status line names the folder or archive a half was read from by its own last name and the entry's folders
    ///     inside the source, never the location on this computer: a Windows install path, a path written with forward
    ///     slashes and a source ending in a separator all give ARENA2, and an archive source gives its file name. ⛔
    ///     Rival: the source as stored (the E: path the looks of November 24 showed, which the owner's note of
    ///     November 23 asks to remove).
    /// </summary>
    [Fact]
    public void StatusLine_NamesTheGameFolder_NeverThePathOnThisComputer()
    {
        var catalog = new EnglishQuestCatalog();
        const string steam = @"E:\SteamLibrary\SteamApps\common\The Elder Scrolls Daggerfall\DF\DAGGER\ARENA2";
        var windows = Preview(DaggerfallQuestPreparationStatus.Prepared,
            Component(DaggerfallQuestAvailability.Readable, "B0B71Y03.QBN", steam, 60),
            Component(DaggerfallQuestAvailability.Readable, "B0B71Y03.QRC", "/home/player/dagger/ARENA2/", 40));
        var nested = Preview(DaggerfallQuestPreparationStatus.Prepared,
            Component(DaggerfallQuestAvailability.Readable, "ARENA2/B0B71Y03.QBN", @"D:\Games\DAGGER", 60),
            Component(DaggerfallQuestAvailability.Readable, "B0B71Y03.QRC", @"F:\DAGGER\ARENA2\PACKED.DAT", 40));

        var line = DaggerfallQuestPageStatus.StatusLine(windows)!.Resolve(catalog);

        Assert.Equal("B0B71Y03.QBN read from ARENA2; B0B71Y03.QRC read from ARENA2", line);
        Assert.Equal(@"B0B71Y03.QBN read from DAGGER\ARENA2; B0B71Y03.QRC read from PACKED.DAT",
            DaggerfallQuestPageStatus.StatusLine(nested)!.Resolve(catalog));
        Assert.Equal("read from ARENA2, 60 bytes", DaggerfallQuestPageStatus.StatusDocument(
                windows with { Status = DaggerfallQuestPreparationStatus.Unavailable }, new object()).Facts[0].Value
            .Resolve(catalog));
        Assert.Equal(@"ARENA2\COUNT.DAT", DaggerfallQuestGamePath.Of(
            Component(DaggerfallQuestAvailability.Readable, "COUNT.DAT", steam, 89)));
        Assert.Empty(catalog.Missing);
    }

    /// <summary>
    ///     The links note says why each kind of link the host refused does not open, once per kind in link-kind order,
    ///     and nothing when nothing was refused; a refused movie or face sheet of a page that opens them is one whose
    ///     file is not beside the quest, the movie's sentence first. ⛔ Rivals: a sentence per refused link (records
    ///     twice), the policy's refusals whatever the page holds (sounds on a page without a sound link), and a face
    ///     sheet called a movie (the note before DF-QUEST-PORTRAITS, which had no face link to refuse).
    /// </summary>
    [Fact]
    public void RefusedLinks_SaysWhyEachRefusedKindDoesNotOpen()
    {
        var catalog = new EnglishQuestCatalog();
        var assets = DaggerfallQuestLinkPolicy.ForHost(DaggerfallQuestPageHostKind.Assets, mapsAvailable: false);
        var data = DaggerfallQuestLinkPolicy.ForHost(DaggerfallQuestPageHostKind.Data, mapsAvailable: true);
        DaggerfallQuestLinkTarget[] refusedOnAssets =
        [
            DaggerfallQuestLinkTarget.Sound(0),
            DaggerfallQuestLinkTarget.Record(DaggerfallRecordSource.LocationRecordType, 1),
            DaggerfallQuestLinkTarget.Map(17, 179, false),
            DaggerfallQuestLinkTarget.Record(DaggerfallRecordSource.QuestRecordType, 2)
        ];

        Assert.Null(DaggerfallQuestPageStatus.RefusedLinks([], data));
        Assert.Equal("Record links open from Explore > Data > Records. Place links need the Map Viewer to show " +
                     "this source's world. Sounds play from their records in Explore > Data > Records.",
            DaggerfallQuestPageStatus.RefusedLinks(refusedOnAssets, assets)!.Resolve(catalog));
        Assert.Equal("A movie link opens only when its file is beside the quest in this source.",
            DaggerfallQuestPageStatus.RefusedLinks([DaggerfallQuestLinkTarget.Asset("ANIM0008.VID")], data)!
                .Resolve(catalog));
        Assert.Equal("Movie links do not open here.", DaggerfallQuestPageStatus.RefusedLinks(
            [DaggerfallQuestLinkTarget.Asset("ANIM0007.VID")], data with { Assets = false })!.Resolve(catalog));
        Assert.Equal("A face link opens only when its sheet is beside the quest in this source.",
            DaggerfallQuestPageStatus.RefusedLinks(
                [DaggerfallQuestLinkTarget.Asset("FACE11I0.CIF"), DaggerfallQuestLinkTarget.Asset("KIDS00I0.CIF")],
                data)!.Resolve(catalog));
        Assert.Equal("A movie link opens only when its file is beside the quest in this source. A face link opens " +
                     "only when its sheet is beside the quest in this source.",
            DaggerfallQuestPageStatus.RefusedLinks(
                [DaggerfallQuestLinkTarget.Asset("FACE10I0.CIF"), DaggerfallQuestLinkTarget.Asset("ANIM0008.VID")],
                assets)!.Resolve(catalog));
        Assert.Equal("Face links do not open here.", DaggerfallQuestPageStatus.RefusedLinks(
            [DaggerfallQuestLinkTarget.Asset("FACE00I0.CIF")], data with { Assets = false })!.Resolve(catalog));
        Assert.Empty(catalog.Missing);
    }

    /// <summary>
    ///     Every status, message and link outcome uses an authored key, and the keys used are exactly the listed ones:
    ///     so each listed key is held to the arguments it is really given.
    /// </summary>
    [Fact]
    public void EveryPageKeyIsAuthoredAndUsed()
    {
        var catalog = new EnglishQuestCatalog();
        var halves = new[]
        {
            Component(DaggerfallQuestAvailability.Readable, "A.QBN", "lower", 60),
            Component(DaggerfallQuestAvailability.AbsentObserved, "A.QRC", null, null),
            Component(DaggerfallQuestAvailability.Unavailable, "A.QBN", null, null),
            Component(DaggerfallQuestAvailability.InvalidInput, "A.QRC", null, null),
            Component(DaggerfallQuestAvailability.NotPrepared, "A.QBN", null, null)
        };
        var documents = Enum.GetValues<DaggerfallQuestPreparationStatus>()
            .Select(status =>
                DaggerfallQuestPageStatus.StatusDocument(Preview(status, halves[2], halves[3]), new object()))
            .Append(DaggerfallQuestPageStatus.StatusDocument(Preview(DaggerfallQuestPreparationStatus.Unavailable,
                halves[0], halves[4]), new object()))
            .Append(DaggerfallQuestPageStatus.StatusDocument(Preview(DaggerfallQuestPreparationStatus.Unavailable,
                halves[0], halves[1]), new object()))
            .Append(DaggerfallQuestPageStatus.FailureDocument("A.QRC", new InvalidOperationException("fault"),
                new object(), 1))
            .Append(DaggerfallQuestPageStatus.MessageDocument("S0000002", DaggerfallQuestPageStatus.NoSource(),
                new object(), 1));
        DocumentText[] messages =
        [
            DaggerfallQuestPageStatus.Preparing("A.QRC"),
            DaggerfallQuestPageStatus.StatusLine(Preview(DaggerfallQuestPreparationStatus.Prepared, halves[0],
                halves[1]))!,
            DaggerfallQuestPageStatus.NoQuestFiles("S0000002"),
            DaggerfallQuestPageStatus.AmbiguousQuestFiles("S0000002"),
            DaggerfallQuestPageStatus.LinkStale(),
            DaggerfallQuestPageStatus.LinkMapsNotRouted(),
            DaggerfallQuestPageStatus.LinkNoWorld(),
            DaggerfallQuestPageStatus.LinkMapNotListed("daggerfall/location/17/179"),
            DaggerfallQuestPageStatus.LinkMapNoView("Castle 179", "no scene"),
            DaggerfallQuestPageStatus.LinkMapNoView("Castle 179", null),
            DaggerfallQuestPageStatus.LinkAssetMissing("ANIM0007.VID"),
            DaggerfallQuestPageStatus.LinkNotAvailable(),
            DaggerfallQuestPageStatus.RefusedLinks(
            [
                DaggerfallQuestLinkTarget.Record(DaggerfallRecordSource.QuestRecordType, 1),
                DaggerfallQuestLinkTarget.Map(17, 179, true), DaggerfallQuestLinkTarget.Asset("ANIM0008.VID"),
                DaggerfallQuestLinkTarget.Sound(0)
            ], DaggerfallQuestLinkPolicy.ForHost(DaggerfallQuestPageHostKind.Assets, mapsAvailable: false))!,
            DaggerfallQuestPageStatus.RefusedLinks([DaggerfallQuestLinkTarget.Asset("ANIM0007.VID")],
                DaggerfallQuestLinkPolicy.All with { Assets = false })!,
            DaggerfallQuestPageStatus.RefusedLinks([DaggerfallQuestLinkTarget.Asset("FACE10I0.CIF")],
                DaggerfallQuestLinkPolicy.All)!,
            DaggerfallQuestPageStatus.RefusedLinks([DaggerfallQuestLinkTarget.Asset("KIDS00I0.CIF")],
                DaggerfallQuestLinkPolicy.All with { Assets = false })!,
            DocumentText.Resource(DaggerfallQuestPageStatus.StatusNameKey),
            DocumentText.Resource(DaggerfallQuestPageStatus.DetailsNameKey)
        ];
        var texts = documents.SelectMany(document => new[] { document.Title, document.Caption, document.Note }
                .Concat(document.Facts.SelectMany(fact => new[] { fact.Name, fact.Value })))
            .OfType<DocumentText>()
            .Concat(messages);

        var resolved = texts.Select(text => text.Resolve(catalog)).ToList();

        Assert.NotEmpty(resolved);
        Assert.Empty(catalog.Missing);
        Assert.Equal(DaggerfallQuestPageStatus.ResourceKeys.Order(StringComparer.Ordinal),
            catalog.Keys.Where(key => key.StartsWith("DaggerfallQuestPage_", StringComparison.Ordinal)));
        Assert.All(DaggerfallQuestPageStatus.ResourceKeys, AssertAuthored);
    }

    /// <summary>A fault's message is shown raw, braces and all, beside the selected file's name.</summary>
    [Fact]
    public void FailureDocument_KeepsTheMessageRaw()
    {
        var catalog = new EnglishQuestCatalog();

        var document = DaggerfallQuestPageStatus.FailureDocument("A.QRC",
            new InvalidDataException("Bad {0} value: 100%"), new object(), 7);

        Assert.Equal("A.QRC", document.Title.Resolve(catalog));
        Assert.Equal("The quest could not be read: Bad {0} value: 100%", document.Caption!.Resolve(catalog));
        Assert.Equal(7, document.Domain.SourceGeneration);
        Assert.Empty(document.Links);
    }

    /// <summary>
    ///     The host controls' captions (the Data pane's Quest | Fields switch, the Assets pane's Back to quest button
    ///     and its named forms) are authored, dash-free and format with the arguments the panes pass.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="arguments">How many arguments the pane passes.</param>
    [Theory]
    [InlineData("Records_QuestMode.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name", 0)]
    [InlineData("Records_QuestModeQuest.Text", 0)]
    [InlineData("Records_QuestModeFields.Text", 0)]
    [InlineData("Assets_QuestReturn.Content", 0)]
    [InlineData("Assets_QuestReturn.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name", 0)]
    [InlineData("Assets_QuestReturn.AutomationProperties.HelpText", 0)]
    [InlineData("Assets_QuestReturn.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip", 0)]
    [InlineData("Assets_QuestReturnNamed", 1)]
    [InlineData("Assets_QuestReturnNamedName", 1)]
    [InlineData("DaggerfallQuest_LinkInTask", 2)]
    public void HostCaptionsAreAuthoredAndFormat(string key, int arguments)
    {
        AssertAuthored(key);
        var values = Enumerable.Range(1, arguments).Select(static value => (object)("arg" + value)).ToArray();
        var formatted = string.Format(CultureInfo.InvariantCulture, EnglishResources.All[key], values);
        Assert.All(values, value => Assert.Contains((string)value, formatted, StringComparison.Ordinal));
    }

    /// <summary>
    ///     The Back to quest button is captioned through RuntimeLocalization.Uid, whose binder resolves help text only
    ///     as "AutomationProperties.HelpText"; the named forms the pane sets later are separate keys, outside the Uid
    ///     prefix.
    /// </summary>
    [Fact]
    public void QuestReturnUidKeysUseTheSpellingsTheUidBinderResolves()
    {
        var suffixes = EnglishResources.All.Keys
            .Where(key => key.StartsWith("Assets_QuestReturn.", StringComparison.Ordinal))
            .Select(key => key["Assets_QuestReturn.".Length..])
            .Order(StringComparer.Ordinal);

        Assert.Equal(QuestReturnSuffixes.Order(StringComparer.Ordinal), suffixes);
        Assert.Single(EnglishResources.All.Keys, key => key.StartsWith("Records_QuestMode.", StringComparison.Ordinal));
    }

    private static void AssertAuthored(string key)
    {
        Assert.True(EnglishResources.All.TryGetValue(key, out var text), key);
        Assert.False(string.IsNullOrWhiteSpace(text), key);
        Assert.DoesNotContain((char)0x2014, text);
        Assert.DoesNotContain((char)0x2013, text);
    }

    private static DaggerfallQuestComponent Component(DaggerfallQuestAvailability availability, string path,
        string? source, int? length)
    {
        return new DaggerfallQuestComponent(availability, path, source, source is null ? null : path, length, null,
            "why", source is null ? [] : [source]);
    }

    private static DaggerfallQuestPreview Preview(DaggerfallQuestPreparationStatus status,
        DaggerfallQuestComponent? program, DaggerfallQuestComponent? text)
    {
        return new DaggerfallQuestPreview(Guid.NewGuid(), "source", 1, 0, status, "why {0}", @"ARENA2\A.QRC", program,
            text, null, null, null, null, []);
    }
}

/// <summary>Resolves keys from the English resources, recording each key asked for and each one missing.</summary>
internal sealed class EnglishQuestCatalog : IStringCatalog
{
    /// <summary>Every key resolved, in ordinal order.</summary>
    public SortedSet<string> Keys { get; } = new(StringComparer.Ordinal);

    /// <summary>Every key the English resources lack.</summary>
    public SortedSet<string> Missing { get; } = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public CultureInfo Culture => CultureInfo.InvariantCulture;

    /// <inheritdoc />
    public string GetString(string key)
    {
        Keys.Add(key);
        if (EnglishResources.All.TryGetValue(key, out var text))
        {
            return text;
        }

        Missing.Add(key);
        return key;
    }

    /// <inheritdoc />
    public string Format(string key, params object?[] arguments)
    {
        return string.Format(CultureInfo.InvariantCulture, GetString(key), arguments);
    }
}
