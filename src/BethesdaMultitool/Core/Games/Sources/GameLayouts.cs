using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Games.Sources;

/// <summary>
///     Every place a user could point at a game's program, one row per program and layout: the program's path from the
///     opened folder, its format, and where the game's master (plugin games) or its classic data root sits from there.
///     <para>
///         A row is matched by the program's NAME only to find a candidate; the game is then confirmed by its DATA (the
///         master through <see cref="GameDetector" />, the classic root through <see cref="ClassicGameLocator" />), so
///         a stray or renamed program is never trusted by name. Each row says where it was read: a build folder of the
///         corpus (Sample/Builds), an installed Steam game, or the compatibility matrix's build text. Two rows are
///         INFERRED (Fallout 76 and Starfield: neither game is installed here).
///     </para>
/// </summary>
internal static class GameLayouts
{
    /// <summary>The rows, in this order: the plugin games, then the classic games.</summary>
    internal static IReadOnlyList<GameLayout> All { get; } =
    [
        // Morrowind. Read: the 2026-6-15 Steam build (Morrowind.exe, Morrowind Launcher.exe, Data Files\Morrowind.esm).
        Plugin(BethesdaGame.Morrowind, GameSourcePlatform.Pc, "Morrowind.exe", ExecutableFormat.Mz,
            @"Data Files\Morrowind.esm"),
        Plugin(BethesdaGame.Morrowind, GameSourcePlatform.Pc, "Morrowind Launcher.exe", ExecutableFormat.Mz,
            @"Data Files\Morrowind.esm"),
        // Read: both Xbox builds (2002-5-18 and the 2003-10-21 Game of the Year Edition): XBEH at the disc root.
        Plugin(BethesdaGame.Morrowind, GameSourcePlatform.Xbox, "Morrowind.xbe", ExecutableFormat.Xbe,
            @"Data Files\Morrowind.esm"),
        Plugin(BethesdaGame.Morrowind, GameSourcePlatform.Xbox, "Default.xbe", ExecutableFormat.Xbe,
            @"Data Files\Morrowind.esm"),

        // Oblivion. Read: the 2022-6-18 Steam build (Oblivion.exe, OblivionLauncher.exe, Data\Oblivion.esm).
        Plugin(BethesdaGame.Oblivion, GameSourcePlatform.Pc, "Oblivion.exe", ExecutableFormat.Mz,
            @"Data\Oblivion.esm"),
        Plugin(BethesdaGame.Oblivion, GameSourcePlatform.Pc, "OblivionLauncher.exe", ExecutableFormat.Mz,
            @"Data\Oblivion.esm"),
        // Read: the installed Oblivion Remastered (E:, top-level listing) and its matrix row's build text.
        Plugin(BethesdaGame.Oblivion, GameSourcePlatform.Pc, "OblivionRemastered.exe", ExecutableFormat.Mz,
            @"OblivionRemastered\Content\Dev\ObvData\Data\Oblivion.esm"),
        // Read: the 2006-2-13 Xbox 360 build (default.xex, data\Oblivion.esm; a second copy in Data2).
        Plugin(BethesdaGame.Oblivion, GameSourcePlatform.Xbox360, "default.xex", ExecutableFormat.Xex,
            @"data\Oblivion.esm"),

        // Fallout 3. Read: the 2026-2-15 Steam build (Fallout3.exe, Fallout3Launcher.exe, Data\Fallout3.esm) and the
        // 2008-9-26 PC DVD's Game folder (Game\Fallout3.exe, Game\Data\Fallout3.esm).
        Plugin(BethesdaGame.Fallout3, GameSourcePlatform.Pc, "Fallout3.exe", ExecutableFormat.Mz,
            @"Data\Fallout3.esm"),
        Plugin(BethesdaGame.Fallout3, GameSourcePlatform.Pc, "Fallout3Launcher.exe", ExecutableFormat.Mz,
            @"Data\Fallout3.esm"),
        // Read: the 2008-9-26 PC DVD's root (FalloutLauncher.exe beside Game\). Fallout 1's Steam launcher has the
        // same name: the data decides.
        Plugin(BethesdaGame.Fallout3, GameSourcePlatform.Pc, "FalloutLauncher.exe", ExecutableFormat.Mz,
            @"Game\Data\Fallout3.esm"),
        // Read: the 2008-8-22 Xbox 360 build (default.xex, Data\Fallout3.esm).
        Plugin(BethesdaGame.Fallout3, GameSourcePlatform.Xbox360, "default.xex", ExecutableFormat.Xex,
            @"Data\Fallout3.esm"),

        // Fallout: New Vegas. Read: the 2022-5-24 Steam build (FalloutNV.exe, FalloutNVLauncher.exe,
        // Data\FalloutNV.esm).
        Plugin(BethesdaGame.FalloutNewVegas, GameSourcePlatform.Pc, "FalloutNV.exe", ExecutableFormat.Mz,
            @"Data\FalloutNV.esm"),
        Plugin(BethesdaGame.FalloutNewVegas, GameSourcePlatform.Pc, "FalloutNVLauncher.exe", ExecutableFormat.Mz,
            @"Data\FalloutNV.esm"),
        // Read: the 2010-8-22 Xbox 360 final and the 2010 and 2011 prototypes (default.xex, Data\FalloutNV.esm).
        Plugin(BethesdaGame.FalloutNewVegas, GameSourcePlatform.Xbox360, "default.xex", ExecutableFormat.Xex,
            @"Data\FalloutNV.esm"),
        // Read: the 2010-9-5 PS3 build (PS3_GAME\USRDIR\EBOOT.BIN, SCE\0; the master stored as FALLOUTNV.ESM).
        Plugin(BethesdaGame.FalloutNewVegas, GameSourcePlatform.PlayStation3, @"PS3_GAME\USRDIR\EBOOT.BIN",
            ExecutableFormat.Ps3Self, @"PS3_GAME\USRDIR\DATA\FalloutNV.esm"),

        // Skyrim. Read: the 2026-6-16 Steam build (TESV.exe, SkyrimLauncher.exe, Data\Skyrim.esm) and the 2011-10-6
        // Steam disc's Game folder (Game\SkyrimLauncher.exe).
        Plugin(BethesdaGame.Skyrim, GameSourcePlatform.Pc, "TESV.exe", ExecutableFormat.Mz, @"Data\Skyrim.esm"),
        Plugin(BethesdaGame.Skyrim, GameSourcePlatform.Pc, "SkyrimLauncher.exe", ExecutableFormat.Mz,
            @"Data\Skyrim.esm"),
        // Read: the 2026-8-31 Special Edition Steam build (SkyrimSE.exe, SkyrimSELauncher.exe).
        Plugin(BethesdaGame.Skyrim, GameSourcePlatform.Pc, "SkyrimSE.exe", ExecutableFormat.Mz, @"Data\Skyrim.esm"),
        Plugin(BethesdaGame.Skyrim, GameSourcePlatform.Pc, "SkyrimSELauncher.exe", ExecutableFormat.Mz,
            @"Data\Skyrim.esm"),
        // Read: the 2011-9-27 Xbox 360 build (extracted\default.xex, extracted\Data\Skyrim.esm).
        Plugin(BethesdaGame.Skyrim, GameSourcePlatform.Xbox360, "default.xex", ExecutableFormat.Xex,
            @"Data\Skyrim.esm"),

        // Fallout 4. Read: the installed Fallout 4 (E:, top-level listing: Fallout4.exe, Fallout4Launcher.exe, Data).
        Plugin(BethesdaGame.Fallout4, GameSourcePlatform.Pc, "Fallout4.exe", ExecutableFormat.Mz,
            @"Data\Fallout4.esm"),
        Plugin(BethesdaGame.Fallout4, GameSourcePlatform.Pc, "Fallout4Launcher.exe", ExecutableFormat.Mz,
            @"Data\Fallout4.esm"),

        // Fallout 76. INFERRED: not installed here. The folder and master are the test helpers' (Fallout76,
        // Data\SeventySix.esm) and the program's name the backlog's (docs/backlog/game-fallout76.md); that the
        // program sits beside Data is not measured.
        Plugin(BethesdaGame.Fallout76, GameSourcePlatform.Pc, "Fallout76.exe", ExecutableFormat.Mz,
            @"Data\SeventySix.esm"),

        // Starfield. INFERRED: not installed here. The folder and master are the test helpers' (Starfield,
        // Data\Starfield.esm) and the program's name the backlog's (docs/backlog/feature-command-tables.md); that the
        // program sits beside Data is not measured.
        Plugin(BethesdaGame.Starfield, GameSourcePlatform.Pc, "Starfield.exe", ExecutableFormat.Mz,
            @"Data\Starfield.esm"),

        // Arena. Read: the 1994-10-18 CD build (ACD.EXE at the data root), the v1.04 floppy's Disk 8 and the installed
        // Steam game (A.EXE), and the Steam install's ARENA wrapper (ARENA\A.EXE, ARENA\ACD.EXE).
        Classic(BethesdaGame.Arena, "ACD.EXE", ExecutableFormat.Mz, ""),
        Classic(BethesdaGame.Arena, "A.EXE", ExecutableFormat.Mz, ""),
        Classic(BethesdaGame.Arena, @"ARENA\ACD.EXE", ExecutableFormat.Mz, "ARENA"),
        Classic(BethesdaGame.Arena, @"ARENA\A.EXE", ExecutableFormat.Mz, "ARENA"),

        // Daggerfall. Read: every Daggerfall build (FALL.EXE at the data root), the CD builds and Steam (DAGGER.EXE),
        // the 1996-9-6 and 1997-6-26 CDs (DAGGER\FALL.EXE), the Steam build (DF\DAGGER\FALL.EXE; the matrix's
        // "open DF\DAGGER"), the 1996-11-27 demo (DAGLITE\FALL.EXE), the 1996-10-21 demo (Dag\DAGDEMO\FALL.EXE) and the
        // 1995-11-9 demo (Game\FALL.EXE, beside its installer's DAGGER folder, which holds no FALL.EXE; the 1995-10
        // demo's FALL.EXE sits at its build folder's root, the first row).
        Classic(BethesdaGame.Daggerfall, "FALL.EXE", ExecutableFormat.Mz, ""),
        Classic(BethesdaGame.Daggerfall, "DAGGER.EXE", ExecutableFormat.Mz, ""),
        Classic(BethesdaGame.Daggerfall, @"DAGGER\FALL.EXE", ExecutableFormat.Mz, "DAGGER"),
        Classic(BethesdaGame.Daggerfall, @"DF\DAGGER\FALL.EXE", ExecutableFormat.Mz, @"DF\DAGGER"),
        Classic(BethesdaGame.Daggerfall, @"DAGLITE\FALL.EXE", ExecutableFormat.Mz, "DAGLITE"),
        Classic(BethesdaGame.Daggerfall, @"Dag\DAGDEMO\FALL.EXE", ExecutableFormat.Mz, @"Dag\DAGDEMO"),
        Classic(BethesdaGame.Daggerfall, @"Game\FALL.EXE", ExecutableFormat.Mz, "Game"),

        // Battlespire. Read: the 2026-8-31 Steam build (GAME.EXE) and the 1997-11-13 CD (batspire\GAME.EXE; the
        // matrix's "open batspire").
        Classic(BethesdaGame.Battlespire, "GAME.EXE", ExecutableFormat.Mz, ""),
        Classic(BethesdaGame.Battlespire, @"batspire\GAME.EXE", ExecutableFormat.Mz, "batspire"),

        // Redguard. Read: the 2026-8-31 Steam build's Redguard folder (REDGUARD.EXE, RG.EXE) and the Steam wrapper
        // (the matrix's "open Redguard"), and the 1998-11-25 demo's build folder (Game\Common_Files\REDGUARD.EXE, the
        // demo's launcher, MZ, in its Common_Files file group beside WORLD.INI and ENGDEMO.RTX). The demo's game
        // program, Rgfx.exe, sits at the build's root, outside that group: no row names it, and it resolves as a
        // renamed program through the folder rule on its own folder, the build folder this row places.
        Classic(BethesdaGame.Redguard, "REDGUARD.EXE", ExecutableFormat.Mz, ""),
        Classic(BethesdaGame.Redguard, "RG.EXE", ExecutableFormat.Mz, ""),
        Classic(BethesdaGame.Redguard, @"Redguard\REDGUARD.EXE", ExecutableFormat.Mz, "Redguard"),
        Classic(BethesdaGame.Redguard, @"Redguard\RG.EXE", ExecutableFormat.Mz, "Redguard"),
        Classic(BethesdaGame.Redguard, @"Game\Common_Files\REDGUARD.EXE", ExecutableFormat.Mz, @"Game\Common_Files"),

        // Fallout 2. Read: the 2022-7-1 Steam build (fallout2.exe, fallout2HR.exe, Fallout2Launcher.exe).
        Classic(BethesdaGame.Fallout2, "FALLOUT2.EXE", ExecutableFormat.Mz, ""),
        Classic(BethesdaGame.Fallout2, "fallout2HR.exe", ExecutableFormat.Mz, ""),
        Classic(BethesdaGame.Fallout2, "Fallout2Launcher.exe", ExecutableFormat.Mz, ""),

        // Fallout. Read: the 2023-6-13 Steam build (FALLOUTW.EXE, falloutwHR.exe, FalloutLauncher.exe: the name of
        // Fallout 3's DVD launcher too, the data decides) and the profile's marker alternative FALLOUT.EXE
        // (GameProfiles).
        Classic(BethesdaGame.Fallout1, "FALLOUTW.EXE", ExecutableFormat.Mz, ""),
        Classic(BethesdaGame.Fallout1, "falloutwHR.exe", ExecutableFormat.Mz, ""),
        Classic(BethesdaGame.Fallout1, "FalloutLauncher.exe", ExecutableFormat.Mz, ""),
        Classic(BethesdaGame.Fallout1, "FALLOUT.EXE", ExecutableFormat.Mz, ""),

        // Fallout Tactics. Read: the 2023-6-13 Steam build (BOS.exe, BOS_HR.exe).
        Classic(BethesdaGame.FalloutTactics, "BOS.exe", ExecutableFormat.Mz, ""),
        Classic(BethesdaGame.FalloutTactics, "BOS_HR.exe", ExecutableFormat.Mz, ""),
        Classic(BethesdaGame.FalloutTactics, @"Disc 1\FalloutTacticsLauncher.exe", ExecutableFormat.Mz, "Disc 1"),

        // Van Buren. Read: the 2003-12-9 PC prototype (F3.exe, MZ, beside English.stf, resource.rht and data\).
        Classic(BethesdaGame.VanBuren, "F3.exe", ExecutableFormat.Mz, ""),

        // Fallout: Brotherhood of Steel. Read: the 2003-10-4 Xbox build (extracted\default.xbe, XBEH).
        Classic(BethesdaGame.FalloutBrotherhoodOfSteel, "default.xbe", ExecutableFormat.Xbe, "",
            GameSourcePlatform.Xbox),

        // Oblivion PSP. Read: five PSP builds (PSP_GAME\SYSDIR\EBOOT.BIN, \x7FELF) and the 2007-1-11 build
        // (PSP_GAME\SYSDIR\BOOT.BIN).
        Classic(BethesdaGame.OblivionPsp, @"PSP_GAME\SYSDIR\EBOOT.BIN", ExecutableFormat.Elf, "",
            GameSourcePlatform.Psp),
        Classic(BethesdaGame.OblivionPsp, @"PSP_GAME\SYSDIR\BOOT.BIN", ExecutableFormat.Elf, "",
            GameSourcePlatform.Psp),

        // Shadowkey. Read: the 2004-10-27 N-Gage build (system\apps\6r51\6r51.app, UID1 79 00 00 10) and the matrix's
        // "open system\apps\6r51".
        Classic(BethesdaGame.Shadowkey, "6r51.app", ExecutableFormat.SymbianApp, "", GameSourcePlatform.NGage),
        Classic(BethesdaGame.Shadowkey, @"system\apps\6r51\6r51.app", ExecutableFormat.SymbianApp,
            @"system\apps\6r51", GameSourcePlatform.NGage)
    ];

    /// <summary>The rows whose program file name is <paramref name="fileName" /> (ordinal, ignoring case).</summary>
    /// <param name="fileName">A program's file name.</param>
    /// <returns>The rows in table order.</returns>
    internal static IEnumerable<GameLayout> ForExecutableName(string fileName)
    {
        return All.Where(layout => string.Equals(layout.ExecutableName, fileName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Whether <paramref name="fileName" /> is the master file name of a plugin row of the game.</summary>
    /// <param name="game">The game.</param>
    /// <param name="fileName">A plugin's file name.</param>
    /// <returns>True when a plugin row of <paramref name="game" /> names that master.</returns>
    internal static bool IsMasterFileName(BethesdaGame game, string fileName)
    {
        foreach (var layout in All)
        {
            if (layout.Game == game && layout.MasterPath is { } master &&
                string.Equals(LastSegment(master), fileName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     The platform of a classic install: Brotherhood of Steel's by its boot file (Xbox for default.xbe,
    ///     PlayStation 2 for SYSTEM.CNF); none for the J2ME titles (a JAR names no handset); any other classic game's
    ///     first row.
    /// </summary>
    /// <param name="profile">The classic game's profile.</param>
    /// <param name="root">The install's data root (a folder, or a disc image that is the install).</param>
    /// <returns>The platform, or <see cref="GameSourcePlatform.Unknown" />.</returns>
    internal static GameSourcePlatform ClassicPlatform(GameProfile profile, string root)
    {
        ArgumentNullException.ThrowIfNull(profile);
        switch (profile.Game)
        {
            case BethesdaGame.FalloutBrotherhoodOfSteel:
                if (HostPath.FileExists(root, "default.xbe"))
                {
                    return GameSourcePlatform.Xbox;
                }

                return HostPath.FileExists(root, "SYSTEM.CNF")
                    ? GameSourcePlatform.PlayStation2
                    : GameSourcePlatform.Unknown;
            case BethesdaGame.Stormhold:
            case BethesdaGame.Dawnstar:
            case BethesdaGame.OblivionMobile:
                return GameSourcePlatform.Unknown;
            default:
                foreach (var layout in All)
                {
                    if (layout.Game == profile.Game)
                    {
                        return layout.Platform;
                    }
                }

                return GameSourcePlatform.Unknown;
        }
    }

    /// <summary>The last segment of an engine-relative path.</summary>
    internal static string LastSegment(string enginePath)
    {
        return enginePath[(enginePath.LastIndexOf('\\') + 1)..];
    }

    private static GameLayout Plugin(BethesdaGame game, GameSourcePlatform platform, string executablePath,
        ExecutableFormat format, string masterPath)
    {
        return new GameLayout(game, platform, executablePath, format, string.Empty, masterPath);
    }

    private static GameLayout Classic(BethesdaGame game, string executablePath, ExecutableFormat format,
        string rootPath, GameSourcePlatform platform = GameSourcePlatform.Pc)
    {
        return new GameLayout(game, platform, executablePath, format, rootPath, null);
    }
}
