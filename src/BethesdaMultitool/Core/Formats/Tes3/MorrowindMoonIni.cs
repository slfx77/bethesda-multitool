using System.Buffers.Text;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>The half-widths of Morrowind's moon quads in local units, before projection on the 512-unit arm.</summary>
internal static class MorrowindMoonIni
{
    internal const float DefaultMasserSize = 150f;
    internal const float DefaultSecundaSize = 50f;

    internal static (float Masser, float Secunda) Read(string? ini)
    {
        if (ini is null || !MorrowindWeatherIni.ParseSections(ini).TryGetValue("Moons", out var entries))
        {
            return (DefaultMasserSize, DefaultSecundaSize);
        }

        var moons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in entries)
        {
            moons.TryAdd(name, value);
        }
        return (ReadSize("Masser Size", DefaultMasserSize), ReadSize("Secunda Size", DefaultSecundaSize));

        float ReadSize(string key, float missing)
        {
            if (!moons.TryGetValue(key, out var text))
            {
                return missing;
            }

            // The native reader converts the leading numeric text with atof.
            return Utf8Parser.TryParse(Encoding.UTF8.GetBytes(text.Trim().Trim('"')), out double value, out _)
                ? (float)value : 0f;
        }
    }
}
