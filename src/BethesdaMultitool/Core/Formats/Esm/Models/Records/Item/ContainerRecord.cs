namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.Item;

/// <summary>
///     Parsed Container record.
/// </summary>
public record ContainerRecord : IReflectedEsmModel
{
    /// <summary>FormID of the container record.</summary>
    public uint FormId { get; init; }

    /// <summary>Editor ID.</summary>
    public string? EditorId { get; init; }

    /// <summary>Display name.</summary>
    public string? FullName { get; init; }

    /// <summary>Container flags.</summary>
    public byte Flags { get; init; }

    /// <summary>Container weight from DATA subrecord (PDB TESWeightForm.fWeight).</summary>
    public float Weight { get; init; }

    /// <summary>Whether this container respawns.</summary>
    public bool Respawns => (Flags & 0x02) != 0;

    /// <summary>Contents of the container.</summary>
    public List<InventoryItem> Contents { get; init; } = [];

    /// <summary>Model path.</summary>
    public string? ModelPath { get; init; }

    /// <summary>Texture hash data from MODT subrecord (opaque bytes — engine validates).</summary>
    public byte[]? TextureHashData { get; init; }

    /// <summary>Script FormID.</summary>
    public uint? Script { get; init; }

    /// <summary>Open sound FormID (SNAM subrecord).</summary>
    public uint? OpenSoundFormId { get; init; }

    /// <summary>Open-sound-loop FormID (QNAM subrecord).</summary>
    public uint? OpenSoundLoopFormId { get; init; }

    /// <summary>Close sound FormID (RNAM subrecord).</summary>
    public uint? CloseSoundFormId { get; init; }

    /// <summary>Object bounds (OBND subrecord, 12 bytes int16[6]).</summary>
    public ObjectBounds? Bounds { get; init; }

    /// <summary>Offset in the dump where this record was found.</summary>
    public long Offset { get; init; }

    /// <summary>Whether the record was detected as big-endian (Xbox 360).</summary>
    public bool IsBigEndian { get; init; }
}
