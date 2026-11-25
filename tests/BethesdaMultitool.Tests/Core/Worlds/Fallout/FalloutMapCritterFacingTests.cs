using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Rendering.Level2D;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Fallout;

/// <summary>
///     A placed critter faces its stored rotation in the map's pictures (<see cref="FalloutMapLevel2DSource.SpriteFor" />):
///     a synthetic map (version 19, elevation 0 only) places two critters at rotation 3 over a loose art tree. The rat's
///     art is split by direction, <c>rataa.fr0</c> (palette index 10, red) and <c>rataa.fr3</c> (index 30, blue), as
///     CRITTER.DAT stores some critters; the dog's is one whole <c>dogaa.frm</c> (index 20, green). Written from literal
///     big-endian layouts (<see cref="FalloutWorldTestData" />); no production writer produces any byte.
/// </summary>
public sealed class FalloutMapCritterFacingTests
{
    private const int RatHex = 40 * 200 + 21;

    private const int DogHex = 40 * 200 + 31;

    private const byte FrontIndex = 10;

    private const byte DogIndex = 20;

    private const byte RotatedIndex = 30;

    /// <summary>
    ///     The split critter at rotation 3 draws its <c>.fr3</c> frame (blue), in the picture at its anchor too; the
    ///     whole-file critter still draws its <c>.frm</c> (green). ⚠ Near miss: the map before this fix asked the art id
    ///     without the rotation, whose last file name is <c>rataa.fr0</c>, and drew the rat red at every rotation.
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
            ["ART/CRITTERS/rataa.fr0"] = FalloutWorldTestData.Sprite(4, 4, FrontIndex),
            ["ART/CRITTERS/rataa.fr3"] = FalloutWorldTestData.Sprite(4, 4, RotatedIndex),
            ["ART/CRITTERS/dogaa.frm"] = FalloutWorldTestData.Sprite(4, 4, DogIndex)
        };
        var art = new FalloutMapArt(path => files.GetValueOrDefault(path));
        return (new FalloutMapLevel2DSource(map, art, 0), map);
    }

    /// <summary>Two critters at rotation 3, art ids 0x01000000 (rat, line 0) and 0x01000001 (dog, line 1).</summary>
    private static byte[] MapBytes()
    {
        var builder = new FalloutWorldTestData.MapBuilder(19, "SPLIT.MAP", 0xC, RatHex, 0, 0);
        builder.Tile(0, 10, 20, 1, 1);
        builder.Objects(0,
            FalloutWorldTestData.Placed(RatHex, 0x01000000, 0x01000001, 0, rotation: 3, extra: new byte[44]),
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
