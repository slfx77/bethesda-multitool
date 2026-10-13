namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     The common-header fields of one Fallout 4 material file that <see cref="NifK6MaterialFiles" /> writes (the rest
///     of the 63 bytes are zero but for the z-write and z-test bytes, which are set).
/// </summary>
internal sealed record NifK6MaterialHeader
{
    /// <summary>Tile flags: bit 0 tiles U, bit 1 tiles V.</summary>
    public uint TileFlags { get; init; } = 3;

    /// <summary>UV offset.</summary>
    public (float U, float V) UvOffset { get; init; }

    /// <summary>UV scale.</summary>
    public (float U, float V) UvScale { get; init; } = (1f, 1f);

    /// <summary>Alpha (the opacity).</summary>
    public float Alpha { get; init; } = 1f;

    /// <summary>The blend enable byte.</summary>
    public bool Blend { get; init; }

    /// <summary>The source blend function (an AlphaFunction: 6 SRC_ALPHA).</summary>
    public uint SourceBlend { get; init; } = 6;

    /// <summary>The destination blend function (an AlphaFunction: 7 INV_SRC_ALPHA).</summary>
    public uint DestinationBlend { get; init; } = 7;

    /// <summary>The alpha-test threshold byte.</summary>
    public byte TestThreshold { get; init; } = 128;

    /// <summary>The alpha-test enable byte.</summary>
    public bool Test { get; init; }

    /// <summary>The two-sided byte.</summary>
    public bool TwoSided { get; init; }

    /// <summary>The environment-mapping enable byte (BGSM).</summary>
    public bool EnvironmentMapping { get; init; }

    /// <summary>The environment-mapping mask scale (BGSM).</summary>
    public float EnvironmentMaskScale { get; init; } = 1f;
}
