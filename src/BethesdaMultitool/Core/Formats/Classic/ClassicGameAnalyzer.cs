using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Formats.SaveGame.Oblivion;
using BethesdaMultitool.Core.Formats.SaveGame.Psp;
using BethesdaMultitool.Core.Formats.SaveGame.Starfield;
using BethesdaMultitool.Core.Formats.Travels.Saves;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The classic-game arm of the semantic loader. Where the ESM/DMP arms scan a record stream,
///     a classic source is AN INSTALL: the profile + root resolve via <see cref="ClassicGameLocator" />,
///     the per-game record source synthesizes a <c>RecordCollection</c> of generic records
///     (<see cref="ClassicFormIdScheme" /> ids), and everything downstream — stats/list/show/diff,
///     the resolver, the GUI Records tab — consumes it exactly as it consumes the Morrowind parse.
///     <para>
///         Arena and Daggerfall synthesize today; Fallout and Fallout 2 their prototypes, scripts and
///         message files (<see cref="FalloutInstallRecords" />). The remaining per-game synthesizers plug
///         into the same switch as their format layers land. A game whose
///         synthesizer has not landed yet still resolves and returns an empty collection stamped
///         with its profile, so the plumbing above it is exercised from the first milestone.
///     </para>
///     <para>
///         The TES Travels J2ME titles are installs packaged as ONE JAR, so the source may also be
///         that file: <see cref="ClassicGameLocator.DetectFromArchive" /> claims it and the record
///         sources read through the mounted <see cref="IGameFileSystem" /> rather than a directory,
///         which makes a JAR and the directory it was unpacked into interchangeable.
///     </para>
///     <para>
///         A disc image may be the install too, by the rule Explore and <c>render classic-world</c>
///         apply (<see cref="ClassicSourceProbe.TryDetectDiscInstall" />, which names the games):
///         only a game whose readers read the image itself is synthesized from one, and an image of
///         any other game is refused with the rule's reason.
///     </para>
/// </summary>
internal static class ClassicGameAnalyzer
{
    /// <summary>
    ///     Loads the classic install owning <paramref name="filePath" /> (a declared artifact file,
    ///     or an install root directory) into a <see cref="UnifiedAnalysisResult" />.
    /// </summary>
    public static Task<UnifiedAnalysisResult> LoadAsync(string filePath, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (OblivionSaveFile.Probe(filePath) != OblivionSaveFile.SaveKind.Unknown)
        {
            return Task.FromResult(CreateResult(Path.GetFullPath(filePath), filePath,
                new RecordCollection { Game = BethesdaGame.Oblivion }));
        }

        if (StarfieldSaveFile.Probe(filePath))
        {
            return Task.FromResult(CreateResult(Path.GetFullPath(filePath), filePath,
                new RecordCollection { Game = BethesdaGame.Starfield }));
        }

        if (OblivionPspSaveFile.FindPayload(filePath) is { } pspSave)
        {
            return Task.FromResult(CreateResult(pspSave, pspSave,
                new RecordCollection { Game = BethesdaGame.OblivionPsp }));
        }

        if (ShadowkeySaveArchive.IsSave(filePath))
        {
            return Task.FromResult(CreateResult(Path.GetFullPath(filePath), filePath,
                new RecordCollection { Game = BethesdaGame.Shadowkey }));
        }

        if (ClassicTravelsSaveFields.TryDescribeFreeJ2meSaveFile(filePath) is { } store)
        {
            var save = TravelsSaveGame.Parse(J2meRecordStoreFiles.Load(store));
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(CreateResult(store.PrimaryPath, filePath, new RecordCollection { Game = save.Game }));
        }

        if (ClassicOblivionMobileSaveFields.TryDescribeFreeJ2meSaveFile(filePath) is { } esoStore)
        {
            // Decoded once here so that a save the game would fail to load fails the open, as a Travels save does.
            _ = OblivionMobileSave.Parse(J2meRecordStoreFiles.Load(esoStore));
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(CreateResult(esoStore.PrimaryPath, filePath,
                new RecordCollection { Game = BethesdaGame.OblivionMobile }));
        }

        (GameProfile Profile, string Root)? located;
        string? discRefusal = null;
        if (Directory.Exists(filePath))
        {
            located = ClassicGameLocator.DetectDirectoryRoot(filePath);
        }
        else if (ClassicGameLocator.DetectFromArchive(filePath) is { } packaged)
        {
            located = (packaged, Path.GetFullPath(filePath));
        }
        else
        {
            // A console disc image is an install in one file, like a J2ME JAR: the image mounts
            // through the format layer, so the locator sees only its entry names. It is taken by
            // the rule Explore and render classic-world apply, so only a game whose readers open the
            // image itself is synthesized from it, never an empty collection for another game; that
            // game is refused with the rule's reason, unless the image lies inside an install, which
            // then opens as for any other file there.
            var (disc, refusal) = ClassicSourceProbe.TryDetectDiscInstall(filePath);
            discRefusal = refusal;
            located = disc is { } admitted
                ? (admitted, Path.GetFullPath(filePath))
                : ClassicGameLocator.DetectRootForFile(filePath);
        }

        if (located is not var (resolvedProfile, root))
        {
            throw new InvalidOperationException(discRefusal is not null
                ? $"'{Path.GetFileName(filePath)}' is {discRefusal}; pass the install directory the image unpacks to."
                : $"'{Path.GetFileName(filePath)}' is not inside a recognizable classic game install " +
                  "(no profile's install markers matched the directory or its ancestors).");
        }

        // The install root is where the markers matched; the data lives under the profile's loose
        // root (Daggerfall's ARENA2, empty for Arena whose root IS the data directory). The loose
        // root is engine-spelled and the install case-insensitive, so it resolves through HostPath.
        var dataRoot = HostPath.ResolveDirectory(root, resolvedProfile.ClassicLooseRoot);
        var records = new RecordCollection { Game = resolvedProfile.Game };
        switch (resolvedProfile.Game)
        {
            case BethesdaGame.Arena:
                ArenaRecordSource.Populate(dataRoot, records, cancellationToken);
                break;
            case BethesdaGame.Daggerfall:
                DaggerfallRecordSource.Populate(dataRoot, records, cancellationToken);
                break;
            case BethesdaGame.Battlespire:
                BattlespireRecordSource.Populate(dataRoot, records, cancellationToken);
                break;
            case BethesdaGame.Redguard:
                RedguardRecordSource.Populate(dataRoot, records, cancellationToken);
                break;
            case BethesdaGame.Fallout1:
            case BethesdaGame.Fallout2:
                // Fallout's assets live in the DATs, not loose, so this one takes the INSTALL root
                // and mounts the layered file system itself rather than reading a data directory:
                // the prototypes, then the scripts (their bytes, undecoded) and the message files (their entries).
                FalloutInstallRecords.Populate(root, resolvedProfile.Game, records, cancellationToken);
                break;
            case BethesdaGame.Stormhold:
            case BethesdaGame.Dawnstar:
            case BethesdaGame.Shadowkey:
            case BethesdaGame.OblivionMobile:
            case BethesdaGame.OblivionPsp:
                PopulateTravels(resolvedProfile, root, records, cancellationToken);
                break;
            case BethesdaGame.FalloutTactics:
                // The missions live in the mis-*.bos archives with loose overrides under core\;
                // the profile's globs give that precedence, so the source takes the INSTALL root.
                TacticsRecordSource.Populate(root, records, cancellationToken);
                break;
            case BethesdaGame.FalloutBrotherhoodOfSteel:
            {
                // Like a J2ME JAR, this install is ONE FILE — a PS2 disc image — so it mounts as an
                // archive; a directory is the extracted disc and mounts through the profile.
                using var disc = File.Exists(root)
                    ? GameFileSystem.OpenArchive(root)
                    : GameFileSystem.OpenGameRoot(resolvedProfile, root);
                BosRecordSource.Populate(disc, records, cancellationToken);
                break;
            }
            case BethesdaGame.VanBuren:
                // Reads English.stf, resource.rht and the eight data\_*.grp groups by path; no .grp is mounted.
                VanBurenRecordSource.Populate(root, records, cancellationToken);
                break;
        }

        // Stormhold and Dawnstar carry NPC dialogue as grouped strings, and the Dialogue viewer
        // reads RecordCollection.DialogueTree — so attaching one here lights up the existing tab
        // with no viewer change at all. The other three Travels games have no speaker-grouped
        // string table, and an empty tree would advertise a feature they do not have.
        var dialogueSignature = resolvedProfile.Game switch
        {
            BethesdaGame.Stormhold => StormholdRecordSource.SignaturePrefix + TravelsRecordSynthesizer.StringCode,
            BethesdaGame.Dawnstar => DawnstarRecordSource.SignaturePrefix + TravelsRecordSynthesizer.StringCode,
            _ => null
        };

        if (dialogueSignature is not null)
        {
            var tree = TravelsDialogueTreeBuilder.Build(records.GenericRecords, dialogueSignature);
            if (tree.OrphanTopics.Count > 0)
            {
                records = records with { DialogueTree = tree };
            }
        }

        return Task.FromResult(CreateResult(root, filePath, records));
    }

    private static UnifiedAnalysisResult CreateResult(string source, string filePath, RecordCollection records)
    {
        return new UnifiedAnalysisResult
        {
            Records = records,
            Resolver = records.CreateResolver(),
            FileType = AnalysisFileType.ClassicGameData,
            FilePath = source,
            RawResult = new AnalysisResult { FilePath = source, FileSize = AnalysisSourcePath.SizeOf(filePath) }
        };
    }

    /// <summary>
    ///     Mounts a Travels install — the JAR itself when <paramref name="root" /> is a file, else
    ///     the directory through its profile (loose root + declared archive globs) — and hands the
    ///     filesystem to the game's record source.
    /// </summary>
    private static void PopulateTravels(
        GameProfile profile, string root, RecordCollection records, CancellationToken cancellationToken)
    {
        using var install = File.Exists(root)
            ? GameFileSystem.OpenArchive(root)
            : GameFileSystem.OpenGameRoot(profile, root);

        switch (profile.Game)
        {
            case BethesdaGame.Stormhold:
                StormholdRecordSource.Populate(install, records, cancellationToken);
                break;
            case BethesdaGame.Dawnstar:
                DawnstarRecordSource.Populate(install, records, cancellationToken);
                break;
            case BethesdaGame.Shadowkey:
                ShadowkeyRecordSource.Populate(install, records, cancellationToken);
                break;
            case BethesdaGame.OblivionMobile:
                OblivionMobileRecordSource.Populate(install, records, cancellationToken);
                break;
            case BethesdaGame.OblivionPsp:
                // The odd one out: a GR.ARC pack reaches 216 MB, so this source reads it where it
                // is stored (its tables, 12 bytes of each entry, its string databases, for the
                // strings' id names one pass over the whole pack and the boot file, and for the
                // template and spawner records every template member and every entry that opens
                // with a class registry, each read whole once, and for the item, rule and icon
                // records every entry that opens with a class registry or a named resource, read
                // whole once more) rather than pulling the whole pack through the mounted filesystem.
                OblivionPspRecordSource.Populate(root, records, cancellationToken);
                break;
        }
    }
}
