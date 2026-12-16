using System.Globalization;
using BethesdaMultitool.Core.Formats.SaveGame.Models;

namespace BethesdaMultitool.Core.Formats.SaveGame.Reading;

/// <summary>
///     Fields that the game writes one after another, each followed by a pipe byte. A layout lists "NAME:kind" pairs;
///     the kinds are b (byte), h (16 bits), n (32-bit number), x (32 bits shown in hex), f (float), v (three floats),
///     s (six bytes in one piece) and r (record).
/// </summary>
internal sealed class FieldLayout
{
    private readonly (string Name, char Kind)[] _fields;

    internal FieldLayout(string prefix, string fields) =>
        _fields =
        [
            .. fields.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Select(field => (prefix + field[..^2], field[^1]))
        ];

    /// <summary>Reads every field, up to the end of the data.</summary>
    internal void Read(ref FormDataReader r, DecodedFormData result)
    {
        foreach (var (name, kind) in _fields)
        {
            var start = r.Position;
            if (ReadValue(ref r, kind) is not { } value)
            {
                return;
            }

            result.Fields.Add(new DecodedField
            {
                Name = name,
                Value = value,
                DisplayValue = Describe(value),
                DataOffset = start,
                DataLength = r.Position - start
            });
        }
    }

    /// <summary>
    ///     Reads a counted list whose entries all have the same kinds of fields. With
    ///     <paramref name="kindsOfTypeOne" />, an entry whose first byte is 1 has those instead.
    /// </summary>
    internal static void ReadList(ref FormDataReader r, DecodedFormData result, string name, string kinds,
        string? kindsOfTypeOne = null)
    {
        if (!r.HasData(1))
        {
            return;
        }

        var start = r.Position;
        var count = r.ReadVsval();
        r.TrySkipPipe();
        var entries = new List<DecodedField>();
        for (uint i = 0; i < count && r.HasData(1); i++)
        {
            entries.Add(ReadEntry(ref r, $"[{i}]",
                kindsOfTypeOne != null && r.PeekByte() == 1 ? kindsOfTypeOne : kinds));
        }

        result.Fields.Add(new DecodedField
        {
            Name = name,
            DisplayValue = $"{count} entries",
            DataOffset = start,
            DataLength = r.Position - start,
            Children = entries
        });
    }

    private static DecodedField ReadEntry(ref FormDataReader r, string name, string kinds)
    {
        var start = r.Position;
        var values = new List<object>(kinds.Length);
        foreach (var kind in kinds)
        {
            if (ReadValue(ref r, kind) is { } value)
            {
                values.Add(value);
            }
        }

        return new DecodedField
        {
            Name = name,
            Value = new SavedListEntry(values),
            DisplayValue = string.Join(", ", values.Select(Describe)),
            DataOffset = start,
            DataLength = r.Position - start
        };
    }

    private static object? ReadValue(ref FormDataReader r, char kind)
    {
        var size = kind switch { 'b' => 1, 'h' => 2, 'r' => 3, 's' => 6, 'v' => 12, _ => 4 };
        if (!r.HasData(size))
        {
            return null;
        }

        object value = kind switch
        {
            'b' => r.ReadByte(),
            'h' => r.ReadUInt16(),
            'r' => r.ReadRefId(),
            's' => r.ReadBytes(size),
            'v' => new[] { r.ReadFloat(), r.ReadFloat(), r.ReadFloat() },
            'f' => r.ReadFloat(),
            'x' => r.ReadUInt32(),
            _ => r.ReadInt32()
        };
        r.TrySkipPipe();
        return value;
    }

    private static string Describe(object value) => value switch
    {
        uint bits => $"0x{bits:X8}",
        float number => FormFieldWriter.FormatFloat(number),
        byte[] bytes => string.Join(' ', bytes),
        float[] numbers => $"({string.Join(", ", numbers.Select(FormFieldWriter.FormatFloat))})",
        IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? ""
    };
}
