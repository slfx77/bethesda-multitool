using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>A 1995 QRC field reference, identified by its section and full decimal record key.</summary>
internal readonly record struct DaggerfallQbn1995Macro(string Token, int Section, uint Key)
{
    internal static bool TryRead(ReadOnlySpan<byte> bytes, out int length, out int section, out uint key)
    {
        length = 0;
        section = -1;
        key = 0;
        if (bytes.Length < 5 || !bytes.StartsWith("%z"u8) || bytes[3] is < (byte)'a' or > (byte)'z')
        {
            return false;
        }

        section = bytes[2] switch
        {
            (byte)'i' => 0,
            (byte)'n' => 3,
            (byte)'l' => 4,
            _ => -1
        };
        if (section < 0)
        {
            return false;
        }

        var end = 4;
        while (end < bytes.Length && bytes[end] is >= (byte)'0' and <= (byte)'9')
        {
            end++;
        }

        if (!uint.TryParse(bytes[4..end], NumberStyles.None, CultureInfo.InvariantCulture, out key))
        {
            return false;
        }

        length = end;
        return true;
    }

    internal static IEnumerable<(int MessageId, DaggerfallQbn1995Macro Macro)> Read(DaggerfallTextFile? text)
    {
        foreach (var record in text?.Records ?? [])
        {
            var raw = record.Raw;
            for (var i = 0; i < raw.Length;)
            {
                if (TryRead(raw.Span[i..], out var length, out var section, out var key))
                {
                    var token = Encoding.ASCII.GetString(raw.Span.Slice(i, length));
                    yield return (record.Id, new DaggerfallQbn1995Macro(token, section, key));
                    i += length;
                }
                else
                {
                    i += DaggerfallTextTokens.TakesArgument(raw.Span[i]) ? 2 : 1;
                }
            }
        }
    }
}
