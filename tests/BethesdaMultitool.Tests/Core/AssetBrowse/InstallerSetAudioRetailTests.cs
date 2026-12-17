using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks that every sound of the Morrowind and Oblivion installer sets reaches the
///     Windows player through Explore &gt; Assets as the Steam release's sound does. A disc opened at its data1.hdr is
///     mounted in place as the game's data folder (<see cref="ExploreSourcePlanner" />,
///     <see cref="BethesdaBrowseSource" />), Oblivion's sound and voice archives inside the cabinets included, and
///     <see cref="AssetAudioSource.TryLoad" /> hands every <c>.wav</c> and <c>.mp3</c> leaf to the player as its
///     stored bytes. The same call on the Steam install's data folder, opened as Explore opens it, must hand over the
///     same bytes for the same path, except for the files named per disc.
/// </summary>
/// <remarks>
///     The expectations were measured on December 14, 2026 from the files <c>archive extract</c> wrote (each checked
///     against the cabinet's stored MD5) and from Steam's files. The three Morrowind CDs carry an older recording of
///     Sound\Fx\REGN\rocks8.wav than Steam's (the same 16-bit PCM header, different samples). Steam's Shivering Isles
///     voice archive, which Steam's data folder reads before Oblivion - Voices1.bsa, holds its own copy of one base
///     game line (28,840 bytes against the disc's 24,660); every Oblivion archive on the discs equals Steam's of the
///     same name byte for byte. Three voice files are empty in the shipped archives (on Steam too), and the audio
///     source returns no sound for them. Measured December 17, 2026: the Game of the Year Edition's Disc 2 and the
///     Shivering Isles disc, each mounted at the Oblivion.esm it carries, give the Shivering Isles sound and voice
///     archives (and Disc 2 Knights.bsa), each Steam's byte for byte; an independent count of their files, each
///     path once as the data folder reads them (<c>TestOutput/matrix-plan-20261116/OB-SI-SOUNDS/oracle</c>),
///     finds no file that differs from Steam's and four empty Knights of the Nine voices, empty on Steam too.
///     Every WAV is 16-bit PCM (format tag 1), and every MP3 starts, after an
///     optional ID3v2 tag, with an MPEG-1 Layer III frame header at 44,100 Hz; the test reads those few header
///     fields itself.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class InstallerSetAudioRetailTests
{
    private const string Morrowind2002 = "The Elder Scrolls III - Morrowind (2002-4-26, PC - Final)";
    private const string Morrowind2003 = "The Elder Scrolls III - Morrowind (2003-9-10, PC - Final)";
    private const string Morrowind2004 = "The Elder Scrolls III - Morrowind (2004-8-11, PC - Final)";
    private const string Tribunal2002 = "The Elder Scrolls III - Tribunal (2002-10-30, PC - Final)";
    private const string Tribunal2003 = "The Elder Scrolls III - Tribunal (2003-9-12, PC - Final)";
    private const string Bloodmoon = "The Elder Scrolls III - Bloodmoon (2003-5-1, PC - Final)";
    private const string MorrowindSteam = "The Elder Scrolls III - Morrowind (2026-6-15, Steam - Final)";
    private const string Oblivion2006 = "The Elder Scrolls IV - Oblivion (2006-5-4, PC - Final)";
    private const string OblivionGoty =
        "The Elder Scrolls IV - Oblivion - Game of the Year Edition (2007-8-21, PC - Final)";
    private const string ShiveringIsles = "The Elder Scrolls IV - Shivering Isles (2007-3-5, PC - Final)";
    private const string OblivionSteam = "The Elder Scrolls IV - Oblivion (2022-6-18, Steam - Final)";

    private const string OlderRocks = @"Sound\Fx\REGN\rocks8.wav";
    private const string ShiveringIslesLine = @"sound\voice\oblivion.esm\breton\m\sqfin_greeting_0018a960_1.mp3";

    private const string EmptyVoices = @"sound\voice\oblivion.esm\argonian\m\generic_goodbye_0002b7ae_1.mp3|"
        + @"sound\voice\oblivion.esm\imperial\f\charactergen_lost_00053265_1.mp3|"
        + @"sound\voice\oblivion.esm\redguard\m\charactergen_unseen_00053268_1.mp3";

    private const string EmptyKnightsVoices = @"sound\voice\knights.esp\high elf\m\nd02_attack_00002a28_1.mp3|"
        + @"sound\voice\knights.esp\imperial\m\nd02_attack_00002a28_1.mp3|"
        + @"sound\voice\knights.esp\nord\m\nd02_attack_00002a28_1.mp3|"
        + @"sound\voice\knights.esp\redguard\m\nd02_attack_00002a28_1.mp3";

    /// <summary>
    ///     Every sound of one installer set reaches the player as the Steam release's file of the same path.
    /// </summary>
    /// <param name="disc">The corpus build holding the set.</param>
    /// <param name="set">The set's folder in the build; empty for the build's root.</param>
    /// <param name="steam">The Steam build compared with.</param>
    /// <param name="steamData">The Steam build's data folder.</param>
    /// <param name="waves">The set's <c>.wav</c> files in its data folder and its archives.</param>
    /// <param name="mp3s">The set's <c>.mp3</c> files in its data folder and its archives.</param>
    /// <param name="differs">The paths whose bytes differ from Steam's, separated by <c>|</c>.</param>
    /// <param name="empty">The paths of empty files, which give no sound, separated by <c>|</c>.</param>
    /// <returns>A task that completes when every sound of the set was checked.</returns>
    [Theory]
    [InlineData(Morrowind2002, "", MorrowindSteam, "Data Files", 551, 5_338, OlderRocks, "")]
    [InlineData(Morrowind2003, "", MorrowindSteam, "Data Files", 551, 5_338, OlderRocks, "")]
    [InlineData(Morrowind2004, "", MorrowindSteam, "Data Files", 551, 5_338, OlderRocks, "")]
    [InlineData(Tribunal2002, "", MorrowindSteam, "Data Files", 65, 696, "", "")]
    [InlineData(Tribunal2003, "", MorrowindSteam, "Data Files", 65, 696, "", "")]
    [InlineData(Bloodmoon, "", MorrowindSteam, "Data Files", 94, 431, "", "")]
    [InlineData(Oblivion2006, "", OblivionSteam, "Data", 1_533, 38_926, ShiveringIslesLine, EmptyVoices)]
    [InlineData(OblivionGoty, "Disc 1", OblivionSteam, "Data", 1_533, 38_926, ShiveringIslesLine, EmptyVoices)]
    [InlineData(OblivionGoty, "Disc 2", OblivionSteam, "Data", 538, 11_827, "", EmptyKnightsVoices)]
    [InlineData(ShiveringIsles, "", OblivionSteam, "Data", 499, 9_548, "", "")]
    public async Task EverySoundOfAnInstallerSetReachesThePlayerAsTheSteamReleasesFile(string disc, string set,
        string steam, string steamData, int waves, int mp3s, string differs, string empty)
    {
        ArgumentNullException.ThrowIfNull(differs);
        ArgumentNullException.ThrowIfNull(empty);
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var header = RealAssetPaths.SampleFile(Path.Combine("Builds", disc, set, "data1.hdr"));
        var steamFolder = RealAssetPaths.SampleDirectory(Path.Combine("Builds", steam, steamData));
        Assert.SkipWhen(header is null || steamFolder is null, RealAssetPaths.SkipMessage($"{disc} and {steam}"));

        var plan = ExploreSourcePlanner.Create(header!, token);
        Assert.IsType<InstallerPluginSource>(plan.MountedPrimary);
        await using var installer = BethesdaBrowseSource.Open(plan, sniffContent: true, token);
        await using var shipped = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(steamFolder!, token),
            sniffContent: true, token);
        var steamSounds = new Dictionary<string, AssetNode>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in Descendants(shipped.Session.Root).Where(node => node.Kind == AssetNodeKind.Audio))
        {
            steamSounds[node.VirtualPath] = node;
        }

        var (waveCount, mp3Count) = (0, 0);
        var different = new List<string>();
        var silent = new List<string>();
        var problems = new List<string>();
        foreach (var node in Descendants(installer.Session.Root).Where(node => node.Kind == AssetNodeKind.Audio))
        {
            token.ThrowIfCancellationRequested();
            var wave = node.Name.EndsWith(".wav", StringComparison.OrdinalIgnoreCase);
            if (wave) { waveCount++; }
            else if (node.Name.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase)) { mp3Count++; }
            else { problems.Add($"{node.VirtualPath}: not a .wav or .mp3"); }

            Assert.True(AssetAudioSource.CanPlay(node), $"{disc}: {node.VirtualPath} is not offered to the player.");
            Assert.True(steamSounds.TryGetValue(node.VirtualPath, out var twin), $"Steam has no {node.VirtualPath}.");
            var played = AssetAudioSource.TryLoad(installer.Session, node, token);
            var expected = AssetAudioSource.TryLoad(shipped.Session, twin, token);
            if (played is not { } sound)
            {
                silent.Add(node.VirtualPath);
                Assert.Empty(Assert.IsType<byte[]>(installer.Session.FileSystem.TryReadAllBytes(node.VirtualPath)));
                Assert.Null(expected);
                continue;
            }

            if (expected is not { } steamSound)
            {
                problems.Add($"{node.VirtualPath}: Steam's copy gives no sound");
                continue;
            }

            if (!sound.Riff.AsSpan().SequenceEqual(steamSound.Riff))
            {
                different.Add(node.VirtualPath);
            }

            if ((wave ? WaveProblem(sound.Riff) : Mp3Problem(sound.Riff)) is { } problem)
            {
                problems.Add($"{node.VirtualPath}: {problem}");
            }
        }

        Assert.Equal((waves, mp3s), (waveCount, mp3Count));
        var byPath = StringComparer.OrdinalIgnoreCase;
        Assert.Equal(Split(differs), different.Order(byPath), byPath);
        Assert.Equal(Split(empty), silent.Order(byPath), byPath);
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Take(20)));
    }

    /// <summary>
    ///     Null for a RIFF WAVE whose first fmt chunk says 16-bit PCM (tag 1); otherwise what it is instead.
    /// </summary>
    private static string? WaveProblem(byte[] riff)
    {
        if (riff.Length < 12 || !riff.AsSpan(0, 4).SequenceEqual("RIFF"u8) ||
            !riff.AsSpan(8, 4).SequenceEqual("WAVE"u8))
        {
            return "not a RIFF WAVE";
        }

        for (var position = 12; position + 8 <= riff.Length;)
        {
            var size = BitConverter.ToUInt32(riff, position + 4);
            if (riff.AsSpan(position, 4).SequenceEqual("fmt "u8) && size >= 16 && position + 24 <= riff.Length)
            {
                var tag = BitConverter.ToUInt16(riff, position + 8);
                var bits = BitConverter.ToUInt16(riff, position + 22);
                return tag == 1 && bits == 16 ? null : $"format tag {tag}, {bits} bits";
            }

            var next = position + 8L + size + (size & 1);
            if (next > riff.Length)
            {
                break;
            }

            position = (int)next;
        }

        return "no fmt chunk";
    }

    /// <summary>
    ///     Null when the first frame header, after an ID3v2 tag if there is one, is MPEG-1 Layer III at 44,100 Hz:
    ///     eleven sync bits, version bits 11, layer bits 01, sample-rate index 00.
    /// </summary>
    private static string? Mp3Problem(byte[] mp3)
    {
        var position = 0;
        if (mp3.Length >= 10 && mp3.AsSpan(0, 3).SequenceEqual("ID3"u8))
        {
            position = 10 + ((mp3[6] & 0x7F) << 21 | (mp3[7] & 0x7F) << 14 | (mp3[8] & 0x7F) << 7 | (mp3[9] & 0x7F));
        }

        if (position + 4 > mp3.Length || mp3[position] != 0xFF || (mp3[position + 1] & 0xE0) != 0xE0)
        {
            return $"no frame sync at {position}";
        }

        var version = (mp3[position + 1] >> 3) & 3;
        var layer = (mp3[position + 1] >> 1) & 3;
        var rate = (mp3[position + 2] >> 2) & 3;
        return (version, layer, rate) == (3, 1, 0) ? null : $"version {version}, layer {layer}, rate index {rate}";
    }

    private static string[] Split(string paths) =>
        [.. paths.Split('|', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.OrdinalIgnoreCase)];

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
