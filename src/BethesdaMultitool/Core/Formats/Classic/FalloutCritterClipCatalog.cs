using BethesdaMultitool.Core.Formats.Fallout;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     Lists every animation a Fallout critter has art for, the way the game names its files: for each weapon code 0 to
///     <see cref="FalloutArtId.LastWeaponCode" /> and each animation code 0 to <see cref="LastAnimationCode" /> for which
///     <see cref="FalloutArtId.TryGetCodeLetters" /> names a file, the critter's art id with those codes takes its alias
///     line where the animation uses one (<see cref="FalloutArtId.WithAlias" />), and for each of the six directions the
///     ids <c>art_id</c> composes (<see cref="FalloutArtId.ArtIdsFacing" />: a split animation's own direction file, then
///     <c>.fr0</c>, then the whole <c>.frm</c>) are tried in the game's order; the first whose file exists is the
///     direction's. An animation with no file in any direction is not listed. A weapon code lists only the animations
///     whose file it changes (its stand, walk, armed series and throw); the others play the unarmed list's files, as the
///     game names them for an armed critter too.
///     <para>
///         Measured on the retail Fallout 2 CRITTER.DAT (2026-11-30): 7,120 files, 4,149 .frm and 495 stems split into
///         .fr0 to .fr5; HMWARR holds 29 letter pairs, HANPWR 117. A split file's six direction offsets are all 0, so a
///         split file's direction run is its only run (read for mascrpba.fr0, .fr2 and .fr5).
///     </para>
/// </summary>
internal static class FalloutCritterClipCatalog
{
    /// <summary>The last animation code a critter file is named for: 0x40, the called-shot picture (na).</summary>
    internal const int LastAnimationCode = 0x40;

    /// <summary>The data-root-relative folder the critter list names its files in.</summary>
    internal const string CritterFolder = "ART/CRITTERS/";

    /// <summary>The bits an animation and weapon code and a rotation field occupy in an art id.</summary>
    private const uint CodeAndRotationMask = (0xFFu << 16) | (0xFu << 12) | (0x7u << 28);

    /// <summary>Builds the list.</summary>
    /// <param name="fid">The critter's art id, as its prototype stores it (type 1).</param>
    /// <param name="listNames">The lines of <c>ART/CRITTERS/CRITTERS.LST</c>, 0-based.</param>
    /// <param name="exists">Whether the install holds a data-root-relative path (each path is asked once).</param>
    /// <param name="cancellationToken">Checked once per animation code.</param>
    /// <returns>The clips, weapon code first, then animation code, ascending.</returns>
    /// <exception cref="ArgumentException">The art id is not a critter's.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    internal static IReadOnlyList<FalloutCritterClip> Build(uint fid, IReadOnlyList<string> listNames,
        Func<string, bool> exists, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(listNames);
        ArgumentNullException.ThrowIfNull(exists);
        if (FalloutArtId.Type(fid) != FalloutArtId.CritterType)
        {
            throw new ArgumentException("Expected a critter art id.", nameof(fid));
        }

        var known = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        bool Exists(string name)
        {
            if (!known.TryGetValue(name, out var found))
            {
                found = exists(CritterFolder + name);
                known.Add(name, found);
            }

            return found;
        }

        var clips = new List<FalloutCritterClip>();
        var unarmed = new Dictionary<int, string?[]>();
        for (var weapon = 0; weapon <= FalloutArtId.LastWeaponCode; weapon++)
        {
            for (var animation = 0; animation <= LastAnimationCode; animation++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!FalloutArtId.TryGetCodeLetters(animation, weapon, out var first, out var second))
                {
                    continue;
                }

                var id = (fid & ~CodeAndRotationMask) | ((uint)animation << 16) | ((uint)weapon << 12);
                var line = FalloutArtId.Index(FalloutArtId.WithAlias(id, listNames));
                if (line >= listNames.Count)
                {
                    continue;
                }

                var (ids, files) = Facings(id, listNames[line], Exists);
                if (files.All(static file => file is null))
                {
                    continue;
                }

                if (weapon == 0)
                {
                    unarmed[animation] = files;
                }
                else if (unarmed.TryGetValue(animation, out var plain) &&
                         plain.SequenceEqual(files, StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                clips.Add(new FalloutCritterClip(animation, weapon, first, second, ids, files));
            }
        }

        return clips;
    }

    /// <summary>Per direction, the first id of the game's order whose file exists, and that file's name.</summary>
    private static (uint?[] Ids, string?[] Files) Facings(uint id, string listEntry, Func<string, bool> exists)
    {
        var ids = new uint?[FalloutArtId.LastDirection + 1];
        var files = new string?[ids.Length];
        for (var direction = 0; direction < ids.Length; direction++)
        {
            foreach (var candidate in FalloutArtId.ArtIdsFacing(id, direction))
            {
                var name = FalloutArtId.FileNamesFor(candidate, listEntry).FirstOrDefault();
                if (name is not null && exists(name))
                {
                    ids[direction] = candidate;
                    files[direction] = name;
                    break;
                }
            }
        }

        return (ids, files);
    }
}
