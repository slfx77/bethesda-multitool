using BethesdaMultitool.Core.Formats.SaveGame.Plugin;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.SaveGame.Oblivion;

/// <summary>
///     Reads the values of an Oblivion save. Most record IDs are stored as a place in the save's list of IDs; a record
///     that the game made during play (FF......) is stored as its own ID.
/// </summary>
internal sealed class OblivionSaveReader(byte[] bytes, int position, int end, IReadOnlyList<uint> ids)
    : PluginSaveReader(bytes, position, end)
{
    private const uint FirstCreated = 0xFF000000;

    public static bool IsCreated(uint formId) => formId >= FirstCreated;

    /// <summary>A record's ID in the save's load order; 0 for none.</summary>
    public uint Id()
    {
        var stored = UInt32();
        return IsCreated(stored) ? stored
            : stored < ids.Count ? ids[(int)stored]
            : throw new InvalidDataException($"Record {stored} is not in the save's list of {ids.Count}.");
    }

    public List<uint> Ids() => ShortList(reader => reader.Id());

    /// <summary>A list behind a uint16 count.</summary>
    public List<T> ShortList<T>(Func<OblivionSaveReader, T> item) => List(UInt16(), _ => item(this));

    public float[] Singles(int count)
    {
        var values = new float[count];
        for (var index = 0; index < count; index++)
        {
            values[index] = Single();
        }

        return values;
    }

    /// <summary>Changes of actor values: the value's number and the amount.</summary>
    public List<(byte Value, float Amount)> Modifiers() => ShortList(reader => (reader.Byte(), reader.Single()));

    /// <summary>A uint8 length and Windows-1252 bytes; some texts count a final zero.</summary>
    public string ByteText() => EsmStringUtils.DecodeGameText(Take(Byte())).TrimEnd('\0');

    /// <summary>Data of another kind behind its uint16 length.</summary>
    public void SkipShortBlock() => Take(UInt16());

    /// <summary>The local variables of a script: their numbers, each with a number or a record, then one more entry.</summary>
    public void SkipScriptVariables()
    {
        const uint recordKind = 0xF;
        for (var left = UInt16(); left > 0; left--)
        {
            Take(UInt32() >> 28 == recordKind ? sizeof(uint) : sizeof(double));
        }

        if (Byte() != 0)
        {
            Take(sizeof(double));
        }
    }
}
