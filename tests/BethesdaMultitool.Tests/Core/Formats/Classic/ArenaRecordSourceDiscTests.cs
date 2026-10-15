using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Worlds.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Arena's records from a disc image are the records from the directory it unpacks to (<see cref="ArenaDiscTestData" />):
///     the record source reads both through the one library, so the .INF files (TEST.INF only inside GLOBAL.BSA, read out
///     of the image and deciphered), TEMPLATE.DAT and the CITYDATA locations come out line for line the same, and
///     <c>stats</c> on the image (<see cref="ClassicGameAnalyzer" />) finds Arena and its records. Each test reads the
///     directory as well, the control that its path is unchanged.
/// </summary>
public sealed class ArenaRecordSourceDiscTests
{
    /// <summary>
    ///     Every record from the image is the directory's; the archived .INF is deciphered (its floor texture counted),
    ///     the template's two entries and the CITYDATA.00 province and locations are there, and the decoy archive's .INF,
    ///     two folders down, is not.
    /// </summary>
    [Fact]
    public void Populate_FromTheImage_IsTheDirectorys()
    {
        using var disc = ArenaDiscTestData.Create();
        var token = TestContext.Current.CancellationToken;
        var fromDirectory = new RecordCollection();
        var fromImage = new RecordCollection();

        ArenaRecordSource.Populate(disc.Install.Root, fromDirectory, token);
        ArenaRecordSource.Populate(disc.Image, fromImage, token);

        Assert.Equal(ArenaDiscParity.RecordLines(fromDirectory), ArenaDiscParity.RecordLines(fromImage));
        var inf = Assert.Single(fromImage.GenericRecords,
            static record => record.RecordType == ArenaRecordSource.InfRecordType);
        Assert.Equal("TEST", inf.EditorId);
        Assert.Equal(1, inf.Fields["FloorTextures"]);
        Assert.Equal(2, fromImage.GenericRecords.Count(static record =>
            record.RecordType == ArenaRecordSource.TemplateRecordType));
        Assert.Contains(fromImage.GenericRecords, static record =>
            record.RecordType == ArenaRecordSource.LocationRecordType && record.FullName == "Abcdef");
        Assert.DoesNotContain(fromImage.GenericRecords, static record => record.EditorId == "DECOY");
    }

    /// <summary>
    ///     The Arena CD's own layout: no CITYDATA.00 at the root, only CITYDATA.65. The image falls back to it as the
    ///     directory does, so its locations are there; the near miss (no CITYDATA copy at all) lists none.
    /// </summary>
    [Fact]
    public void CityDataFallback_FromTheImage_IsTheDirectorys()
    {
        using var disc = ArenaDiscTestData.Create(arrange: static root =>
            File.Move(Path.Combine(root, "CITYDATA.00"), Path.Combine(root, "CITYDATA.65")));
        var token = TestContext.Current.CancellationToken;
        var fromDirectory = new RecordCollection();
        var fromImage = new RecordCollection();

        ArenaRecordSource.Populate(disc.Install.Root, fromDirectory, token);
        ArenaRecordSource.Populate(disc.Image, fromImage, token);

        Assert.Equal(ArenaDiscParity.RecordLines(fromDirectory), ArenaDiscParity.RecordLines(fromImage));
        Assert.Contains(fromImage.GenericRecords, static record =>
            record.RecordType == ArenaRecordSource.LocationRecordType && record.FullName == "Abcdef");

        using var bare = ArenaDiscTestData.Create(arrange: static root =>
            File.Delete(Path.Combine(root, "CITYDATA.00")));
        var none = new RecordCollection();
        ArenaRecordSource.Populate(bare.Image, none, token);
        Assert.DoesNotContain(none.GenericRecords, static record =>
            record.RecordType == ArenaRecordSource.LocationRecordType);
    }

    /// <summary>
    ///     <c>stats</c> on the image: the analyzer detects Arena from the image's entries and synthesizes the directory's
    ///     records, stamped with the image as the install.
    /// </summary>
    [Fact]
    public async Task Analyzer_LoadsTheImageAsTheDirectory()
    {
        using var disc = ArenaDiscTestData.Create();
        var token = TestContext.Current.CancellationToken;

        var fromDirectory = await ClassicGameAnalyzer.LoadAsync(disc.Install.Root, token);
        var fromImage = await ClassicGameAnalyzer.LoadAsync(disc.Image, token);

        Assert.Equal(BethesdaGame.Arena, fromImage.Records.Game);
        Assert.Equal(Path.GetFullPath(disc.Image), fromImage.FilePath);
        Assert.NotEmpty(fromImage.Records.GenericRecords);
        Assert.Equal(ArenaDiscParity.RecordLines(fromDirectory.Records), ArenaDiscParity.RecordLines(fromImage.Records));
    }

    /// <summary>The .INF walk <c>classic text</c> shares reads the image as the directory: names, order and plain bytes.</summary>
    [Fact]
    public void EnumerateInfFiles_FromTheImage_IsTheDirectorys()
    {
        using var disc = ArenaDiscTestData.Create();
        var token = TestContext.Current.CancellationToken;

        var fromDirectory = ArenaRecordSource.EnumerateInfFiles(disc.Install.Root, token);
        var fromImage = ArenaRecordSource.EnumerateInfFiles(disc.Image, token);

        Assert.Equal(fromDirectory.Select(static file => file.Name), fromImage.Select(static file => file.Name));
        Assert.Equal(fromDirectory.Select(static file => file.PlainBytes), fromImage.Select(static file => file.PlainBytes));
        Assert.Equal("TEST.INF", Assert.Single(fromImage).Name);
    }
}
