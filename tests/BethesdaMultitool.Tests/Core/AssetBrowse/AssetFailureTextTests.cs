// SPDX-License-Identifier: 0BSD
using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Media.Music;
using BethesdaMultitool.Tests.Core.Formats.Audio;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     ASSET-FAILURE-PATH (look 111's D6): the failure text Core builds for Explore > Assets (a model tile's failure
///     marker, NIF or classic mesh, a Daggerfall quest page's reasons and an FM song's refusal) names a local file
///     inside the opened source, or by its last name, never by its drive path, resolved through the application's
///     English resources as the window resolves them. On build 69 guar.nif's tile read "Model thumbnail unavailable:
///     Could not find file 'C:\...\data1.hdr!Data Files\Morrowind.bsa'." with the whole drive path.
/// </summary>
public sealed class AssetFailureTextTests
{
    private const string Set =
        @"C:\Users\Someone\Sample\Builds\The Elder Scrolls III - Morrowind (2002-4-26, PC - Final)\data1.hdr";

    /// <summary>A quest's reason naming its file on this computer.</summary>
    private const string QuestReason = @"Could not read C:\Users\Someone\DAGGER\ARENA2\A.QRC";

    /// <summary>A half's reason the page shows as "unavailable: ...".</summary>
    private const string ProgramReason = @"Access to the path 'C:\Users\Someone\DAGGER\ARENA2\A.QBN' is denied.";

    /// <summary>A half's reason the page shows as "outside the page's limits: ...".</summary>
    private const string TextReason =
        @"C:\Users\Someone\DAGGER\ARENA2\A.QRC holds 70,000 bytes, more than the page reads.";

    private static readonly EnglishResourceCatalog Catalog = new(CultureInfo.InvariantCulture);

    /// <summary>The two halves' values as the page shows them.</summary>
    private static readonly string[] ShownHalves =
    [
        "unavailable: Access to the path 'A.QBN' is denied.",
        "outside the page's limits: A.QRC holds 70,000 bytes, more than the page reads."
    ];

    /// <summary>What the host logs whole for that page: the preview's reason, then each shown half's.</summary>
    private static readonly string[] LoggedReasons = [QuestReason, ProgramReason, TextReason];

    /// <summary>
    ///     The NIF tile's failure names the nested archive inside the opened set. Near miss: the message passed through
    ///     whole (build 69) keeps "C:\Users\Someone\".
    /// </summary>
    [Fact]
    public void ANifTileFailureNamesTheFileInsideTheSource()
    {
        var text = AssetModelTileDiagnostic.RenderFailed(
            "Could not find file '" + Set + @"!Data Files\Morrowind.bsa'.", Set).Resolve(Catalog);

        Assert.Equal(@"Model thumbnail unavailable: Could not find file 'data1.hdr!Data Files\Morrowind.bsa'.", text);
        Assert.DoesNotContain(@"C:\", text, StringComparison.Ordinal);
    }

    /// <summary>A reason that names no local path reads as the reader wrote it.</summary>
    [Fact]
    public void AReasonWithoutAPathIsKept()
    {
        Assert.Equal("Model thumbnail unavailable: The selected file does not contain a NIF header.",
            AssetModelTileDiagnostic.RenderFailed("The selected file does not contain a NIF header.", Set)
                .Resolve(Catalog));
    }

    /// <summary>
    ///     A classic mesh's failed preparation names its file inside the opened install; with no source stated, the
    ///     file's last name. Near miss: the unchanged Unprepared kept the drive path.
    /// </summary>
    [Fact]
    public void AClassicMeshTileFailureNamesTheFileInsideTheSource()
    {
        var prepared = new ClassicMeshTilePreparation(ClassicMeshTileOutcome.Failed, null, null,
            @"Could not read C:\Games\DAGGER\ARENA2\ARCH3D.BSA", 10, 20);

        var inside = ClassicMeshThumbnailSource.Unprepared(prepared, @"C:\Games\DAGGER\ARENA2");
        var unstated = ClassicMeshThumbnailSource.Unprepared(prepared);

        Assert.NotNull(inside.Diagnostic);
        Assert.Equal(@"Model thumbnail unavailable: Could not read ARENA2\ARCH3D.BSA", inside.Diagnostic.Resolve(Catalog));
        Assert.NotNull(unstated.Diagnostic);
        Assert.Equal("Model thumbnail unavailable: Could not read ARCH3D.BSA", unstated.Diagnostic.Resolve(Catalog));
        Assert.False(inside.Declined);
    }

    /// <summary>
    ///     A Redguard 3dfx decline keeps its detail as given: the source's path touches only a reader's failure. The
    ///     detail is a path inside the source here (a real decline carries the mesh's tag) so that the near miss, the
    ///     decline routed through the rule too, shows "Redguard\FXART\v4.0" and fails.
    /// </summary>
    [Fact]
    public void ADeclineIsNotAFailure()
    {
        var fxart = ClassicMeshThumbnailSource.Unprepared(
            new ClassicMeshTilePreparation(ClassicMeshTileOutcome.Fxart, null, null, @"C:\Games\Redguard\FXART\v4.0",
                10, 20),
            @"C:\Games\Redguard");

        Assert.True(fxart.Declined);
        Assert.NotNull(fxart.Diagnostic);
        Assert.Equal(@"No reader for Redguard's 3dfx meshes yet (tag C:\Games\Redguard\FXART\v4.0).",
            fxart.Diagnostic.Resolve(Catalog));
    }

    /// <summary>
    ///     A quest page that cannot show its quest, or whose read faulted, names a local path in the reason by its last
    ///     name, as the page names a source (ARENA2). Near miss: the reason raw keeps "C:\Users\Someone\DAGGER\".
    /// </summary>
    [Fact]
    public void AQuestPageReasonNamesTheSourceByItsLastName()
    {
        var preview = new DaggerfallQuestPreview(Guid.NewGuid(), "source", 1, 0,
            DaggerfallQuestPreparationStatus.Unavailable,
            @"IOException while observing C:\Users\Someone\DAGGER\ARENA2: Access to the path " +
            @"'C:\Users\Someone\DAGGER\ARENA2\QUESTS' is denied.",
            @"ARENA2\A.QRC", null, null, null, null, null, null, []);

        var unavailable = DaggerfallQuestPageStatus.StatusDocument(preview, new object());
        var failed = DaggerfallQuestPageStatus.FailureDocument("A.QRC",
            new FileNotFoundException(@"Could not find file 'C:\Users\Someone\DAGGER\ARENA2\A.QRC'."), new object(), 1);

        Assert.Equal("This quest cannot be shown: IOException while observing ARENA2: Access to the path 'QUESTS' is denied.",
            unavailable.Caption!.Resolve(Catalog));
        Assert.Equal("IOException while observing ARENA2: Access to the path 'QUESTS' is denied.",
            unavailable.Note!.Resolve(Catalog));
        Assert.Equal("The quest could not be read: Could not find file 'A.QRC'.", failed.Caption!.Resolve(Catalog));
    }

    /// <summary>
    ///     A half the page could not read, or that falls outside its limits, names a local path in its reason by its last
    ///     name too (the page's other three reason sites: the invalid caption and both halves' values), and the reasons
    ///     the page shortened are the ones its host logs whole: the preview's, then each shown half's. Near misses: a
    ///     half's reason raw keeps "C:\Users\Someone\"; a list of every reason would log a readable half's (never
    ///     shown) and a reason that names no path.
    /// </summary>
    [Fact]
    public void AQuestHalfsReasonNamesItsFileByItsLastName()
    {
        var program = new DaggerfallQuestComponent(DaggerfallQuestAvailability.Unavailable, @"ARENA2\A.QBN", null, null,
            null, null, ProgramReason, []);
        var text = new DaggerfallQuestComponent(DaggerfallQuestAvailability.InvalidInput, @"ARENA2\A.QRC", null, null,
            null, null, TextReason, []);
        var preview = new DaggerfallQuestPreview(Guid.NewGuid(), "source", 1, 0,
            DaggerfallQuestPreparationStatus.InvalidInput, QuestReason, @"ARENA2\A.QRC", program, text, null, null,
            null, null, []);

        var document = DaggerfallQuestPageStatus.StatusDocument(preview, new object());

        Assert.Equal("This file does not read as a quest within the page's limits: Could not read A.QRC",
            document.Caption!.Resolve(Catalog));
        Assert.Equal("Could not read A.QRC", document.Note!.Resolve(Catalog));
        Assert.Equal(ShownHalves, document.Facts.Select(fact => fact.Value.Resolve(Catalog)));
        Assert.Equal(LoggedReasons, DaggerfallQuestPageStatus.ShortenedReasons(preview));
        Assert.Empty(DaggerfallQuestPageStatus.ShortenedReasons(preview with
        {
            Reason = "The quest is busy.",
            Program = program with { Availability = DaggerfallQuestAvailability.Readable },
            Text = null
        }));
    }

    /// <summary>
    ///     An FM song's refusal names the install folder its driver data was looked for in by its last name (the
    ///     install's DAGGER directory). Near misses: the reason passed through whole (before this change) keeps
    ///     "C:\Users\Someone\"; a path cut at its first space leaves "The Elder Scrolls Daggerfall\DF\DAGGER".
    /// </summary>
    [Fact]
    public void AnFmRefusalNamesTheDriverFolderByItsLastName()
    {
        var song = new AssetMusicSong(
            HmiMusicSource.FromBytes(HmiMidiConverterTests.Vector(), "FMOVER_S.HMI", "FMOVER_S.HMI", null, null),
            DaggerfallSongDevices.Classify("FMOVER_S.HMI"))
        {
            FmUnavailableReason =
                @"The FM driver needs HMIMDRV.386 in C:\Users\Someone\Games\The Elder Scrolls Daggerfall\DF\DAGGER."
        };

        var refusal = AssetMusicSource.FmRefusal(song, Catalog);

        Assert.StartsWith(
            "FM playback unavailable: The FM driver needs HMIMDRV.386 in DAGGER. This song is written for the FM chip (",
            refusal, StringComparison.Ordinal);
        Assert.DoesNotContain(@"C:\", refusal, StringComparison.Ordinal);
        Assert.DoesNotContain(@"Daggerfall\", refusal, StringComparison.Ordinal);
    }
}
