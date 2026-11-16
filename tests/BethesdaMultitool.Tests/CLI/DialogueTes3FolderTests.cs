using BethesdaMultitool.CLI.Commands.Dialogue;
using BethesdaMultitool.Tests.Core.Formats.Tes3;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3Bytes;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     The dialogue commands and a folder: only `dialogue topic`, `tree` and `npc` read one, and only Morrowind's Data
///     Files (another game's folder is refused from its headers); `dialogue npc` lists the merged view's lines only.
/// </summary>
public sealed class DialogueTes3FolderTests
{
    /// <summary>A subcommand outside topic, tree and npc refuses a folder, even Morrowind's.</summary>
    [Fact]
    public async Task AnotherSubcommandRefusesAFolder()
    {
        var folder = NewFolder();
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(folder, "Morrowind.esm"), Tes3Header(),
                TestContext.Current.CancellationToken);

            var loaded = await DialogueCommand.LoadAndParseAsync(folder, TestContext.Current.CancellationToken);

            Assert.Null(loaded);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    /// <summary>A folder whose master has no TES3 header is refused by topic, tree and npc.</summary>
    [Fact]
    public async Task AnotherGamesFolderIsRefused()
    {
        var folder = NewFolder();
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(folder, "Fallout3.esm"), Join("TES4"u8.ToArray(), new byte[20]),
                TestContext.Current.CancellationToken);

            var loaded = await DialogueCommand.LoadFileOrDataFilesAsync(folder, TestContext.Current.CancellationToken);

            Assert.Null(loaded);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    /// <summary>
    ///     `dialogue npc` groups the merged view's lines: the expansion's "j20" only. Near miss: result.Dialogues,
    ///     which lists the replaced master version beside its replacement.
    /// </summary>
    [Fact]
    public void NpcListsOnlyTheMergedLines()
    {
        var lines = DialogueTreeCommand.SpeakerLines(Tes3DialogueFixtures.ReplacedJournalFixture()).ToList();

        Assert.Equal(0x01000031u, Assert.Single(lines).FormId);
    }

    private static string NewFolder()
    {
        return Directory.CreateDirectory(
            Path.Combine(Path.GetTempPath(), "bmt-tes3-folder-tests", Guid.NewGuid().ToString("N"))).FullName;
    }

    /// <summary>A header-only TES3 master: the record header and a 300-byte HEDR.</summary>
    private static byte[] Tes3Header()
    {
        return Join("TES3"u8.ToArray(), U32(308), U32(0), U32(0), "HEDR"u8.ToArray(), U32(300), new byte[300]);
    }
}
