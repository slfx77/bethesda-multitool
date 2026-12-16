using System.Globalization;

namespace BethesdaMultitool.Tests.Core.Formats.Bink2;

/// <summary>
///     The 78 Bink 2 movies of Fallout 4, Fallout 76, Starfield and Oblivion Remastered, as the installed games hold
///     them, with what the games' own library (bink2w64.dll) decodes them to.
/// </summary>
/// <remarks>
///     Measured December 16, 2026. The header facts were read by a separate Python reader. The digests come from the
///     library itself: <c>BinkDoFrame</c> and <c>BinkGetFrameBuffersInfo</c>, called through the DLL of Fallout 76 or
///     Starfield. A picture's digest is the first 16 hex digits of the SHA-256 over its visible Y, Cr and Cb samples;
///     a movie's is the same over the digests of its pictures <see cref="First" /> and onward, joined.
/// </remarks>
/// <param name="Game">The group the movie is in: Fallout4, Fallout76, Starfield or Oblivion.</param>
/// <param name="Name">The file name without <c>.bk2</c>, under the game's movie folder.</param>
/// <param name="Magic">The file's first four letters.</param>
/// <param name="Width">Width in pixels.</param>
/// <param name="Height">Height in pixels.</param>
/// <param name="Frames">Pictures in the movie.</param>
/// <param name="Rate">Pictures a second, dividend over divisor.</param>
/// <param name="KeyFrames">Key frames in the movie.</param>
/// <param name="TrackIds">The ids of its sound tracks, or <c>-</c>.</param>
/// <param name="Length">The file's length in bytes.</param>
/// <param name="First">The first compared picture, a key frame, from 0.</param>
/// <param name="Count">Compared pictures: 24 or more, with at least 16 different ones among them.</param>
/// <param name="Digest">The digest of those pictures.</param>
internal sealed record Bink2RetailMovies(
    string Game,
    string Name,
    string Magic,
    int Width,
    int Height,
    int Frames,
    string Rate,
    int KeyFrames,
    string TrackIds,
    long Length,
    int First,
    int Count,
    string Digest)
{
    private const string Table =
        """
        # Fallout4
        AGILITY KB2g 1920x1080 3789 24/1 1 1,2,3,4,5 381902820 0 24 f8829e6700a5874e
        CHARISMA KB2g 1920x1080 3853 24/1 1 1,2,3,4,5 400271092 0 24 bdba54e0d0637bba
        Endgame_FEMALE_A KB2g 1920x1080 2941 30/1 10 1,2,3,4,5 221085404 1698 26 d3c249233735f077
        Endgame_FEMALE_B KB2g 1920x1080 3148 30/1 9 1,2,3,4,5 191813488 1666 27 555a91d528a61167
        Endgame_MALE_A KB2g 1920x1080 2941 30/1 10 1,2,3,4,5 221373680 1671 50 e1b75ccefb032bec
        Endgame_MALE_B KB2g 1920x1080 2608 30/1 8 1,2,3,4,5 194541812 1312 28 87952755117db70f
        ENDURANCE KB2g 1920x1080 3550 24/1 1 1,2,3,4,5 371586760 0 24 1b6cd6daf37264ed
        GameIntro_V3_B KB2g 1920x1080 262 24000/1001 1 0,1,2,3,4,5 27330800 0 24 089bea856ee69c68
        INTELLIGENCE KB2g 1920x1080 3694 24/1 1 1,2,3,4,5 386805116 0 24 0d05772a4cbf04f7
        Intro KB2g 1920x1080 3944 24000/1001 2 1,2,3,4,5 380362384 0 30 5b83cbd8fab3b1c1
        LUCK KB2g 1920x1080 3859 24/1 1 1,2,3,4,5 405196056 0 24 07bd468e60cf136b
        MainMenuLoop KB2g 1920x1080 4028 30/1 2 - 322255456 0 24 35f362e856b5be2b
        PERCEPTION KB2g 1920x1080 3613 24/1 1 1,2,3,4,5 378189860 0 24 70532d8f753b24c8
        STRENGTH KB2g 1920x1080 3309 24/1 1 1,2,3,4,5 346788624 0 24 52424b5378205174
        # Fallout76
        AtomShop KB2j 1920x1080 2600 30000/1001 1 - 134891048 0 24 5bf8fc629e5e54a0
        BGSLogo4k KB2g 1920x1080 315 30/1 1 0 16001504 0 24 e4d088c3a0198728
        Intro KB2j 1920x1080 4687 30000/1001 1 1,2,3,4,5,8 259594248 0 65 47fe4d9afef3da94
        MainMenuLoop KB2j 3840x2160 6272 60/1 1 - 812881948 0 24 339f6b95c5e6b1a2
        # Starfield
        ArtifactVision01 KB2j 2560x1440 345 30000/1001 73 - 28801684 172 24 58162cdfb300b8dc
        ArtifactVision02 KB2j 2560x1440 345 30000/1001 71 - 28800936 172 24 fcd9f72a6832ee04
        ArtifactVision03 KB2j 2560x1440 345 30000/1001 69 - 28804244 172 24 06df245d38cd193b
        ArtifactVision04 KB2j 2560x1440 345 30000/1001 71 - 28800400 172 24 05a472ca706ba1d4
        ArtifactVision05 KB2j 2560x1440 345 30000/1001 70 - 28799412 172 24 18c49dc0d2cc2a84
        ArtifactVision06 KB2j 2560x1440 345 30000/1001 66 - 28804720 172 24 cd37857c33df6994
        ArtifactVision07 KB2j 2560x1440 345 30000/1001 69 - 28804668 172 24 58857cf47b71e355
        ArtifactVision08 KB2j 2560x1440 345 30000/1001 67 - 28804004 172 24 69384f4dd67df3ef
        ArtifactVision09 KB2j 2560x1440 345 30000/1001 73 - 28800740 172 24 42963cf29cf1b3ae
        BGS_LOGO_1080p_BinkVersion KB2j 1920x1080 220 30000/1001 2 0 11416192 0 24 d0bb6c278fb1029c
        EndingVision KB2j 2560x1440 3206 30000/1001 12 1,2,3,4,5,8 287405528 15 24 a0a19fdb1e58afa0
        MainMenuLoop KB2j 3840x2160 2114 30000/1001 1 - 476197580 0 24 98ab3e65bdc7d486
        PowerVision_Alien KB2j 2560x1440 305 30000/1001 46 - 25395572 147 24 02560e376568e3bb
        PowerVision_AntiGravField KB2j 2560x1440 304 30/1 40 - 27658348 149 24 25444e1755f32606
        PowerVision_CreateVac KB2j 2560x1440 304 30/1 39 - 27658480 149 24 8badfbc3521fec3d
        PowerVision_CreatorsPeace KB2j 2560x1440 304 30000/1001 49 - 25314952 148 24 8b329e57805a6c5e
        PowerVision_Earthbound KB2j 2560x1440 304 30/1 41 - 27658392 149 24 3a88d79f4983ad6f
        PowerVision_Elemental KB2j 2560x1440 304 30/1 42 - 27311676 149 24 1409bb1a994bc838
        PowerVision_Eternal KB2j 2560x1440 304 30/1 41 - 27658532 149 24 1f96e566c440c943
        PowerVision_GravDash KB2j 2560x1440 304 30/1 40 - 27659352 149 24 380e61b948787de9
        PowerVision_GravityWave KB2j 2560x1440 304 30/1 40 - 27658376 149 24 3823dd88a1cd361b
        PowerVision_GravityWell KB2j 2560x1440 304 30/1 39 - 27658344 149 24 34457d07da794128
        PowerVision_InnerDemon KB2j 2560x1440 304 30/1 38 - 27658504 149 24 6a36bb27a767eb56
        PowerVision_LifeForced KB2j 2560x1440 304 30/1 40 - 27658540 149 24 5a33c1f0ccd20aaa
        PowerVision_MoonForm KB2j 2560x1440 304 30/1 38 - 27658536 149 24 a9c24fb42407521f
        PowerVision_ParallelSelf KB2j 2560x1440 304 30/1 40 - 27658868 149 24 12ccad1ec7a837f5
        PowerVision_ParticleBeam KB2j 2560x1440 304 30/1 38 - 27658520 149 24 068a3b40a589c850
        PowerVision_PersonalAtmosphere KB2j 2560x1440 304 30/1 39 - 27658568 149 24 3444cb46633ee2c5
        PowerVision_PhasedTime KB2j 2560x1440 304 30/1 38 - 27659796 149 24 4da6a6686d7259b6
        PowerVision_Precognition KB2j 2560x1440 304 30/1 41 - 27658796 149 24 a16eb637f96a041d
        PowerVision_ReactiveShield KB2j 2560x1440 304 30/1 39 - 27658680 149 24 f83daa374960ce3c
        PowerVision_SenseStar KB2j 2560x1440 304 30/1 40 - 27658492 149 24 a47e404afee84aa4
        PowerVision_SolarFlare KB2j 2560x1440 304 30/1 39 - 27658388 149 24 d01fc871f955491c
        PowerVision_SunlessSpace KB2j 2560x1440 304 30/1 39 - 27658872 149 24 73b6a1a44e0dad23
        PowerVision_Supernova KB2j 2560x1440 304 30/1 38 - 27658592 149 24 2c0bbe45e7f05b36
        PowerVision_VoidForm KB2j 2560x1440 304 30/1 44 - 27658360 152 24 25c9b67d5569dbb0
        # Oblivion
        Altar_Menu_BGS_Logo_16x9 KB2n 2560x1440 180 30/1 1 0 3873256 0 24 66e7857ef92fe8c2
        Altar_Menu_Virtuos_Logo_16x9 KB2n 2560x1440 180 30/1 1 0 2084608 0 24 7ff1533ccd4f2109
        HelpMenu/HelpMenu_Blocking KB2n 1280x720 418 30/1 1 - 12839960 0 24 9c2c2c4be48721a0
        HelpMenu/HelpMenu_Clairvoyance KB2n 1280x720 420 30/1 1 - 12904400 0 24 e19dea3abf07f2ac
        HelpMenu/HelpMenu_Crime KB2n 1280x720 577 30/1 4 - 17723884 183 24 929a764325a751af
        HelpMenu/HelpMenu_Crosshair KB2n 1280x720 450 30/1 5 - 13826556 0 24 18acbb348cc69813
        HelpMenu/HelpMenu_Dodging KB2n 1280x720 322 30/1 2 - 9890632 0 24 b020b035f27221f7
        HelpMenu/HelpMenu_Fatigue KB2n 1280x720 450 30/1 1 - 13825716 0 24 79b60db9fc743814
        HelpMenu/HelpMenu_Horses KB2n 1280x720 526 30/1 1 - 16162560 0 24 ccbb502995e840fc
        HelpMenu/HelpMenu_Jail KB2n 1280x720 477 30/1 4 - 14654876 295 24 b9a6280688372eeb
        HelpMenu/HelpMenu_LevelingUp KB2n 1280x720 669 30/1 2 - 20119540 0 24 ace6e8b23d685800
        HelpMenu/HelpMenu_Lockpicking KB2n 1280x720 450 30/1 1 - 8043480 0 24 b2596422a2bf9fb0
        HelpMenu/HelpMenu_MeleeAttacks KB2n 1280x720 357 30/1 1 - 10964840 0 24 a0b6ffb55275654c
        HelpMenu/HelpMenu_Movement KB2n 1280x720 693 30/1 1 - 21288612 0 24 6ba44d7e9dd8fd06
        HelpMenu/HelpMenu_Persuasion KB2n 1280x720 1053 30/1 1 - 21413988 0 24 066669380b7adc5c
        HelpMenu/HelpMenu_Pickpocket KB2n 1280x720 303 30/1 1 - 9310032 0 24 ee8599d936adaadf
        HelpMenu/HelpMenu_RangedAttacks KB2n 1280x720 450 30/1 1 - 13824208 0 24 896df094931a65e7
        HelpMenu/HelpMenu_ShieldBash KB2n 1280x720 450 30/1 1 - 13823328 0 24 07b4ee1c6c12fe12
        HelpMenu/HelpMenu_SoulTrap KB2n 1280x720 420 30/1 2 - 12904916 0 24 3404a7db2d9c7c8d
        HelpMenu/HelpMenu_Swimming KB2n 1280x720 529 30/1 1 - 16252188 0 24 883538c922b409ad
        Ignite_21_9_H264 KB2n 3440x1440 303 30/1 1 0 35747664 0 30 c729991a94b0c5a2
        Intro_21_9 KB2n 3360x1440 3480 30/1 11 - 247169564 1321 24 9f1d3f4ed179d7c6
        Loop_21_9_H264 KB2n 3440x1440 300 30/1 1 0 37162476 0 24 54f3d07091cca417
        Outro_21_9 KB2n 3360x1440 1740 30/1 1 - 193016748 0 50 d2f273e34df83ea0
        """;

    /// <summary>The movies of one group.</summary>
    /// <param name="game">Fallout4, Fallout76, Starfield or Oblivion.</param>
    internal static List<Bink2RetailMovies> Of(string game)
    {
        var movies = new List<Bink2RetailMovies>();
        var group = string.Empty;
        foreach (var line in Table.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                group = line[2..];
            }
            else if (group == game)
            {
                movies.Add(Parse(group, line.Split(' ')));
            }
        }

        return movies;
    }

    private static Bink2RetailMovies Parse(string game, string[] cells)
    {
        var size = cells[2].Split('x');
        return new Bink2RetailMovies(game, cells[0], cells[1], Number(size[0]), Number(size[1]), Number(cells[3]),
            cells[4], Number(cells[5]), cells[6], Number(cells[7]), Number(cells[8]), Number(cells[9]), cells[10]);
    }

    private static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);
}
