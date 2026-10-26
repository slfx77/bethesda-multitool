namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>
///     Scanned RACE record data.
/// </summary>
internal sealed class RaceScanEntry
{
    public string? EditorId { get; init; }
    public string? MaleSkeletonModelPath { get; init; }
    public string? FemaleSkeletonModelPath { get; init; }
    /// <summary>The authored Skyrim NAM3/MNAM/MODL animation project, independent of ANAM skeletal geometry.</summary>
    public string? MaleBehaviorProjectPath { get; init; }
    /// <summary>The authored Skyrim NAM3/FNAM/MODL animation project, independent of ANAM skeletal geometry.</summary>
    public string? FemaleBehaviorProjectPath { get; init; }
    /// <summary>Malformed or ambiguous authored project fields; never geometry preparation failures.</summary>
    public IReadOnlyList<string> BehaviorProjectIssues { get; init; } = [];
    public uint? SkinFormId { get; init; }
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
