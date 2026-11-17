using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     The table of how FALL.EXE 1.07 draws each TEXTURE.nnn set (<see cref="DaggerfallTextureDraws" />), pinned to
///     the SPRITE-ALPHA design's texture_draw_table.tsv: 148 flat sets, 20 picture-only sets, 251 face sets with 53
///     among them, and the 53 sets no read reaches, 472 in all (the sets a retail install holds). A copy that drifts
///     from the read fails here.
/// </summary>
public sealed class DaggerfallTextureDrawsTests
{
    /// <summary>The 53 installed sets no read of the program reaches (texture_draw_table.tsv, class "none").</summary>
    private static readonly int[] NoUseReadArchives =
    [
        5, 11, 25, 30, 45, 54, 76, 80, 83, 84, 99, 101, 105, 106, 111, 129, 130, 145, 148, 173, 180, 185, 186, 194, 195,
        197, 198, 215, 217, 233, 253, 298, 299, 311, 325, 329, 330, 332, 345, 347, 348, 411, 425, 429, 430, 445, 446,
        447, 448, 457, 473, 506, 507
    ];

    /// <summary>
    ///     One record of each kind the reads name, and the near misses of a coarser rule: a placed flat (176), a
    ///     creature (255), a corpse (380), a winter tree (504), a missile (375), the guard (399), a clothing picture
    ///     (432), an item picture (254), an armor variant (250), the ground (2, and 4 in rain), a sign face (53 record
    ///     0 and 22) and the two sign flats (53 records 21 and 24), and sets no read reaches (233, 253, 506, 298). Near
    ///     misses: a per-set rule for 53 (fails 53/0 or 53/21); "255 to 299 are creatures" (fails 298); "500 to 511
    ///     are nature" (fails 506); the armor variants left unread (fails 250).
    /// </summary>
    /// <param name="archive">The set.</param>
    /// <param name="record">The record.</param>
    /// <param name="expected">The draw the reads give.</param>
    [Theory]
    [InlineData(176, 0, DaggerfallTextureDraw.Flat)]
    [InlineData(255, 0, DaggerfallTextureDraw.Flat)]
    [InlineData(380, 1, DaggerfallTextureDraw.Flat)]
    [InlineData(504, 3, DaggerfallTextureDraw.Flat)]
    [InlineData(375, 0, DaggerfallTextureDraw.Flat)]
    [InlineData(399, 0, DaggerfallTextureDraw.Flat)]
    [InlineData(432, 0, DaggerfallTextureDraw.Picture)]
    [InlineData(254, 0, DaggerfallTextureDraw.Picture)]
    [InlineData(250, 0, DaggerfallTextureDraw.Picture)]
    [InlineData(233, 0, DaggerfallTextureDraw.NoUseRead)]
    [InlineData(253, 0, DaggerfallTextureDraw.NoUseRead)]
    [InlineData(2, 0, DaggerfallTextureDraw.Face)]
    [InlineData(4, 0, DaggerfallTextureDraw.Face)]
    [InlineData(53, 0, DaggerfallTextureDraw.Face)]
    [InlineData(53, 21, DaggerfallTextureDraw.FlatAndFace)]
    [InlineData(53, 24, DaggerfallTextureDraw.FlatAndFace)]
    [InlineData(53, 22, DaggerfallTextureDraw.Face)]
    [InlineData(506, 0, DaggerfallTextureDraw.NoUseRead)]
    [InlineData(298, 0, DaggerfallTextureDraw.NoUseRead)]
    internal void EachRecordTakesTheDrawItsReadGives(int archive, int record, DaggerfallTextureDraw expected)
    {
        Assert.Equal(expected, DaggerfallTextureDraws.Of(archive, record));
    }

    /// <summary>
    ///     The class counts of texture_draw_table.tsv: 148 flat, 20 picture-only, 251 face (250 and the both-ways 53).
    ///     Near miss: a copy that dropped or added one set.
    /// </summary>
    [Fact]
    public void TheListsHoldTheCountsOfTheRead()
    {
        Assert.Equal(148, DaggerfallTextureDraws.FlatArchives.Length);
        Assert.Equal(20, DaggerfallTextureDraws.PictureArchives.Length);
        Assert.Equal(251, DaggerfallTextureDraws.FaceArchives.Length);
        Assert.Contains(DaggerfallTextureDraws.SignArchive, DaggerfallTextureDraws.FaceArchives);
        Assert.DoesNotContain(DaggerfallTextureDraws.SignArchive, DaggerfallTextureDraws.FlatArchives);
    }

    /// <summary>
    ///     Each list is strictly ascending, which the binary search in <see cref="DaggerfallTextureDraws.Of" /> needs.
    ///     Near miss: an unsorted face list, where a search misses sets that are there.
    /// </summary>
    [Fact]
    public void EachListIsStrictlyAscending()
    {
        foreach (var list in new[]
                 {
                     DaggerfallTextureDraws.FlatArchives,
                     DaggerfallTextureDraws.PictureArchives,
                     DaggerfallTextureDraws.FaceArchives
                 })
        {
            for (var i = 1; i < list.Length; i++)
            {
                Assert.True(list[i - 1] < list[i], $"{list[i - 1]} before {list[i]}");
            }
        }
    }

    /// <summary>
    ///     The three lists and the 53 unread sets are pairwise disjoint and together the 472 sets of a retail install;
    ///     every unread set draws as <see cref="DaggerfallTextureDraw.NoUseRead" /> on every record. Near misses: a set
    ///     in two lists (the first match would hide the other), and an unread set placed in a list by guess.
    /// </summary>
    [Fact]
    public void TheListsAndTheUnreadSetsAreDisjointAndCoverTheInstall()
    {
        int[][] groups =
        [
            DaggerfallTextureDraws.FlatArchives,
            DaggerfallTextureDraws.PictureArchives,
            DaggerfallTextureDraws.FaceArchives,
            NoUseReadArchives
        ];
        var all = groups.SelectMany(static group => group).ToArray();

        Assert.Equal(472, all.Length);
        Assert.Equal(472, all.Distinct().Count());
        foreach (var archive in NoUseReadArchives)
        {
            Assert.Equal(DaggerfallTextureDraw.NoUseRead, DaggerfallTextureDraws.Of(archive, 0));
            Assert.Equal(DaggerfallTextureDraw.NoUseRead, DaggerfallTextureDraws.Of(archive, 21));
        }
    }

    /// <summary>
    ///     A set number is exactly three digits after "TEXTURE." in any case. Near misses: a four-digit or lettered
    ///     suffix read as a number; another name with the digits.
    /// </summary>
    /// <param name="name">The file name.</param>
    /// <param name="parses">Whether it names a set.</param>
    /// <param name="archive">The set number, or 0.</param>
    [Theory]
    [InlineData("TEXTURE.176", true, 176)]
    [InlineData("texture.053", true, 53)]
    [InlineData("TEXTURE.ABC", false, 0)]
    [InlineData("TEXTURE.0531", false, 0)]
    [InlineData("TEXTURE.+12", false, 0)]
    [InlineData("TEXBSI.176", false, 0)]
    public void ASetNumberIsThreeDigitsAfterTheName(string name, bool parses, int archive)
    {
        Assert.Equal(parses, DaggerfallTextureDraws.TryParseArchive(name, out var parsed));
        Assert.Equal(archive, parsed);
    }

    /// <summary>
    ///     A flat, a picture and the both-ways records skip index 0; a face and an unread set do not. Near miss: a face
    ///     made see-through, which would show holes in every wall swatch.
    /// </summary>
    /// <param name="draw">The draw.</param>
    /// <param name="skips">Whether the game skips value 0 there.</param>
    [Theory]
    [InlineData(DaggerfallTextureDraw.Flat, true)]
    [InlineData(DaggerfallTextureDraw.Picture, true)]
    [InlineData(DaggerfallTextureDraw.FlatAndFace, true)]
    [InlineData(DaggerfallTextureDraw.Face, false)]
    [InlineData(DaggerfallTextureDraw.NoUseRead, false)]
    internal void OnlyTheDrawsThatSkipZeroAreSeeThrough(DaggerfallTextureDraw draw, bool skips)
    {
        Assert.Equal(skips, DaggerfallTextureDraws.SkipsIndexZero(draw));
    }
}
