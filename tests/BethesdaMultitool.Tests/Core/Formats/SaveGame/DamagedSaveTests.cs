using System.Text;
using BethesdaMultitool.Core.Formats.SaveGame.Export;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Formats.SaveGame.Reading;
using BethesdaMultitool.Core.Formats.SaveGame.Stfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

/// <summary>
///     Xbox 360 saves whose package was damaged: pieces out of place, overwritten, or mixed with another save. The
///     package's checksums decide what belongs to the save; all saves here are invented.
/// </summary>
public class DamagedSaveTests
{
    private const int Block = StfsTestPackage.Block;
    private const int Cluster = 4 * Block;
    private const int FormBytes = 1012; // 11 bytes of head, 1,001 bytes of data

    [Theory]
    [InlineData(40)] // one hash table
    [InlineData(800)] // two hash tables and a top table
    public void WholePackage_IsReadAsBefore(int forms)
    {
        var save = BuildSave(1, forms);

        var result = StfsContainer.TryExtract(StfsTestPackage.Build(save));

        Assert.Equal(StfsExtractionMethod.Standard, result.Method);
        Assert.Equal(StfsTestPackage.FirstSaveOffset, result.PayloadOffset);
        Assert.Empty(result.Gaps);
        Assert.Equal(save, result.Payload);
        var parsed = SaveFileParser.Parse(StfsTestPackage.Build(save));
        Assert.Null(parsed.Damage);
        Assert.Equal(forms, parsed.ChangedForms.Count);
        Assert.Equal(forms, parsed.FormIdArray.Count);
        Assert.Equal(0x1000u, Assert.Single(parsed.VisitedWorldspaces));
        Assert.Equal(parsed.Screenshot!.Height, parsed.Screenshot.IntactRows);
        Assert.DoesNotContain("Damaged save", Summary(parsed), StringComparison.Ordinal);
    }

    [Fact]
    public void PiecesOutOfPlace_ArePutBack()
    {
        var save = BuildSave(1, 800);
        var package = StfsTestPackage.Build(save);
        var moved = package.ToArray();
        // The header ends inside the third 16 KB cluster; every later cluster trades places with its mirror image.
        var (first, last) = (3, package.Length / Cluster - 1);
        for (var cluster = first; cluster <= last; cluster++)
        {
            package.AsSpan(cluster * Cluster, Cluster).CopyTo(moved.AsSpan((first + last - cluster) * Cluster));
        }

        var result = StfsContainer.TryExtract(moved);

        Assert.Equal(StfsExtractionMethod.Checksums, result.Method);
        Assert.Empty(result.Gaps);
        Assert.Equal(save, result.Payload);
        Assert.Equal("FO3SAVEGAME", Encoding.ASCII.GetString(moved, result.PayloadOffset!.Value, 11));
        Assert.Null(SaveFileParser.Parse(moved).Damage);
    }

    [Fact]
    public void MissingEnd_IsAGapAndTheFormsBeforeItAreRead()
    {
        var save = BuildSave(1, 800);
        var package = StfsTestPackage.Build(save);
        var whole = SaveFileParser.Parse(package);
        const int kept = 200;
        StfsTestPackage.EraseFrom(package, kept);

        var parsed = SaveFileParser.Parse(package);

        Assert.Equal(new SaveGap(kept * Block, save.Length - kept * Block), Assert.Single(parsed.Damage!.Gaps));
        Assert.Equal(save.Length - kept * Block, parsed.Damage.MissingBytes);
        var bytes = kept * Block - (int)whole.LocationTable.ChangedFormsOffset;
        Assert.Equal(bytes / FormBytes, parsed.ChangedForms.Count);
        for (var form = 0; form < parsed.ChangedForms.Count; form++)
        {
            Assert.Equal(whole.ChangedForms[form].Data, parsed.ChangedForms[form].Data);
        }

        Assert.Equal(whole.Header.Plugins, parsed.Header.Plugins);
        Assert.Equal(whole.Statistics.Values, parsed.Statistics.Values);
        Assert.Equal(whole.Screenshot!.Rgb, parsed.Screenshot!.Rgb);
        Assert.Equal(288, parsed.Screenshot.IntactRows);
        Assert.Empty(parsed.FormIdArray);
        Assert.Empty(parsed.VisitedWorldspaces);
        Assert.Contains($"Changed forms read: {parsed.ChangedForms.Count} of 800", Summary(parsed),
            StringComparison.Ordinal);
    }

    [Fact]
    public void MissingFromThePictureOn_KeepsTheHeaderAndTheRowsBeforeTheGap()
    {
        var package = StfsTestPackage.Build(BuildSave(1, 800));
        var whole = SaveFileParser.Parse(package);
        StfsTestPackage.EraseFrom(package, 50);

        var parsed = SaveFileParser.Parse(package);

        var rows = (50 * Block - whole.Header.ScreenshotDataOffset) / (512 * 3);
        Assert.Equal(rows, parsed.Screenshot!.IntactRows);
        Assert.Equal(whole.Screenshot!.Rgb[..(rows * 1536)], parsed.Screenshot.Rgb[..(rows * 1536)]);
        Assert.True(parsed.Screenshot.Rgb.AsSpan(rows * 1536).IndexOfAnyExcept((byte)0) < 0);
        Assert.Equal(whole.Header.PlayerName, parsed.Header.PlayerName);
        Assert.Equal(whole.Header.PlayerCell, parsed.Header.PlayerCell);
        Assert.Empty(parsed.Header.Plugins);
        Assert.Empty(parsed.GlobalData1);
        Assert.Empty(parsed.ChangedForms);
        Assert.Empty(parsed.FormIdArray);
    }

    [Fact]
    public void AnotherSavesPieces_AreNotReadAsThisSave()
    {
        // No top table, and the second half of the file holds another, smaller save with its own tables.
        var save = BuildSave(1, 800);
        var package = StfsTestPackage.Build(save);
        var other = StfsTestPackage.Build(BuildSave(2, 300));
        StfsTestPackage.EraseTopTable(package);
        const int from = 0xB0000;
        other.AsSpan(0x8000, Math.Min(other.Length - 0x8000, package.Length - from)).CopyTo(package.AsSpan(from));

        var result = StfsContainer.TryExtract(package);

        var kept = result.Gaps[0].Offset;
        Assert.Equal((from - StfsTestPackage.FirstSaveOffset) / Block * Block, kept);
        Assert.Equal(save.Length - kept, Assert.Single(result.Gaps).Length);
        Assert.Equal(save[..kept], result.Payload![..kept]);
        Assert.True(result.Payload.AsSpan(kept).IndexOfAnyExcept((byte)0) < 0);
    }

    [Fact]
    public void TwoSavesThatBothFillThePackage_AreNotGuessedBetween()
    {
        var package = StfsTestPackage.Build(BuildSave(1, 800));
        var other = StfsTestPackage.Build(BuildSave(2, 800));
        StfsTestPackage.EraseTopTable(package);
        package.AsSpan(StfsTestPackage.FirstSaveOffset, Block).Clear(); // no save to find by position either
        other.AsSpan(0x8000, 0x8000).CopyTo(package.AsSpan(0xC0000));
        package.AsSpan(0xC0000 + 0x5000, Block).Clear();

        var error = Assert.Throws<InvalidDataException>(() => SaveFileParser.Parse(package));

        Assert.Contains("damaged", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NothingOfThePackageLeft_SaysThatTheSaveIsDamaged()
    {
        var package = StfsTestPackage.Build(BuildSave(1, 800));
        package.AsSpan(0xA000).Fill(0xAA);

        var error = Assert.Throws<InvalidDataException>(() => SaveFileParser.Parse(package));

        Assert.StartsWith("This save is damaged", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FirstBlockMissing_SaysThatTheSaveIsDamaged()
    {
        var package = StfsTestPackage.Build(BuildSave(1, 800));
        package.AsSpan(StfsTestPackage.FirstSaveOffset, Block).Fill(0xAA);

        var error = Assert.Throws<InvalidDataException>(() => SaveFileParser.Parse(package));

        Assert.Contains("first block", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void PackageOfAnotherGame_IsNotCalledDamaged()
    {
        var save = BuildSave(1, 40);
        Encoding.ASCII.GetBytes("TES4SAVEGAME").CopyTo(save, 0);

        var error = Assert.Throws<InvalidDataException>(() => SaveFileParser.Parse(StfsTestPackage.Build(save)));

        Assert.Contains("no Fallout 3 or New Vegas save", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void PackageWithoutChecksums_IsStillReadByPosition()
    {
        var save = BuildSave(1, 800);
        var package = StfsTestPackage.Build(save);
        package.AsSpan(0x381, 20).Clear();
        for (var group = 0; group < 2; group++)
        {
            package.AsSpan(StfsTestPackage.TableOffset(group), 2 * Block).Clear();
        }

        var result = StfsContainer.TryExtract(package);

        Assert.Equal(StfsExtractionMethod.Standard, result.Method);
        Assert.Null(result.PayloadOffset);
        Assert.Equal(save, result.Payload);
    }

    [Fact]
    public void IntactEnd_StopsAtTheNextGap()
    {
        var damage = new SaveDamage(100, [new SaveGap(20, 10), new SaveGap(60, 5)]);

        int[] offsets = [0, 19, 25, 30, 59, 64, 65];
        int[] ends = [20, 20, 25, 60, 60, 64, 100];
        Assert.Equal(ends, offsets.Select(damage.IntactEnd).ToArray());
        Assert.Equal(15, damage.MissingBytes);
        Assert.Equal("15 of 100 bytes are missing or overwritten, in 2 places, the first from byte 20.",
            damage.Describe());
    }

    private static string Summary(SaveFile save)
    {
        return SaveReportGenerator.GenerateAllReports(save, null, null)["save_summary.txt"];
    }

    /// <summary>A save with a 512 x 288 picture, one plugin, two statistics and some changed forms.</summary>
    private static byte[] BuildSave(int seed, int forms)
    {
        var random = new Random(seed);
        using var header = new MemoryStream();
        using (var writer = new BinaryWriter(header, Encoding.ASCII, true))
        {
            foreach (var value in (uint[])[48, 512, 288, 7])
            {
                Field(writer, value);
            }

            Text(writer, "Wanderer");
            Text(writer, "Drifter");
            Field(writer, 3);
            Text(writer, "Test Cell");
            Text(writer, "000.05.05");
        }

        using var plugins = new MemoryStream();
        using (var writer = new BinaryWriter(plugins, Encoding.ASCII, true))
        {
            writer.Write((byte)1);
            writer.Write((byte)'|');
            Text(writer, "Invented.esm");
        }

        using var save = new MemoryStream();
        using (var writer = new BinaryWriter(save, Encoding.ASCII, true))
        {
            writer.Write("FO3SAVEGAME"u8);
            writer.Write((uint)header.Length);
            writer.Write(header.ToArray());
            var picture = new byte[512 * 288 * 3];
            random.NextBytes(picture);
            writer.Write(picture);
            writer.Write((byte)21);
            writer.Write((uint)plugins.Length);
            writer.Write(plugins.ToArray());

            const int statistics = 8 + 5 + 2 * 5;
            var globalData = (uint)(save.Position + FileLocationTable.Size);
            var changedForms = globalData + statistics;
            var formIds = changedForms + (uint)(forms * FormBytes);
            foreach (var value in (uint[])[formIds, 0, globalData, changedForms, formIds, 1, 0, (uint)forms, 0])
            {
                writer.Write(value);
            }

            writer.Write(new byte[FileLocationTable.Size - 36]);
            writer.Write(0u);
            writer.Write(statistics - 8u);
            foreach (var value in (uint[])[2, 11, 12])
            {
                Field(writer, value);
            }

            for (var form = 1; form <= forms; form++)
            {
                writer.Write((byte[])[0, (byte)(form >> 8), (byte)form]); // an index into the FormID list
                writer.Write(0u);
                writer.Write((byte)(0x40 | 9)); // a two-byte length follows; not a reference type
                writer.Write((byte)21);
                writer.Write((ushort)(FormBytes - 11));
                var data = new byte[FormBytes - 11];
                random.NextBytes(data);
                writer.Write(data);
            }

            writer.Write((uint)forms);
            for (var form = 0; form < forms; form++)
            {
                writer.Write(0x2000u + (uint)form);
            }

            writer.Write(1u);
            writer.Write(0x1000u);
        }

        return save.ToArray();
    }

    private static void Field(BinaryWriter writer, uint value)
    {
        writer.Write(value);
        writer.Write((byte)'|');
    }

    private static void Text(BinaryWriter writer, string value)
    {
        writer.Write((ushort)value.Length);
        writer.Write((byte)'|');
        writer.Write(Encoding.ASCII.GetBytes(value));
        writer.Write((byte)'|');
    }
}
