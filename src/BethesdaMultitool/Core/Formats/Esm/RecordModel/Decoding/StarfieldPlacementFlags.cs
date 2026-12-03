namespace BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;

/// <summary>Starfield Creation Kit object placement defaults, dialog 521. The slope and water radios have
/// meaningful clear states. Three flags have no verified caption and retain their individual masks.</summary>
internal static class StarfieldPlacementFlags
{
    internal static DecodedNode Describe(DecodedNode field, byte flags)
    {
        var labels = new List<string>();
        if ((flags & 0x01) != 0)
        {
            labels.Add("Conform to slope");
        }
        if ((flags & 0x02) != 0)
        {
            labels.Add("0x02");
        }
        if ((flags & 0x04) != 0)
        {
            labels.Add("Rotate Z to slope");
        }
        labels.Add((flags & 0x08) != 0 ? "Min slope" : "Max slope");
        if ((flags & 0x10) != 0)
        {
            labels.Add("Place as marker");
        }
        labels.Add((flags & 0x20) != 0 ? "Outside water height" : "Inside water height");
        if ((flags & 0x40) != 0)
        {
            labels.Add("0x40");
        }
        if ((flags & 0x80) != 0)
        {
            labels.Add("0x80");
        }

        var meaning = string.Join(", ", labels);
        var hex = $"0x{flags:X2}";
        return field with { Value = $"{hex} [{meaning}]", CodeText = hex, CodeMeaning = meaning };
    }
}
