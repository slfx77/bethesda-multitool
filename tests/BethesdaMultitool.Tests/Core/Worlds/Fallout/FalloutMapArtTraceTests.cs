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
    private const uint RatAtRotationThree = 0x31000000;

    private const string RatFr3 = "ART/CRITTERS/rataa.fr3";

    private const string RatFrm = "ART/CRITTERS/rataa.frm";

    private const string RatFr0 = "ART/CRITTERS/rataa.fr0";

    /// <summary>The files the rat at rotation 3 is resolved through, in order, and what became of each.</summary>
    private static readonly (string Path, FalloutMapArtFileOutcome Outcome)[] RatFiles =
    [
        (RatFr3, FalloutMapArtFileOutcome.ParseFailed),
        (RatFrm, FalloutMapArtFileOutcome.NotFound),
        (RatFrm, FalloutMapArtFileOutcome.NotFound),
        (RatFr0, FalloutMapArtFileOutcome.Parsed)
    ];

    private static readonly uint[] RotatedThenStored = [0x31000000, 0x01000000];

    private static readonly uint[] StoredRat = [0x01000000];

    private static readonly uint[] StoredRotatedRat = [0x21000000];

    private static readonly uint[] StoredWall = [0x03000000];

    /// <summary>
    ///     A rat asked at rotation 3: its <c>.fr3</c> is read and does not parse (10 bytes), its <c>.frm</c> is absent (asked
    ///     twice, as the coded name and as the standing name) and its <c>.fr0</c> parses. The trace says so file by file in
    ///     <see cref="FalloutArtId.FileNamesFor" />'s order and ends on the very sprite <see cref="FalloutMapArt.Sprite(uint)" />
    ///     returns. ⚠ Near miss: without the parse failures the <c>.fr3</c> reads as absent, which is all
    ///     <see cref="FalloutMapArt.Missing" /> says of it.
    /// </summary>
    [Fact]
    public void Trace_NamesEachFileTriedAndWhatBecameOfIt()
    {
        var art = Art();

        var trace = art.Trace(RatAtRotationThree);

        Assert.Equal("ART/CRITTERS/CRITTERS.LST", trace.ListPath);
        Assert.Equal(1, trace.ListCount);
        Assert.Equal(0, trace.Index);
        Assert.Equal("rat", trace.ListEntry);
        Assert.Equal(RatFiles, trace.Files.Select(static file => (file.Path, file.Outcome)));
        Assert.Contains("shorter than", trace.Files[0].Error, StringComparison.Ordinal);
        Assert.Null(trace.Files[3].Error);
        Assert.NotNull(trace.Sprite);
        Assert.Same(art.Sprite(RatAtRotationThree), trace.Sprite);
        Assert.Equal(trace.Files[0].Error, Assert.Contains(RatFr3, art.ParseFailures));
        Assert.DoesNotContain(RatFrm, art.ParseFailures);
        Assert.Contains(RatFr3, art.Missing);
        Assert.Contains(RatFrm, art.Missing);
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
    ///     A critter whose art id carries no rotation asks it at its own rotation 3 first, then the stored id; at rotation 0,
    ///     or with a rotation already in its art id, it asks the stored id alone, as a wall at rotation 3 does. These are the
    ///     ids <see cref="FalloutMapLevel2DSource.SpriteFor" /> asks (<c>FalloutMapCritterFacingTests</c> pins what it draws).
    /// </summary>
    [Fact]
    public void ArtIdsAsked_TheRotatedIdFirst_OnlyForACritterWithoutARotation()
    {
        var builder = new FalloutWorldTestData.MapBuilder(19, "ASKED.MAP", 0xC, 8021, 0, 0);
        builder.Objects(0,
            FalloutWorldTestData.Placed(8021, 0x01000000, 0x01000001, 0, rotation: 3, extra: new byte[44]),
            FalloutWorldTestData.Placed(8023, 0x01000000, 0x01000001, 0, rotation: 0, extra: new byte[44]),
            FalloutWorldTestData.Placed(8025, 0x21000000, 0x01000001, 0, rotation: 3, extra: new byte[44]),
            FalloutWorldTestData.Placed(8027, 0x03000000, 0x03000001, 0, rotation: 3, extra: new byte[4]));

        var objects = FalloutMapFile.Parse(builder.Build(true), "ASKED.MAP", static _ => null).Elevations[0].Objects;

        Assert.Equal(4, objects.Count);
        Assert.Equal(RotatedThenStored, FalloutMapLevel2DSource.ArtIdsAsked(objects[0]));
        Assert.Equal(StoredRat, FalloutMapLevel2DSource.ArtIdsAsked(objects[1]));
        Assert.Equal(StoredRotatedRat, FalloutMapLevel2DSource.ArtIdsAsked(objects[2]));
        Assert.Equal(StoredWall, FalloutMapLevel2DSource.ArtIdsAsked(objects[3]));
    }

    /// <summary>
    ///     A palette, the critter list (line 0 <c>rat</c>), a 10-byte <c>rataa.fr3</c> that cannot parse and a one-frame
    ///     <c>rataa.fr0</c>; no <c>rataa.frm</c>.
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
