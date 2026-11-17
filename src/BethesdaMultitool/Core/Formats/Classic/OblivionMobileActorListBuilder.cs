using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Core.Worlds.OblivionMobile;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     Projects Oblivion mobile's actor template records (<c>OMAC</c>, <see cref="OblivionMobileRecordSource" />) into the
///     classic actor list, and draws a template's standing facings from its install for the list's picture.
///     <para>
///         A row is a template, named by its sprite set's stem and its row: the template has no name of its own (the name
///         the game shows over an actor comes from each SPAWN, so the names are a stat). The stats keep the record's
///         field order with the audited key names; keys 12 and 16 are not read and stay marked unnamed. The six
///         attributes show the stored value and the value the game shows, three times it; the zero ranges show the
///         game's defaults (docs/formats/reference/travels-mobile.md, "Oblivion mobile: actor templates").
///     </para>
/// </summary>
internal static class OblivionMobileActorListBuilder
{
    /// <summary>The game name a template's picture carries.</summary>
    public const string PictureGame = "OblivionMobile";

    /// <summary>The fields shown with another label, and whether the label is a meaning the reader stands behind.</summary>
    private static readonly Dictionary<string, (string Label, bool IsNamed)> Labels = new(StringComparer.Ordinal)
    {
        ["SpriteSet"] = ("Sprite set", true),
        ["StringIndex"] = ("String index", true),
        ["SpriteSetFrom"] = ("Sprite set from", true),
        ["Key12"] = ("Key 12", false),
        ["DetectionRange"] = ("Detection Range", true),
        ["AttackRange"] = ("Attack Range", true),
        ["Key16"] = ("Key 16", false),
        ["GrowthProfile"] = ("Growth Profile", true),
        ["CombatStyle"] = ("Combat Style", true),
        ["AttackInterval"] = ("Attack Interval", true),
        ["SpawnsOutsideSlot0"] = ("Spawns outside slot 0", true),
        ["SpawnNames"] = ("Names given by SPAWN", true),
        ["BlockStringWriters"] = ("Block string writers", true),
        ["SpawnFacing"] = ("Spawn facing", true),
        ["Facing1"] = ("Facing 1", true),
        ["Facing2"] = ("Facing 2", true),
        ["Facing3"] = ("Facing 3", true),
        ["Facing4"] = ("Facing 4", true),
        ["MirroredFacings"] = ("Mirrored facings", true)
    };

    /// <summary>The six attributes the game shows at three times the stored value (keys 3, 4, 5, 6, 8 and 9).</summary>
    private static readonly HashSet<string> Attributes = new(StringComparer.Ordinal)
    {
        "Strength",
        "Intelligence",
        "Willpower",
        "Agility",
        "Endurance",
        "Personality"
    };

    /// <summary>Builds the list from every <c>OMAC</c> record, in FormID order (that is, row order).</summary>
    /// <param name="records">The synthesized records; anything else is ignored.</param>
    /// <param name="gameName">Label for the list.</param>
    /// <returns>The list.</returns>
    public static ClassicActorList Build(IEnumerable<GenericEsmRecord> records, string gameName)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentException.ThrowIfNullOrWhiteSpace(gameName);

        var actors = new List<ClassicActor>();
        foreach (var record in records
                     .Where(static record => string.Equals(record.RecordType,
                         OblivionMobileRecordSource.ActorTemplateRecordType, StringComparison.Ordinal))
                     .OrderBy(static record => record.FormId))
        {
            var row = record.Fields.TryGetValue("Row", out var stored) && stored is int value ? value : 0;
            var title = record.FullName ?? record.EditorId ?? string.Empty;
            var name = string.Create(CultureInfo.InvariantCulture, $"{title} (template {row})");
            var present = record.Fields.TryGetValue("Atlas", out var atlas)
                          && string.Equals(atlas as string, OblivionMobileRecordSource.AtlasPresent, StringComparison.Ordinal);
            var picture = present && record.Fields.TryGetValue("SpriteSet", out var spriteSet) && spriteSet is string set
                ? new ClassicActorPicture(PictureGame, set)
                : null;
            actors.Add(new ClassicActor(record.FormId, name, record.EditorId ?? string.Empty, "Template", ReadStats(record))
            {
                Picture = picture
            });
        }

        return new ClassicActorList(gameName, actors);
    }

    /// <summary>
    ///     Opens an install, reads a sprite set and draws its four standing facings
    ///     (<see cref="OblivionMobileActorPicture.Draw" />). Never throws for a missing or unreadable install, atlas or
    ///     sheet (a read failure, an atlas that does not parse, a sheet that is not a PNG or does not decode): the caption
    ///     says what failed.
    /// </summary>
    /// <param name="installRoot">The JAR, or the folder it was unpacked into.</param>
    /// <param name="spriteSet">The sprite set as the template names it (<c>/oh_dremora.cml</c>) or its bare name.</param>
    /// <returns>The pictures, or none with a caption.</returns>
    public static OblivionMobileActorPictures DrawFromInstall(string installRoot, string spriteSet)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(spriteSet);

        var fileName = OblivionMobileAtlasPairing.FileNameOf(spriteSet);
        try
        {
            using var install = OblivionMobileWorldInstall.Open(installRoot);
            var bytes = install.Read(spriteSet);
            if (bytes is null)
            {
                return OblivionMobileActorPicture.NoPicture(fileName, MissingAtlasCaption(spriteSet));
            }

            var atlas = OblivionMobileAtlas.Parse(bytes, fileName);
            return OblivionMobileActorPicture.Draw(atlas, install.Read);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidDataException
                                            or NotSupportedException or ImageMagick.MagickException)
        {
            return OblivionMobileActorPicture.NoPicture(fileName, "No picture: " + failure.Message);
        }
    }

    /// <summary>
    ///     The four standing facings of <see cref="DrawFromInstall" /> as the classic actor picture set the Actors tab and
    ///     <c>classic actors export</c> show: frame keys <c>facing1</c> to <c>facing4</c>, each facing's accessible name,
    ///     the top offsets that put the actors' points on one row (<see cref="OblivionMobileActorPicture.TopOffsets" />)
    ///     and the caption as it is. The status is "not drawn: " and the caption when no facing has a picture, else
    ///     <see cref="ClassicActorPictureSource.StatusOf" />.
    /// </summary>
    /// <param name="installRoot">The JAR, or the folder it was unpacked into.</param>
    /// <param name="spriteSet">The sprite set as the template names it.</param>
    /// <returns>The set; never throws for a missing or unreadable install, atlas or sheet.</returns>
    public static ClassicActorPictureSet DrawSet(string installRoot, string spriteSet)
    {
        var pictures = DrawFromInstall(installRoot, spriteSet);
        var offsets = OblivionMobileActorPicture.TopOffsets(pictures.Facings);
        var frames = new List<ClassicActorFrame>(pictures.Facings.Count);
        for (var i = 0; i < pictures.Facings.Count; i++)
        {
            var facing = pictures.Facings[i];
            frames.Add(new ClassicActorFrame(
                string.Create(CultureInfo.InvariantCulture, $"facing{facing.Facing}"),
                OblivionMobileActorPicture.FacingName(facing.Facing), facing.Rgba, facing.Width, facing.Height, offsets[i],
                facing.Missing));
        }

        var status = frames.Exists(static frame => frame.Rgba is not null)
            ? ClassicActorPictureSource.StatusOf(frames, [], [])
            : "not drawn: " + pictures.Caption;
        return new ClassicActorPictureSet(frames, pictures.Caption, status);
    }

    /// <summary>
    ///     The caption of a template whose atlas the install does not hold (Read for the China 2007-9-10 build's template
    ///     5: the atlas loader fails and the game stops at its error screen).
    /// </summary>
    /// <param name="spriteSet">The sprite set as the template names it.</param>
    /// <returns>The caption.</returns>
    public static string MissingAtlasCaption(string spriteSet)
    {
        ArgumentNullException.ThrowIfNull(spriteSet);
        return "No picture: the install holds no " + spriteSet + ". The game cannot spawn this template in this build: "
               + "its atlas loader fails and the game stops at its error screen.";
    }

    private static List<ClassicActorStat> ReadStats(GenericEsmRecord record)
    {
        var stats = new List<ClassicActorStat>();
        foreach (var (field, value) in record.Fields)
        {
            if (value is null || string.Equals(field, "Row", StringComparison.Ordinal))
            {
                continue;
            }

            var (label, isNamed) = Labels.TryGetValue(field, out var known) ? known : (field, true);
            stats.Add(new ClassicActorStat(label, FormatValue(field, value), isNamed));
        }

        return stats;
    }

    private static string FormatValue(string field, object value)
    {
        var text = value is IFormattable formattable
            ? formattable.ToString(null, CultureInfo.InvariantCulture)
            : value.ToString() ?? string.Empty;
        if (value is not int number)
        {
            return text;
        }

        if (Attributes.Contains(field))
        {
            return string.Create(CultureInfo.InvariantCulture, $"{number} ({number * 3} in the game)");
        }

        if (number == 0 && string.Equals(field, "DetectionRange", StringComparison.Ordinal))
        {
            return "0 (300 in the game)";
        }

        return number == 0 && string.Equals(field, "AttackRange", StringComparison.Ordinal)
            ? "0 (200 in the game)"
            : text;
    }
}
