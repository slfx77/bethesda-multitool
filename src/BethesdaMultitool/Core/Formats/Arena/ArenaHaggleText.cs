using System.Text;
using BethesdaMultitool.Core.Formats.Classic;

namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>The one-based file selector at ACD.EXE v1.07 1194:807D.</summary>
internal enum ArenaHaggleKind
{
    Equip = 1,
    MagesGuild = 2,
    Tavern = 3,
    Selling = 4,
    Artifact1 = 5,
    Artifact2 = 6
}

/// <summary>
///     One shop or artifact-informant table in storage order. ACD.EXE v1.07 loads the entire file at
///     1194:8665 and locates a row by skipping NUL-terminated strings at 1194:5585.
/// </summary>
internal sealed class ArenaHaggleText
{
    public const int SituationCount = 5;
    public const int BandCount = 5;
    public const int VariantCount = 3;
    public const int ArtifactCount = 16;
    private const int RowScanBytes = 3000;

    private static readonly Encoding DosText = CodePagesEncodingProvider.Instance.GetEncoding(437)
        ?? throw new NotSupportedException("The DOS code page 437 is unavailable.");

    private ArenaHaggleText(ArenaHaggleKind kind, string[] lines)
    {
        Kind = kind;
        Lines = Array.AsReadOnly(lines);
    }

    public ArenaHaggleKind Kind { get; }
    public bool IsInformant => Kind is ArenaHaggleKind.Artifact1 or ArenaHaggleKind.Artifact2;

    /// <summary>Decoded DOS text including its authored whitespace, percent codes and placeholder strings.</summary>
    public IReadOnlyList<string> Lines { get; }

    public static string FileNameFor(ArenaHaggleKind kind) => kind switch
    {
        ArenaHaggleKind.Equip => "EQUIP.DAT",
        ArenaHaggleKind.MagesGuild => "MUGUILD.DAT",
        ArenaHaggleKind.Tavern => "TAVERN.DAT",
        ArenaHaggleKind.Selling => "SELLING.DAT",
        ArenaHaggleKind.Artifact1 => "ARTFACT1.DAT",
        ArenaHaggleKind.Artifact2 => "ARTFACT2.DAT",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown Arena haggle file selector.")
    };

    /// <summary>Reads exactly 75 shop rows or 240 informant rows, each including its terminating NUL.</summary>
    public static ArenaHaggleText Parse(ArenaHaggleKind kind, ReadOnlySpan<byte> data)
    {
        var name = FileNameFor(kind);
        var count = kind is ArenaHaggleKind.Artifact1 or ArenaHaggleKind.Artifact2
            ? ArtifactCount * SituationCount * VariantCount
            : SituationCount * BandCount * VariantCount;
        if (data.IsEmpty || data[^1] != 0)
        {
            throw new InvalidDataException($"{name} is missing its final NUL.");
        }

        var lines = new string[count];
        for (var i = 0; i < count; i++)
        {
            if (data.IsEmpty)
            {
                throw new InvalidDataException($"{name} ends after {i} rows. It requires {count}.");
            }

            // Each skip at 1194:5591 scans at most 3,000 bytes, including the terminator.
            // The final row is reached after the last skip, so this scan limit does not apply to it.
            var scan = i == count - 1 ? data : data[..Math.Min(data.Length, RowScanBytes)];
            var length = scan.IndexOf((byte)0);
            if (length < 0)
            {
                throw new InvalidDataException($"{name} row {i} has no NUL within {RowScanBytes} bytes.");
            }

            lines[i] = DosText.GetString(data[..length]);
            data = data[(length + 1)..];
        }

        if (!data.IsEmpty)
        {
            throw new InvalidDataException($"{name} contains {data.Length} extra bytes after its {count} rows.");
        }

        return new ArenaHaggleText(kind, lines);
    }

    /// <summary>
    ///     Merchant byte [13CA] at 1194:8432. Values 1..100 select bands 0..4. Zero underflows to
    ///     0xFF (the low byte of 0xFF times 3 is 253) and values above 100 spill past a
    ///     situation's five bands. <see cref="ShopLine" />
    ///     addresses only the five bands actually stored in each situation.
    /// </summary>
    public static byte BandOf(byte merchantValue) =>
        merchantValue == 0 ? byte.MaxValue : (byte)((merchantValue - 1) / 20);

    /// <summary>A shop response at the coordinates used at 1194:8432..8465.</summary>
    public string ShopLine(int situation, int band, int variant)
    {
        if (IsInformant)
        {
            throw new InvalidOperationException($"{FileNameFor(Kind)} holds artifact informant rows.");
        }

        CheckCoordinate(situation, SituationCount, nameof(situation));
        CheckCoordinate(band, BandCount, nameof(band));
        CheckCoordinate(variant, VariantCount, nameof(variant));
        return Lines[(situation * BandCount + band) * VariantCount + variant];
    }

    /// <summary>A reachable informant response. At 1194:8421 the deal situation skips the variant roll.</summary>
    public string InformantLine(int artifact, int situation, int variant)
    {
        var line = StoredInformantLine(artifact, situation, variant);
        if (situation == 1 && variant != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(variant), variant, "The deal situation selects variant 0.");
        }

        return line;
    }

    /// <summary>One stored informant slot, including the two unused variants in each artifact's deal situation.</summary>
    public string StoredInformantLine(int artifact, int situation, int variant)
    {
        if (!IsInformant)
        {
            throw new InvalidOperationException($"{FileNameFor(Kind)} holds shop rows.");
        }

        CheckCoordinate(artifact, ArtifactCount, nameof(artifact));
        CheckCoordinate(situation, SituationCount, nameof(situation));
        CheckCoordinate(variant, VariantCount, nameof(variant));
        return Lines[(artifact * SituationCount + situation) * VariantCount + variant];
    }

    /// <summary>The authored percent codes in first-use order, using the same lexical rule as the ATPL view.</summary>
    public static IReadOnlyList<string> Codes(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return ArenaRecordViews.TemplateCodes([text]);
    }

    private static void CheckCoordinate(int value, int count, string name)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value, name);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(value, count, name);
    }
}
