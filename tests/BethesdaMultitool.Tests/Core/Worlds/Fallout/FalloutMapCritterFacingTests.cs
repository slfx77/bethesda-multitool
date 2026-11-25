using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Rendering.Level2D;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Fallout;

/// <summary>
///     A placed critter faces its stored rotation in the map's pictures (<see cref="FalloutMapLevel2DSource.SpriteFor" />):
///     a synthetic map (version 19, elevation 0 only) places two critters at rotation 3 over a loose art tree. The rat
///     plays its b-series animation 0x14, which CRITTER.DAT stores split by direction, <c>ratba.fr0</c> (palette index
///     10, red) and <c>ratba.fr3</c> (index 30, blue); the dog stands, and standing art is one whole <c>dogaa.frm</c>
///     (index 20, green), beside which a stray <c>dogaa.fr3</c> (blue) lies that the game never names. Written from
///     literal big-endian layouts (<see cref="FalloutWorldTestData" />); no production writer produces any byte.
/// </summary>
public sealed class FalloutMapCritterFacingTests
{
    private const int RatHex = 40 * 200 + 21;

    private const int DogHex = 40 * 200 + 31;

    private const byte FrontIndex = 10;

    private const byte DogIndex = 20;

    private const byte RotatedIndex = 30;

    /// <summary>
    ///     The split animation at rotation 3 draws its <c>.fr3</c> frame (blue), in the picture at its anchor too; the
    ///     standing critter draws its whole <c>.frm</c> (green), not the stray <c>.fr3</c>. ⚠ Near misses: asking the art
    ///     id without the rotation, whose file is <c>.frm</c> or (before that) <c>.fr0</c>, draws the rat red or not at
    ///     all at every rotation; asking every critter's <c>.fr&lt;rotation&gt;</c> first drew the standing dog blue.
    /// </summary>
    [Fact]
    public void SplitCritter_DrawsTheFileOfItsRotation()
    {
        var (source, map) = Load();
        var objects = map.Elevations[0].Objects;
        var rat = objects.Single(static item => item.Hex == RatHex);
        var dog = objects.Single(static item => item.Hex == DogHex);

        var ratSprite = source.SpriteFor(rat);
        var dogSprite = source.SpriteFor(dog);

        Assert.NotNull(ratSprite);
        Assert.NotNull(dogSprite);
        Assert.Equal(RotatedIndex, ratSprite.Value.Frame.Bitmap.Indices[0]);
        Assert.Equal(DogIndex, dogSprite.Value.Frame.Bitmap.Indices[0]);
        Assert.Equal((0, 0, 255, 255), PictureAt(source, rat, ratSprite.Value));
        Assert.Equal((0, 255, 0, 255), PictureAt(source, dog, dogSprite.Value));
    }

    /// <summary>
    ///     <see cref="FalloutMapLevel2DSource.Draws" /> answers for this elevation's own objects only: the rat is drawn,
    ///     and the same record parsed a second time (another object) is not. ⚠ Near miss: a test of the object's fields
    ///     alone, which would call the stranger drawn.
    /// </summary>
    [Fact]
    public void Draws_AnswersForItsOwnElevationsObjectsOnly()
    {
        var (source, map) = Load();
        var rat = map.Elevations[0].Objects.Single(static item => item.Hex == RatHex);
        var stranger = FalloutMapFile.Parse(MapBytes(), "SPLIT.MAP", static _ => null).Elevations[0].Objects
            .Single(static item => item.Hex == RatHex);

        Assert.True(source.Draws(rat));
        Assert.False(source.Draws(stranger));
    }

    private static (FalloutMapLevel2DSource Source, FalloutMapFile Map) Load()
    {
        var map = FalloutMapFile.Parse(MapBytes(), "SPLIT.MAP", static _ => null);
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            [FalloutPalette.FileName] = Palette(),
            ["ART/CRITTERS/CRITTERS.LST"] = "rat\r\ndog\r\n"u8.ToArray(),
            ["ART/CRITTERS/ratba.fr0"] = FalloutWorldTestData.Sprite(4, 4, FrontIndex),
            ["ART/CRITTERS/ratba.fr3"] = FalloutWorldTestData.Sprite(4, 4, RotatedIndex),
            ["ART/CRITTERS/dogaa.frm"] = FalloutWorldTestData.Sprite(4, 4, DogIndex),
            ["ART/CRITTERS/dogaa.fr3"] = FalloutWorldTestData.Sprite(4, 4, RotatedIndex)
        };
        var art = new FalloutMapArt(path => files.GetValueOrDefault(path));
        return (new FalloutMapLevel2DSource(map, art, 0), map);
    }

    /// <summary>
    ///     Two critters at rotation 3, art ids 0x01140000 (rat, line 0, animation 0x14) and 0x01000001 (dog, line 1,
    ///     standing).
    /// </summary>
    private static byte[] MapBytes()
    {
        var builder = new FalloutWorldTestData.MapBuilder(19, "SPLIT.MAP", 0xC, RatHex, 0, 0);
        builder.Tile(0, 10, 20, 1, 1);
        builder.Objects(0,
            FalloutWorldTestData.Placed(RatHex, 0x01140000, 0x01000001, 0, rotation: 3, extra: new byte[44]),
            FalloutWorldTestData.Placed(DogHex, 0x01000001, 0x01000002, 0, rotation: 3, extra: new byte[44]));
        return builder.Build(true);
    }

    /// <summary>A 6-bit palette: index 10 red, 20 green, 30 blue, every other entry black (index 0 transparent).</summary>
    private static byte[] Palette()
    {
        var palette = new byte[768];
        palette[FrontIndex * 3] = 63;
        palette[DogIndex * 3 + 1] = 63;
        palette[RotatedIndex * 3 + 2] = 63;
        return palette;
    }

    /// <summary>The "Floor and objects" picture's pixel at the middle of an object's sprite.</summary>
    private static (int R, int G, int B, int A) PictureAt(FalloutMapLevel2DSource source, FalloutMapObject item,
        (FalloutFrmDirection Direction, FalloutFrmFrame Frame) sprite)
    {
        var render = source.Render(Level2DLayer.Walls) ??
                     throw new InvalidOperationException("The source drew no objects picture.");
        var (left, top) = FalloutMapLevel2DSource.ObjectPosition(item, sprite.Direction, sprite.Frame);
        var (x, y) = source.ToRaster(left + sprite.Frame.Width / 2, top + sprite.Frame.Height / 2);
        var at = (y * render.Width + x) * 4;
        return (render.Rgba[at], render.Rgba[at + 1], render.Rgba[at + 2], render.Rgba[at + 3]);
    }
}
