using System.Numerics;

namespace BethesdaMultitool.Core.Formats.SaveGame.Oblivion;

/// <summary>Where a reference stands, as its changed record begins.</summary>
/// <param name="WorldOrCell">The interior cell or the worldspace; 0 when the save names none.</param>
/// <param name="Position">Where it stands, or null when only its cell changed.</param>
/// <param name="Rotation">Its turn around the three axes, in radians.</param>
/// <param name="Base">What a reference made during play shows; 0 for one that a plugin holds.</param>
internal sealed record OblivionPlace(uint WorldOrCell, Vector3? Position, Vector3? Rotation, uint Base)
{
    private const uint CreatedFlag = 1 << 1;
    private const uint MovedFlags = 0xC;
    private const uint RawCellFlag = 1 << 11;
    private const uint CellFlag = 1 << 23;
    private const uint StartFlag = 1u << 31;

    /// <summary>The place in front of a changed reference, or null when its flags announce none.</summary>
    public static OblivionPlace? Read(OblivionSaveReader reader, uint flags)
    {
        if ((flags & CreatedFlag) != 0)
        {
            // The kind of object: 0 plain, 1 an arrow, 2 a spell in flight, 3 one that stays for good.
            reader.UInt32();
            var shown = reader.Id();
            return new OblivionPlace(reader.Id(), reader.Vector(), reader.Vector(), shown);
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
