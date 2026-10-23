namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.World;

/// <summary>
///     What TESWaterForm::Load leaves in the engine's 196-byte WaterShaderData after it reads one of the two
///     FO3/FNV WATR visual-data forms older than the 196-byte DNAM. The reader keeps the stored fields in
///     <see cref="WaterRecord.VisualProperties" /> and names the form under <see cref="FormKey" />. The drawn
///     water (<see cref="WaterAppearance.FromVisualProperties" />) and a converted 196-byte DNAM take
///     <see cref="WithEngineLoadValues" />, a copy with the engine's values written in; the stored dictionary
///     is never changed. A 196-byte DNAM, every other game's reader and a runtime (DMP) image of the loaded
///     struct carry no form key, so the rule leaves them exactly as they are.
/// </summary>
/// <remarks>
///     <para>
///         Engine source: TESWaterForm::Load in the FNV Xbox 360 MemDebug build of 2010-8-22
///         (tools/GhidraProject/water_rendering_decompiled.txt:5378-5514, helper names from that build's PDB);
///         WaterShaderData's field names and offsets from Core/Formats/Esm/Runtime/pdb_layouts.json.
///     </para>
///     <para>
///         186-byte DATA, Read (lines 5422-5444, disassembly 0x823BCA14..0x823BCA5C): a DATA whose size is
///         not TESForm::GetDataSizeAdded (the 2-byte damage) goes through TESForm::LoadData into
///         WaterShaderData, then the engine stores 100.0 into fHeightUVScale0..2 (+172, +176, +180), 1.0, 0.5
///         and 0.25 into fAmplitude0..2 (+184, +188, +192) and calls TESAttackDamageForm::SetAttackDamage(0).
///         The Xbox 360 twin of every retail legacy DATA record stores exactly these values (Measured).
///     </para>
///     <para>
///         184-byte DNAM, Inferred: the DNAM branch (lines 5460-5465) reads the chunk into WaterShaderData
///         with a 196-byte cap (TESFile::GetChunkData, Read), so fAmplitude0..2 keep the values they held
///         before; the record's Xbox 360 twins store 0, 0, 0 there (Measured), which this rule uses. Its UV
///         scales are the stored ones.
///     </para>
///     <para>
///         Fallout 3 shares the rule, which is Read in FNV's Load only: for Fallout 3 it is Inferred from it and
///         Measured in Fallout 3's Xbox 360 twins (the 11 legacy DATA twins store 100, 100, 100, 1.0, 0.5, 0.25,
///         LamplightWater's twin 100, 100, 100, 0, 0, 0). No Fallout 3 decompile of TESWaterForm::Load is in the
///         repo.
///     </para>
/// </remarks>
internal static class ClassicWaterLoadRule
{
    /// <summary>The VisualProperties key naming the stored form. A 196-byte DNAM carries none.</summary>
    internal const string FormKey = "ClassicVisualDataForm";

    /// <summary>The legacy 186-byte DATA: the DNAM's first 184 bytes, then the U16 'Damage (Old Format)'.</summary>
    internal const string LegacyData186 = "DATA186";

    /// <summary>The 184-byte DNAM: the 196-byte DNAM without its three Noise Layer Amplitude Scales.</summary>
    internal const string Dnam184 = "DNAM184";

    // fHeightUVScale0..2 after the DATA branch (Read).
    private const float LegacyDataUvScale = 100f;

    private static readonly string[] UvScaleKeys =
        ["NoiseLayer1UVScale", "NoiseLayer2UVScale", "NoiseLayer3UVScale"];

    private static readonly string[] AmplitudeKeys =
        ["NoiseLayer1AmpScale", "NoiseLayer2AmpScale", "NoiseLayer3AmpScale"];

    // fAmplitude0..2 after the DATA branch (Read).
    private static readonly float[] LegacyDataAmplitudes = [1f, 0.5f, 0.25f];

    // fAmplitude0..2 after a 184-byte DNAM (Inferred; the Xbox 360 twins store these, Measured).
    private static readonly float[] ShortDnamAmplitudes = [0f, 0f, 0f];

    /// <summary>
    ///     The stored form a dictionary names; null for a 196-byte DNAM, another game or a runtime image.
    /// </summary>
    internal static string? FormOf(IReadOnlyDictionary<string, object?>? properties)
    {
        return properties is not null && properties.TryGetValue(FormKey, out var form) ? form as string : null;
    }

    /// <summary>
    ///     The dictionary as TESWaterForm::Load leaves the record: <paramref name="properties" /> itself when it
    ///     names no older form, else a copy with the engine's UV scales (186-byte DATA only) and amplitude scales
    ///     written in.
    /// </summary>
    internal static IReadOnlyDictionary<string, object?> WithEngineLoadValues(
        IReadOnlyDictionary<string, object?> properties)
    {
        var form = FormOf(properties);
        if (form is not (LegacyData186 or Dnam184))
        {
            return properties;
        }

        var loaded = new Dictionary<string, object?>(properties);
        var legacyData = form == LegacyData186;
        var amplitudes = legacyData ? LegacyDataAmplitudes : ShortDnamAmplitudes;
        for (var layer = 0; layer < AmplitudeKeys.Length; layer++)
        {
            loaded[AmplitudeKeys[layer]] = amplitudes[layer];
            if (legacyData)
            {
                loaded[UvScaleKeys[layer]] = LegacyDataUvScale;
            }
        }

        return loaded;
    }

    /// <summary>
    ///     The damage a record holds once loaded: 0 when its visual data came from the 186-byte DATA, whose branch
    ///     ends in SetAttackDamage(0) (Read), else the stored 2-byte DATA damage. That the zero comes last is
    ///     Inferred from xEdit's subrecord order, which puts the 2-byte damage DATA before the visual data.
    /// </summary>
    internal static ushort EngineDamage(ushort storedDamage, IReadOnlyDictionary<string, object?>? properties)
    {
        if (FormOf(properties) == LegacyData186)
        {
            return 0;
        }

        return storedDamage;
    }
}
