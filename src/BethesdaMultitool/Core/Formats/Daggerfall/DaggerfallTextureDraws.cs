using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     Which TEXTURE.nnn sets FALL.EXE 1.07 draws as flats, as 2D pictures or on model faces and the ground, read
///     from its program and data (docs/formats/reference/daggerfall.md keeps the reads and their addresses). A record
///     does not say how it is drawn: the draw decides. Every flat goes through the game's flat rasterizers, which skip
///     texel value 0, and every 2D picture through blits that skip it; a model face and the ground draw value 0 as
///     palette entry 0. So index 0 of a frame is see-through exactly where the game draws the frame as a flat or a
///     picture (<see cref="SkipsIndexZero" />).
///     <para>
///         The table is data with its source: each group below names where it comes from. Of the 472 sets a retail
///         install holds, 148 are flats, 20 pictures only, 250 faces only, one (53) is both, by record, and 53 are
///         reached by no read: those keep index 0 as a color (<see cref="DaggerfallTextureDraw.NoUseRead" />). The
///         per-set sources are in the SPRITE-ALPHA design's texture_draw_table.tsv.
///     </para>
/// </summary>
internal static class DaggerfallTextureDraws
{
    /// <summary>The sign set whose records 21 and 24 are drawn both ways; its other records are faces only.</summary>
    internal const int SignArchive = 53;

    /// <summary>
    ///     Placed as flats in the block data (BLOCKS.BSA: the flats, people and miscellaneous flats of the RMB and RDB
    ///     blocks), 40 sets. 199 is also the marker set and 210 the player's light; 500, 501 and 504 are nature sets
    ///     too.
    /// </summary>
    private static readonly int[] PlacedFlatArchives =
    [
        96, 97, 98, 100, 175, 176, 177, 178, 179, 181, 182, 183, 184, 190, 199, 200, 201, 202, 203, 204, 205, 206,
        207, 208, 209, 210, 211, 212, 213, 214, 216, 218, 300, 301, 334, 346, 357, 500, 501, 504
    ];

    /// <summary>
    ///     Creatures: 255 + the creature's id, ids 0 to 42 (TEXTURE.294, id 39, is not installed and no caller names
    ///     it), 42 sets.
    /// </summary>
    private static readonly int[] CreatureArchives =
    [
        255, 256, 257, 258, 259, 260, 261, 262, 263, 264, 265, 266, 267, 268, 269, 270, 271, 272, 273, 274, 275, 276,
        277, 278, 279, 280, 281, 282, 283, 284, 285, 286, 287, 288, 289, 290, 291, 292, 293, 295, 296, 297
    ];

    internal static ReadOnlySpan<int> CreatureArchiveNumbers => CreatureArchives;

    /// <summary>
    ///     Class enemies: 432 + the class's base set + 0 or 1 (classes 0 to 17: 475 to 490), class 18 is 399, and one
    ///     special id picks one of 491 to 495 at random, 22 sets.
    /// </summary>
    private static readonly int[] ClassEnemyArchives =
    [
        399, 475, 476, 477, 478, 479, 480, 481, 482, 483, 484, 485, 486, 487, 488, 489, 490, 491, 492, 493, 494, 495
    ];

    /// <summary>
    ///     Corpses and blood: the dead creature's set from a table by creature id (96, 305, 306, 400, 401, 405, 406),
    ///     and 380 for blood and every other corpse, 434 instead when DAGGER.GRD exists, 9 sets.
    /// </summary>
    private static readonly int[] CorpseAndBloodArchives = [96, 305, 306, 380, 400, 401, 405, 406, 434];

    /// <summary>
    ///     Townsfolk: a table by climate class, sex and a random pick (381 to 398, 451 to 456), and the guard 399 one
    ///     time in 32, 25 sets.
    /// </summary>
    private static readonly int[] TownsfolkArchives =
    [
        381, 382, 383, 384, 385, 386, 387, 388, 389, 390, 391, 392, 393, 394, 395, 396, 397, 398, 399, 451, 452, 453,
        454, 455, 456
    ];

    /// <summary>
    ///     Nature sets by climate (REGFLAT.BIN: 500, 501, 502, 503, 504, 508, 510), plus one in winter (501 to 505,
    ///     509, 511), drawn as the wilderness scenery flats, 10 sets.
    /// </summary>
    private static readonly int[] NatureArchives = [500, 501, 502, 503, 504, 505, 508, 509, 510, 511];

    /// <summary>Spell missiles: one set per element, 375 to 379.</summary>
    private static readonly int[] MissileArchives = [375, 376, 377, 378, 379];

    /// <summary>
    ///     Inventory pictures of the item templates whose sets are pictures only (234, 235, 239, 245, 254); sets 200 to
    ///     218 and 380, also item pictures, are flats too and stay in <see cref="FlatArchives" />.
    /// </summary>
    private static readonly int[] ItemPictureArchives = [234, 235, 239, 245, 254];

    /// <summary>
    ///     The race and armor variants of those pictures: 235, 239 and 245 plus 1 to 3 by the player's race (236 to
    ///     238, 240 to 242, 246 to 248), and the armor set 245 turned into 249 by the player's sex, with its race
    ///     variants (249 to 252).
    /// </summary>
    private static readonly int[] PictureVariantArchives =
    [
        236, 237, 238, 240, 241, 242, 246, 247, 248, 249, 250, 251, 252
    ];

    /// <summary>The clothing pictures of the paper doll, one set per sex: 432 and 433.</summary>
    private static readonly int[] ClothingPictureArchives = [432, 433];

    /// <summary>The 148 flat sets, ascending: the union of the flat groups above.</summary>
    internal static readonly int[] FlatArchives = Union(PlacedFlatArchives, CreatureArchives, ClassEnemyArchives,
        CorpseAndBloodArchives, TownsfolkArchives, NatureArchives, MissileArchives);

    /// <summary>The 20 sets drawn only as 2D pictures, ascending: the union of the picture groups above.</summary>
    internal static readonly int[] PictureArchives = Union(ItemPictureArchives, PictureVariantArchives,
        ClothingPictureArchives);

    /// <summary>
    ///     The 251 sets drawn on model faces or as the ground, ascending: the sets the planes of ARCH3D.BSA's models
    ///     name, their climate variants, and the ground sets by climate (2 to 4, 102 to 104, 302 to 304, 402 to 404,
    ///     plus one in winter and two in rain). 53 is here too; its records 21 and 24 are also flats
    ///     (<see cref="SignArchive" />).
    /// </summary>
    internal static readonly int[] FaceArchives =
    [
        0, 1, 2, 3, 4, 6, 7, 8, 9, 10, 12, 13, 14, 15, 16, 17, 18, 19, 20, 22, 23, 24, 26, 27, 28, 29, 31, 33, 35, 36,
        37, 38, 39, 40, 41, 42, 43, 44, 46, 47, 48, 49, 50, 53, 55, 56, 57, 58, 59, 60, 61, 62, 63, 64, 65, 66, 67, 68,
        69, 70, 71, 72, 73, 74, 75, 77, 79, 81, 82, 85, 86, 87, 88, 89, 90, 91, 92, 93, 94, 95, 102, 103, 104, 107, 108,
        109, 110, 112, 113, 114, 115, 116, 117, 118, 119, 120, 121, 122, 123, 124, 125, 126, 127, 128, 131, 132, 133,
        134, 135, 136, 137, 138, 139, 140, 141, 142, 143, 144, 146, 147, 149, 150, 151, 152, 153, 154, 155, 156, 157,
        158, 159, 160, 161, 162, 163, 164, 165, 166, 167, 168, 169, 170, 171, 172, 174, 302, 303, 304, 307, 308, 309,
        310, 312, 313, 314, 315, 316, 317, 318, 319, 320, 321, 322, 323, 324, 326, 327, 328, 331, 333, 335, 336, 337,
        338, 339, 340, 341, 342, 343, 344, 349, 350, 351, 352, 353, 354, 355, 356, 358, 359, 360, 361, 362, 363, 364,
        365, 366, 368, 369, 370, 371, 372, 374, 402, 403, 404, 407, 408, 409, 410, 412, 413, 414, 415, 416, 417, 418,
        419, 420, 422, 423, 424, 426, 427, 428, 431, 435, 436, 437, 438, 439, 440, 442, 443, 444, 449, 450, 458, 459,
        460, 461, 462, 463, 464, 465, 466, 467, 468, 469, 470, 474
    ];

    /// <summary>The draw of record <paramref name="record" /> of TEXTURE.<paramref name="archive" />.</summary>
    /// <param name="archive">The set's number, the digits of its file name.</param>
    /// <param name="record">The record's index in the set.</param>
    /// <returns>How the game draws that record, or <see cref="DaggerfallTextureDraw.NoUseRead" />.</returns>
    internal static DaggerfallTextureDraw Of(int archive, int record)
    {
        if (archive == SignArchive && (record == 21 || record == 24))
        {
            return DaggerfallTextureDraw.FlatAndFace;
        }

        if (Array.BinarySearch(FlatArchives, archive) >= 0)
        {
            return DaggerfallTextureDraw.Flat;
        }

        if (Array.BinarySearch(PictureArchives, archive) >= 0)
        {
            return DaggerfallTextureDraw.Picture;
        }

        if (Array.BinarySearch(FaceArchives, archive) >= 0)
        {
            return DaggerfallTextureDraw.Face;
        }

        return DaggerfallTextureDraw.NoUseRead;
    }

    /// <summary>Whether the game skips texel value 0 in this draw, so the preview shows index 0 with alpha 0.</summary>
    /// <param name="draw">The draw.</param>
    /// <returns>True for a flat, a picture and the both-ways records.</returns>
    internal static bool SkipsIndexZero(DaggerfallTextureDraw draw)
    {
        return draw is DaggerfallTextureDraw.Flat or DaggerfallTextureDraw.Picture
            or DaggerfallTextureDraw.FlatAndFace;
    }

    /// <summary>The set number of a TEXTURE.nnn file name: exactly three digits after "TEXTURE.".</summary>
    /// <param name="fileName">The file name, without a folder.</param>
    /// <param name="archive">The number, or 0 when the name is not TEXTURE.nnn.</param>
    /// <returns>Whether the name is TEXTURE. followed by exactly three digits.</returns>
    internal static bool TryParseArchive(string fileName, out int archive)
    {
        archive = 0;
        if (!DaggerfallTextureFile.IsTextureFileName(fileName) || fileName.Length != 11)
        {
            return false;
        }

        return int.TryParse(fileName.AsSpan(8), NumberStyles.None, CultureInfo.InvariantCulture, out archive);
    }

    /// <summary>The distinct members of the groups, ascending: the order a binary search needs.</summary>
    /// <param name="groups">The groups of one class.</param>
    /// <returns>The sorted union.</returns>
    private static int[] Union(params int[][] groups) =>
        [.. groups.SelectMany(static group => group).Distinct().Order()];
}
