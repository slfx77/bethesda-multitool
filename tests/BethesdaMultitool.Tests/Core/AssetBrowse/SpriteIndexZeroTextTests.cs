using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The line under the preview's palette panel that says what index 0 of a Daggerfall TEXTURE frame is in the game
///     (<see cref="SpriteIndexZeroText" />), resolved from the English catalog the GUI compiles: each draw has its own
///     words, a sheet of one draw shows that draw's line and a mixed sheet says it differs by record.
/// </summary>
public sealed class SpriteIndexZeroTextTests
{
    private static readonly EnglishResourceCatalog English = new(CultureInfo.InvariantCulture);

    private static readonly DaggerfallTextureDraw[] TwoFlats = [DaggerfallTextureDraw.Flat, DaggerfallTextureDraw.Flat];

    private static readonly DaggerfallTextureDraw[] FaceThenBoth =
    [
        DaggerfallTextureDraw.Face,
        DaggerfallTextureDraw.FlatAndFace
    ];

    /// <summary>Every key <see cref="SpriteIndexZeroText.Keys" /> names, one row each.</summary>
    public static TheoryData<string> IndexZeroKeys
    {
        get
        {
            var keys = new TheoryData<string>();
            foreach (var key in SpriteIndexZeroText.Keys)
            {
                keys.Add(key);
            }

            return keys;
        }
    }

    /// <summary>Each key exists in the English catalog, is not blank and uses no em or en dash.</summary>
    /// <param name="key">The resource key.</param>
    [Theory]
    [MemberData(nameof(IndexZeroKeys))]
    public void EveryIndexZeroKeyExistsInEnglish(string key)
    {
        Assert.True(EnglishResources.All.TryGetValue(key, out var text), key);
        Assert.False(string.IsNullOrWhiteSpace(text), key);
        Assert.DoesNotContain((char)0x2014, text);
        Assert.DoesNotContain((char)0x2013, text);
    }

    /// <summary>
    ///     Each draw has its own words, all among the keys. Near miss: two draws sharing one sentence, which would
    ///     state a face as see-through or an unread set as read.
    /// </summary>
    [Fact]
    public void EveryDrawHasItsOwnWords()
    {
        var keys = Enum.GetValues<DaggerfallTextureDraw>().Select(SpriteIndexZeroText.Key).ToArray();

        Assert.Equal(keys.Length, keys.Distinct(StringComparer.Ordinal).Count());
        Assert.All(keys, key => Assert.Contains(key, SpriteIndexZeroText.Keys));
        Assert.DoesNotContain(SpriteIndexZeroText.MixedKey, keys);
    }

    /// <summary>
    ///     The words of each line as the window shows them: a flat and a picture say see-through and why, the
    ///     both-ways records say the game also draws them as a color on the sign model, a face says palette entry 0 on
    ///     model faces or the ground, and an unread set says no draw was read. Near misses: "black" for palette entry 0
    ///     (not read: a shaded face may map it); "models and the ground" (only 12 face sets are ground); a hint to a
    ///     view that cannot show the entry's color under alpha 0; a line that states an unread set's draw as the
    ///     game's.
    /// </summary>
    /// <param name="draw">The draw.</param>
    /// <param name="words">The English line.</param>
    [Theory]
    [InlineData(DaggerfallTextureDraw.Flat,
        "Index 0 is see-through: the game draws this set as flat figures, which skip it.")]
    [InlineData(DaggerfallTextureDraw.Picture,
        "Index 0 is see-through: the game skips it when it draws these pictures on screen.")]
    [InlineData(DaggerfallTextureDraw.FlatAndFace,
        "Index 0 is see-through, as on the game's flat; on its sign model the game draws it as a color, palette " +
        "entry 0.")]
    [InlineData(DaggerfallTextureDraw.Face,
        "Index 0 is palette entry 0: the game draws this set on model faces or the ground.")]
    [InlineData(DaggerfallTextureDraw.NoUseRead,
        "Index 0 is shown as palette entry 0: no draw of this set by the game was read.")]
    internal void EachDrawSaysWhatIndexZeroIs(DaggerfallTextureDraw draw, string words)
    {
        Assert.Equal(words, English.GetString(SpriteIndexZeroText.Key(draw)));
    }

    /// <summary>
    ///     A sheet whose frames share one draw shows that draw's line; frames drawn two ways show the mixed line;
    ///     a picture that is not a TEXTURE set shows none. Near miss: the first frame's line for a mixed sheet, which
    ///     would call 53's faces see-through.
    /// </summary>
    [Fact]
    public void ASheetShowsItsSharedDrawOrSaysItDiffers()
    {
        Assert.Equal("AssetPreview_IndexZeroFlat", SpriteIndexZeroText.SheetKey(TwoFlats));
        Assert.Equal(SpriteIndexZeroText.MixedKey, SpriteIndexZeroText.SheetKey(FaceThenBoth));
        Assert.Null(SpriteIndexZeroText.SheetKey(null));
        Assert.Equal("Index 0 differs by record here: turn Sprite sheet off and select a frame to see which.",
            English.GetString(SpriteIndexZeroText.MixedKey));
    }
}
