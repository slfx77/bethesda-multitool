using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Core.Worlds.OblivionMobile;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Oblivion mobile actor templates on the three staged builds' JARs:
///     the <c>OMAC</c> records, the census of the facing and shadow sprites, and the standing pictures. The counts are
///     Measured in the earlier readings (TestOutput/mobile-20261111/OBL-MARKERS/re/PLACEMENT.md lines 204-208,
///     OBL-BLOCKS/RESULT.md 404-408); the English oh_dremora values are the worked examples of
///     TestOutput/mobile-20261111/OBL-ACTORS/spec/ANSWERS.md Q3 (rule Read, data Measured in
///     OBL-ATLAS/re/out/measure-en.txt lines 380-383 and 393), and the facings 3 and 4 are derived from the same lines by
///     the same arithmetic (review finding 3).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class OblivionMobileActorRetailTests
{
    /// <summary>The English oh_dremora facings' widths, heights and points (ANSWERS.md Q3 and review finding 3).</summary>
    private static readonly (int Width, int Height, int PointX, int PointY)[] DremoraFacings =
    [
        (33, 44, -9, 38),
        (33, 51, -1, 45),
        (33, 44, -1, 38),
        (33, 51, -9, 45)
    ];

    /// <summary>The English oh_dremora facings' first-frame labels (measure-en.txt lines 380-383).</summary>
    private static readonly string[] DremoraLabels =
        ["e00_s001_id001_f00", "e00_s000_id002_f00", "e00_s002_id003_f00", "e00_s003_id004_f00"];

    /// <summary>Which English oh_dremora facings are stored mirrored (measure-en.txt lines 380-383: m1 on ids 2 and 3).</summary>
    private static readonly bool[] DremoraMirrored = [false, true, true, false];

    /// <summary>The top offsets that put the four points on one row: 45 less 38, 45, 38, 45.</summary>
    private static readonly int[] DremoraTopOffsets = [7, 0, 7, 0];

    /// <summary>The empguard body's id.</summary>
    private static readonly byte[] FacingTwo = [2];

    /// <summary>The record fields that name the four facings' and the shadow's first frames.</summary>
    private static readonly string[] SpriteFields = ["Facing1", "Facing2", "Facing3", "Facing4", "Shadow"];

    /// <summary>The frame keys of an Oblivion mobile picture set, in facing order.</summary>
    private static readonly string[] FacingKeys = ["facing1", "facing2", "facing3", "facing4"];

    public static TheoryData<string, int, int> Builds()
    {
        // (build, templates, templates with an atlas the build ships)
        return new TheoryData<string, int, int>
        {
            { "2006-7-14", 20, 20 },
            { "2007-9-20", 20, 20 },
            { "2007-9-10", 23, 22 }
        };
    }

    /// <summary>
    ///     B1: the templates are <c>startup.scr</c>'s rows 1 to 20 (23 in 2007-9-10), each spawned with its own key-1
    ///     string; template 10 is oh_dremora in all three builds, template 20 oh_dremora (oh_empguard in 2007-9-10), and
    ///     2007-9-10's template 5 names /oh_npc.cml, which the build does not ship. Near misses: a key-1 decode or row
    ///     selection defect (a row taking index 0); the wrong count.
    /// </summary>
    [Theory]
    [MemberData(nameof(Builds))]
    public void Templates_AreStartupsRows(string build, int templates, int withAtlas)
    {
        var rows = Templates(Populate(build));

        Assert.Equal(templates, rows.Count);
        Assert.Equal(Enumerable.Range(1, templates), rows.Select(static row => Field<int>(row, "Row")));
        Assert.All(rows, static row => Assert.Equal("key 1", Field<string>(row, "SpriteSetFrom")));
        Assert.Equal(withAtlas, rows.Count(static row => Field<string>(row, "Atlas") == OblivionMobileRecordSource.AtlasPresent));
        Assert.Equal("/oh_dremora.cml", Field<string>(rows[9], "SpriteSet"));
        Assert.Equal(build == "2007-9-10" ? "/oh_empguard.cml" : "/oh_dremora.cml", Field<string>(rows[19], "SpriteSet"));
        if (build == "2007-9-10")
        {
            Assert.Equal("/oh_npc.cml", Field<string>(rows[4], "SpriteSet"));
            Assert.Equal(OblivionMobileRecordSource.AtlasMissing, Field<string>(rows[4], "Atlas"));
        }
    }

    /// <summary>
    ///     B2 (review finding 7): every template atlas a build ships holds sprites 1 to 4 and sprite 200 with a drawable
    ///     first frame. The names of the atlases are written to the test output; a failure names the atlas that lacks a
    ///     sprite (Measured in OBL-ATLAS/re/out/actor-ids.txt: oh_magic and oh_menu hold no sprite 200; whether a
    ///     template names either was not known before this test).
    /// </summary>
    [Theory]
    [MemberData(nameof(Builds))]
    public void EveryTemplateAtlas_HoldsTheFourFacingsAndTheShadow(string build, int templates, int withAtlas)
    {
        var rows = Templates(Populate(build)).Where(static row =>
            Field<string>(row, "Atlas") == OblivionMobileRecordSource.AtlasPresent).ToList();
        Assert.Equal(withAtlas, rows.Count);
        Assert.InRange(withAtlas, 1, templates);

        var lacking = new List<string>();
        foreach (var row in rows)
        {
            var atlas = Field<string>(row, "SpriteSet");
            TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{build} template {Field<int>(row, "Row")}: {atlas}"));
            foreach (var key in SpriteFields)
            {
                if (Field<string>(row, key).StartsWith("no sprite", StringComparison.Ordinal))
                {
                    lacking.Add(atlas + " " + key);
                }
            }
        }

        // A failure lists each atlas and the field that lacks its sprite.
        Assert.Empty(lacking);
    }

    /// <summary>
    ///     B2b: each template with an atlas draws four standing facings from the JAR; 2007-9-10's template 5 draws none
    ///     and its caption names /oh_npc.cml. Near misses: a throw on the missing atlas; a picture for it.
    /// </summary>
    [Theory]
    [MemberData(nameof(Builds))]
    public void EveryShippedAtlas_DrawsFourFacings(string build, int templates, int withAtlas)
    {
        var jar = Jar(build);
        var list = OblivionMobileActorListBuilder.Build(Populate(build).GenericRecords, "OblivionMobile");
        Assert.Equal(templates, list.Actors.Count);

        var drawn = 0;
        foreach (var actor in list.Actors)
        {
            if (actor.Picture is not { } picture)
            {
                continue;
            }

            var pictures = OblivionMobileActorListBuilder.DrawFromInstall(jar, picture.Key);
            Assert.All(pictures.Facings, facing => Assert.True(facing.Rgba is not null, pictures.Caption));
            Assert.StartsWith("Standing, facings 1 to 4", pictures.Caption, StringComparison.Ordinal);
            var set = OblivionMobileActorListBuilder.DrawSet(jar, picture.Key);
            Assert.Equal("drawn", set.Status);
            Assert.Equal(FacingKeys, set.Frames.Select(static frame => frame.Key));
            Assert.Equal(OblivionMobileActorPicture.TopOffsets(pictures.Facings),
                set.Frames.Select(static frame => frame.TopOffset));
            drawn++;
        }

        Assert.Equal(withAtlas, drawn);
        if (build == "2007-9-10")
        {
            var missing = OblivionMobileActorListBuilder.DrawFromInstall(jar, "/oh_npc.cml");
            Assert.All(missing.Facings, static facing => Assert.Null(facing.Rgba));
            Assert.Equal(OblivionMobileActorListBuilder.MissingAtlasCaption("/oh_npc.cml"), missing.Caption);
            Assert.Equal("not drawn: " + OblivionMobileActorListBuilder.MissingAtlasCaption("/oh_npc.cml"),
                OblivionMobileActorListBuilder.DrawSet(jar, "/oh_npc.cml").Status);
        }
    }

    /// <summary>
    ///     B3: English oh_dremora's four facings as ANSWERS.md Q3 works them out (facing 1 33 x 44, point (-9, 38); facing
    ///     2 33 x 51, point (-1, 45)), with their labels, mirror flags and the shadow's label; facing 1's body pixels equal a
    ///     control cut made here from the decoded /c4.png at (0, 0, 32 x 43), unmirrored, at canvas (1, 0) (the point's x
    ///     -9 plus dx 10; its y 38 less 43 plus 5). Near misses: the body from sprite 2 for facing 1 (33 x 46, mirrored);
    ///     the halved difference of the widths (a shadow one pixel to the left).
    /// </summary>
    [Fact]
    public void English_Dremora_StandsAsMeasured()
    {
        var jar = Jar("2006-7-14");

        var pictures = OblivionMobileActorListBuilder.DrawFromInstall(jar, "/oh_dremora.cml");

        Assert.Equal("e01_s000_id200_f00", pictures.ShadowLabel);
        Assert.Equal(
            "Standing, facings 1 to 4 (down-left, up-right, down-right, up-left); a spawned actor faces 2. "
            + "oh_dremora.cml. Mirrored frames placed by an inferred rule.",
            pictures.Caption);
        Assert.Equal(DremoraFacings, pictures.Facings.Select(static facing =>
            (facing.Width, facing.Height, facing.PointX, facing.PointY)));
        Assert.Equal(DremoraLabels, pictures.Facings.Select(static facing => facing.BodyLabel));
        Assert.Equal(DremoraMirrored, pictures.Facings.Select(static facing => facing.StoredMirrored));
        Assert.Equal(DremoraTopOffsets, OblivionMobileActorPicture.TopOffsets(pictures.Facings));

        using var install = OblivionMobileWorldInstall.Open(jar);
        var bytes = install.Read("c4.png");
        Assert.NotNull(bytes);
        var sheet = PngImageDecoder.Decode(bytes);
        var facing = pictures.Facings[0];
        Assert.NotNull(facing.Rgba);
        var compared = 0;
        for (var row = 0; row < 43; row++)
        {
            for (var column = 0; column < 32; column++)
            {
                var from = (row * sheet.Width + column) * 4;
                if (sheet.Pixels[from + 3] != 255)
                {
                    continue;
                }

                var to = (row * facing.Width + column + 1) * 4;
                Assert.Equal(sheet.Pixels.AsSpan(from, 4).ToArray(), facing.Rgba.AsSpan(to, 4).ToArray());
                compared++;
            }
        }

        Assert.NotEqual(0, compared);
    }

    /// <summary>
    ///     B4: 2007-9-10 oh_empguard's facing 2 is cut through its entry's four palette pairs (palette source Measured in
    ///     OBL-ATLAS: "/c4.png with 4 palette pair(s) applied"), so it differs from the same frame cut here from the stored
    ///     /c4.png, and the drawn facing shows the paired pixels. Near miss: the pairs ignored (no pixel differs).
    /// </summary>
    [Fact]
    public void China0910_Empguard_StandsInTheGamesColors()
    {
        var jar = Jar("2007-9-10");
        using var install = OblivionMobileWorldInstall.Open(jar);
        var atlasBytes = install.Read("oh_empguard.cml");
        Assert.NotNull(atlasBytes);
        var atlas = OblivionMobileAtlas.Parse(atlasBytes, "oh_empguard.cml");

        var body = Assert.Single(OblivionMobileAtlasSprites.CutFirstFrames(atlas, FacingTwo, install.Read));
        Assert.NotNull(body);
        Assert.Equal("/c4.png with 4 palette pair(s) applied", body.PaletteSource);

        var sheetBytes = install.Read("c4.png");
        Assert.NotNull(sheetBytes);
        var stored = PngImageDecoder.Decode(sheetBytes);
        var frame = body.Frame;
        var differing = 0;
        for (var row = 0; row < frame.Height; row++)
        {
            for (var column = 0; column < frame.Width; column++)
            {
                var sourceX = frame.Mirror ? frame.SourceX + frame.Width - 1 - column : frame.SourceX + column;
                var sourceY = frame.SourceY + row;
                if (sourceX >= stored.Width || sourceY >= stored.Height)
                {
                    continue;
                }

                var from = (sourceY * stored.Width + sourceX) * 4;
                var to = (row * frame.Width + column) * 4;
                if (!stored.Pixels.AsSpan(from, 4).SequenceEqual(body.Texture.Pixels.AsSpan(to, 4)))
                {
                    differing++;
                }
            }
        }

        // Zero would mean the pairs changed no pixel of the empguard's facing 2.
        Assert.NotEqual(0, differing);

        var facing = OblivionMobileActorPicture.Draw(atlas, install.Read).Facings[1];
        Assert.NotNull(facing.Rgba);
        var left = facing.PointX + frame.OffsetX;
        var top = facing.PointY - frame.Height + frame.OffsetY;
        for (var row = 0; row < frame.Height; row++)
        {
            for (var column = 0; column < frame.Width; column++)
            {
                var from = (row * frame.Width + column) * 4;
                if (body.Texture.Pixels[from + 3] != 255)
                {
                    continue;
                }

                var to = ((top + row) * facing.Width + left + column) * 4;
                Assert.Equal(body.Texture.Pixels.AsSpan(from, 4).ToArray(), facing.Rgba.AsSpan(to, 4).ToArray());
            }
        }
    }

    /// <summary>
    ///     2007-9-10's template 5 names an atlas the build does not ship, so a SPAWN of it that loads the atlas would
    ///     stop the game (docs/formats/reference/travels-mobile.md, the actor templates). Measured on the build by this
    ///     test's first run: NO SPAWN instruction names template 5 (0, and 0 with a slot other than 0), and the SPAWNs of
    ///     the 23 templates sum to 282, the number an earlier census of the same build's scripts counted without a split
    ///     by template (TestOutput/mobile-20261111/OBL-ACTORS/spec/ANSWERS.md, Q5: an independent count). The numbers
    ///     of every template go to the test output. A slot-0 SPAWN loads no atlas while a player object exists (Read); a
    ///     count of instructions cannot know that (Inferred). The rows a generated level spawns are not counted here.
    ///     Controls: a count that books a SPAWN on the neighboring row gives template 5 a number above 0; one that
    ///     skips or repeats a script or a chunk misses 282.
    /// </summary>
    [Fact]
    public void China0910_Template5_SpawnCounts()
    {
        var rows = Templates(Populate("2007-9-10"));
        var total = 0;
        foreach (var row in rows)
        {
            total += Field<int>(row, "Spawns");
            TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"template {Field<int>(row, "Row")}: spawns {Field<int>(row, "Spawns")}, outside slot 0 {Field<int>(row, "SpawnsOutsideSlot0")}"));
        }

        var five = Assert.Single(rows, static row => Field<int>(row, "Row") == 5);
        Assert.Equal(0, Field<int>(five, "Spawns"));
        Assert.Equal(0, Field<int>(five, "SpawnsOutsideSlot0"));
        Assert.Equal(282, total);
    }

    private static string Jar(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = build == "2006-7-14"
            ? RealAssetPaths.Travels.OblivionMobileJar()
            : RealAssetPaths.Travels.OblivionMobileChinaJar(build);
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage($"the Oblivion mobile {build} JAR"));
        return jar;
    }

    private static RecordCollection Populate(string build)
    {
        var jar = Jar(build);
        var records = new RecordCollection();
        using var install = new ArchiveFileSystem(jar);
        OblivionMobileRecordSource.Populate(install, records, TestContext.Current.CancellationToken);
        return records;
    }

    private static List<GenericEsmRecord> Templates(RecordCollection records)
    {
        return
        [
            .. records.GenericRecords
                .Where(static record => record.RecordType == OblivionMobileRecordSource.ActorTemplateRecordType)
                .OrderBy(static record => record.FormId)
        ];
    }

    private static T Field<T>(GenericEsmRecord record, string key)
    {
        Assert.True(record.Fields.ContainsKey(key), $"{record.EditorId}: no field '{key}'.");
        return Assert.IsType<T>(record.Fields[key]);
    }
}
