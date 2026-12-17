using System.Numerics;

namespace BethesdaMultitool.Core.Formats.SaveGame.Oblivion;

/// <summary>Where a reference stands, as its changed record begins.</summary>
/// <param name="WorldOrCell">The interior cell or the worldspace; 0 when the save names none.</param>
/// <param name="Position">Where it stands, or null when only its cell changed.</param>
/// <param name="Rotation">Its turn around the three axes, in radians.</param>
/// <param name="Base">What a reference made during play shows; 0 for a spell and for one that a plugin holds.</param>
internal sealed record OblivionPlace(uint WorldOrCell, Vector3? Position, Vector3? Rotation, uint Base)
{
    private const uint CreatedFlag = 1 << 1;
    private const uint MovedFlags = 0xC;
    private const uint RawCellFlag = 1 << 11;
    private const uint CellFlag = 1 << 23;
    private const uint StartFlag = 1u << 31;

    /// <summary>Plain for everything that a plugin holds.</summary>
    public OblivionObjectKind Kind { get; init; }

    /// <summary>The shape of a spell in flight; the game files it where other objects name what they show.</summary>
    public OblivionSpellShape Shape { get; init; }

    /// <summary>The place in front of a changed reference, or null when its flags announce none.</summary>
    public static OblivionPlace? Read(OblivionSaveReader reader, uint flags)
    {
        if ((flags & CreatedFlag) != 0)
        {
            var kind = (OblivionObjectKind)reader.UInt32();
            var shown = reader.Id();
            var isSpell = kind == OblivionObjectKind.Spell;
            return new OblivionPlace(reader.Id(), reader.Vector(), reader.Vector(), isSpell ? 0 : shown)
            {
                Kind = kind,
                Shape = isSpell ? (OblivionSpellShape)shown : default
            };
        }

        if ((flags & MovedFlags) != 0)
        {
            if ((flags & StartFlag) != 0)
            {
                // Where it stood at first; where it stands now follows.
                reader.Id();
                reader.Vector();
            }

            return new OblivionPlace(reader.Id(), reader.Vector(), reader.Vector(), 0);
        }

        return (flags & CellFlag) == 0
            ? null
            : new OblivionPlace((flags & RawCellFlag) != 0 ? reader.UInt32() : reader.Id(), null, null, 0);
    }
}

/// <summary>What the game made a reference as.</summary>
internal enum OblivionObjectKind : uint
{
    Plain,

    /// <summary>An arrow that flies, or that still sticks where it hit.</summary>
    Arrow,

    Spell,

    /// <summary>A plain object that stays for good.</summary>
    Persistent
}

/// <summary>How a spell flies.</summary>
internal enum OblivionSpellShape : uint
{
    Ball,
    Bolt,
    Spray,
    Fog
}
