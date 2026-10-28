using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;

/// <summary>What a Brotherhood of Steel scene element is (<see cref="BosLevelWorldIds.TryDecode" />).</summary>
internal enum BosLevelWorldElementKind
{
    /// <summary>The level's world document (<see cref="BosLevelWorldIds.GeometryElement" />).</summary>
    World,

    /// <summary>The level's ground document, the collision terraces (<see cref="BosLevelWorldIds.GroundElement" />).</summary>
    Ground,

    /// <summary>A placed object of class 1, 2, 3 or 13 (<see cref="BosLevelWorldIds.ObjectFamily" />).</summary>
    Object,

    /// <summary>A placed actor, class 0 (<see cref="BosLevelWorldIds.ActorFamily" />).</summary>
    Actor,

    /// <summary>A weapon a placed actor holds (<see cref="BosLevelWorldIds.WeaponFamily" />; 3D only).</summary>
    Weapon
}

/// <summary>
///     The stable identities of the Brotherhood of Steel world catalog, each derived from a level's directory path, never
///     from enumeration order: <c>bos/level/data/c1/bar</c> is the level's entry, its document, its frame and its model key.
/// </summary>
/// <remarks>
///     The path is the level directory's tree path (<see cref="BosLevelDirectory.DirectoryPath" />: data root, chapter
///     directory and directory code), lower-cased: the PS2 tree spells it upper case (<c>DATA/C1/CRB_1A</c>) and the Xbox
///     tree lower case with mixed-case level directories (<c>resx/c1/CRB_1a</c>), and both discs are case-insensitive, so
///     one level has one identity however its tree spells it. The data root keeps a tree that holds both consoles' roots
///     unambiguous. The same path is what Explore's tree shows for the level's files, so a browsed level file maps to its
///     entry by name alone (<see cref="ForAsset" />).
///     <para>
///         <b>Scene elements</b> (bos-level-instances, design 3.B.3; owner call O-7): the level's scene places one instance
///         per part, each with its own identity, unique within the level: <see cref="GeometryElement" /> (top byte 0x40, the
///         world document), <see cref="GroundElement" /> (0x40, low bits 1: the ground document), and, with the placement's
///         index in the low bits, <see cref="ObjectFamily" /> (0x02: classes 1, 2, 3 and 13), <see cref="ActorFamily" />
///         (0x03: class 0) and <see cref="WeaponFamily" /> (0x04: a held weapon, the actor's placement index with the
///         weapon's spawn slot shifted left 16). The start markers' family 0x01 is the map's
///         (<see cref="BosLevelWorldMapBuilder.StartFamily" />). A placement list's count is an s16 (spec 14.1), so every
///         index is below 2^15 and the families cannot overlap (design R15). The 2D map's object and actor markers carry the
///         SAME identities as their 3D instances (Shared's WorldSceneInstance: an identity "shared with any 2D marker of the
///         same object"), so a selection carries between the views; a weapon has no marker, and a weapon the scene does not
///         draw (the 5 CRB_2 weapons on empty hardpoints) has no instance either.
///     </para>
///     <para>
///         <b>Model keys</b> (design 3.B.3; Shared reserves <c>path#variant</c> for a model key's variant): the world part is
///         <c>&lt;level&gt;#world</c> (<see cref="WorldModel" />), the ground part <c>&lt;level&gt;#ground</c>
///         (<see cref="GroundModel" />) and an object, actor or weapon document <c>&lt;level&gt;#object/&lt;document&gt;</c>
///         (<see cref="ObjectModel" />), the document named by the scene reader (<c>#MESH</c>, <c>#MESH/#TEXTURE</c>, and
///         <c>@#ANIMATION</c> for a posed actor). The bare level identity still names the composed level document.
///     </para>
/// </remarks>
internal static class BosLevelWorldIds
{
    /// <summary>The prefix of level entries, documents, frames and model keys.</summary>
    public const string LevelPrefix = "bos/level/";

    /// <summary>The prefix of the chapter groups (one per data root and chapter directory).</summary>
    public const string ChapterGroupPrefix = "bos.chapter/";

    /// <summary>The element identity of a level's world document instance (the level geometry).</summary>
    public const ulong GeometryElement = 0x4000_0000_0000_0000UL;

    /// <summary>The element identity of a level's ground document instance (the collision terraces).</summary>
    public const ulong GroundElement = 0x4000_0000_0000_0001UL;

    /// <summary>The family (top byte) of a placed object's identity, classes 1, 2, 3 and 13.</summary>
    public const ulong ObjectFamily = 0x0200_0000_0000_0000UL;

    /// <summary>The family (top byte) of a placed actor's identity, class 0.</summary>
    public const ulong ActorFamily = 0x0300_0000_0000_0000UL;

    /// <summary>The family (top byte) of a held weapon's identity.</summary>
    public const ulong WeaponFamily = 0x0400_0000_0000_0000UL;

    /// <summary>The separator of a model key's part (Shared's <c>path#variant</c>).</summary>
    public const char ModelPartSeparator = '#';

    /// <summary>The largest placement index an identity carries (16 bits; retail indices are below 2^15).</summary>
    public const int MaximumPlacementIndex = 0xFFFF;

    /// <summary>The largest weapon spawn slot an identity carries (the engine spawns slots 0 to 2).</summary>
    public const int MaximumWeaponSlot = 0xFF;

    private const ulong FamilyMask = 0xFF00_0000_0000_0000UL;

    private const ulong OrdinalMask = 0x00FF_FFFF_FFFF_FFFFUL;

    /// <summary>The extensions of the files that belong to one level and open it: the level file and the level clump.</summary>
    private static readonly string[] LevelExtensions = [".ddf", ".clp"];

    /// <summary>Virtual paths use backslashes; a path from elsewhere may use slashes.</summary>
    private static readonly char[] PathSeparators = ['\\', '/'];

    /// <summary>The identity of a level.</summary>
    /// <param name="level">The level directory.</param>
    /// <returns>The identity.</returns>
    public static string Level(BosLevelDirectory level)
    {
        ArgumentNullException.ThrowIfNull(level);
        return LevelPrefix + Key(level.DirectoryPath);
    }

    /// <summary>The identity of a level's chapter group: its data root and chapter directory.</summary>
    /// <param name="level">The level directory.</param>
    /// <returns>The group identity.</returns>
    public static string ChapterGroup(BosLevelDirectory level)
    {
        ArgumentNullException.ThrowIfNull(level);
        return ChapterGroupPrefix +
               Key(level.DataRoot.Length == 0 ? level.Chapter : string.Join('/', level.DataRoot, level.Chapter));
    }

    /// <summary>The identity of a placed object (classes 1, 2, 3 and 13) and of its 2D marker.</summary>
    /// <param name="placementIndex">The placement's index in its list.</param>
    /// <returns>The identity.</returns>
    public static ulong ObjectElement(int placementIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(placementIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(placementIndex, MaximumPlacementIndex);
        return ObjectFamily | (uint)placementIndex;
    }

    /// <summary>The identity of a placed actor (class 0) and of its 2D marker.</summary>
    /// <param name="placementIndex">The placement's index in its list.</param>
    /// <returns>The identity.</returns>
    public static ulong ActorElement(int placementIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(placementIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(placementIndex, MaximumPlacementIndex);
        return ActorFamily | (uint)placementIndex;
    }

    /// <summary>The identity of a weapon a placed actor holds (3D only).</summary>
    /// <param name="actorPlacementIndex">The actor's placement index.</param>
    /// <param name="slot">The weapon's spawn slot (0 to 2 on retail).</param>
    /// <returns>The identity.</returns>
    public static ulong WeaponElement(int actorPlacementIndex, int slot)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(actorPlacementIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(actorPlacementIndex, MaximumPlacementIndex);
        ArgumentOutOfRangeException.ThrowIfNegative(slot);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(slot, MaximumWeaponSlot);
        return WeaponFamily | ((ulong)(uint)slot << 16) | (uint)actorPlacementIndex;
    }

    /// <summary>What a scene element's identity names (see the type remarks), or false for any other identity.</summary>
    /// <param name="elementId">The identity.</param>
    /// <param name="kind">What it names.</param>
    /// <param name="placementIndex">The placement's index (a weapon's: its actor's), or -1 for the world and the ground.</param>
    /// <param name="slot">A weapon's spawn slot, else -1.</param>
    /// <returns>True for a world, ground, object, actor or weapon identity.</returns>
    public static bool TryDecode(ulong elementId, out BosLevelWorldElementKind kind, out int placementIndex,
        out int slot)
    {
        kind = BosLevelWorldElementKind.World;
        placementIndex = -1;
        slot = -1;
        if (elementId == GeometryElement)
        {
            return true;
        }

        if (elementId == GroundElement)
        {
            kind = BosLevelWorldElementKind.Ground;
            return true;
        }

        var family = elementId & FamilyMask;
        var ordinal = elementId & OrdinalMask;
        if (family is ObjectFamily or ActorFamily && ordinal <= MaximumPlacementIndex)
        {
            kind = family == ObjectFamily ? BosLevelWorldElementKind.Object : BosLevelWorldElementKind.Actor;
            placementIndex = (int)ordinal;
            return true;
        }

        if (family == WeaponFamily && ordinal >> 16 <= MaximumWeaponSlot)
        {
            kind = BosLevelWorldElementKind.Weapon;
            placementIndex = (int)(ordinal & MaximumPlacementIndex);
            slot = (int)(ordinal >> 16);
            return true;
        }

        return false;
    }

    /// <summary>The model key of a level's world part.</summary>
    /// <param name="levelId">The level's identity.</param>
    /// <returns><c>&lt;level&gt;#world</c>.</returns>
    public static string WorldModel(string levelId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(levelId);
        return levelId + ModelPartSeparator + "world";
    }

    /// <summary>The model key of a level's ground part.</summary>
    /// <param name="levelId">The level's identity.</param>
    /// <returns><c>&lt;level&gt;#ground</c>.</returns>
    public static string GroundModel(string levelId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(levelId);
        return levelId + ModelPartSeparator + "ground";
    }

    /// <summary>The model key of one of a level's object documents (an object's, an actor's or a held weapon's).</summary>
    /// <param name="levelId">The level's identity.</param>
    /// <param name="documentName">The document's name as the scene reader gives it.</param>
    /// <returns><c>&lt;level&gt;#object/&lt;document&gt;</c>.</returns>
    public static string ObjectModel(string levelId, string documentName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(levelId);
        ArgumentException.ThrowIfNullOrWhiteSpace(documentName);
        return levelId + ModelPartSeparator + "object/" + documentName;
    }

    /// <summary>The level a model key names: the whole key, or the text before its part separator.</summary>
    /// <param name="modelKey">The model key.</param>
    /// <returns>The level's identity.</returns>
    public static string LevelOfModel(string modelKey)
    {
        ArgumentNullException.ThrowIfNull(modelKey);
        var separator = modelKey.IndexOf(ModelPartSeparator, StringComparison.Ordinal);
        return separator < 0 ? modelKey : modelKey[..separator];
    }

    /// <summary>A tree path as an identity's key: <c>/</c> separators, no leading or trailing one, lower case.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The key.</returns>
    public static string Key(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return path.Replace('\\', '/').Trim('/').ToLowerInvariant();
    }

    /// <summary>
    ///     The level a browsed file opens: a <c>&lt;code&gt;.DDF</c> or <c>&lt;code&gt;.CLP</c> inside a directory named
    ///     <c>&lt;code&gt;</c> under a chapter directory (the layout <c>&lt;root&gt;/&lt;chapter&gt;/&lt;code&gt;/</c> of
    ///     spec 1), without regard to case; null for anything else (ALL.DDF, a <c>_T</c> or <c>_S</c> clump, whose stem
    ///     names no level directory, a global clump).
    /// </summary>
    /// <param name="assetPath">The asset's virtual path, with either separator.</param>
    /// <returns>The identity, which the loaded catalog may or may not hold.</returns>
    public static string? ForAsset(string assetPath)
    {
        ArgumentNullException.ThrowIfNull(assetPath);
        var segments = assetPath.Split(PathSeparators, StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 3)
        {
            return null;
        }

        var name = segments[^1];
        var extension = Path.GetExtension(name);
        var stem = Path.GetFileNameWithoutExtension(name);
        if (stem.Length == 0 || !LevelExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase) ||
            !stem.Equals(segments[^2], StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return LevelPrefix + Key(string.Join('/', segments[..^1]));
    }
}
