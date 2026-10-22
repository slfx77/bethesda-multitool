using BethesdaMultitool.Core.Media.Music;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Music;

/// <summary>
///     The device each Daggerfall song is written for, as FALL.EXE's song tables name it
///     (<see cref="DaggerfallSongDevices" />, V-DEV's default-suite half; DaggerfallSongDevicesRetailTests reads the
///     tables out of both FALL.EXE builds). Expected values are the census
///     (TestOutput/music-s2-gm-renderer-20261021, receipts/out/song_tables_steam.txt and song_tables_cd10.txt).
/// </summary>
public sealed class DaggerfallSongDevicesTests
{
    /// <summary>
    ///     130 songs: 71 General MIDI (55 read from table A, 16 inferred from table B and the code pairs) and 59 FM (45 read,
    ///     14 inferred), over 122 table A slots, 20 table B slots and 8 code pairs.
    /// </summary>
    [Fact]
    public void Songs_CountEachClassAndHowItIsEstablished()
    {
        var songs = DaggerfallSongDevices.Songs.Values.ToList();

        int Count(DaggerfallSongDeviceClass deviceClass, DaggerfallSongEvidence evidence)
        {
            return songs.Count(s => s.Class == deviceClass && s.Evidence == evidence);
        }

        Assert.Equal(130, songs.Count);
        Assert.Equal((55, 16, 45, 14), (Count(DaggerfallSongDeviceClass.GeneralMidi, DaggerfallSongEvidence.Read),
            Count(DaggerfallSongDeviceClass.GeneralMidi, DaggerfallSongEvidence.Inferred),
            Count(DaggerfallSongDeviceClass.Fm, DaggerfallSongEvidence.Read),
            Count(DaggerfallSongDeviceClass.Fm, DaggerfallSongEvidence.Inferred)));
        Assert.Equal((122, 20, 8), (DaggerfallSongDevices.TableA.Count, DaggerfallSongDevices.TableB.Count,
            DaggerfallSongDevices.CodePairs.Count));
    }

    /// <summary>
    ///     OVERSNOW.HMI is table A slot 32 (1.07 0x18772C, the 1.0 CD 0x1775F0), a General MIDI song whose FM counterpart
    ///     is FMOVER_S.HMI in slot 93 (and 94, for SNOWING.HMI); a path and lower case find it.
    /// </summary>
    [Fact]
    public void Oversnow_IsTableASlot32_WithFmoverSAsItsCounterpart()
    {
        var song = DaggerfallSongDevices.Classify("C:\\games\\music\\oversnow.hmi");
        var fm = DaggerfallSongDevices.Classify("FMOVER_S.HMI");

        Assert.Equal(("OVERSNOW.HMI", DaggerfallSongDeviceClass.GeneralMidi, DaggerfallSongEvidence.Read),
            (song.Song, song.Class, song.Evidence));
        var site = Assert.Single(song.Sites);
        Assert.Equal(new DaggerfallSongSite("table A slot 32", 0x18772C, 0x1775F0), site);
        Assert.Equal("table A slot 32 (FALL.EXE 1.07 0x18772C, 1.0 CD 0x1775F0)", site.ToString());
        Assert.Equal("FMOVER_S.HMI", Assert.Single(song.Counterparts));
        string[] fmSites = ["table A slot 93", "table A slot 94"];
        string[] fmCounterparts = ["OVERSNOW.HMI", "SNOWING.HMI"];
        Assert.Equal((DaggerfallSongDeviceClass.Fm, DaggerfallSongEvidence.Read), (fm.Class, fm.Evidence));
        Assert.Equal(fmSites, fm.Sites.Select(static s => s.Place));
        Assert.Equal(fmCounterparts, fm.Counterparts);
    }

    /// <summary>
    ///     A counterpart is the slot 61 places on: 10.HMI sits in slots 54 and 60, so it has two (11FM, 21FM), and
    ///     FM_SQR_2 stands for six General MIDI songs, GSHOP's through a code pair 9 bytes after GSHOP's name.
    /// </summary>
    [Fact]
    public void Counterparts_FollowTheSlotsAndTheCodePairs()
    {
        string[] ten = ["11FM.HMI", "21FM.HMI"];
        string[] square = ["FOLK1.HMI", "FOLK2.HMI", "FOLK3.HMI", "GSHOP.HMI", "SQUARE_2.HMI", "TAVERN.HMI"];
        var gshop = DaggerfallSongDevices.Classify("GSHOP.HMI");
        var squareSong = DaggerfallSongDevices.Classify("FM_SQR_2.HMI");

        Assert.Equal(ten, DaggerfallSongDevices.Classify("10.HMI").Counterparts);
        Assert.Equal(square, squareSong.Counterparts);
        Assert.Equal((DaggerfallSongDeviceClass.GeneralMidi, DaggerfallSongEvidence.Inferred), (gshop.Class, gshop.Evidence));
        Assert.Equal("code pair (General MIDI side) (FALL.EXE 1.07 0x7803F, 1.0 CD 0x761A7)",
            Assert.Single(gshop.Sites).ToString());
        Assert.Equal(DaggerfallSongEvidence.Read, squareSong.Evidence);
        Assert.Contains(new DaggerfallSongSite("code pair (FM side)", 0x78048, 0x761B0), squareSong.Sites);
    }

    /// <summary>Table B pairs D1 to D10 with D1FM to D10FM, inferred: D5FM is slot 14 (1.07 0x1878E4, 1.0 CD 0x1777A8).</summary>
    [Fact]
    public void TableB_PairsEachDungeonSongWithItsFmSong()
    {
        var song = DaggerfallSongDevices.Classify("D5FM.HMI");

        Assert.Equal((DaggerfallSongDeviceClass.Fm, DaggerfallSongEvidence.Inferred), (song.Class, song.Evidence));
        Assert.Equal(new DaggerfallSongSite("table B slot 14", 0x1878E4, 0x1777A8), Assert.Single(song.Sites));
        Assert.Equal("D5.HMI", Assert.Single(song.Counterparts));
    }

    /// <summary>Every counterpart is a song of the other class, and names the song back.</summary>
    [Fact]
    public void Counterparts_AreOfTheOtherClassAndNameTheSongBack()
    {
        foreach (var song in DaggerfallSongDevices.Songs.Values)
        {
            Assert.NotEmpty(song.Counterparts);
            foreach (var name in song.Counterparts)
            {
                var other = DaggerfallSongDevices.Songs[name];
                Assert.NotEqual(song.Class, other.Class);
                Assert.Contains(song.Song, other.Counterparts);
            }
        }
    }

    /// <summary>21.HMI, TEST.HMI and any other name are unclassified, with no site and no counterpart.</summary>
    [Theory]
    [InlineData("21.HMI")]
    [InlineData("TEST.HMI")]
    [InlineData("VECTOR.HMI")]
    public void UnnamedSongs_AreUnclassified(string name)
    {
        var song = DaggerfallSongDevices.Classify(name);

        Assert.Equal((name, DaggerfallSongDeviceClass.Unclassified, DaggerfallSongEvidence.None),
            (song.Song, song.Class, song.Evidence));
        Assert.Empty(song.Sites);
        Assert.Empty(song.Counterparts);
        Assert.False(DaggerfallSongDevices.Songs.ContainsKey(name));
    }

    /// <summary>
    ///     Table A splits at slot 61, where no song sits in both halves. Near misses: a split at 60 puts 10.HMI (slots 54
    ///     and 60) in both, a split at 62 FM_DNGN1 (slots 61 and 62).
    /// </summary>
    [Theory]
    [InlineData(60, "10.HMI")]
    [InlineData(61, null)]
    [InlineData(62, "FM_DNGN1.HMI")]
    public void TableA_SplitsAtSlot61_WhereNoSongSitsInBothHalves(int split, string? inBoth)
    {
        var both = DaggerfallSongDevices.TableA
            .Select((song, slot) => (Song: song, Fm: slot >= split))
            .GroupBy(static p => p.Song, StringComparer.Ordinal)
            .Where(static g => g.Select(static p => p.Fm).Distinct().Count() == 2)
            .Select(static g => g.Key)
            .ToList();

        Assert.Equal(61, DaggerfallSongDevices.TableAFmStart);
        if (inBoth is null)
        {
            Assert.Empty(both);
        }
        else
        {
            Assert.Equal(inBoth, Assert.Single(both));
        }
    }
}
