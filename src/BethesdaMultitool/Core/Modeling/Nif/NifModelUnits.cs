using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The NIF document's units and source basis (plan section 3, "Document and header"; design section 4.1). Units come
///     from <see cref="GameProfiles" /> for the game named by the <see cref="BethesdaModelRegistration.GameOption" /> app
///     option (the shell sets it from <c>--game</c> or from the ESM found under the data root), with the profile's own
///     provenance and evidence. Without the option the game is not established, and the FNV value is used as
///     <see cref="SceneValueProvenance.Assumed" />: BS 14 to 34 ship in both FNV and FO3, whose values differ by 0.0012%.
/// </summary>
/// <remarks>
///     Accepted option values are <c>fnv</c>, <c>fo3</c> and the <see cref="BethesdaGame" /> names of the games that ship
///     Gamebryo 20.x NIF streams (Oblivion, Fallout3, FalloutNewVegas, Skyrim, Fallout4, Fallout76, Starfield) and, since
///     cut-2 package K8, Morrowind (NetImmerse 4.0.0.2), matched without regard to case; <c>auto</c> means the shell did
///     not establish a game and is treated as absent. Any other value is an error rather than a silent fallback.
/// </remarks>
internal static class NifModelUnits
{
    /// <summary>The evidence stated when no game is established.</summary>
    public const string AssumedGameEvidence =
        "BS 14\u201334 ship in FNV and FO3; game not established; FO3's 1/69.9904 differs by 0.0012%";

    /// <summary>The evidence stated for the NIF source basis.</summary>
    public const string BasisEvidence =
        "Gamebryo Z-up right-handed; BMT GLB exporter maps (x,y,z)\u2192(x,z,\u2212y)";

    private static readonly BethesdaGame[] NifGames =
    [
        BethesdaGame.Morrowind, BethesdaGame.Oblivion, BethesdaGame.Fallout3, BethesdaGame.FalloutNewVegas,
        BethesdaGame.Skyrim, BethesdaGame.Fallout4, BethesdaGame.Fallout76, BethesdaGame.Starfield
    ];

    /// <summary>
    ///     The NIF basis: +Z up, +Y forward, right-handed, not normalized by the reader, Assumed. The GLB writer requires
    ///     cardinal up and forward directions (ModelGltfCoordinates.cs:125-141).
    /// </summary>
    public static SceneSourceBasis Basis { get; } = new(Vector3.UnitZ, Vector3.UnitY, SceneHandedness.RightHanded,
        normalizedByReader: false, SceneValueProvenance.Assumed, BasisEvidence);

    /// <summary>Resolves the document units from the read's app options.</summary>
    /// <exception cref="ArgumentException">The game option names no NIF-era game.</exception>
    public static SceneUnits Resolve(IReadOnlyDictionary<string, string> appOptions)
    {
        ArgumentNullException.ThrowIfNull(appOptions);
        if (!appOptions.TryGetValue(BethesdaModelRegistration.GameOption, out var value) ||
            string.Equals(value, "auto", StringComparison.OrdinalIgnoreCase))
        {
            var assumed = GameProfiles.For(BethesdaGame.FalloutNewVegas).Units;
            return new SceneUnits(assumed.MetersPerUnit, SceneValueProvenance.Assumed, AssumedGameEvidence);
        }

        var game = ParseGame(value);
        var units = GameProfiles.For(game).Units;
        var source = appOptions.TryGetValue(BethesdaModelRegistration.GameEvidenceOption, out var evidence) &&
                     !string.IsNullOrWhiteSpace(evidence)
            ? $"{BethesdaModelRegistration.GameOption}={value} ({evidence})"
            : $"{BethesdaModelRegistration.GameOption}={value}";
        return new SceneUnits(units.MetersPerUnit, ToSceneProvenance(units.Provenance),
            string.Create(CultureInfo.InvariantCulture, $"{game} per {source}: {units.Evidence}"));
    }

    /// <summary>
    ///     Resolves explicit game evidence first, then the bounded Oblivion key inference, then (cut-2 package K4) the
    ///     Skyrim inference from the exact Skyrim LE key and (cut-2 package K5) the exact Skyrim SE key, and (cut-2
    ///     package K6) the Fallout 4 inference from the exact Fallout 4 key, and (cut-2 package K7) the Fallout 76
    ///     inference from the exact Fallout 76 key, and (cut-2 package K8) the Morrowind inference from the 4.0.0.2
    ///     key, and (cut-2 package K10) the Starfield inference from the three Starfield keys. Reused Fallout names,
    ///     and the four Oblivion editor-marker names that 4.0.0.2 also ships, remain ambiguous; a name excludes
    ///     inference but never proves a particular game or edition.
    /// </summary>
    public static SceneUnits Resolve(IReadOnlyDictionary<string, string> appOptions, NifInfo info, string path)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(path);
        var explicitOrDefault = Resolve(appOptions);
        if (appOptions.TryGetValue(BethesdaModelRegistration.GameOption, out var selected) &&
            !string.Equals(selected, "auto", StringComparison.OrdinalIgnoreCase))
        {
            return explicitOrDefault;
        }

        if (NifModelProbe.IsSkyrimKey(info.BinaryVersion, info.UserVersion, info.BsVersion, info.IsBigEndian))
        {
            return InferredSkyrim(info);
        }

        if (NifModelProbe.IsFallout4Key(info.BinaryVersion, info.UserVersion, info.BsVersion, info.IsBigEndian))
        {
            return InferredFallout4(info);
        }

        if (NifModelProbe.IsFallout76Key(info.BinaryVersion, info.UserVersion, info.BsVersion, info.IsBigEndian))
        {
            return InferredFallout76(info);
        }

        if (NifModelProbe.IsStarfieldKey(info.BinaryVersion, info.UserVersion, info.BsVersion, info.IsBigEndian))
        {
            return InferredStarfield(info);
        }

        if (NifModelProbe.IsMorrowindKey(info.BinaryVersion, info.UserVersion, info.BsVersion, info.IsBigEndian))
        {
            return InferredMorrowind(info, explicitOrDefault, path);
        }

        if (!NifModelProbe.IsLegacySceneGraphKey(info.BinaryVersion, info.UserVersion, info.BsVersion,
                info.IsBigEndian))
        {
            return explicitOrDefault;
        }

        var name = path.Replace('\\', '/').Split('/')[^1];
        if (info.BinaryVersion == NifModelProbe.LegacyKfVersion && IsReusedFalloutName(name))
        {
            return new SceneUnits(explicitOrDefault.MetersPerUnit, SceneValueProvenance.Assumed,
                "20.0.0.4 is shared by Oblivion and six Fallout assets; this name is ambiguous, not proof of " +
                "edition; game not established, FNV units assumed; select --game for an established profile");
        }

        var units = GameProfiles.For(BethesdaGame.Oblivion).Units;
        return new SceneUnits(units.MetersPerUnit, SceneValueProvenance.Assumed,
            string.Create(CultureInfo.InvariantCulture,
                $"Oblivion inferred from the NIF key ({NifModelProbe.Describe(info.BinaryVersion, info.UserVersion, info.BsVersion, info.IsBigEndian)}); " +
                $"the game inference is Assumed; the profile unit factor is {units.Provenance}: {units.Evidence}"));
    }

    /// <summary>
    ///     The Skyrim profile's units for a file of either Skyrim key with no game established. Only Skyrim ships the LE
    ///     key (32,286 Skyrim LE files and one Skyrim SE leftover in the 2026-10-03 key census,
    ///     <c>TestOutput/cut2-remaining-plans-20261003/receipts/nif_key_report.txt</c>) and only Skyrim SE the SE key
    ///     (cut-2 package K5, <c>TestOutput/cut2-k5-skyrim-se-reader-20261012/receipts/k5-census.json</c>); LE and SE share
    ///     the RE-1 factor, read from both TESV.exe and SkyrimSE.exe. The game is still inferred, never read from the file,
    ///     so the provenance is Assumed.
    /// </summary>
    private static SceneUnits InferredSkyrim(NifInfo info)
    {
        var units = GameProfiles.For(BethesdaGame.Skyrim).Units;
        return new SceneUnits(units.MetersPerUnit, SceneValueProvenance.Assumed,
            string.Create(CultureInfo.InvariantCulture,
                $"Skyrim inferred from the NIF key ({NifModelProbe.Describe(info.BinaryVersion, info.UserVersion, info.BsVersion, info.IsBigEndian)}); " +
                $"the game inference is Assumed; the profile unit factor is {units.Provenance}: {units.Evidence}"));
    }

    /// <summary>
    ///     The Fallout 4 profile's units for a file of the Fallout 4 key with no game established (cut-2 package K6). Only
    ///     Fallout 4 ships the key among the corpus's games (every NIF-family entry of its archives, and none of Skyrim's
    ///     or Fallout 76's: <c>TestOutput/cut2-k6-fallout4-reader-20261012/receipts/k6-census.json</c>; Fallout 4 VR is
    ///     not in the corpus). The game is inferred, never read from the file, so the provenance is Assumed; the profile
    ///     factor itself is Assumed too (Fallout4.exe has not been read for it, RE-1 follow-up), and its evidence says so.
    /// </summary>
    private static SceneUnits InferredFallout4(NifInfo info)
    {
        var units = GameProfiles.For(BethesdaGame.Fallout4).Units;
        var identity = NifModelProbe.Describe(info.BinaryVersion, info.UserVersion, info.BsVersion, info.IsBigEndian);
        return new SceneUnits(units.MetersPerUnit, SceneValueProvenance.Assumed,
            string.Create(CultureInfo.InvariantCulture,
                $"Fallout 4 inferred from the NIF key ({identity}); the game inference is Assumed; the profile unit " +
                $"factor is {units.Provenance}: {units.Evidence}"));
    }

    /// <summary>
    ///     The Fallout 76 profile's units for a file of the Fallout 76 key with no game established (cut-2 package K7).
    ///     Only Fallout 76 ships the key among the corpus's games (every NIF-family entry of its archives:
    ///     <c>TestOutput/cut2-k7-fallout76-reader-20261012/receipts/k7-keys.json</c>; none of Fallout 4's, Skyrim's or
    ///     Starfield's). The game is inferred, never read from the file, so the provenance is Assumed; the profile factor
    ///     is itself Assumed (the Creation Engine lineage factor; Fallout76.exe has not been read), and its evidence says
    ///     so.
    /// </summary>
    private static SceneUnits InferredFallout76(NifInfo info)
    {
        var units = GameProfiles.For(BethesdaGame.Fallout76).Units;
        var identity = NifModelProbe.Describe(info.BinaryVersion, info.UserVersion, info.BsVersion, info.IsBigEndian);
        return new SceneUnits(units.MetersPerUnit, SceneValueProvenance.Assumed,
            string.Create(CultureInfo.InvariantCulture,
                $"Fallout 76 inferred from the NIF key ({identity}); the game inference is Assumed; the profile unit " +
                $"factor is {units.Provenance}: {units.Evidence}"));
    }

    /// <summary>
    ///     The Starfield profile's units for a file of a Starfield key with no game established (cut-2 package K10).
    ///     Only Starfield ships the keys among the corpus's games (BS 172, 173 and 175 are every admitted NIF-family
    ///     entry of its archives and of no other game's:
    ///     <c>TestOutput/cut2-k10-starfield-nif-reader-20261013/receipts/k10-keys.json</c>), and the profile row is the
    ///     one the lone <c>.mesh</c> reader declares (StarfieldMeshModelUnits), so a NIF and the <c>.mesh</c> files it
    ///     names share one unit. The game is inferred, never read from the file, so the provenance is Assumed; the
    ///     profile factor is itself Assumed (Starfield.exe has not been read), and its evidence says so.
    /// </summary>
    private static SceneUnits InferredStarfield(NifInfo info)
    {
        var units = GameProfiles.For(BethesdaGame.Starfield).Units;
        var identity = NifModelProbe.Describe(info.BinaryVersion, info.UserVersion, info.BsVersion, info.IsBigEndian);
        return new SceneUnits(units.MetersPerUnit, SceneValueProvenance.Assumed,
            string.Create(CultureInfo.InvariantCulture,
                $"Starfield inferred from the NIF key ({identity}); the game inference is Assumed; the profile unit " +
                $"factor is {units.Provenance}: {units.Evidence}"));
    }

    /// <summary>
    ///     The Morrowind profile's units for a file of the 4.0.0.2 key with no game established (cut-2 package K8): the
    ///     key is Morrowind's (every NIF-family entry of its three archives) and the profile's 1/70 factor is itself
    ///     Assumed (Morrowind.exe has not been read for it, RE-1). Four Oblivion editor markers ship at the key too, under
    ///     names Morrowind also ships (<see cref="IsSharedMarkerName" />): for those the game is not established and the
    ///     default units stay, as for the reused Fallout names at 20.0.0.4. The game is inferred, never read from the file,
    ///     so the provenance is Assumed.
    /// </summary>
    private static SceneUnits InferredMorrowind(NifInfo info, SceneUnits explicitOrDefault, string path)
    {
        var identity = NifModelProbe.Describe(info.BinaryVersion, info.UserVersion, info.BsVersion, info.IsBigEndian);
        var name = path.Replace('\\', '/').Split('/')[^1];
        if (IsSharedMarkerName(name))
        {
            return new SceneUnits(explicitOrDefault.MetersPerUnit, SceneValueProvenance.Assumed,
                "4.0.0.2 is shared by Morrowind and four Oblivion editor markers of the same names; this name is " +
                "ambiguous, not proof of a game; game not established, FNV units assumed; select --game for an " +
                "established profile");
        }

        var units = GameProfiles.For(BethesdaGame.Morrowind).Units;
        return new SceneUnits(units.MetersPerUnit, SceneValueProvenance.Assumed,
            string.Create(CultureInfo.InvariantCulture,
                $"Morrowind inferred from the NIF key ({identity}); the game inference is Assumed; the profile unit " +
                $"factor is {units.Provenance}: {units.Evidence}"));
    }

    /// <summary>
    ///     The four editor-marker names Oblivion - Meshes.bsa ships at NetImmerse 4.0.0.2 (measured 2026-10-13,
    ///     <c>TestOutput/cut2-k8-morrowind-reader-20261013/receipts/k8-oblivion-4002.json</c>), which Morrowind.bsa ships
    ///     at the same key under the same names.
    /// </summary>
    private static bool IsSharedMarkerName(string name)
    {
        return name.Equals("marker_arrow.nif", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("marker_divine.nif", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("marker_temple.nif", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("marker_travel.nif", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsReusedFalloutName(string name)
    {
        return name.Equals("eatidle.kf", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("pistolvariant01.kf", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("talk_handsatside_moving.kf", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("talk_handsatside_moving2.kf", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("talk_handsatside_still2.kf", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("collisionboxstatic.nif", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Parses a game option value (see the type remarks).</summary>
    /// <exception cref="ArgumentException">The value names no NIF-era game.</exception>
    public static BethesdaGame ParseGame(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var trimmed = value.Trim();
        if (string.Equals(trimmed, "fnv", StringComparison.OrdinalIgnoreCase))
        {
            return BethesdaGame.FalloutNewVegas;
        }

        if (string.Equals(trimmed, "fo3", StringComparison.OrdinalIgnoreCase))
        {
            return BethesdaGame.Fallout3;
        }

        foreach (var game in NifGames)
        {
            if (string.Equals(trimmed, game.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                return game;
            }
        }

        throw new ArgumentException(
            $"The {BethesdaModelRegistration.GameOption} option '{value}' names no game that ships NIF files (use fnv, " +
            "fo3 or one of Morrowind, Oblivion, Fallout3, FalloutNewVegas, Skyrim, Fallout4, Fallout76, Starfield).",
            nameof(value));
    }

    /// <summary>Maps a game-profile provenance to the document's provenance vocabulary.</summary>
    public static SceneValueProvenance ToSceneProvenance(UnitProvenance provenance)
    {
        return provenance switch
        {
            UnitProvenance.ReverseEngineered => SceneValueProvenance.ReverseEngineered,
            UnitProvenance.Authored => SceneValueProvenance.Authored,
            UnitProvenance.Assumed => SceneValueProvenance.Assumed,
            _ => throw new ArgumentOutOfRangeException(nameof(provenance), provenance, "Unknown unit provenance.")
        };
    }
}
