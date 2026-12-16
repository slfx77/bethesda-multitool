using System.Numerics;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.SaveGame.Plugin;

/// <summary>A faction a person is in, with the rank there.</summary>
internal readonly record struct PluginSavedFaction(SaveRefId Faction, sbyte Rank);

/// <summary>A face slider of Fallout 4: the morph's key and how far it is moved.</summary>
internal readonly record struct PluginSavedMorph(uint Key, float Value);

/// <summary>A face region of Fallout 4: its ID and how it is moved, turned and scaled (nine numbers).</summary>
internal sealed record PluginSavedFaceRegion(uint Id, IReadOnlyList<float> Values);

/// <summary>A tint layer of a Fallout 4 face: its ID, the row of its color list (-1 for none) and its strength.</summary>
internal readonly record struct PluginSavedTint(ushort Id, int Color, float Strength);

/// <summary>
///     The parts of a person's NPC_ record that a Skyrim or Fallout 4 save changed. A part the save does not state is
///     null and stays as the plugins have it.
///     <para>
///         The order and the sizes come from the games' own writers (<c>TESNPC::SaveGame</c> in TESV.exe and the
///         Fallout 4 beta of the symbol files). Measured December 15, 2026: 28,683 people of Skyrim saves and 4,091 of
///         Fallout 4 saves end exactly at their last byte.
///     </para>
/// </summary>
internal sealed record PluginSavedPerson
{
    private const uint FormPart = 0x1;
    private const uint BasePart = 0x2;
    private const uint AiPart = 0x8;
    private const uint SpellsPart = 0x10;
    private const uint NamePart = 0x20;
    private const uint FactionsPart = 0x40;
    private const uint SkillsPart = 0x200;
    private const uint ClassPart = 0x400;
    private const uint FacePart = 0x800;
    private const uint OutfitPart = 0x1000;
    private const uint SleepOutfitPart = 0x2000;
    private const uint BodyPart = 0x4000;
    private const uint SexPart = 0x1000000;
    private const uint RacePart = 0x2000000;
    private const int SkillCount = 18;

    public string? Name { get; private init; }

    public bool? IsFemale { get; private init; }

    public SaveRefId? Race { get; private init; }

    /// <summary>The second race the part states; the games' programs call it the original one.</summary>
    public SaveRefId? OriginalRace { get; private init; }

    public SaveRefId? Class { get; private init; }

    public IReadOnlyList<PluginSavedFaction>? Factions { get; private init; }

    /// <summary>
    ///     Three lists: in Skyrim the first holds spells and the third shouts. No save measured fills the second, and
    ///     none of Fallout 4 states the part.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<SaveRefId>>? SpellLists { get; private init; }

    /// <summary>Skyrim's 18 base skills in the record's order: One-Handed first, Enchanting last.</summary>
    public byte[]? BaseSkills { get; private init; }

    /// <summary>Whether the save states the face; the parts below are the whole face then.</summary>
    public bool HasFace { get; private init; }

    public SaveRefId? HairColor { get; private init; }

    /// <summary>The color of the beard in Fallout 4.</summary>
    public SaveRefId? FacialHairColor { get; private init; }

    /// <summary>The skin tint: red in the low byte.</summary>
    public uint? SkinTint { get; private init; }

    /// <summary>The texture set of the whole face, where one is set.</summary>
    public SaveRefId? FaceTexture { get; private init; }

    public IReadOnlyList<SaveRefId> HeadParts { get; private init; } = [];

    /// <summary>Skyrim's 19 face sliders in the order of the record's NAM9.</summary>
    public IReadOnlyList<float> FaceSliders { get; private init; } = [];

    /// <summary>Skyrim's face presets in the order of the record's NAMA; null where none is chosen.</summary>
    public IReadOnlyList<uint?> FacePresets { get; private init; } = [];

    /// <summary>The face sliders of Fallout 4.</summary>
    public IReadOnlyList<PluginSavedMorph> FaceMorphs { get; private init; } = [];

    /// <summary>The face regions of Fallout 4.</summary>
    public IReadOnlyList<PluginSavedFaceRegion> FaceRegions { get; private init; } = [];

    /// <summary>The tint layers of a Fallout 4 face: makeup, scars, dirt.</summary>
    public IReadOnlyList<PluginSavedTint> FaceTints { get; private init; } = [];

    /// <summary>The body of Fallout 4: how thin, muscular and heavy it is.</summary>
    public Vector3? BodyWeight { get; private init; }

    /// <summary>The sizes of the body's parts in Fallout 4, in the order of the record's MRSV.</summary>
    public IReadOnlyList<float> BodyRegions { get; private init; } = [];

    public SaveRefId? Outfit { get; private init; }

    public SaveRefId? SleepOutfit { get; private init; }

    /// <summary>How many bytes follow the last part; 0 for a whole record of its own.</summary>
    public int BytesLeft { get; private init; }

    internal static PluginSavedPerson Read(PluginSaveReader reader, uint flags, BethesdaGame game)
    {
        var person = game == BethesdaGame.Skyrim ? ReadSkyrim(reader, flags) : ReadFallout4(reader, flags);
        return person with { BytesLeft = reader.Left };
    }

    private static PluginSavedPerson ReadSkyrim(PluginSaveReader reader, uint flags)
    {
        var person = ReadStart(reader, flags, baseBytes: 24, aiBytes: 20);
        if ((flags & SkillsPart) != 0)
        {
            // The record's own DNAM, 52 bytes: the skills lead it.
            person = person with { BaseSkills = reader.Take(52)[..SkillCount].ToArray() };
        }

        person = ReadClassAndRace(reader, flags, person);
        if ((flags & FacePart) != 0)
        {
            person = ReadFaceColors(reader, person, hasFacialHairColor: false);
            person = person with { HeadParts = reader.List(item => item.Record()) };
            if (reader.Byte() != 0)
            {
                person = person with
                {
                    FaceSliders = reader.LongList(item => item.Single()),
                    FacePresets = reader.LongList<uint?>(item => item.UInt32() is var preset && preset != uint.MaxValue
                        ? preset
                        : null)
                };
            }
        }

        return ReadOutfits(reader, flags, ReadSex(reader, flags, person));
    }

    private static PluginSavedPerson ReadFallout4(PluginSaveReader reader, uint flags)
    {
        var person = ReadSex(reader, flags, ReadStart(reader, flags, baseBytes: 20, aiBytes: 24));
        if ((flags & SkillsPart) != 0)
        {
            reader.Take(8);
        }

        person = ReadClassAndRace(reader, flags, person);
        if ((flags & FacePart) != 0)
        {
            person = ReadFaceColors(reader, person, hasFacialHairColor: true);
            person = person with
            {
                HeadParts = reader.List(item => item.Record()),
                FaceMorphs = reader.Byte() != 0
                    ? reader.LongList(item => new PluginSavedMorph(item.UInt32(), item.Single()))
                    : [],
                FaceRegions = reader.LongList(item =>
                    new PluginSavedFaceRegion(item.UInt32(), item.List(9, value => value.Single()))),
                FaceTints = reader.LongList(item => new PluginSavedTint(item.UInt16(), item.Int32(), item.Single()))
            };
        }

        if ((flags & BodyPart) != 0)
        {
            person = person with { BodyRegions = reader.LongList(item => item.Single()), BodyWeight = reader.Vector() };
        }

        return ReadOutfits(reader, flags, person);
    }

    private static PluginSavedPerson ReadStart(PluginSaveReader reader, uint flags, int baseBytes, int aiBytes)
    {
        var person = new PluginSavedPerson();
        reader.Take(((flags & FormPart) != 0 ? 6 : 0) + ((flags & BasePart) != 0 ? baseBytes : 0));
        if ((flags & FactionsPart) != 0)
        {
            person = person with
            {
                Factions = reader.List(item => new PluginSavedFaction(item.Record(), (sbyte)item.Byte()))
            };
        }

        if ((flags & SpellsPart) != 0)
        {
            person = person with { SpellLists = reader.List(3, list => list.List(item => item.Record())) };
        }

        reader.Take((flags & AiPart) != 0 ? aiBytes : 0);
        return (flags & NamePart) != 0 ? person with { Name = reader.Text() } : person;
    }

    private static PluginSavedPerson ReadClassAndRace(PluginSaveReader reader, uint flags, PluginSavedPerson person)
    {
        if ((flags & ClassPart) != 0)
        {
            person = person with { Class = reader.Record() };
        }

        return (flags & RacePart) != 0
            ? person with { Race = reader.Record(), OriginalRace = reader.Record() }
            : person;
    }

    private static PluginSavedPerson ReadFaceColors(PluginSaveReader reader, PluginSavedPerson person,
        bool hasFacialHairColor)
    {
        person = person with { HasFace = true };
        if (reader.Byte() == 0)
        {
            return person;
        }

        return person with
        {
            HairColor = reader.Record(),
            FacialHairColor = hasFacialHairColor ? reader.Record() : null,
            SkinTint = reader.UInt32(),
            FaceTexture = reader.Record() is { IsNull: false } texture ? texture : null
        };
    }

    private static PluginSavedPerson ReadSex(PluginSaveReader reader, uint flags, PluginSavedPerson person) =>
        (flags & SexPart) != 0 ? person with { IsFemale = reader.Byte() != 0 } : person;

    private static PluginSavedPerson ReadOutfits(PluginSaveReader reader, uint flags, PluginSavedPerson person) =>
        person with
        {
            Outfit = (flags & OutfitPart) != 0 ? reader.Record() : null,
            SleepOutfit = (flags & SleepOutfitPart) != 0 ? reader.Record() : null
        };
}
