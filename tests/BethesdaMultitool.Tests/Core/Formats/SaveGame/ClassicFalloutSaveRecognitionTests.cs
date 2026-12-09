using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Tactics;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

public sealed class ClassicFalloutSaveRecognitionTests
{
    [Fact]
    public void MagicDistinguishesUnrelatedFilesFromTruncatedFalloutAndTacticsSaves()
    {
        using var temp = new CliExeRunner.TempDirectory();
        var path = Path.Combine(temp.Path, "SAVE.DAT");
        File.WriteAllBytes(path, "other file"u8.ToArray());
        Assert.Null(ClassicFalloutSaveFields.TryRead(path));
        File.WriteAllBytes(path, Encoding.ASCII.GetBytes(FalloutSaveFile.Magic));
        Assert.Throws<InvalidDataException>(() => ClassicFalloutSaveFields.TryRead(path));
        File.WriteAllBytes(path, "<saveh>\0"u8.ToArray());
        Assert.Throws<InvalidDataException>(() => ClassicFalloutSaveFields.TryRead(path));
    }

    [Fact]
    public void UnknownVersionIsNotGuessedFromThePathOrCharacter()
    {
        using var temp = new CliExeRunner.TempDirectory();
        var slot = Directory.CreateDirectory(Path.Combine(temp.Path, "Fallout 2", "DATA", "SAVEGAME", "SLOT01"));
        var path = Path.Combine(slot.FullName, "SAVE.DAT");
        var bytes = new byte[FalloutSaveBody.GameVariablesOffset + sizeof(int)];
        Encoding.ASCII.GetBytes(FalloutSaveFile.Magic).CopyTo(bytes, 0);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(FalloutSaveFile.VersionOffset), 0x00010099);
        "V13ENT.SAV"u8.CopyTo(bytes.AsSpan(FalloutSaveFile.MapNameOffset));
        File.WriteAllBytes(path, bytes);
        var error = Assert.Throws<InvalidDataException>(() => ClassicFalloutSaveFields.TryRead(path));
        Assert.Contains("0x00010099", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ListingContinuesPastALockedSlotAndSkipsEmptyOrForeignCandidates()
    {
        using var temp = new CliExeRunner.TempDirectory();
        var saves = Directory.CreateDirectory(Path.Combine(temp.Path, "DaTa", "SaveGame"));
        var bytes = new byte[FalloutSaveBody.GameVariablesOffset + sizeof(int)];
        Encoding.ASCII.GetBytes(FalloutSaveFile.Magic).CopyTo(bytes, 0);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(FalloutSaveFile.VersionOffset), FalloutSaveFile.Fallout1Version);
        string Slot(string number) => Path.Combine(saves.CreateSubdirectory(number).FullName, "save.dat");
        var locked = Slot("slot01");
        var readable = Slot("slot02");
        File.WriteAllBytes(locked, bytes);
        File.WriteAllBytes(readable, bytes);
        _ = Slot("slot03");
        File.WriteAllBytes(Slot("slot04"), "unrelated"u8.ToArray());
        File.WriteAllBytes(Slot("backup"), bytes);
        using var writer = new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var result = ClassicFalloutSaveFields.EnumeratePaths(BethesdaGame.Fallout1, temp.Path).ToArray();
        Assert.Equal([readable], result, StringComparer.OrdinalIgnoreCase);
        Assert.Empty(ClassicFalloutSaveFields.EnumeratePaths(BethesdaGame.Fallout2, temp.Path));
    }

    [Fact]
    public void TacticsDiscoverySkipsDamagedHeadersAndFindsTheNextCampaign()
    {
        using var temp = new CliExeRunner.TempDirectory();
        var saves = Directory.CreateDirectory(Path.Combine(temp.Path, "core", "user", "save"));
        var header = TacticsSyntheticBytes.SaveHeader(1, ["", "", "", "", ""], new float[6]);
        File.WriteAllBytes(Path.Combine(saves.FullName, "1-truncated.sav"), header[..12]);

        var firstImage = header.AsSpan().IndexOf("<zar>"u8);
        Assert.True(firstImage >= 0);
        var oversized = (byte[])header.Clone();
        // The final u32 in an empty ZAR declares its pixel payload. The claimed bytes do not exist.
        BinaryPrimitives.WriteUInt32LittleEndian(oversized.AsSpan(firstImage + 17), int.MaxValue);
        File.WriteAllBytes(Path.Combine(saves.FullName, "2-oversized.sav"), oversized);
        var valid = Path.Combine(saves.FullName, "3-campaign.sav");
        File.WriteAllBytes(valid, [.. header, .. TacticsSyntheticBytes.Tag("campaign_save", "1"), 0, 0, 0, 0]);

        var onlySlot = Assert.Single(ClassicFalloutSaveFields.EnumeratePaths(BethesdaGame.FalloutTactics, temp.Path));
        Assert.Equal(valid, onlySlot, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void TacticsDiscoveryReadsOnlyTheHeaderOfAnArchiveOverTwoGiB()
    {
        var header = TacticsSyntheticBytes.SaveHeader(1, ["", "", "", "", ""], new float[6]);
        using var large = new LargeArchiveStream([.. header, .. TacticsSyntheticBytes.Tag("campaign_save", "1")]);
        Assert.True(ClassicFalloutSaveFields.HasTacticsArchive(large));
    }

    // Actual available bytes end at the tag, even though the archive reports a much larger payload.
    private sealed class LargeArchiveStream(byte[] prefix) : MemoryStream(prefix)
    {
        public override long Length => (long)int.MaxValue + 1;
    }
}
