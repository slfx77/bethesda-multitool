using BethesdaMultitool.Core.Formats.SaveGame.Models;

namespace BethesdaMultitool.Core.Formats.SaveGame.Export;

/// <summary>Counts how far a save's changed records were read. Every record is in exactly one of the counts.</summary>
internal sealed class SaveDecodeCoverage
{
    /// <summary>Records read to their last byte.</summary>
    internal int Full { get; private set; }

    /// <summary>Records read in part.</summary>
    internal int Partial { get; private set; }

    /// <summary>Records of a known type of which nothing could be read.</summary>
    internal int Failed { get; private set; }

    /// <summary>Records whose whole change is in their flags: they have no data to read.</summary>
    internal int NoData { get; private set; }

    /// <summary>Records of a type without a reader.</summary>
    internal int Unsupported { get; private set; }

    internal long TotalBytes { get; private set; }

    internal long DecodedBytes { get; private set; }

    internal int Total => Full + Partial + Failed + NoData + Unsupported;

    internal string Percent => TotalBytes > 0 ? $"{100.0 * DecodedBytes / TotalBytes:F1}%" : "N/A";

    /// <summary>The word for one record in the changed records table.</summary>
    internal static string Status(ChangedForm form, DecodedFormData? decoded) => decoded switch
    {
        _ when form.Data.Length == 0 => "NoData",
        null => "NotDecoded",
        { FullyDecoded: true } => "Full",
        { BytesConsumed: > 0 } => "Partial",
        _ => "Failed"
    };

    internal void Add(ChangedForm form, DecodedFormData? decoded)
    {
        TotalBytes += form.Data.Length;
        DecodedBytes += decoded?.BytesConsumed ?? 0;
        switch (Status(form, decoded))
        {
            case "NoData":
                NoData++;
                break;
            case "NotDecoded":
                Unsupported++;
                break;
            case "Full":
                Full++;
                break;
            case "Partial":
                Partial++;
                break;
            default:
                Failed++;
                break;
        }
    }
}
