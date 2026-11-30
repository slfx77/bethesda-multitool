using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Browsing;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks of the quest page's hosts against the Steam install, opened as Explore
///     opens it (<see cref="AssetBrowseSession.TryOpenGameRoot" />): every quest name finds its leaf, every program's
///     page links only to what the source opens through the Data pane's policy, and P0B1XL08 shows the game's missing
///     text. The expected figures are earlier pins (<c>DaggerfallQuestReferenceRetailTests</c>, the quest view design's
///     section 1.2), not measurements of this code.
/// </summary>
/// <remarks>
///     The Q4a preview measured its admission on four quests only; this is the first all-quest run through the VFS. A
///     page a preview limit refuses here is a finding to report, never a reason to loosen the test.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallQuestPageRetailTests
{
    private static readonly DaggerfallQuestLinkPolicy DataPolicy =
        DaggerfallQuestLinkPolicy.ForHost(DaggerfallQuestPageHostKind.Data, mapsAvailable: true);

    private static readonly string[] TextOnlyQuests = ["M0B40Y04", "P0B10L08"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     All 234 quest names find their leaf in the tree's root, where the game-root mount puts ARENA2: a QBN for the
    ///     232 programs and the QRC of the two text-only quests, none ambiguous.
    /// </summary>
    [Fact]
    public void Steam_EveryQuestName_FindsItsLeafAtTheRoot()
    {
        var arena2 = RequireArena2();
        using var session = OpenSession(arena2);

        var matches = DaggerfallQuestFile.EnumerateNames(arena2)
            .Select(name => (Name: name, Match: DaggerfallQuestAssetLocator.FindQuest(session.Root, name))).ToList();

        Assert.Equal(234, matches.Count);
        Assert.All(matches, match =>
        {
            Assert.False(match.Match.Ambiguous, match.Name);
            Assert.NotNull(match.Match.Node);
            Assert.DoesNotContain("\\", match.Match.Node.VirtualPath, StringComparison.Ordinal);
        });
        Assert.Equal(232, matches.Count(match =>
            match.Match.Node!.VirtualPath.EndsWith(".QBN", StringComparison.OrdinalIgnoreCase)));
        Assert.Equal(TextOnlyQuests, matches
            .Where(match => match.Match.Node!.VirtualPath.EndsWith(".QRC", StringComparison.OrdinalIgnoreCase))
            .Select(match => match.Name.ToUpperInvariant()).Order(StringComparer.Ordinal));
    }

    /// <summary>
    ///     Every program's page, prepared through Explore's owner with the Data pane's policy, links only to what this
    ///     source opens: the 30 named places' DLOC records and Maps entries (11 exteriors, 19 dungeons), every one
    ///     listed by the source's world catalog; the 10 named movies, each the file beside its quest in the fixed tree,
    ///     and their DVID records; the 2 named sounds' links, each opening its DSND record, with no second record row
    ///     (DF-AUDIO-1); the 82 face sheet links of the 23 face actions, one per sheet a face may come from, each the
    ///     sheet beside its quest, and the faces themselves, drawn through this source's file system: 714 pictures in
    ///     21 quests, no sheet or palette left undrawn (DF-QUEST-PORTRAITS, counted by its tools/measure_faces.py). How
    ///     many dungeon entries offer a scene is printed.
    /// </summary>
    [Fact]
    public async Task Steam_EveryQuestPage_LinksOnlyToWhatThisSourceOpens()
    {
        var arena2 = RequireArena2();
        await using var opened = await OpenAsync(arena2);
        var root = opened.Session.Root;
        var leaves = root.Children
            .Where(child => child.Kind != AssetNodeKind.Folder &&
                            child.Name.EndsWith(".QBN", StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.Equal(232, leaves.Count);

        var links = new List<(AssetNode Leaf, DaggerfallQuestLinkTarget Target)>();
        var refused = new List<string>();
        var notDrawn = new List<string>();
        var faceQuests = 0;
        var pictures = 0;
        foreach (var leaf in leaves)
        {
            var result = await opened.Preparation.RunAsync(opened.Service, leaf, DataPolicy);
            if (result.Preview is { Status: DaggerfallQuestPreparationStatus.Prepared, Document: { } document } preview)
            {
                links.AddRange(document.Targets.Select(target => (leaf, target)));
                notDrawn.AddRange(preview.Faces.NotDrawn.Select(name => leaf.Name + ": " + name));
                faceQuests += preview.Faces.Pictures.Count > 0 ? 1 : 0;
                pictures += preview.Faces.Pictures.Count;
            }
            else
            {
                var status = result.Preview?.Status.ToString() ?? result.Failure?.Message ?? "superseded";
                refused.Add(leaf.Name + ": " + status + " " + result.Preview?.Reason);
            }
        }

        var output = TestContext.Current.TestOutputHelper;
        output?.WriteLine("refused: " + (refused.Count == 0 ? "none" : string.Join("; ", refused)));
        Assert.Empty(refused);
        Assert.Empty(notDrawn);
        Assert.Equal((21, 714), (faceQuests, pictures));

        int Count(DaggerfallQuestLinkKind kind, string? recordType = null) => links.Count(link =>
            link.Target.Kind == kind && (recordType is null || link.Target.RecordType == recordType));

        var places = links.Where(link => link.Target.Kind == DaggerfallQuestLinkKind.MapLocation).ToList();
        Assert.Equal(30, places.Count);
        var dungeons = places.Count(link => link.Target.IsDungeon);
        Assert.Equal((11, 19), (places.Count - dungeons, dungeons));
        Assert.Equal(30, Count(DaggerfallQuestLinkKind.Record, DaggerfallRecordSource.LocationRecordType));
        var assets = links.Where(link => link.Target.Kind == DaggerfallQuestLinkKind.Asset).ToList();
        var movies = assets.Where(link => !DaggerfallQuestFaces.IsFaceSheet(link.Target.FileName)).ToList();
        Assert.Equal(10, movies.Count);
        Assert.All(movies, link => Assert.EndsWith(".VID", link.Target.FileName!, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(82, assets.Count - movies.Count);
        Assert.All(assets, link => Assert.NotNull(
            DaggerfallQuestAssetLocator.FindSibling(root, link.Leaf.VirtualPath, link.Target.FileName!)));
        Assert.Equal(10, Count(DaggerfallQuestLinkKind.Record, DaggerfallRecordSource.VideoRecordType));
        Assert.Equal(0, Count(DaggerfallQuestLinkKind.Record, DaggerfallRecordSource.SoundRecordType));
        Assert.Equal(2, Count(DaggerfallQuestLinkKind.Sound, DaggerfallRecordSource.SoundRecordType));
        var started = Count(DaggerfallQuestLinkKind.Record, DaggerfallRecordSource.QuestRecordType);
        output?.WriteLine(string.Create(CultureInfo.InvariantCulture, $"started-quest record links: {started}"));

        await using var world = ClassicWorldAdapters.TryOpen(opened.Session.Profile, opened.Session.SourcePath, 1);
        Assert.NotNull(world);
        var catalog = await world.LoadCatalogAsync(Token);
        var entries = places.Select(link => DaggerfallQuestLinkRouting.MapEntryId(link.Target))
            .Distinct(StringComparer.Ordinal).ToList();
        Assert.DoesNotContain(entries, id => !catalog.TryGetEntry(id, out _));
        var scenes = places.Where(link => link.Target.IsDungeon)
            .Count(link => catalog.TryGetEntry(DaggerfallQuestLinkRouting.MapEntryId(link.Target), out var entry) &&
                           entry.HasScene3D);
        output?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"dungeon place links whose entry offers a scene: {scenes} of {dungeons}"));
    }

    /// <summary>
    ///     P0B1XL08 has no text of its own name: its page is prepared with the game's TextMissing diagnostic, the text
    ///     half observed absent, and no probable sibling fact (that toggle is quest view slice Q4c, off by default).
    /// </summary>
    [Fact]
    public async Task Steam_P0B1XL08_ShowsTheGamesMissingText_AndNoProbableSibling()
    {
        var arena2 = RequireArena2();
        await using var opened = await OpenAsync(arena2);
        var leaf = DaggerfallQuestAssetLocator.FindQuest(opened.Session.Root, "P0B1XL08").Node;
        Assert.NotNull(leaf);

        var result = await opened.Preparation.RunAsync(opened.Service, leaf, DataPolicy);

        var preview = result.Preview;
        Assert.NotNull(preview);
        Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, preview.Status);
        var quest = preview.Quest;
        Assert.NotNull(quest);
        Assert.Null(quest.Text);
        Assert.Contains(quest.Diagnostics, diagnostic => diagnostic.Kind == DaggerfallQbnDiagnosticKind.TextMissing);
        Assert.Equal(DaggerfallQuestAvailability.AbsentObserved, preview.Text!.Availability);
        var probable = EnglishResources.All["DaggerfallQuest_FactProbableText"];
        var catalog = new EnglishQuestCatalog();
        Assert.DoesNotContain(preview.Document!.Document.Facts, fact => fact.Name.Resolve(catalog) == probable);
    }

    private static string RequireArena2()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Daggerfall Steam ARENA2"));
        return root;
    }

    /// <summary>The install the way Explore opens it: the game root, ARENA2's parent.</summary>
    private static AssetBrowseSession OpenSession(string arena2)
    {
        var install = Directory.GetParent(Path.TrimEndingDirectorySeparator(arena2))?.FullName
                      ?? throw new InvalidOperationException("ARENA2 has no install parent.");
        var session = AssetBrowseSession.TryOpenGameRoot(install);
        Assert.NotNull(session);
        Assert.Equal(BethesdaGame.Daggerfall, session.Profile?.Game);
        return session;
    }

    /// <summary>
    ///     The install published as Explore's current opening, with its owner, its service and one preparation.
    /// </summary>
    private static async Task<Opened> OpenAsync(string arena2)
    {
        var session = OpenSession(arena2);
        var browser = new BrowserSession();
        await browser.ReplaceAsync(new BethesdaBrowseSource(session), Token);
        var owner = new DaggerfallQuestPreviewOwner();
        owner.Attach(browser.Current!);
        var service = owner.For(browser.Current);
        Assert.NotNull(service);
        return new Opened(browser, session, owner, service, new DaggerfallQuestPreparation());
    }

    /// <summary>One opened install and the page machinery over it, retired in Explore's order.</summary>
    private sealed record Opened(BrowserSession Browser, AssetBrowseSession Session, DaggerfallQuestPreviewOwner Owner,
        DaggerfallQuestPreviewSource Service, DaggerfallQuestPreparation Preparation) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await Preparation.DisposeAsync();
            await Owner.DisposeAsync();
            await Browser.DisposeAsync();
        }
    }
}
