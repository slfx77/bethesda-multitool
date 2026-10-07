namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.Magic;

/// <summary>
///     Parsed Explosion (EXPL) record.
/// </summary>
public record ExplosionRecord : IReflectedEsmModel
{
    public uint FormId { get; init; }
    public string? EditorId { get; init; }
    public string? FullName { get; init; }

    /// <summary>Model path from MODL subrecord.</summary>
    public string? ModelPath { get; init; }

    /// <summary>Force from DATA.</summary>
    public float Force { get; init; }

    /// <summary>Damage from DATA.</summary>
    public float Damage { get; init; }

    /// <summary>Radius from DATA.</summary>
    public float Radius { get; init; }

    /// <summary>Light FormID from DATA.</summary>
    public uint Light { get; init; }

    /// <summary>Sound1 FormID from DATA.</summary>
    public uint Sound1 { get; init; }

    /// <summary>Flags from DATA.</summary>
    public uint Flags { get; init; }

    /// <summary>IS Radius from DATA (image space modifier radius).</summary>
    public float IsRadius { get; init; }

    /// <summary>Impact Data Set FormID from DATA.</summary>
    public uint ImpactDataSet { get; init; }

    /// <summary>Sound2 FormID from DATA.</summary>
    public uint Sound2 { get; init; }

    /// <summary>Enchantment/Object Effect FormID from EITM subrecord.</summary>
    public uint Enchantment { get; init; }

    /// <summary>Radiation level from DATA.</summary>
    public float RadiationLevel { get; init; }

    /// <summary>Radiation dissipation time from DATA.</summary>
    public float RadiationDissipationTime { get; init; }

    /// <summary>Radiation radius from DATA.</summary>
    public float RadiationRadius { get; init; }

    /// <summary>Sound attenuation level from DATA.</summary>
    public uint SoundLevel { get; init; }

    public long Offset { get; init; }
    public bool IsBigEndian { get; init; }
}
