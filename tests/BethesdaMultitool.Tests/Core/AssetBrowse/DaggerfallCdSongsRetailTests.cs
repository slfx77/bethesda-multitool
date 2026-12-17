using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Media.Music;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) check that the Daggerfall 1.0 CD's songs reach the Assets pane's player as the
///     Steam release's do: the CD opened as Explore opens a game root, every song of its MIDI.BSA read and classified
///     as the pane reads it (<see cref="AssetMusicSource.Read" />), each FM song with the CD's own driver and banks,
///     and one General MIDI and one FM song rendered from the CD to the same PCM as from Steam.
/// </summary>
/// <remarks>
///     Measured December 17, 2026 outside the app (<c>TestOutput/matrix-plan-20261116/DF10-SONGS/oracle</c>):
///     <c>df_songs.py</c>, a reader of MIDI.BSA's name directory of its own (its 131 entries tile the file exactly),
///     lists the same 131 .HMI entries with the same SHA-256 on the CD and in Steam's DF\DAGGER, and the same
///     MIDI.BSA, HMIMDRV.386, MELODIC.BNK and DRUM.BNK, byte for byte. The pinned digests are its output.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallCdSongsRetailTests
{
    private const string MidiBsa = "bfb1366f8bc65b05aeab06aae8d767f6f9f534152a03102a6c090ec3777d9997";

    private static readonly Dictionary<string, string> Pinned = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DUNGEON.HMI"] = "4a4acf0f458a83c2e82a4b879d6a63ab4b4de6fa92820fe831e8acf5ec1504ea",
        ["FM_DNGN1.HMI"] = "5fb85ddeef1bff51cb27999faea43d4a4975a21f4211cf1dad53b3fba7dea8d9",
        ["21.HMI"] = "2537ab0dfecee5ac48df6659bd231ad11ee4364e63426f2ef1fdf18f60be6df3"
    };

    /// <summary>
    ///     The CD's 131 MIDI.BSA songs read in its Assets mount from MIDI.BSA at the oracle's digest, each at Steam's
    ///     song digest (the pinned three at the oracle's) and with Steam's device class; every FM song finds the CD's
    ///     own FM driver and banks; DUNGEON.HMI (General MIDI) and FM_DNGN1.HMI (FM) render from the CD to Steam's PCM,
    ///     not silent.
    /// </summary>
    [Fact]
    public void EverySongOfTheCdReadsAndPlaysAsSteamsDoes()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var cdArena2 = RealAssetPaths.Classics.DaggerfallCdArena2();
        var steamArena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(cdArena2 is null || steamArena2 is null,
            RealAssetPaths.SkipMessage("the Daggerfall 1.0 CD and the Steam install"));
        var token = TestContext.Current.CancellationToken;
        using var cd = AssetBrowseSession.TryOpenGameRoot(Directory.GetParent(cdArena2!)!.FullName,
            cancellationToken: token);
        using var steam = AssetBrowseSession.TryOpenGameRoot(Directory.GetParent(steamArena2!)!.FullName,
            cancellationToken: token);
        Assert.NotNull(cd);
        Assert.NotNull(steam);
        var cdSongs = Songs(cd);
        var steamSongs = Songs(steam);
        Assert.Equal(steamSongs.Keys.Order(StringComparer.OrdinalIgnoreCase),
            cdSongs.Keys.Order(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);

        var read = new Dictionary<string, (AssetMusicSong Cd, AssetMusicSong Steam)>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, path) in cdSongs)
        {
            var song = AssetMusicSource.Read(cd.FileSystem, path, token);
            var twin = AssetMusicSource.Read(steam.FileSystem, steamSongs[name], token);
            if (song.Source.Entry is null)
            {
                continue;
            }

            Assert.Equal(("MIDI.BSA", MidiBsa), (song.Source.Source, song.Source.ContainerSha256));
            Assert.Equal((name, twin.Source.SongSha256, twin.Device.Class),
                (name, song.Source.SongSha256, song.Device.Class));
            if (Pinned.TryGetValue(name, out var digest))
            {
                Assert.Equal(digest, song.Source.SongSha256);
            }

            if (song.Device.Class == DaggerfallSongDeviceClass.Fm)
            {
                Assert.True(song.FmInstall is not null, $"{name}: {song.FmUnavailableReason}");
            }

            read[name] = (song, twin);
        }

        Assert.Equal(131, read.Count);
        Assert.Equal(DaggerfallSongDeviceClass.GeneralMidi, read["DUNGEON.HMI"].Cd.Device.Class);
        Assert.Equal(DaggerfallSongDeviceClass.Fm, read["FM_DNGN1.HMI"].Cd.Device.Class);
        // The bank the program ships, from the repository: a test run has no copy beside its own program.
        var bank = RealAssetPaths.Music.GeneralUserGsBank();
        Assert.NotNull(bank);
        var renderer = new MeltySynthGmRenderer(GeneralMidiBank.LoadPinned(bank));
        foreach (var name in (string[])["DUNGEON.HMI", "FM_DNGN1.HMI"])
        {
            var played = AssetMusicSource.RenderPlaybackPreview(read[name].Cd, () => renderer, token).Audio.Riff;
            var expected = AssetMusicSource.RenderPlaybackPreview(read[name].Steam, () => renderer, token).Audio.Riff;
            Assert.True(played.AsSpan().SequenceEqual(expected), $"{name}: the CD's render differs from Steam's.");
            Assert.True(played.AsSpan(PlayableAudio.WavHeaderBytes).IndexOfAnyExcept((byte)0) >= 0,
                $"{name} is silent.");
        }
    }

    private static Dictionary<string, string> Songs(AssetBrowseSession session)
    {
        var songs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in Descendants(session.Root).Where(AssetMusicSource.IsSong))
        {
            Assert.True(songs.TryAdd(node.Name, node.VirtualPath), $"{node.Name} twice");
        }

        return songs;
    }

    private static IEnumerable<AssetNode> Descendants(AssetNode node)
    {
        foreach (var child in node.Children)
        {
            yield return child;
            foreach (var descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }
}
