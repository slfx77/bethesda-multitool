namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>
///     Scanned RACE record data.
/// </summary>
internal sealed class RaceScanEntry
{
    public string? EditorId { get; init; }
    public string? MaleSkeletonModelPath { get; init; }
    public string? FemaleSkeletonModelPath { get; init; }
    /// <summary>The authored Skyrim, Fallout 4 or 76 NAM3/MNAM/MODL animation project, independent of ANAM skeletal geometry.</summary>
    public string? MaleBehaviorProjectPath { get; init; }
    /// <summary>The authored Skyrim, Fallout 4 or 76 NAM3/FNAM/MODL animation project, independent of ANAM skeletal geometry.</summary>
    public string? FemaleBehaviorProjectPath { get; init; }
    /// <summary>
    ///     Fallout 4 and 76: whether every person of the race animates as a man (DATA offset 88, flag 0x200;
    ///     TESRace::QIsUngendered, read by Actor::GetAnimationSex), such as a robot's.
    /// </summary>
    public bool UngenderedAnimations { get; init; }
    /// <summary>Malformed or ambiguous authored project fields; never geometry preparation failures.</summary>
    public IReadOnlyList<string> BehaviorProjectIssues { get; init; } = [];
    public uint? SkinFormId { get; init; }

    /// <summary>Fallout 4 and Skyrim: the race whose clothes this one wears where an armature does not name it (RNAM).</summary>
    public uint? ArmorRaceFormId { get; init; }

    /// <summary>Fallout 4 and 76: the race whose subgraph table this one uses when it has none of its own (SRAC).</summary>
    public uint? SubgraphTemplateRaceFormId { get; init; }

    /// <summary>Fallout 4 and 76: the race's own subgraph table, in record order.</summary>
    public IReadOnlyList<FalloutSubgraph> Subgraphs { get; init; } = [];

    /// <summary>Fallout 4 and 76: what was incomplete in the subgraph table; it never refuses a person.</summary>
    public IReadOnlyList<string> SubgraphIssues { get; init; } = [];

    /// <summary>Fallout 4 and 76: the keywords every member of the race carries (KWDA).</summary>
    public IReadOnlyList<uint> KeywordFormIds { get; init; } = [];

    /// <summary>Skyrim: the spells and abilities of everyone of the race (SPLO).</summary>
    public IReadOnlyList<uint> AbilityFormIds { get; init; } = [];
    /// <summary>Fallout 4: the hair color of a person whose record names none, for men and women (HCLF).</summary>
    public uint? MaleHairColorFormId { get; init; }
    public uint? FemaleHairColorFormId { get; init; }
    public IReadOnlyList<RaceHeadPartReference> MaleHeadParts { get; init; } = [];
    public IReadOnlyList<RaceHeadPartReference> FemaleHeadParts { get; init; } = [];
    public bool HasMalformedHeadPartReferences { get; init; }
    public uint? OlderRaceFormId { get; init; }
    public uint? YoungerRaceFormId { get; init; }
    public uint? DefaultEyesFormId { get; init; }
    public string? MaleHeadModelPath { get; init; }
    public string? FemaleHeadModelPath { get; init; }
    public string? MaleHeadTexturePath { get; init; }
    public string? FemaleHeadTexturePath { get; init; }
    public string? MaleEarModelPath { get; init; }
    public string? FemaleEarModelPath { get; init; }
    public string? MaleEarTexturePath { get; init; }
    public string? FemaleEarTexturePath { get; init; }
    public string? MaleMouthModelPath { get; init; }
    public string? FemaleMouthModelPath { get; init; }
    public string? MaleLowerTeethModelPath { get; init; }
    public string? FemaleLowerTeethModelPath { get; init; }
    public string? MaleUpperTeethModelPath { get; init; }
    public string? FemaleUpperTeethModelPath { get; init; }
    public string? MaleTongueModelPath { get; init; }
    public string? FemaleTongueModelPath { get; init; }

    // Fallout 3 and New Vegas RACE ICON of head parts 2 to 5 (mouth, lower teeth, upper teeth, tongue), the record
    // spelling without the textures\ root. The engine textures each part from it and skips a part whose ICON is empty.

    /// <summary>The male mouth texture, RACE head part INDX 2 ICON (Fallout 3 and New Vegas).</summary>
    public string? MaleMouthTexturePath { get; init; }

    /// <summary>The female mouth texture, RACE head part INDX 2 ICON (Fallout 3 and New Vegas).</summary>
    public string? FemaleMouthTexturePath { get; init; }

    /// <summary>The male lower teeth texture, RACE head part INDX 3 ICON (Fallout 3 and New Vegas).</summary>
    public string? MaleLowerTeethTexturePath { get; init; }

    /// <summary>The female lower teeth texture, RACE head part INDX 3 ICON (Fallout 3 and New Vegas).</summary>
    public string? FemaleLowerTeethTexturePath { get; init; }

    /// <summary>The male upper teeth texture, RACE head part INDX 4 ICON (Fallout 3 and New Vegas).</summary>
    public string? MaleUpperTeethTexturePath { get; init; }

    /// <summary>The female upper teeth texture, RACE head part INDX 4 ICON (Fallout 3 and New Vegas).</summary>
    public string? FemaleUpperTeethTexturePath { get; init; }

    /// <summary>The male tongue texture, RACE head part INDX 5 ICON (Fallout 3 and New Vegas).</summary>
    public string? MaleTongueTexturePath { get; init; }

    /// <summary>The female tongue texture, RACE head part INDX 5 ICON (Fallout 3 and New Vegas).</summary>
    public string? FemaleTongueTexturePath { get; init; }

    /// <summary>Fallout 4 and 76: the slots at which headwear hides the head, the hair and the beard (DATA).</summary>
    public Fallout4HeadSlots? Fallout4HeadSlots { get; init; }

    /// <summary>
    ///     Fallout 4 and 76: whether the race's people have a baked FaceGen head (DATA flag 0x2). The game loads none
    ///     for a race without it, such as a dog or a deathclaw (QueuedCharacter::QueueModels, TESRace::GetFaceGenHead).
    ///     Null when DATA does not hold the flags.
    /// </summary>
    public bool? FaceGenHead { get; init; }

    /// <summary>Skyrim: the slots at which headwear hides the head and the hair (DATA).</summary>
    public SkyrimHeadSlots? SkyrimHeadSlots { get; init; }

    public string? MaleEyeLeftModelPath { get; init; }
    public string? FemaleEyeLeftModelPath { get; init; }
    public string? MaleEyeRightModelPath { get; init; }
    public string? FemaleEyeRightModelPath { get; init; }
    public float[]? MaleFaceGenSymmetric { get; init; }
    public float[]? FemaleFaceGenSymmetric { get; init; }
    public float[]? MaleFaceGenAsymmetric { get; init; }
    public float[]? FemaleFaceGenAsymmetric { get; init; }
    public float[]? MaleFaceGenTexture { get; init; }

    public float[]? FemaleFaceGenTexture { get; init; }

    // Body mesh paths (from body parts section after NAM1)
    public string? MaleUpperBodyPath { get; init; }
    public string? FemaleUpperBodyPath { get; init; }
    public string? MaleLowerBodyPath { get; init; }
    public string? FemaleLowerBodyPath { get; init; }
    public string? MaleHandPath { get; init; }
    public string? FemaleHandPath { get; init; }
    public string? MaleFootPath { get; init; }
    public string? FemaleFootPath { get; init; }
    public string? MaleTailPath { get; init; }
    public string? FemaleTailPath { get; init; }
    public string? MaleLeftHandPath { get; init; }
    public string? FemaleLeftHandPath { get; init; }
    public string? MaleRightHandPath { get; init; }
    public string? FemaleRightHandPath { get; init; }
    public string? MaleBodyTexturePath { get; init; }
    public string? FemaleBodyTexturePath { get; init; }
    public string? MaleLowerBodyTexturePath { get; init; }
    public string? FemaleLowerBodyTexturePath { get; init; }
    public string? MaleHandTexturePath { get; init; }
    public string? FemaleHandTexturePath { get; init; }
    public string? MaleFootTexturePath { get; init; }
    public string? FemaleFootTexturePath { get; init; }
    public string? MaleTailTexturePath { get; init; }
    public string? FemaleTailTexturePath { get; init; }
}

/// <summary>An authored Skyrim RACE INDX/HEAD pair; the index is retained without assigning a guessed part kind.</summary>
internal sealed record RaceHeadPartReference(uint Index, uint FormId);
