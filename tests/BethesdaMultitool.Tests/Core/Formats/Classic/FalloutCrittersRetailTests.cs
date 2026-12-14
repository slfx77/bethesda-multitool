using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): the critter list of the four Fallout builds of Sample/Builds, loaded as the
///     Actors tab and <c>classic actors export</c> load an install (ClassicGameAnalyzer, then ClassicActorLists), with
///     every critter's portrait (the export's and the thumbnail's drawing) and the view the Actors tab opens on (the
///     unarmed stand facing south-east) compared with a reading made outside the app.
///     <para>
///         The oracle is TestOutput/matrix-plan-20261116/FO12-ACTORS-TEST/critter_oracle.py, written without reading
///         BMT's DAT, PRO or FRM readers. It reads the DATs itself (DAT1 big-endian with LZSS whose dictionary is
///         reset for each block, a raw block's length the low 15 bits of its header word; DAT2 with zlib), loose
///         files over CRITTER.DAT over MASTER.DAT (Fallout 2 Steam: data, f2_res.dat, patch000.dat, critter.dat,
///         master.dat), every line of PROTO\CRITTERS\CRITTERS.LST and its .PRO (PID at 0, FID at 8, big-endian), the
///         FID's line of ART\CRITTERS\CRITTERS.LST, the base before the comma plus <c>aa.frm</c>, and that file's
///         direction 2 first frame through COLOR.PAL (6-bit promoted, FF FF FF sentinels, index 0 transparent). The
///         FRMs check its LZSS reading: every standing FRM's frames tile its frame area exactly with the reset
///         dictionary, and harobe, nablue and nabrwn do not without it.
///     </para>
///     <para>
///         A row per critter in list order: <c>PID caption width height opaque md5</c>, the md5 over the frame's RGBA
///         with each transparent pixel as four zero bytes and every other as R G B 255; <c>PID missing</c> where no
///         standing file is read. The digest is the md5 of the rows joined by line feeds. Fallout's Steam build lacks
///         nachldaa.frm (its CRITTER.DAT holds NACHLDBN, NA, RH, RJ and RK only), so its two nachld prototypes, PIDs
///         0x0100002A and 0x010000C7, draw no portrait and the Actors tab opens no standing clip for them; the 1997 CD
///         has the file. Both Fallout 2 builds read the same rows.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class FalloutCrittersRetailTests
{
    private const string Fallout1Cd = @"Builds\Fallout (1997-9-30, PC - Final)";
    private const string Fallout1Steam = @"Builds\Fallout (2023-6-13, Steam - Final)";
    private const string Fallout2Cd = @"Builds\Fallout 2 (1998-10-22, PC - Final)";
    private const string Fallout2Steam = @"Builds\Fallout 2 (2022-7-1, Steam - Final)";

    [Theory]
    [InlineData("fallout1-cd", 312, 312, 4_042, "178eff9e9eddd3563505142d7a87ff43", "")]
    [InlineData("fallout1-steam", 312, 310, 4_008, "3d3662b64e6c9cd61c5a325621f450e3", "0x0100002A 0x010000C7")]
    [InlineData("fallout2-cd", 483, 483, 6_251, "78b1524e8dcd80a50ecdb83dfd5f5d6b", "")]
    [InlineData("fallout2-steam", 483, 483, 6_251, "78b1524e8dcd80a50ecdb83dfd5f5d6b", "")]
    public async Task EveryCritterIsListedAndDrawsTheFrameReadOutsideTheApp(
        string build, int critters, int drawn, int standingFrames, string digest, string missing)
    {
        var token = TestContext.Current.CancellationToken;
        var (game, root) = Locate(build);
        using var result = await ClassicGameAnalyzer.LoadAsync(root, token);
        Assert.Equal(game, result.Records.Game);
        var list = ClassicActorLists.For(result.Records.Game, result.Records.GenericRecords);
        Assert.NotNull(list);
        Assert.Equal(critters, list.Actors.Count);

        using var fallout = new FalloutCritterPictures(result.Records.Game, result.FilePath);
        var rows = new List<string>(list.Actors.Count);
        var notDrawn = new List<string>();
        var frames = 0;
        foreach (var actor in list.Actors)
        {
            var pid = Assert.Single(actor.Stats, stat => stat.Name == "ProtoId").Value;
            var picture = actor.Picture;
            Assert.NotNull(picture);
            var set = ClassicActorPictureSource.Draw(result.FilePath, picture, token, fallout);
            var source = ClassicActorSpriteSources.Open(result.FilePath, picture, fallout, token);
            var standing = source.Catalog.Clips.ToList().FindIndex(static clip => clip.Key == "aa");
            if (set.Frames.Count == 0)
            {
                Assert.StartsWith("No readable sprite for ", set.Caption, StringComparison.Ordinal);
                Assert.Equal(-1, standing);
                notDrawn.Add(pid);
                rows.Add(pid + " missing");
                continue;
            }

            var frame = Assert.Single(set.Frames);
            Assert.NotNull(frame.Rgba);
            var (opaque, md5) = Describe(frame.Rgba, frame.Width, frame.Height);
            rows.Add(string.Create(CultureInfo.InvariantCulture,
                $"{pid} {set.Caption} {frame.Width} {frame.Height} {opaque} {md5}"));

            // The Actors tab opens the same critter on its unarmed stand facing south-east: the same first frame.
            Assert.Equal(standing, source.Catalog.DefaultClip);
            Assert.Equal(FalloutArtId.SouthEast, source.Catalog.DefaultDirection);
            var clip = source.LoadClip(standing, token);
            var run = clip.Runs[FalloutArtId.SouthEast];
            Assert.NotNull(run);
            Assert.Equal(set.Caption.ToUpperInvariant(), run.Source);
            var first = run.Frames[0];
            Assert.Equal((frame.Width, frame.Height), (first.Width, first.Height));
            Assert.Equal(md5, Describe(first.Rgba, first.Width, first.Height).Md5);
            frames += run.Frames.Count;
        }

        Assert.Equal(drawn, rows.Count - notDrawn.Count);
        Assert.Equal(missing, string.Join(' ', notDrawn));
        Assert.Equal(standingFrames, frames);
        Assert.Equal(digest, Md5(Encoding.UTF8.GetBytes(string.Join('\n', rows))));
    }

    /// <summary>The opaque pixels and the md5 of the frame, transparent pixels zeroed and alpha 255 kept.</summary>
    private static (int Opaque, string Md5) Describe(byte[] rgba, int width, int height)
    {
        Assert.Equal(width * height * 4, rgba.Length);
        var normalized = new byte[rgba.Length];
        var opaque = 0;
        for (var at = 0; at < rgba.Length; at += 4)
        {
            var alpha = rgba[at + 3];
            if (alpha == 0)
            {
                continue;
            }

            Assert.Equal(255, alpha);
            opaque++;
            normalized[at] = rgba[at];
            normalized[at + 1] = rgba[at + 1];
            normalized[at + 2] = rgba[at + 2];
            normalized[at + 3] = 255;
        }

        return (opaque, Md5(normalized));
    }

    // MD5 here is a PIXEL IDENTITY check against a measured digest, not a security primitive.
#pragma warning disable CA5351
    private static string Md5(byte[] bytes) => Convert.ToHexStringLower(MD5.HashData(bytes));
#pragma warning restore CA5351

    private static (BethesdaGame Game, string Root) Locate(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var directory = RealAssetPaths.SampleDirectory(build switch
        {
            "fallout1-cd" => Fallout1Cd,
            "fallout1-steam" => Fallout1Steam,
            "fallout2-cd" => Fallout2Cd,
            _ => Fallout2Steam
        });
        Assert.SkipWhen(directory is null, RealAssetPaths.SkipMessage(build));
        Assert.True(FalloutScriptInstall.TryLocate(directory, out var game, out var root), directory);
        return (game, root);
    }
}
