using System.Text;
using BethesdaMultitool.Core.Formats.SaveGame.Plugin;

namespace BethesdaMultitool.Core.Formats.SaveGame.Unreal;

/// <summary>
///     One named value of an Unreal Engine 5.3 save: what its tag says, and where its data lies. The tag is the name, the
///     type, the data's length and place in a fixed array (int32 each), what the type adds (an array's item type, a
///     map's two types, a structure's name and GUID, a switch's value), and a byte that announces a GUID.
/// </summary>
/// <param name="Name">The property's name in the game's program.</param>
/// <param name="Type">Its type, such as <c>IntProperty</c>.</param>
/// <param name="Inner">The type of an array's items, a map's keys or an enumeration, or a structure's name.</param>
/// <param name="Bytes">The bytes that hold the data.</param>
/// <param name="Start">Where the data begins in <paramref name="Bytes" />.</param>
/// <param name="Length">How long the data is.</param>
internal sealed record UnrealProperty(string Name, string Type, string? Inner, byte[] Bytes, int Start, int Length)
{
    private const int GuidLength = 16;

    /// <summary>Reads the properties up to the name <c>None</c> that ends them.</summary>
    public static Dictionary<string, UnrealProperty> ReadAll(byte[] bytes, PluginSaveReader reader)
    {
        var properties = new Dictionary<string, UnrealProperty>();
        while (ReadText(reader) is var name && name != "None")
        {
            var type = ReadText(reader);
            var (length, _) = (reader.Int32(), reader.Int32());
            string? inner = null;
            switch (type)
            {
                case "ArrayProperty" or "SetProperty" or "EnumProperty" or "ByteProperty":
                    inner = ReadText(reader);
                    break;
                case "MapProperty":
                    (inner, _) = (ReadText(reader), ReadText(reader));
                    break;
                case "StructProperty":
                    inner = ReadText(reader);
                    reader.Take(GuidLength);
                    break;
                case "BoolProperty":
                    reader.Byte();
                    break;
            }

            if (reader.Byte() != 0)
            {
                reader.Take(GuidLength);
            }

            properties[name] = new UnrealProperty(name, type, inner, bytes, reader.Position, length);
            reader.Take(length);
        }

        return properties;
    }

    /// <summary>An int32 length that counts the final zero, then Latin-1 bytes, or UTF-16 when it is negative.</summary>
    public static string ReadText(PluginSaveReader reader)
    {
        var length = reader.Int32();
        return length switch
        {
            0 => "",
            > 0 => Encoding.Latin1.GetString(reader.Take(length)[..^1]),
            _ => Encoding.Unicode.GetString(reader.Take(-2L * length)[..^2])
        };
    }

    /// <summary>The values inside a structure.</summary>
    public Dictionary<string, UnrealProperty> ReadFields() => ReadAll(Bytes, Open());

    /// <summary>The structures of an array, one after the other.</summary>
    public List<Dictionary<string, UnrealProperty>> ReadItems()
    {
        var reader = Open();
        var count = reader.Int32();
        if (count > 0)
        {
            // The items share one tag: name, type, length, place, the structure's name, its GUID and a byte.
            (_, _, _, _, _) = (ReadText(reader), ReadText(reader), reader.Int32(), reader.Int32(), ReadText(reader));
            reader.Take(GuidLength + 1);
        }

        return reader.List(count, _ => ReadAll(Bytes, reader));
    }

    /// <summary>The entries of a map. An entry is at least as long as one byte; none may have been removed.</summary>
    public Dictionary<string, T> ReadMap<T>(Func<PluginSaveReader, T> value)
    {
        var reader = Open();
        if (reader.Int32() != 0)
        {
            throw new InvalidDataException($"The map {Name} lists removed entries.");
        }

        var map = new Dictionary<string, T>();
        foreach (var (key, item) in reader.List(reader.Int32(), entry => (ReadText(entry), value(entry))))
        {
            map[key] = item;
        }

        return map;
    }

    public string ReadText() => ReadText(Open());

    /// <summary>The bytes of a byte array, behind their number.</summary>
    public PluginSaveReader OpenBytes()
    {
        var reader = Open();
        var count = reader.Int32();
        return count == reader.Left
            ? reader
            : throw new InvalidDataException($"{Name} states {count} bytes and holds {reader.Left}.");
    }

    public PluginSaveReader Open() => new(Bytes, Start, Start + Length);
}
