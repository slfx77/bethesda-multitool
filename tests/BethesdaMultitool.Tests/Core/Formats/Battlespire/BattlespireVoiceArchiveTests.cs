using BethesdaMultitool.Core.Formats.Battlespire;
using Xunit;
using F = BethesdaMultitool.Tests.Core.Formats.Battlespire.BattlespireTalkScreenFixture;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     The voices of an install (BS-DIALOGUE-SPRITE, BattlespireVoiceArchive): a loose WAVES.BSA in the install, as the
///     1997 CD's batspire holds it, serves a step's <c>&lt;code&gt;.WAV</c> ignoring case, as GAME.EXE's find does; an
///     install with no archive holds nothing. The Steam image's archive inside Battlespire.bin is checked by
///     BattlespireTalkScreenRetailTests (no synthetic disc image here).
/// </summary>
public sealed class BattlespireVoiceArchiveTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-battlespire-voices-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    /// <summary>
    ///     The loose archive serves sk1a11.wav as SK1A11.WAV's bytes; a name it lacks reads as none. Near miss: a
    ///     case-sensitive find (none for sk1a11.wav).
    /// </summary>
    [Fact]
    public void ALooseArchiveServesAVoiceIgnoringCase()
    {
        var wave = F.Wave(F.VoiceRate);
        File.WriteAllBytes(Path.Combine(_folder, BattlespireVoiceArchive.ArchiveName),
            F.Bsa(("SK1A11.WAV", wave), ("SK1A21.WAV", F.Wave(10))));

        using var voices = BattlespireVoiceArchive.Open(_folder);

        Assert.True(voices.HasArchive);
        Assert.Equal(2, voices.Count);
        Assert.Equal(Path.Combine(_folder, BattlespireVoiceArchive.ArchiveName), voices.Source);
        Assert.Equal(wave, voices.Read("sk1a11.wav"));
        Assert.Null(voices.Read("SK1A12.WAV"));
    }

    /// <summary>An install with neither WAVES.BSA nor Battlespire.bin holds no voice and names no source.</summary>
    [Fact]
    public void AnInstallWithNoArchiveHoldsNothing()
    {
        using var voices = BattlespireVoiceArchive.Open(_folder);

        Assert.False(voices.HasArchive);
        Assert.Equal(0, voices.Count);
        Assert.Null(voices.Source);
        Assert.Null(voices.Read("SK1A11.WAV"));
    }
}
