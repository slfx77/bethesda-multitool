using System.Security.Cryptography;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) check that a Morrowind line's voice plays from a CD's InstallShield set as
///     the Dialogue panel plays it: the disc opened at its data1.hdr as Explore opens it, the lines read from the
///     master Explore opens from the disc (Morrowind.esm, Tribunal.esm or Bloodmoon.esm), and each voiced line's file
///     found and read by <see cref="MorrowindVoiceLine" /> on the set's mount, the panel's route.
/// </summary>
/// <remarks>
///     Measured December 17, 2026 outside the app by <c>TestOutput/matrix-plan-20261116/MW-CD-VOICES/oracle</c>:
///     <c>is6_list.py</c> lists each set's files from its data1.hdr alone, and <c>mw_cd_voices.py</c> reads the
///     disc's master (extracted with its stored MD5 checked) for its INFOs that name a sound file (SNAM) and looks each
///     up in that list. Morrowind, each of the three discs: 4,513 voiced lines, 4,508 of whose files the set holds;
///     the other five name a file no set holds (four <c>Vo\v\CrAtk_NF00n.mp3</c>, which the sets carry under
///     <c>Vo\n\f</c>, and <c>vo\d\f\Hit_DF007.mp3</c>), the same five the Steam build lacks. Tribunal, both discs:
///     678 and 674, four missing. Bloodmoon: 1,073 and 875; 198 of its lines name files of the Morrowind disc, which
///     the Bloodmoon set does not carry. Each pinned line's file is the Steam release's byte for byte.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class MorrowindCdVoiceRetailTests
{
    private const string MorrowindMissing =
        "100895772021910289|22437481287205476|3083298241703228067|5768283312980027048|7252113851652132572";

    private const string TribunalMissing =
        "11100172091303423659|2753017911425526969|299702217312473358|487276111250324150";

    /// <summary>
    ///     Every voiced line of the disc's master looks its file up on the set as the panel does: the oracle's count
    ///     found, each in the PC layout, and (where pinned) the oracle's missing lines not found; the pinned line reads
    ///     as the stored MP3, handed to the player as it is.
    /// </summary>
    /// <param name="disc">The CD's build.</param>
    /// <param name="master">The master Explore opens from the disc.</param>
    /// <param name="voiced">The master's voiced lines.</param>
    /// <param name="found">The lines whose file the set holds.</param>
    /// <param name="missing">The missing lines' ids, ordinal order, separated by <c>|</c>; empty: count only.</param>
    /// <param name="line">The pinned line's id.</param>
    /// <param name="stored">The pinned line's stored path.</param>
    /// <param name="bytes">The pinned file's length.</param>
    /// <param name="sha256">The pinned file's SHA-256.</param>
    /// <returns>A task that completes when every line was looked up.</returns>
    [Theory]
    [InlineData("The Elder Scrolls III - Morrowind (2002-4-26, PC - Final)", "Morrowind.esm", 4_513, 4_508,
        MorrowindMissing, "646015902180220935", @"Vo\a\f\Hlo_AF000e.mp3", 12_539,
        "f1a84bc84049e185c3afcb6403e3595f11b366a988e0eefff7c09bec4adc912f")]
    [InlineData("The Elder Scrolls III - Morrowind (2003-9-10, PC - Final)", "Morrowind.esm", 4_513, 4_508,
        MorrowindMissing, "646015902180220935", @"Vo\a\f\Hlo_AF000e.mp3", 12_539,
        "f1a84bc84049e185c3afcb6403e3595f11b366a988e0eefff7c09bec4adc912f")]
    [InlineData("The Elder Scrolls III - Morrowind (2004-8-11, PC - Final)", "Morrowind.esm", 4_513, 4_508,
        MorrowindMissing, "646015902180220935", @"Vo\a\f\Hlo_AF000e.mp3", 12_539,
        "f1a84bc84049e185c3afcb6403e3595f11b366a988e0eefff7c09bec4adc912f")]
    [InlineData("The Elder Scrolls III - Tribunal (2002-10-30, PC - Final)", "Tribunal.esm", 678, 674,
        TribunalMissing, "2195928081229820053", @"vo\d\f\tHlo_DF002.mp3", 24_660,
        "e9c6f0c078f47ab15d4c92c8c6596834305bc511d84c644e55f6b46dc3e30331")]
    [InlineData("The Elder Scrolls III - Tribunal (2003-9-12, PC - Final)", "Tribunal.esm", 678, 674,
        TribunalMissing, "2195928081229820053", @"vo\d\f\tHlo_DF002.mp3", 24_660,
        "e9c6f0c078f47ab15d4c92c8c6596834305bc511d84c644e55f6b46dc3e30331")]
    [InlineData("The Elder Scrolls III - Bloodmoon (2003-5-1, PC - Final)", "Bloodmoon.esm", 1_073, 875,
        "", "60402783913321633", @"vo\misc\bHlo_raven001.mp3", 35_736,
        "dc6a68701711b3f0b248c0d6e16a472300eb15c84ec1d077cc83b0e5f75e004a")]
    public async Task EveryVoicedLineFindsItsFileOnTheSet(string disc, string master, int voiced, int found,
        string missing, string line, string stored, int bytes, string sha256)
    {
        ArgumentNullException.ThrowIfNull(missing);
        BucketBTestGuard.SkipUnlessEnabled();
        var header = RealAssetPaths.SampleFile(Path.Combine("Builds", disc, "data1.hdr"));
        Assert.SkipWhen(header is null, RealAssetPaths.SkipMessage(disc));
        var token = TestContext.Current.CancellationToken;
        var plan = ExploreSourcePlanner.Create(header!, token);
        var plugin = Assert.IsType<InstallerPluginSource>(plan.MountedPrimary);
        Assert.Equal(master, plugin.Name);
        using var result = await UnifiedAnalyzer.AnalyzeMountedPluginAsync(plugin.Identity, plugin.OpenRead,
            cancellationToken: token);
        await using var source = BethesdaBrowseSource.Open(plan, cancellationToken: token);
        var session = source.Session;

        var lines = result.Records.Dialogues
            .Select(info => (Id: info.Tes3?.Id, Stored: MorrowindVoiceLine.StoredPath(info)))
            .Where(entry => entry.Stored is not null)
            .ToList();
        var notFound = new List<string>();
        foreach (var (id, path) in lines)
        {
            token.ThrowIfCancellationRequested();
            var hit = MorrowindVoiceLine.Locate(session.FileSystem, session.SourcePath, path!);
            if (hit is null)
            {
                notFound.Add(id!);
                continue;
            }

            Assert.Equal(MorrowindVoiceLayout.DataFilesSound, hit.Layout);
        }

        Assert.Equal((voiced, found), (lines.Count, lines.Count - notFound.Count));
        if (missing.Length > 0)
        {
            Assert.Equal(missing.Split('|'), notFound.Order(StringComparer.Ordinal));
        }

        var pinned = Assert.Single(lines, entry => entry.Id == line);
        Assert.Equal(stored, pinned.Stored);
        var location = Assert.IsType<MorrowindVoiceLocation>(
            MorrowindVoiceLine.Locate(session.FileSystem, session.SourcePath, stored));
        Assert.Equal(@"Sound\" + stored, location.Path, ignoreCase: true);
        var audio = Assert.IsType<MorrowindVoiceAudio>(
            MorrowindVoiceLine.Read(session.FileSystem, session.SourcePath, location, token));
        Assert.False(audio.ConvertedPcm);
        Assert.Equal(bytes, audio.Audio.Length);
        Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(audio.Audio)));
    }
}
