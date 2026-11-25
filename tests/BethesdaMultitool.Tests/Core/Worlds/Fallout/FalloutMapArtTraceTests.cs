using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Rendering.Level2D;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Fallout;

/// <summary>
///     The diagnostic replay of an art id's resolution (<see cref="FalloutMapArt.Trace" />, with
///     <see cref="FalloutMapArt.ParseFailures" />) and the art ids a placed object asks
///     (<see cref="FalloutMapLevel2DSource.ArtIdsAsked" />), over a loose art tree and a map written from literal layouts
///     (<see cref="FalloutWorldTestData" />); no production writer produces any byte.
/// </summary>
public sealed class FalloutMapArtTraceTests
{
    /// <summary>The rat's b-series animation 0x14 facing direction 3: rotation field 4.</summary>
    private const uint RatBaAtThree = 0x41140000;

    /// <summary>The same animation with no rotation field: the whole file.</summary>
    private const uint RatBaWhole = 0x01140000;

    /// <summary>The same animation facing direction 0: rotation field 1.</summary>
    private const uint RatBaAtZero = 0x11140000;

    private const string RatFr3 = "ART/CRITTERS/ratba.fr3";

    private const string RatFrm = "ART/CRITTERS/ratba.frm";

    private const string RatFr0 = "ART/CRITTERS/ratba.fr0";

    private static readonly (string Path, FalloutMapArtFileOutcome Outcome)[] UnreadableFiles =
        [(RatFr3, FalloutMapArtFileOutcome.ParseFailed)];

    private static readonly (string Path, FalloutMapArtFileOutcome Outcome)[] AbsentFiles =
        [(RatFrm, FalloutMapArtFileOutcome.NotFound)];

    private static readonly (string Path, FalloutMapArtFileOutcome Outcome)[] ParsedFiles =
        [(RatFr0, FalloutMapArtFileOutcome.Parsed)];

    private static readonly uint[] StandingRat = [0x01000000];

    private static readonly uint[] BaRatAtThree = [0x41140000, 0x11140000, 0x01140000];

    private static readonly uint[] BaRatAtZero = [0x11140000, 0x01140000];

    private static readonly uint[] StoredRotatedRat = [0x21140000];

    private static readonly uint[] StoredWall = [0x03000000];

    /// <summary>
    ///     Each art id names the one file <see cref="FalloutArtId.FileNamesFor" /> builds, and its trace says what became
    ///     of it: the rat's b-series animation at direction 3 reads <c>ratba.fr3</c>, which does not parse (10 bytes);
    ///     with no rotation field it asks <c>ratba.frm</c>, which is absent; at direction 0 <c>ratba.fr0</c>, which parses
    ///     and is the very sprite <see cref="FalloutMapArt.Sprite(uint)" /> returns. ⚠ Near miss: without the parse
    ///     failures the <c>.fr3</c> reads as absent, which is all <see cref="FalloutMapArt.Missing" /> says of it.
    /// </summary>
    [Fact]
    public void Trace_NamesTheFileTriedAndWhatBecameOfIt()
    {
        var art = Art();

        var unreadable = art.Trace(RatBaAtThree);
        var absent = art.Trace(RatBaWhole);
        var parsed = art.Trace(RatBaAtZero);

        Assert.Equal("ART/CRITTERS/CRITTERS.LST", unreadable.ListPath);
        Assert.Equal(1, unreadable.ListCount);
        Assert.Equal(0, unreadable.Index);
        Assert.Equal("rat", unreadable.ListEntry);
        Assert.Equal(UnreadableFiles, unreadable.Files.Select(static file => (file.Path, file.Outcome)));
        Assert.Contains("shorter than", unreadable.Files[0].Error, StringComparison.Ordinal);
        Assert.Null(unreadable.Sprite);
        Assert.Equal(AbsentFiles, absent.Files.Select(static file => (file.Path, file.Outcome)));
        Assert.Null(absent.Sprite);
        Assert.Equal(ParsedFiles, parsed.Files.Select(static file => (file.Path, file.Outcome)));
        Assert.Null(parsed.Files[0].Error);
        Assert.NotNull(parsed.Sprite);
        Assert.Same(art.Sprite(RatBaAtZero), parsed.Sprite);
        Assert.Equal(unreadable.Files[0].Error, Assert.Contains(RatFr3, art.ParseFailures));
        Assert.DoesNotContain(RatFrm, art.ParseFailures);
        Assert.Contains(RatFr3, art.Missing);
        Assert.Contains(RatFrm, art.Missing);
        Assert.DoesNotContain(RatFr0, art.Missing);
    }

    /// <summary>
    ///     An id whose line is past its list and an id of a type past the art table try no file: their traces say why (the
    ///     list's count; no list at all) and <see cref="FalloutMapArt.Missing" /> stays empty, which is why a placed object
    ///     whose art id points past its list leaves no trace there.
    /// </summary>
    [Fact]
    public void Trace_ALinePastTheListOrATypePastTheTable_TriesNoFile()
    {
        var art = Art();

        var pastList = art.Trace(0x01000005);
        var pastTable = art.Trace(0x0F000000);

        Assert.Equal(1, pastList.ListCount);
        Assert.Equal(5, pastList.Index);
        Assert.Null(pastList.ListEntry);
        Assert.Empty(pastList.Files);
        Assert.Null(pastList.Sprite);
        Assert.Null(pastTable.ListPath);
        Assert.Null(pastTable.ListCount);
        Assert.Empty(pastTable.Files);
        Assert.Null(pastTable.Sprite);
        Assert.Empty(art.Missing);
    }

    /// <summary>
    ///     A critter whose art id carries no rotation field asks the ids the game composes for its animation at its own
    ///     rotation (<see cref="FalloutArtId.ArtIdsFacing" />): standing, the stored id alone, at rotation 3 as at 0; the
    ///     b-series animation at rotation 3 its <c>.fr3</c>, <c>.fr0</c> and <c>.frm</c> ids, at rotation 0 the last
    ///     two. A critter whose art id carries a field and a wall ask the stored id alone. These are the ids
    ///     <see cref="FalloutMapLevel2DSource.SpriteFor" /> asks (<c>FalloutMapCritterFacingTests</c> pins what it draws).
    ///     ⚠ Near miss: the standing rat at rotation 3 asking its <c>rataa.fr3</c> first, a file the game never names.
    /// </summary>
    [Fact]
    public void ArtIdsAsked_ComposeTheSplitIdsOnlyForTheBSeries()
    {
        var builder = new FalloutWorldTestData.MapBuilder(19, "ASKED.MAP", 0xC, 8021, 0, 0);
        builder.Objects(0,
            FalloutWorldTestData.Placed(8021, 0x01000000, 0x01000001, 0, rotation: 3, extra: new byte[44]),
            FalloutWorldTestData.Placed(8023, 0x01000000, 0x01000001, 0, rotation: 0, extra: new byte[44]),
            FalloutWorldTestData.Placed(8025, 0x01140000, 0x01000001, 0, rotation: 3, extra: new byte[44]),
            FalloutWorldTestData.Placed(8027, 0x01140000, 0x01000001, 0, rotation: 0, extra: new byte[44]),
            FalloutWorldTestData.Placed(8029, 0x21140000, 0x01000001, 0, rotation: 3, extra: new byte[44]),
            FalloutWorldTestData.Placed(8031, 0x03000000, 0x03000001, 0, rotation: 3, extra: new byte[4]));

        var objects = FalloutMapFile.Parse(builder.Build(true), "ASKED.MAP", static _ => null).Elevations[0].Objects;

        Assert.Equal(6, objects.Count);
        Assert.Equal(StandingRat, FalloutMapLevel2DSource.ArtIdsAsked(objects[0]));
        Assert.Equal(StandingRat, FalloutMapLevel2DSource.ArtIdsAsked(objects[1]));
        Assert.Equal(BaRatAtThree, FalloutMapLevel2DSource.ArtIdsAsked(objects[2]));
        Assert.Equal(BaRatAtZero, FalloutMapLevel2DSource.ArtIdsAsked(objects[3]));
        Assert.Equal(StoredRotatedRat, FalloutMapLevel2DSource.ArtIdsAsked(objects[4]));
        Assert.Equal(StoredWall, FalloutMapLevel2DSource.ArtIdsAsked(objects[5]));
    }

    /// <summary>
    ///     A palette, the critter list (line 0 <c>rat</c>), a 10-byte <c>ratba.fr3</c> that cannot parse and a one-frame
    ///     <c>ratba.fr0</c>; no <c>ratba.frm</c>.
    /// </summary>
    private static FalloutMapArt Art()
    {
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            [FalloutPalette.FileName] = new byte[768],
            ["ART/CRITTERS/CRITTERS.LST"] = "rat\r\n"u8.ToArray(),
            [RatFr3] = new byte[10],
            [RatFr0] = FalloutWorldTestData.Sprite(4, 4, 10)
        };
        return new FalloutMapArt(path => files.GetValueOrDefault(path));
    }
}
