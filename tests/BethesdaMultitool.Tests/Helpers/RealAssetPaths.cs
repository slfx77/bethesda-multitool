namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Locates retail game files for the opt-in real-asset suites (the ones behind
///     <c>BucketBTestGuard</c> / <c>RUN_BUCKET_B</c>).
///     Tests must not hardcode an install path: the drive letter and library folder differ per machine,
///     so a literal like <c>E:\SteamLibrary\...</c> resolves only on the machine it was written on. The
///     failure is silent — everywhere else the file simply does not exist, the test skips, and the run
///     reads as "no assets installed" rather than "this test can never run for you".
///     <para>
///         Probe order: the <c>BETHESDA_TEST_DATA_ROOT</c> override (first as a flat directory of
///         masters/archives, then as a mirrored Steam layout), then any repo-relative <c>Sample/</c>
///         candidates the caller offers, then every fixed drive's Steam library. Returns null when
///         nothing matches; callers pair that with <c>Assert.SkipWhen</c> so a missing install skips
///         rather than fails.
///     </para>
/// </summary>
internal static class RealAssetPaths
{
    /// <summary>Environment override pointing at a directory of retail assets.</summary>
    public const string RootVariable = "BETHESDA_TEST_DATA_ROOT";

    // Self-contained on purpose: this file is also linked into tools/EsmSchemaGen.Tests, which is
    // outside the solution and cannot see the rest of this project. Probing upward for
    // Directory.Build.props walks out of the nested bin/ output. Null (no root found) is not an
    // error — it just means the repo-relative candidates are skipped.
    private static readonly Lazy<string?> LazyRepoRoot = new(() =>
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null &&
               !File.Exists(Path.Combine(directory.FullName, "Directory.Build.props")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName;
    });

    private static string? RepoRoot => LazyRepoRoot.Value;

    /// <summary>Standard skip message naming the override, so a skipped run says how to enable it.</summary>
    public static string SkipMessage(string what)
    {
        return $"{what} not found. Install the game or set {RootVariable} to a directory containing it.";
    }

    /// <summary>
    ///     Resolve a file inside a Steam-installed game. <paramref name="gameFolder" /> is the folder
    ///     under <c>steamapps\common</c> (e.g. "Fallout New Vegas"); <paramref name="relativePath" /> is
    ///     the path beneath it (e.g. <c>Data\FalloutNV.esm</c>). Optional
    ///     <paramref name="repoRelativeCandidates" /> are checked against the repo root first-class, for
    ///     assets that also live under <c>Sample/</c>.
    /// </summary>
    public static string? SteamGameFile(
        string gameFolder, string relativePath, params string[] repoRelativeCandidates)
    {
        var steamRelative = Path.Combine(gameFolder, relativePath);

        var root = Environment.GetEnvironmentVariable(RootVariable);
        if (!string.IsNullOrEmpty(root))
        {
            // Flat first: the common case is one scratch folder holding the masters under test.
            var flat = Path.Combine(root, Path.GetFileName(relativePath));
            if (File.Exists(flat))
            {
                return flat;
            }

            var mirrored = Path.Combine(root, steamRelative);
            if (File.Exists(mirrored))
            {
                return mirrored;
            }
        }

        if (RepoRoot is { } repoRoot)
        {
            foreach (var candidate in repoRelativeCandidates)
            {
                var full = Path.Combine(repoRoot, candidate);
                if (File.Exists(full))
                {
                    return full;
                }
            }
        }

        foreach (var library in SteamLibraryRoots())
        {
            var full = Path.Combine(library, steamRelative);
            if (File.Exists(full))
            {
                return full;
            }
        }

        return null;
    }

    /// <summary>
    ///     The New Vegas PC retail DVD's Steam installer manifest.
    ///     <para>
    ///         ⚑ It sits at the BUILD root (user ruling 2026-09-08): the build directory is the
    ///         unpacked disc — <c>Setup.exe</c>, <c>resources/</c>, the <c>.sis</c>, the <c>.sim</c>
    ///         and the five <c>.sid</c> parts — plus <c>FalloutNV/</c> holding the 431 files decrypted
    ///         out of them. The shared <c>../Media/…</c> holds only the disc image, stored as CHD.
    ///     </para>
    ///     <para>
    ///         ⚑ The manifest is PLAINTEXT, so a listing needs no depot key — which is the whole
    ///         reason this fixture is usable in a test at all, since no key ships in this repository.
    ///     </para>
    /// </summary>
    public static string? SteamRetailDiscManifest()
    {
        return SampleFile(
            @"Builds\Fallout - New Vegas (2010-9-16, Steam Disc - Final)\Fallout- New Vegas_disk1.sim");
    }

    /// <summary>
    ///     Resolve a file under the repo's <c>Sample/</c> tree, or the same relative path under the
    ///     <c>BETHESDA_TEST_DATA_ROOT</c> override. <c>Media/</c> paths resolve under the shared
    ///     sibling <c>../Media/</c> tree. For fixtures that are never a Steam install.
    /// </summary>
    public static string? SampleFile(string sampleRelativePath)
    {
        foreach (var candidate in SampleCandidates(sampleRelativePath))
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>Directory counterpart of <see cref="SampleFile" />.</summary>
    public static string? SampleDirectory(string sampleRelativePath)
    {
        foreach (var candidate in SampleCandidates(sampleRelativePath))
        {
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>
    ///     Resolve original disc media under <c>../Media/&lt;build&gt;/</c>: the raw image when
    ///     one is still staged, else the <c>.chd</c> the corpus stores it as.
    ///     <para>
    ///         ⚑ The <c>.chd</c> is returned AS ITSELF — <c>ArchiveReader</c> reads the container
    ///         natively (<c>Core/Formats/DiscImage/Chd/</c>), so nothing here needs chdman at run
    ///         time and a caller sees the same entries either way. Materialising instead would be
    ///         worse than slow: <c>chdman extractcd</c> writes ONE <c>.bin</c> for the whole disc
    ///         and a single-file cue contributes one track region, so a redump's Redbook tracks
    ///         disappear. <see cref="ChdFixture" /> remains for the rare test that genuinely needs
    ///         a file on disk, and for locating chdman as an independent oracle.
    ///     </para>
    /// </summary>
    public static string? DiscMedia(string buildName, string relativeImage)
    {
        return SampleFile(Path.Combine("Media", buildName, relativeImage))
               ?? SampleFile(Path.Combine("Media", buildName, Path.ChangeExtension(relativeImage, ".chd")));
    }

    private static IEnumerable<string> SampleCandidates(string sampleRelativePath)
    {
        // Each spelling is probed as given and then as SampleCorpus rewrites it, so a caller still
        // naming the pre-migration Full_Builds layout resolves into Sample/Builds.
        foreach (var relative in SampleCorpus.Candidates(sampleRelativePath))
        {
            var root = Environment.GetEnvironmentVariable(RootVariable);
            if (!string.IsNullOrEmpty(root))
            {
                yield return Path.Combine(root, relative);
                yield return Path.Combine(root, "Sample", relative);
            }

            if (RepoRoot is { } repoRoot)
            {
                var sharedMedia = relative.Equals("Media", StringComparison.OrdinalIgnoreCase) ||
                                  relative.StartsWith("Media/", StringComparison.OrdinalIgnoreCase) ||
                                  relative.StartsWith(@"Media\", StringComparison.OrdinalIgnoreCase);
                yield return Path.GetFullPath(Path.Combine(repoRoot, sharedMedia ? ".." : "Sample", relative));
            }
        }
    }

    /// <summary>
    ///     Resolve a directory inside a Steam-installed game (a Data folder, say) using the same probe
    ///     order as <see cref="SteamGameFile" />.
    /// </summary>
    public static string? SteamGameDirectory(string gameFolder, string relativePath)
    {
        var steamRelative = Path.Combine(gameFolder, relativePath);

        var root = Environment.GetEnvironmentVariable(RootVariable);
        if (!string.IsNullOrEmpty(root))
        {
            var mirrored = Path.Combine(root, steamRelative);
            if (Directory.Exists(mirrored))
            {
                return mirrored;
            }
        }

        foreach (var library in SteamLibraryRoots())
        {
            var full = Path.Combine(library, steamRelative);
            if (Directory.Exists(full))
            {
                return full;
            }
        }

        return null;
    }

    // Every fixed drive, not just the one this repo happens to sit on: Steam libraries are routinely
    // placed on a separate data drive. Both casings appear in the wild — Steam writes "steamapps",
    // older installs and manual moves leave "SteamApps" — and the distinction matters on Linux.
    private static IEnumerable<string> SteamLibraryRoots()
    {
        foreach (var drive in DriveInfo.GetDrives())
        {
            if (drive.DriveType != DriveType.Fixed || !drive.IsReady)
            {
                continue;
            }

            var rootPath = drive.RootDirectory.FullName;
            yield return Path.Combine(rootPath, "SteamLibrary", "steamapps", "common");
            yield return Path.Combine(rootPath, "SteamLibrary", "SteamApps", "common");
            yield return Path.Combine(rootPath, "Steam", "steamapps", "common");
            yield return Path.Combine(rootPath, "Program Files (x86)", "Steam", "steamapps", "common");
        }
    }

    /// <summary>
    ///     The retail masters the opt-in suites load, each resolved through <see cref="SteamGameFile" />
    ///     so the override, the repo's <c>Sample/</c> tree, and every Steam library are all probed.
    ///     <para>
    ///         These exist because a dozen test files had each grown a private
    ///         <c>ResolveFalloutNvEsm()</c> / <c>ResolveOblivionEsm()</c> that re-implemented the same
    ///         probe by hand — and each copy stopped at a different point in the order, so which
    ///         installs a test could find depended on which copy it happened to inherit. Add a member
    ///         here rather than a private resolver in a test file.
    ///     </para>
    /// </summary>
    public static class Masters
    {
        /// <summary>
        ///     The <em>installed</em> FalloutNV master.
        ///     <para>
        ///         Deliberately does NOT fall back to <c>Sample\ESM\pc_final\FalloutNV.esm</c>. The two
        ///         are not interchangeable — measured 2026-08-21, the Sample copy is 245,650,747 bytes
        ///         (md5 <c>fd13cc17…</c>) while the installed master is 266,840,039 bytes (md5
        ///         <c>0ead5755…</c>). Parity suites must read the master the production build and the
        ///         game itself load; substituting the Sample copy changes which records exist and
        ///         turns real parity into false mismatches. (This is not hypothetical: adding that
        ///         fallback silently repointed the profile-parity suite and produced PACK/DIAL
        ///         divergences that had nothing to do with the code under test.)
        ///     </para>
        /// </summary>
        public static string? FalloutNv()
        {
            return SteamGameFile("Fallout New Vegas", @"Data\FalloutNV.esm");
        }

        /// <summary>The installed Fallout 3 master. Same no-Sample-fallback rule as <see cref="FalloutNv" />.</summary>
        public static string? Fallout3()
        {
            return SteamGameFile("Fallout 3 goty", @"Data\Fallout3.esm");
        }

        public static string? Oblivion()
        {
            return SteamGameFile("Oblivion", @"Data\Oblivion.esm");
        }

        public static string? Skyrim()
        {
            return SteamGameFile("Skyrim", @"Data\Skyrim.esm");
        }

        public static string? Fallout4()
        {
            return SteamGameFile("Fallout 4", @"Data\Fallout4.esm");
        }

        public static string? SeventySix()
        {
            return SteamGameFile("Fallout76", @"Data\SeventySix.esm");
        }

        public static string? Starfield()
        {
            return SteamGameFile("Starfield", @"Data\Starfield.esm");
        }

        public static string? Morrowind()
        {
            return SteamGameFile("Morrowind", @"Data Files\Morrowind.esm");
        }
    }

    /// <summary>
    ///     Retail executables an oracle test reads at run time; a test keeps nothing from one but hashes. A member
    ///     resolves the staged corpus build first, then the install through <see cref="SteamGameFile" />, whose flat
    ///     <see cref="RootVariable" /> probe comes first and cannot tell one game's executable from another's: the
    ///     caller gates on the file's SHA-256 and skips on a mismatch.
    /// </summary>
    public static class Executables
    {
        /// <summary>Oblivion.exe 1.2.0416 (SHA-256 a8f31384...) as the 2022-6-18 Steam build ships it.</summary>
        public static string? Oblivion()
        {
            return SampleFile(@"Builds\The Elder Scrolls IV - Oblivion (2022-6-18, Steam - Final)\Oblivion.exe")
                   ?? SteamGameFile("Oblivion", "Oblivion.exe");
        }
    }

    /// <summary>
    ///     Data roots for the classic pre-Morrowind games. These have no master plugin to resolve —
    ///     their analyzable unit is a directory — so each member returns the data root a
    ///     <c>ClassicGameLocator</c> probe would claim, or null when the game is not installed.
    ///     <para>
    ///         Two installs here are MODDED (Fallout has the Hi-Res patch; Fallout 2 also has sfall
    ///         and the Killap patch), and the Daggerfall/Battlespire save directories ship empty, so
    ///         real-asset tests over these must assert structure, never content counts.
    ///     </para>
    /// </summary>
    public static class Classics
    {
        /// <summary>The corpus name of the TES Arena v1.04 floppy build (Sample/Builds and ../Media alike).</summary>
        private const string ArenaFloppyBuild = "The Elder Scrolls - Arena (1994-3-9, PC Floppy - v1.04)";

        /// <summary>Arena's data root — game files and saves share one directory.</summary>
        public static string? Arena()
        {
            return SteamGameDirectory("The Elder Scrolls Arena", "ARENA");
        }

        /// <summary>
        ///     Daggerfall's data root. <c>DF\DFCD</c> beside it is a duplicate CD mirror — do not
        ///     use it. Note the Steam folder is the full title, not "Daggerfall": a shortened name
        ///     here resolves nowhere and every real-asset test silently skips.
        /// </summary>
        public static string? Daggerfall()
        {
            return SteamGameDirectory("The Elder Scrolls Daggerfall", @"DF\DAGGER\ARENA2");
        }

        public static string? Battlespire()
        {
            return SteamGameDirectory("An Elder Scrolls Legend Battlespire", "GAMEDATA");
        }

        public static string? Redguard()
        {
            return SteamGameDirectory("The Elder Scrolls Adventures Redguard", "Redguard");
        }

        /// <summary>
        ///     The 3dfx <c>fxart</c> directory — the 415 <c>TEXBSI.###</c> texture sets — from
        ///     Redguard Disc 1's extracted InstallShield cabinet. The Steam build ships only the
        ///     software renderer's <c>3dart</c>, so this resolves ONLY from the staged corpus.
        /// </summary>
        public static string? RedguardDisc1FxArt()
        {
            return SampleDirectory(
                @"Builds\The Elder Scrolls Adventures - Redguard (1998-7-24, PC - Final)\Disc 1 (Install)\extracted\fxart");
        }

        /// <summary>
        ///     The Redguard retail CD's second disc ("Play"), whose data track is the game's eleven
        ///     Smacker cutscenes (<c>Intro.smk</c>, <c>Scene*.smk</c>, <c>*_ruins*.smk</c>,
        ///     <c>WIN.SMK</c>) and nothing else of the game. The Steam install ships NO movies — they
        ///     live only on this disc — so the staged build is the only place these resolve from.
        /// </summary>
        public static string? RedguardDiscTwoMovies()
        {
            return SampleDirectory(
                @"Builds\The Elder Scrolls Adventures - Redguard (1998-7-24, PC - Final)\Disc 2 (Play)");
        }

        /// <summary>
        ///     The Battlespire retail CD's <c>videos</c> directory: six Smacker movies beside
        ///     <c>GAME.EXE</c> (NOT under <c>GAMEDATA</c>), which the Steam install does not ship.
        /// </summary>
        public static string? BattlespireCdMovies()
        {
            return SampleDirectory(
                @"Builds\An Elder Scrolls Legend - Battlespire (1997-11-13, PC - Final)\videos");
        }

        /// <summary>
        ///     The Battlespire retail CD's game folder, <c>batspire</c>: <c>GAME.EXE</c> beside <c>GameData</c>
        ///     (spelled so on the disc, with a lower-case <c>bsi.bsa</c>), the install root the classic locator
        ///     detects. It holds no loose <c>.3D</c> file and no loose level, unlike the Steam install.
        /// </summary>
        public static string? BattlespireCd()
        {
            return SampleDirectory(
                @"Builds\An Elder Scrolls Legend - Battlespire (1997-11-13, PC - Final)\batspire");
        }

        /// <summary>Fallout's install root: loose <c>DATA\</c> overrides the DAT archives.</summary>
        public static string? Fallout1()
        {
            return SteamGameDirectory("Fallout", string.Empty);
        }

        /// <summary>Fallout 2's install root: loose <c>data\</c> then f2_res, patch, critter, master.</summary>
        public static string? Fallout2()
        {
            return SteamGameDirectory("Fallout 2", string.Empty);
        }

        public static string? FalloutTactics()
        {
            return SteamGameDirectory("Fallout Tactics", "core");
        }

        /// <summary>
        ///     The cancelled Van Buren (Fallout 3, Dec 9 2003) prototype's install root: <c>data\</c>
        ///     holds the 24 <c>.grp</c> archives. Never a Steam install — staged under Sample/Builds.
        /// </summary>
        public static string? VanBuren()
        {
            return SampleDirectory(@"Builds\Van Buren (2003-12-9, PC - Prototype)");
        }

        /// <summary>
        ///     A Fallout 2 save slot — <c>SAVE.DAT</c> plus its gzip <c>.SAV</c> map sidecars.
        ///     <para>
        ///         ⚠⚠ A live Steam install's <c>SAVEGAME</c> is NOT a stable fixture — both games'
        ///         emptied themselves mid-session on 2026-09-07 (only <c>SAVEGAME</c>, which reads
        ///         as a cloud sync). The STAGED build under <c>Sample/Builds</c> is, so it is
        ///         probed second, exactly as <see cref="DaggerfallCdPackedDat" /> falls back. Do
        ///         not conclude from an empty install that the fixture is gone.
        ///     </para>
        /// </summary>
        public static string? Fallout2SaveSlot()
        {
            return FirstSaveSlot(
                "data",
                Fallout2(),
                SampleDirectory(@"Builds\Fallout 2 (2022-7-1, Steam - Final)"));
        }

        /// <summary>
        ///     A Fallout (1) save slot — <c>SAVE.DAT</c> plus its <c>.SAV</c> map sidecars, under the
        ///     install's <c>DATA\SAVEGAME</c> (upper-case, unlike Fallout 2's <c>data</c>).
        ///     <para>
        ///         ⚠⚠ Same fallback and same warning as <see cref="Fallout2SaveSlot" />: the staged
        ///         build carries the slot the retail tests were written against (SAVE.DAT 38,339 B,
        ///         md5 <c>87c43024d1b55b9af8594c9a1b5f41bd</c>), so those tests pin its identity.
        ///     </para>
        /// </summary>
        public static string? Fallout1SaveSlot()
        {
            return FirstSaveSlot(
                "DATA",
                Fallout1(),
                SampleDirectory(@"Builds\Fallout (2023-6-13, Steam - Final)"));
        }

        /// <summary>
        ///     First <c>SLOT*</c> holding a <c>SAVE.DAT</c> under <c>&lt;root&gt;/&lt;dataFolder&gt;/SAVEGAME</c>,
        ///     over the given install roots in order. Nulls and missing directories are skipped so
        ///     a machine with only one of the two roots still resolves.
        /// </summary>
        private static string? FirstSaveSlot(string dataFolder, params string?[] roots)
        {
            foreach (var root in roots)
            {
                if (root is null)
                {
                    continue;
                }

                var saves = Path.Combine(root, dataFolder, "SAVEGAME");
                if (!Directory.Exists(saves))
                {
                    continue;
                }

                var slot = Directory.EnumerateDirectories(saves, "SLOT*")
                    .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault(d => File.Exists(Path.Combine(d, "SAVE.DAT")));
                if (slot is not null)
                {
                    return slot;
                }
            }

            return null;
        }

        /// <summary>
        ///     A Daggerfall save slot — <c>SAVETREE.DAT</c> plus SAVEVARS.DAT, MAPSAVE.SAV, BIO.DAT,
        ///     RUMOR.DAT, IMAGE.RAW and SAVENAME.TXT. The six slots <c>SAVE0</c>..<c>SAVE5</c> sit
        ///     beside <c>ARENA2</c> (i.e. under <c>DF\DAGGER</c>), one level above what
        ///     <see cref="Daggerfall" /> returns.
        ///     <para>
        ///         ⚠ Depends on the user having PLAYED: all six slot directories exist on a fresh
        ///         install, but an unused one holds only Steam's autocloud stub, so the probe demands
        ///         SAVETREE.DAT and callers must skip rather than fail when no slot carries one.
        ///     </para>
        /// </summary>
        public static string? DaggerfallSaveSlot()
        {
            var arena2 = Daggerfall();
            if (arena2 is null)
            {
                return null;
            }

            var dagger = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(arena2));
            if (dagger is null)
            {
                return null;
            }

            return Enumerable.Range(0, 6)
                .Select(i => Path.Combine(dagger, $"SAVE{i}"))
                .FirstOrDefault(d => File.Exists(Path.Combine(d, "SAVETREE.DAT")));
        }

        /// <summary>
        ///     A Battlespire save slot — <c>SAVETREE.DAT</c> plus SAVEVARS.DAT, SAVENAME.DAT and
        ///     IMAGE.RAW. The ten slots <c>SAVE0</c>..<c>SAVE9</c> sit in the INSTALL ROOT beside
        ///     <c>GAMEDATA</c>, one level above what <see cref="Battlespire" /> returns (there are
        ///     none under GAMEDATA).
        ///     <para>
        ///         ⚠ Depends on the user having PLAYED: like Daggerfall, every slot directory exists
        ///         but an unused one holds only Steam's autocloud stub, so the probe demands
        ///         SAVETREE.DAT and callers must skip rather than fail when no slot carries one.
        ///     </para>
        /// </summary>
        public static string? BattlespireSaveSlot()
        {
            var gameData = Battlespire();
            if (gameData is null)
            {
                return null;
            }

            var installRoot = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(gameData));
            if (installRoot is null)
            {
                return null;
            }

            return Enumerable.Range(0, 10)
                .Select(i => Path.Combine(installRoot, $"SAVE{i}"))
                .FirstOrDefault(d => File.Exists(Path.Combine(d, "SAVETREE.DAT")));
        }

        /// <summary>
        ///     A Fallout Tactics save file — the first <c>*.sav</c> under <c>core\user\save</c>
        ///     (one file per save, named by the player).
        ///     <para>
        ///         ⚠ Depends on the user having PLAYED: the directory and its files only exist once
        ///         a game has been saved, so callers must skip rather than fail when it is absent.
        ///     </para>
        /// </summary>
        public static string? FalloutTacticsSave()
        {
            var core = FalloutTactics();
            if (core is null)
            {
                return null;
            }

            var saves = Path.Combine(core, "user", "save");
            if (!Directory.Exists(saves))
            {
                return null;
            }

            return Directory.EnumerateFiles(saves, "*.sav")
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
        }

        /// <summary>
        ///     The TES Arena v1.04 floppy release as it is staged: one directory per 1.44 MB disk
        ///     under <c>Sample/Builds/…/Disks</c>. Original media, so unlike the Steam probes above
        ///     it resolves only where the corpus is staged.
        /// </summary>
        public static string? ArenaFloppyDisks()
        {
            // The corpus names the build with its date; the undated spelling resolves only through the corpus
            // profile's aliases (SampleCorpus), which a checkout without the private profile does not have.
            return SampleDirectory($@"Builds\{ArenaFloppyBuild}\Disks")
                   ?? SampleDirectory(@"Builds\The Elder Scrolls - Arena (PC Floppy - v1.04)\Disks");
        }

        /// <summary>
        ///     The retail floppy image of disk <paramref name="disk" /> (1 to 8) of the TES Arena v1.04 release, as
        ///     the shared <c>../Media</c> tree stores it (the eight 1,474,560-byte <c>.ima</c> files the
        ///     <see cref="ArenaFloppyDisks" /> folders were extracted from).
        /// </summary>
        public static string? ArenaFloppyImage(int disk)
        {
            return DiscMedia(ArenaFloppyBuild,
                "Elder Scrolls, The - Arena (1994) (v1.04) (Bethesda Softworks LLC) (1.44M) " +
                $"(Disk {disk}) [!].ima");
        }

        /// <summary>
        ///     Disk 1's <c>ARENA.H1</c>, the anchor the installer archive is opened by. The volumes
        ///     live one per disk directory and the reader finds the rest itself.
        /// </summary>
        public static string? ArenaFloppyInstallerAnchor()
        {
            var disks = ArenaFloppyDisks();
            if (disks is null)
            {
                return null;
            }

            return Directory.EnumerateFiles(disks, "ARENA.H1", SearchOption.AllDirectories)
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
        }

        /// <summary>
        ///     The CD's <c>ARENA2\PACKED.DAT</c> — the container holding <c>ARCH3D.BSA</c> and
        ///     <c>DAGGER.SND</c>, which the disc carries in no other form.
        ///     <para>
        ///         Falls back to the Steam install's <c>DF\DFCD</c> mirror, which is the SAME press:
        ///         its PACKED.DAT is md5-identical (<c>fa841d68…</c>) to the staged disc's, so a
        ///         machine with only the Steam install still runs these tests.
        ///     </para>
        /// </summary>
        public static string? DaggerfallCdPackedDat()
        {
            var staged =
                SampleFile(@"Builds\The Elder Scrolls II - Daggerfall (1996-9-6, PC - Final)\DAGGER\ARENA2\PACKED.DAT");
            if (staged is not null)
            {
                return staged;
            }

            var mirror = SteamGameDirectory("The Elder Scrolls Daggerfall", @"DF\DFCD\DAGGER\ARENA2");
            if (mirror is null)
            {
                return null;
            }

            var path = Path.Combine(mirror, "PACKED.DAT");
            return File.Exists(path) ? path : null;
        }

        /// <summary>
        ///     The 1.0 CD's <c>ARENA2</c> directory, for tests of its quest files (QBN, QRC, COUNT.DAT, FACTION.TXT,
        ///     MAPS.BSA): the staged disc build, else the Steam install's <c>DF\DFCD</c> mirror, the same press (its
        ///     231 QBN, 228 QRC, COUNT.DAT, FACTION.TXT and MAPS.BSA are md5-identical to the staged disc's, measured
        ///     2026-10-13).
        /// </summary>
        public static string? DaggerfallCdArena2()
        {
            return SampleDirectory(@"Builds\The Elder Scrolls II - Daggerfall (1996-9-6, PC - Final)\DAGGER\ARENA2")
                   ?? SteamGameDirectory("The Elder Scrolls Daggerfall", @"DF\DFCD\DAGGER\ARENA2");
        }

        /// <summary>
        ///     FALL.EXE 1.07, the build Steam ships (SHA-256 0c89487d...; the 1997-6-26 patch build holds the same file),
        ///     whose song tables <c>DaggerfallSongDevices</c> carries: the staged Steam build, else the Steam install. Looked
        ///     up by directory, never by the flat <see cref="RootVariable" /> probe, which cannot tell it from the 1.0 CD's.
        /// </summary>
        public static string? DaggerfallFallExe()
        {
            return SampleFile(@"Builds\The Elder Scrolls II - Daggerfall (2026-8-31, Steam - Final)\DF\DAGGER\FALL.EXE")
                   ?? FileIn(SteamGameDirectory("The Elder Scrolls Daggerfall", @"DF\DAGGER"), "FALL.EXE");
        }

        /// <summary>
        ///     The 1.0 CD's FALL.EXE (SHA-256 ee37d9e5...): the staged disc build, else the Steam install's <c>DF\DFCD</c>
        ///     mirror, the same press.
        /// </summary>
        public static string? DaggerfallCdFallExe()
        {
            return SampleFile(@"Builds\The Elder Scrolls II - Daggerfall (1996-9-6, PC - Final)\DAGGER\FALL.EXE")
                   ?? FileIn(SteamGameDirectory("The Elder Scrolls Daggerfall", @"DF\DFCD\DAGGER"), "FALL.EXE");
        }

        private static string? FileIn(string? directory, string name)
        {
            if (directory is null)
            {
                return null;
            }

            var path = Path.Combine(directory, name);
            return File.Exists(path) ? path : null;
        }
    }

    /// <summary>
    ///     The General MIDI renderer's bank: GeneralUser GS 2.0.3 BETA, the bank of the game captures C, D and H,
    ///     committed at <c>data/GeneralUser-GS/</c>, where the build takes the shipped copy from too.
    /// </summary>
    public static class Music
    {
        /// <summary>
        ///     <c>data/GeneralUser-GS/GeneralUser-GS.sf2</c> under the repository root (found as every repo-relative
        ///     candidate here is, by probing upward for <c>Directory.Build.props</c>), or null only when no root is
        ///     found. The path is returned whether or not the file is there: the bank is committed, so a missing file
        ///     is a broken checkout that a caller fails on, never a fixture it skips without. Load it through
        ///     <c>GeneralMidiBank.LoadPinned</c>, which refuses any file but the pinned one.
        /// </summary>
        public static string? GeneralUserGsBank()
        {
            return RepoRoot is { } repoRoot
                ? Path.Combine(repoRoot, "data", "GeneralUser-GS", "GeneralUser-GS.sf2")
                : null;
        }
    }

    /// <summary>
    ///     Console-only fixtures, which are disc images rather than installs.
    /// </summary>
    public static class Consoles
    {
        /// <summary>
        ///     Fallout: Brotherhood of Steel (2004, PS2). The disc image is not an install, so the
        ///     Steam probes cannot find it: this checks the <c>BETHESDA_TEST_DATA_ROOT</c> override,
        ///     then the corpus's stored media (<c>FALLOUTBOS.chd</c>, read natively).
        ///     <para>
        ///         ⚑ The <c>D:\PS2\…</c> literal this used to fall back on is GONE (2026-09-09):
        ///         the disc is in the corpus as a CHD whose recorded image hash matches that copy
        ///         exactly (<c>dd8590af02a05e220c74c3174edd41622cc5d17f</c>, verified by decoding
        ///         the container), so the machine-specific path bought nothing. Another machine
        ///         sets the override.
        ///     </para>
        /// </summary>
        public static string? BrotherhoodOfSteelIso()
        {
            const string fileName = "FALLOUTBOS.iso";

            var root = Environment.GetEnvironmentVariable(RootVariable);
            if (!string.IsNullOrEmpty(root))
            {
                var flat = Path.Combine(root, fileName);
                if (File.Exists(flat))
                {
                    return flat;
                }
            }

            return DiscMedia("Fallout - Brotherhood of Steel (2003-10-1, PS2 - Final)", fileName);
        }

        /// <summary>
        ///     The extracted tree of the Fallout: Brotherhood of Steel Xbox disc. Its 39 loose
        ///     <c>.bik</c> movies sit under <c>extracted\resx</c> and are the console half of the
        ///     Bink corpus (the Fallout Tactics half resolves through
        ///     <see cref="Classics.FalloutTactics" />).
        /// </summary>
        public static string? BrotherhoodOfSteelXboxExtracted()
        {
            return SampleDirectory(@"Builds\Fallout - Brotherhood of Steel (2003-10-4, Xbox - Final)\extracted");
        }

        /// <summary>
        ///     The Fallout: Brotherhood of Steel PS2 build directory, the unpacked retail disc: <c>SLUS_205.39</c>,
        ///     <c>SYSTEM.CNF</c> and <c>DATA\</c>, whose <c>C1</c>, <c>C2</c>, <c>C3</c> and <c>T</c> directories hold the
        ///     54 levels. Never a Steam install, so it resolves only where the corpus is staged (through
        ///     <see cref="SampleDirectory" />, which applies <see cref="SampleCorpus" />'s rewrite like its neighbours).
        ///     The disc image itself is <see cref="BrotherhoodOfSteelIso" />; the Xbox disc's extracted tree is
        ///     <see cref="BrotherhoodOfSteelXboxExtracted" />.
        /// </summary>
        public static string? BrotherhoodOfSteelPs2Build()
        {
            return SampleDirectory(@"Builds\Fallout - Brotherhood of Steel (2003-10-1, PS2 - Final)");
        }

        /// <summary>
        ///     Fallout: Brotherhood of Steel (2004, Xbox). A trimmed XDVDFS image — NOT ISO9660,
        ///     though it carries a stub <c>CD001</c> descriptor — so it mounts through
        ///     <c>XdvdfsBackend</c>. Probe order: the <c>BETHESDA_TEST_DATA_ROOT</c> override, then
        ///     the corpus's stored media (a CHD, materialised through <see cref="ChdFixture" />).
        /// </summary>
        public static string? BrotherhoodOfSteelXboxIso()
        {
            const string fileName = "Fallout - Brotherhood of Steel (USA).iso";

            var root = Environment.GetEnvironmentVariable(RootVariable);
            if (!string.IsNullOrEmpty(root))
            {
                var flat = Path.Combine(root, fileName);
                if (File.Exists(flat))
                {
                    return flat;
                }
            }

            return DiscMedia("Fallout - Brotherhood of Steel (2003-10-4, Xbox - Final)", fileName);
        }

        /// <summary>
        ///     The <c>xbox_md5.json</c> manifest beside the extracted Xbox tree: entry path to
        ///     <c>[md5, size]</c> for all 491 files, produced when the disc was extracted. Tests pin
        ///     hashes against it rather than re-hashing the extracted copies, so a corrupted
        ///     extraction cannot make a round-trip agree with itself.
        /// </summary>
        public static string? BrotherhoodOfSteelXboxMd5Manifest()
        {
            return SampleFile(@"Builds\Fallout - Brotherhood of Steel (2003-10-4, Xbox - Final)\xbox_md5.json");
        }

        /// <summary>
        ///     Fallout: New Vegas (2010, Xbox 360) — a FULL redump dump, not a trimmed image, so its
        ///     game partition sits at the XGD2 base <c>0x0FD90000</c> rather than at 0. It is the
        ///     only image in this corpus that exercises a non-zero partition base, which is why the
        ///     XDVDFS tests reach for it as well as for the Brotherhood of Steel disc.
        ///     <para>
        ///         ⚠ Do NOT substitute one of the extracted X360 build trees under
        ///         <c>Sample\Builds\</c>: the point of this fixture is the container, and an
        ///         extracted tree has none.
        ///     </para>
        /// </summary>
        public static string? FalloutNewVegasX360Iso()
        {
            return DiscMedia("Fallout - New Vegas (2010-8-22, X360 - Final)", "Fallout - New Vegas (USA, Europe).iso");
        }

        /// <summary>
        ///     The Oblivion Xbox 360 retail build (2006-2-13), the disc's game partition: <c>default.xex</c>,
        ///     <c>Oblivion.ini</c> and two Data folders, <c>data</c> and <c>Data2</c>, whose ten BSAs sit one folder
        ///     below them (<c>data\Meshes\Oblivion - Meshes.bsa</c>); the ini's <c>[Archive] sArchiveList</c> names six
        ///     of them (those the game mounts, Inferred). Never a Steam install, so it resolves only where the corpus
        ///     is staged (through <see cref="SampleDirectory" />, like the builds above).
        /// </summary>
        public static string? OblivionX360Build()
        {
            return SampleDirectory(@"Builds\The Elder Scrolls IV - Oblivion (2006-2-13, X360 - Final)");
        }

        /// <summary>
        ///     The Morrowind Xbox retail build (2002-5-18), the disc's tree: <c>Morrowind.xbe</c>, <c>Default.xbe</c>
        ///     and <c>Morrowind.ini</c> at the root, then <c>Data Files\Morrowind.esm</c> and the nameless
        ///     <c>Data Files\Morrowind.bsa</c> (10,954 entries known only by their TES3 path hash). Resolves only where
        ///     the corpus is staged (<see cref="SampleDirectory" />).
        /// </summary>
        public static string? MorrowindXboxBuild()
        {
            return SampleDirectory(@"Builds\The Elder Scrolls III - Morrowind (2002-5-18, Xbox - Final)");
        }

        /// <summary>
        ///     The Morrowind Game of the Year Xbox build (2003-10-21): the same layout as
        ///     <see cref="MorrowindXboxBuild" /> (its executable spelled <c>morrowind.xbe</c>), with Tribunal and
        ///     Bloodmoon merged into the one master and a nameless archive of 13,553 entries.
        /// </summary>
        public static string? MorrowindXboxGotyBuild()
        {
            return SampleDirectory(
                @"Builds\The Elder Scrolls III - Morrowind - Game of the Year Edition (2003-10-21, Xbox - Final)");
        }

        /// <summary>
        ///     The Skyrim Xbox 360 retail master (2011-9-27): <c>extracted\Data\Skyrim.esm</c> in its build, big-endian
        ///     ("4SET", signatures stored reversed), 356,830,925 bytes. Its PC twin is the 2011-10-6 Steam Disc build's
        ///     <c>Game\Data\Skyrim.esm</c>. Resolves only where the corpus is staged (<see cref="SampleFile" />).
        /// </summary>
        public static string? SkyrimX360Master()
        {
            return SampleFile(
                @"Builds\The Elder Scrolls V - Skyrim (2011-9-27, X360 - Final)\extracted\Data\Skyrim.esm");
        }

        /// <summary>
        ///     The Fallout 3 Xbox 360 retail master (2008-8-22): <c>Data\Fallout3.esm</c> in its build, big-endian,
        ///     291,648,826 bytes. Its PC twin is the 2008-9-26 PC build's <c>Game\Data\Fallout3.esm</c>. Resolves only
        ///     where the corpus is staged (<see cref="SampleFile" />). The New Vegas Xbox 360 master is
        ///     <see cref="NewVegasBuilds.X360Final2010" />.
        /// </summary>
        public static string? Fallout3X360Master()
        {
            return SampleFile(@"Builds\Fallout 3 (2008-8-22, X360 - Final)\Data\Fallout3.esm");
        }

        /// <summary>
        ///     The Oblivion Xbox 360 retail master (2006-2-13): <c>data\Oblivion.esm</c> in
        ///     <see cref="OblivionX360Build" />, LITTLE-endian (it starts "TES4", as on PC), 247,713,459 bytes, SHA-256
        ///     ecaa3ad3dce77893.... It predates Shivering Isles. Resolves only where the corpus is staged
        ///     (<see cref="SampleFile" />).
        /// </summary>
        public static string? OblivionX360Master()
        {
            return SampleFile(@"Builds\The Elder Scrolls IV - Oblivion (2006-2-13, X360 - Final)\data\Oblivion.esm");
        }
    }

    /// <summary>
    ///     Fixtures for The Elder Scrolls Travels (mobile) titles. None is a Steam install: the
    ///     three J2ME games are single JARs, Shadowkey is an unpacked Symbian tree, and the
    ///     cancelled PSP Oblivion is a set of extracted UMD trees.
    ///     <para>
    ///         ⚠ A JAR or release ZIP is original MEDIA, so it lives under <c>../Media/</c>;
    ///         the tree unpacked from it lives under <c>Sample/Builds/</c>. The two are different
    ///         paths for the same title — pick by whether the caller wants the package or its
    ///         contents.
    ///     </para>
    ///     <para>
    ///         A JAR is its own install root: <c>ClassicGameLocator.DetectFromArchive</c> claims it
    ///         from the entry names, so tests point the analyzer at the JAR directly and never
    ///         unpack it. Shadowkey's root is the <c>system\apps\6R51</c> application directory.
    ///     </para>
    /// </summary>
    public static class Travels
    {
        /// <summary>The Stormhold v1.0.10 release JAR (byte-identical to the 176x208 English test JAR it replaced).</summary>
        public static string? StormholdJar()
        {
            return SampleFile(
                @"Media\The Elder Scrolls Travels - Stormhold (J2ME - Final)\The Elder Scrolls (2003)(Vir2L Studios)(v1.0.10).jar");
        }

        /// <summary>The second, slightly larger v1.0.10 "(a)" Stormhold JAR — the same game, another build.</summary>
        public static string? StormholdAlternateJar()
        {
            return SampleFile(
                @"Media\The Elder Scrolls Travels - Stormhold (J2ME - Final)\The Elder Scrolls (2003)(Vir2L Studios)(v1.0.10)(a).jar");
        }

        public static string? DawnstarJar()
        {
            return SampleFile(
                @"Media\The Elder Scrolls Travels - Dawnstar (J2ME - Final)\test_dawnstar_176x208_eng.jar");
        }

        public static string? OblivionMobileJar()
        {
            return SampleFile(
                @"Media\The Elder Scrolls Travels - Oblivion (2006-7-14, J2ME - Final)\elder_scrolls_iv_oblivion.jar");
        }

        /// <summary>
        ///     The JAR of a China build of Oblivion mobile, or null when it is not staged: <c>2007-9-20</c> (the
        ///     English data set with <c>lang_N.dat</c> tables) or <c>2007-9-10</c> (the larger data set with one
        ///     <c>lang.dat</c>).
        /// </summary>
        public static string? OblivionMobileChinaJar(string date)
        {
            var jar = date switch
            {
                "2007-9-20" => "CC0675D2BC1AC110F033C62DFBB49023.jar",
                "2007-9-10" => "OblivionJ2ME.jar",
                _ => throw new ArgumentOutOfRangeException(nameof(date), date, "No such staged China build.")
            };
            return SampleFile(Path.Combine("Media", OblivionMobileChinaBuild(date), jar));
        }

        /// <summary>The tree unpacked from that JAR (the build's <c>Unpacked</c> folder), or null.</summary>
        public static string? OblivionMobileChinaRoot(string date)
        {
            return SampleDirectory(Path.Combine("Builds", OblivionMobileChinaBuild(date), "Unpacked"));
        }

        private static string OblivionMobileChinaBuild(string date)
        {
            return $"The Elder Scrolls Travels - Oblivion (China) ({date}, J2ME - Final)";
        }

        /// <summary>The Shadowkey application directory (holds 6R51.APP, the 21 zones and the packs).</summary>
        public static string? ShadowkeyRoot()
        {
            return SampleDirectory(Path.Combine("Builds",
                       "The Elder Scrolls Travels - Shadowkey (N-Gage - Final)",
                       "The Elder Scrolls Travels - Shadowkey", "system", "apps", "6R51"))
                   ?? SampleDirectory(Path.Combine("Builds",
                       "The Elder Scrolls Travels - Shadowkey (2004-10-27, N-Gage - Final)",
                       "The Elder Scrolls Travels - Shadowkey", "system", "apps", "6r51"));
        }

        /// <summary>The Shadowkey N-Gage release zip as shipped (the archive-level fixture).</summary>
        public static string? ShadowkeyZip()
        {
            return SampleFile(
                @"Media\The Elder Scrolls Travels - Shadowkey (N-Gage - Final)\The-Elder-Scrolls-Travels-Shadowkey_N-Gage_EN (clean dump).zip");
        }

        /// <summary>
        ///     The dated PSP prototype builds — one extracted UMD tree each, named
        ///     <c>The Elder Scrolls Travels - Oblivion (yyyy-M-d, PSP - Prototype)</c> — in name order;
        ///     empty when none is staged. (They were one directory of six subdirectories until 2026-09-08.)
        /// </summary>
        public static IReadOnlyList<string> OblivionPspBuilds()
        {
            var builds = SampleDirectory("Builds");
            if (builds is null)
            {
                return [];
            }

            return Directory.GetDirectories(builds, "The Elder Scrolls Travels - Oblivion (*, PSP - Prototype)")
                .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        /// <summary>One dated PSP prototype build (<paramref name="date" /> as <c>yyyy-M-d</c>), or null when it is not staged.</summary>
        public static string? OblivionPspBuild(string date)
        {
            return SampleDirectory(Path.Combine("Builds",
                $"The Elder Scrolls Travels - Oblivion ({date}, PSP - Prototype)"));
        }
    }

    /// <summary>
    ///     Plugins from the staged Fallout: New Vegas builds under <c>Sample/Builds</c>, by build. These are the
    ///     files the 2026-09-28 cut-content audit measured, so a test pinned to an audit figure resolves the same
    ///     bytes. ⚠ They are NOT interchangeable with <see cref="Masters.FalloutNv" />, which resolves the installed
    ///     Steam master (266,840,039 B) rather than the staged 2022 retail copy (245,650,747 B).
    ///     <para>
    ///         The July 2010 and Feb 2011 Xbox 360 prototypes are COMPLETE builds, not memory dumps. The July
    ///         ESM is a big-endian container; the Feb 2011 plugins (base game plus DLC, including the earlier
    ///         <c>DeadMansHand.esm</c>) are little-endian.
    ///     </para>
    /// </summary>
    public static class NewVegasBuilds
    {
        /// <summary>The 2010 PC retail DVD (1.0), decrypted out of its Steam depot.</summary>
        public static string? SteamDisc2010(string plugin = "FalloutNV.esm")
        {
            return SampleFile($@"Builds\Fallout - New Vegas (2010-9-16, Steam Disc - Final)\FalloutNV\Data\{plugin}");
        }

        /// <summary>The current PC retail release (patch 1.4, Steam depot of 2022-05-24).</summary>
        public static string? Steam2022(string plugin = "FalloutNV.esm")
        {
            return SampleFile($@"Builds\Fallout - New Vegas (2022-5-24, Steam - Final)\Data\{plugin}");
        }

        /// <summary>The July 2010 Xbox 360 prototype: a complete base-game build in a big-endian container.</summary>
        public static string? X360July2010(string plugin = "FalloutNV.esm")
        {
            return SampleFile($@"Builds\Fallout - New Vegas (2010-7-21, X360 - Prototype)\FalloutNV\Data\{plugin}");
        }

        /// <summary>The Xbox 360 retail disc's game partition.</summary>
        public static string? X360Final2010(string plugin = "FalloutNV.esm")
        {
            return SampleFile($@"Builds\Fallout - New Vegas (2010-8-22, X360 - Final)\Data\{plugin}");
        }

        /// <summary>
        ///     A file in the PlayStation 3 retail disc's data directory (<c>PS3_GAME\USRDIR\DATA</c>), named as the disc
        ///     stores it, in upper case. Its FaceGen geometry morphs are not in the meshes archive but in
        ///     <c>FALLOUT - FACEGEN.BSA</c>, big-endian.
        /// </summary>
        public static string? Ps3Final2010(string plugin = "FALLOUTNV.ESM")
        {
            return SampleFile($@"Builds\Fallout - New Vegas (2010-9-5, PS3 - Final)\PS3_GAME\USRDIR\DATA\{plugin}");
        }

        /// <summary>The February 2011 Xbox 360 prototype: a complete base-game plus DLC build.</summary>
        public static string? X360Proto2011(string plugin = "FalloutNV.esm")
        {
            return SampleFile($@"Builds\Fallout - New Vegas (2011-2-15, X360 - Prototype)\FalloutNV\Data\{plugin}");
        }
    }

    /// <summary>
    ///     Files of the staged Fallout 3 Steam build, <c>Sample/Builds/Fallout 3 (2026-2-15, Steam - Final)</c>: the six
    ///     masters (<c>Fallout3.esm</c>, <c>Anchorage.esm</c>, <c>ThePitt.esm</c>, <c>BrokenSteel.esm</c>,
    ///     <c>PointLookout.esm</c>, <c>Zeta.esm</c>) and the archives in its <c>Data</c> folder, among them
    ///     <c>Fallout - MenuVoices.bsa</c>. Its <c>Fallout3.exe</c> is the 1.7.0.4 image the script command table is
    ///     generated from. Measured 2026-10-29: this build's <c>Fallout3.esm</c> and the installed
    ///     <see cref="Masters.Fallout3" /> are the same file (SHA-256 d9fb0a33...0d06, 288,771,262 bytes), unlike the New
    ///     Vegas pair.
    /// </summary>
    public static class Fallout3Builds
    {
        /// <summary>A file in the 2026-2-15 Steam build's <c>Data</c> folder.</summary>
        public static string? Steam2026(string file = "Fallout3.esm")
        {
            return SampleFile($@"Builds\Fallout 3 (2026-2-15, Steam - Final)\Data\{file}");
        }
    }
}
