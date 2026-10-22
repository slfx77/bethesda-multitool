using System.Security.Cryptography;
using BethesdaMultitool.Core.Media.Music;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Music;

/// <summary>
///     The bank General MIDI renders play (<see cref="GeneralMidiBank" />): only the pinned GeneralUser GS file beside the
///     executable, a missing or different file refused by name (by its length, and at the right length by its
///     SHA-256), never downloaded; a file MeltySynth cannot read refused by the renderer, naming the bank; and the
///     synthetic bank the default suite renders with is the file MeltySynth was shown to read.
/// </summary>
public sealed class GeneralMidiBankTests
{
    /// <summary>No bank beside the executable: refused, naming the path and saying none is downloaded.</summary>
    [Fact]
    public void LoadShipped_WithoutTheBank_IsRefusedByName()
    {
        using var directory = new CliExeRunner.TempDirectory();

        var refusal = Assert.Throws<FileNotFoundException>(() => GeneralMidiBank.LoadShipped(directory.Path));

        Assert.Equal(GeneralMidiBank.ShippedPath(directory.Path), refusal.FileName);
        Assert.Equal(Path.Combine(directory.Path, "GeneralUser-GS", "GeneralUser-GS.sf2"), refusal.FileName);
        Assert.Contains("GeneralUser GS 2.0.3 BETA was not found at", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("never downloads one", refusal.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A file of another length where the bank belongs (here the synthetic bank) is not the pinned bank: refused
    ///     before it is read, never played. Near miss: loading whatever SoundFont sits there.
    /// </summary>
    [Fact]
    public void LoadShipped_AnotherFile_IsRefused()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var path = GeneralMidiBank.ShippedPath(directory.Path);
        Directory.CreateDirectory(Path.Combine(directory.Path, GeneralMidiBank.ShippedDirectoryName));
        File.WriteAllBytes(path, SoundFontTestBank.Build());

        var refusal = Assert.Throws<InvalidDataException>(() => GeneralMidiBank.LoadShipped(directory.Path));

        Assert.Contains("not the 32,319,396 of GeneralUser GS 2.0.3 BETA", refusal.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A file of the pinned length that is not the bank (here 32,319,396 zero bytes) is refused by its SHA-256,
    ///     naming both hashes. Near miss: a pin that checked the length alone would load it.
    /// </summary>
    [Fact]
    public void LoadShipped_AFileOfTheRightLength_IsRefusedByItsHash()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var path = GeneralMidiBank.ShippedPath(directory.Path);
        Directory.CreateDirectory(Path.Combine(directory.Path, GeneralMidiBank.ShippedDirectoryName));
        using (var file = File.Create(path))
        {
            file.SetLength(GeneralMidiBank.ShippedLength);
        }

        var refusal = Assert.Throws<InvalidDataException>(() => GeneralMidiBank.LoadShipped(directory.Path));

        Assert.Contains(
            "is not GeneralUser GS 2.0.3 BETA (SHA-256 8f24041a281baff05abe530b5afde6b7b6117768f89b31a09afe4a7fda67aedb, expected 9575028c7a1f589f5770fccc8cff2734566af40cd26ed836944e9a5152688cfe)",
            refusal.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The synthetic bank is byte for byte the file MeltySynth 2.4.1 was shown to read
    ///     (TestOutput/music-s2-gm-renderer-20261021, receipts/out/meltysynth_parse_check.txt, which parses the bank
    ///     receipts/scripts/sf2_check.py writes): 4,970 bytes, SHA-256 5dac34d8... Near miss: a change to the builder
    ///     that the parse check never saw.
    /// </summary>
    [Fact]
    public void SyntheticBank_IsTheFileMeltySynthWasShownToRead()
    {
        var bank = SoundFontTestBank.Build();

        Assert.Equal(4_970, bank.Length);
        Assert.Equal("5dac34d8c019d4769477ed6f6d607978421402c93f903323c44b4c5dd0dc2a1b",
            Convert.ToHexStringLower(SHA256.HashData(bank)));
    }

    /// <summary>A bank MeltySynth cannot read is refused when the renderer is made, naming the bank.</summary>
    [Fact]
    public void Renderer_RefusesABankItCannotRead()
    {
        var bank = GeneralMidiBank.FromBytes("RIFF\u0004\0\0\0sfbk"u8.ToArray(), "broken bank", "built by the test");

        var refusal = Assert.Throws<InvalidDataException>(() => new MeltySynthGmRenderer(bank));

        Assert.StartsWith("broken bank is not a SoundFont 2 bank MeltySynth can read", refusal.Message, StringComparison.Ordinal);
    }
}
