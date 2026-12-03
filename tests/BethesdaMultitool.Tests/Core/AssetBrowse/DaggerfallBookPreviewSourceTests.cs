using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

[Collection(SequentialIntegrationGroup.Name)]
public sealed class DaggerfallBookPreviewSourceTests
{
    [Fact]
    public void BookUsesItsNumericRecordIdentity()
    {
        var record = new GenericEsmRecord
        {
            RecordType = DaggerfallRecordSource.BookRecordType,
            FormId = ClassicFormIdScheme.Compose(DaggerfallRecordSource.BookDomain, 103),
            EditorId = "../unrelated"
        };

        Assert.Equal("BOK00103.TXT", DaggerfallBookPreviewSource.NameOf(record));
        Assert.Null(DaggerfallBookPreviewSource.NameOf(record with { RecordType = "DTXT" }));
        Assert.Null(DaggerfallBookPreviewSource.NameOf(record with { FormId = 103 }));
        Assert.Null(DaggerfallBookPreviewSource.NameOf(
            record with { FormId = ClassicFormIdScheme.Compose(DaggerfallRecordSource.BookDomain, 100000) }));
    }

    /// <summary>Original indexed pixel at (56,62) is 145. PAL.RAW stores DAC RGB (60,59,11) for this entry.</summary>
    [Fact]
    [Trait("Category", BucketBTestGuard.Category)]
    public void RetailRecordsMountProducesOpaquePaletteMappedBookPixels()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("Daggerfall Steam ARENA2"));
        string install = Directory.GetParent(Path.TrimEndingDirectorySeparator(arena2))!.FullName;
        using var files = GameFileSystem.OpenGameRoot(GameProfiles.For(BethesdaGame.Daggerfall), install);
        var book = DaggerfallBookPreviewSource.Read(files, "BOK00103.TXT", CancellationToken.None);
        Assert.Equal(17, book.PageCount);

        var pixels = book.Draw(0);
        Assert.Equal(320 * 200 * 4, pixels.Length);
        Assert.Equal(new byte[] { 0, 0, 0, 255 }, pixels[..4]);
        int foreground = (62 * 320 + 56) * 4;
        Assert.Equal(new byte[] { 44, 239, 243, 255 }, pixels[foreground..(foreground + 4)]);
    }
}
