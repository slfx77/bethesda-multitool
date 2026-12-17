using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>
///     Resolved visual appearance of an NPC: mesh paths and FaceGen data needed to render.
///     Built incrementally — fields added as rendering phases are implemented.
/// </summary>
internal sealed class NpcAppearance
{
    public BethesdaGame Game { get; init; } = BethesdaGame.Unknown;
    public uint NpcFormId { get; init; }
    public string? EditorId { get; init; }
    public string? FullName { get; init; }
    public bool IsFemale { get; init; }
    /// <summary>Original Skyrim ACBS animation-sex override, retained separately from the actor's physical sex.</summary>
    public bool UsesOppositeGenderAnimations { get; init; }
    /// <summary>The exact authored animation project selected from RACE, normalized to a mesh asset path.</summary>
    public string? BehaviorProjectPath { get; init; }
    /// <summary>Why an authored animation project cannot be selected; independent of geometry preparation.</summary>
    public IReadOnlyList<string> BehaviorProjectIssues { get; init; } = [];
    public string? RenderVariantLabel { get; init; }
    internal BethesdaMultitool.Core.Assets.AssetUseGraph AssetUses { get; set; } = BethesdaMultitool.Core.Assets.AssetUseGraph.Empty;

    // Head mesh
    public string? BaseHeadNifPath { get; init; }
    public string? BaseHeadTriPath { get; init; }
    public string? HeadDiffuseOverride { get; init; }
    public string? FaceGenNifPath { get; init; }

    /// <summary>
    ///     Authored, 128-centered FaceGenMap0 delta for a stock NPC. Oblivion stores this separately
    ///     from the race's base head diffuse; it must be composited rather than used as a diffuse.
    /// </summary>
    public string? AuthoredFaceGenMap0Path { get; init; }

    /// <summary>
    ///     Fallout 3 and New Vegas: the record-side facemod lookup. <see cref="FalloutFaceModOutcome.Authored" /> means
    ///     the engine opens <see cref="AuthoredFaceGenMap0Path" />; whether the file is there is decided when the head
    ///     texture is composed. Null for other games.
    /// </summary>
    public FalloutFaceModResolution? FaceGenMap0Outcome { get; init; }

    // EGM morph coefficients (merged NPC + race base)
    public float[]? FaceGenSymmetricCoeffs { get; init; }
    public float[]? FaceGenAsymmetricCoeffs { get; init; }

    // EGT texture morph coefficients for the current render/export path.
    public float[]? FaceGenTextureCoeffs { get; init; }
    public float[]? NpcFaceGenTextureCoeffs { get; init; }
    public float[]? RaceFaceGenTextureCoeffs { get; init; }

    // Hair mesh and texture
    public string? HairNifPath { get; init; }
    public string? HairTexturePath { get; init; }

    // Eye meshes and texture
    public string? LeftEyeNifPath { get; init; }
    public string? RightEyeNifPath { get; init; }
    public string? EyeTexturePath { get; init; }

    // Race face parts (ears, mouth, teeth, tongue)
    public string? EarNifPath { get; init; }
    public string? EarTexturePath { get; init; }
    public string? MouthNifPath { get; init; }
    public string? LowerTeethNifPath { get; init; }
    public string? UpperTeethNifPath { get; init; }
    public string? TongueNifPath { get; init; }

    /// <summary>
    ///     Fallout 3 and New Vegas: the RACE mouth texture (head part INDX 2 ICON) under the <c>textures\</c> root.
    ///     The engine binds it to the mouth and does not build a mouth without it. Null for other games.
    /// </summary>
    public string? MouthTexturePath { get; init; }

    /// <summary>
    ///     Fallout 3 and New Vegas: the RACE lower teeth texture (INDX 3 ICON), as <see cref="MouthTexturePath" />.
    /// </summary>
    public string? LowerTeethTexturePath { get; init; }

    /// <summary>
    ///     Fallout 3 and New Vegas: the RACE upper teeth texture (INDX 4 ICON), as <see cref="MouthTexturePath" />.
    /// </summary>
    public string? UpperTeethTexturePath { get; init; }

    /// <summary>
    ///     Fallout 3 and New Vegas: the RACE tongue texture (INDX 5 ICON), as <see cref="MouthTexturePath" />.
    /// </summary>
    public string? TongueTexturePath { get; init; }

    // Head parts (eyebrows, beards, NPC HDPT attachments, etc.)
    public List<string>? HeadPartNifPaths { get; init; }
    public IReadOnlyList<NpcHeadPartSource> HeadParts { get; init; } = [];
    public uint? BaseHeadPartFormId { get; init; }
    public IReadOnlyList<RaceHeadPartReference> DefaultHeadParts { get; init; } = [];
    public IReadOnlyList<string> SourcePreparationIssues { get; init; } = [];
    public uint? SkinFormId { get; init; }
    public uint? DefaultOutfitFormId { get; init; }
    public float? Weight { get; init; }
    public Vector3? BodyTint { get; init; }

    /// <summary>
    ///     The stored body tint of Fallout 4 and 76: the color (rgb) and weight (alpha) the game gives every SkinTint surface of an
    ///     actor with a baked face. Null when the record stores none, which leaves those surfaces untinted.
    /// </summary>
    public Vector4? Fallout4BodyTint { get; init; }

    /// <summary>How the record of a Fallout 4 or 76 person changes the bones of the face; null when it changes none.</summary>
    public Fallout4FaceShape? Fallout4Face { get; init; }

    /// <summary>The file that says how far the race and sex of a Fallout 4 or 76 person let those bones go.</summary>
    public string? Fallout4FaceRangePath { get; init; }

    /// <summary>Where the race of a Fallout 4 or 76 actor wears headwear; null for another game.</summary>
    public Fallout4HeadSlots? Fallout4HeadSlots { get; init; }

    /// <summary>The folders a Fallout 4 or 76 person's body animations come from, in the game's search order.</summary>
    public IReadOnlyList<string> FalloutMotionFolders { get; init; } = [];

    /// <summary>What choosing those folders left open; never a reason to refuse the person.</summary>
    public IReadOnlyList<string> FalloutMotionNotes { get; init; } = [];

    /// <summary>Where the race of a Skyrim person wears headwear; null for another game.</summary>
    public SkyrimHeadSlots? SkyrimHeadSlots { get; init; }

    public IReadOnlyList<EquippedItem> SkinParts { get; init; } = [];

    /// <summary>What the permanent abilities of a Skyrim person do; nothing for another game.</summary>
    internal SkyrimAbility SkyrimAbilities { get; init; } = SkyrimAbility.None;

    /// <summary>The Skyrim person's own scripts that can change how it looks; empty for another game.</summary>
    internal IReadOnlyList<SkyrimPersonScript> SkyrimScripts { get; init; } = [];

    // Hair color tint (packed 0x00BBGGRR from HCLR subrecord)
    public uint? HairColor { get; init; }

    /// <summary>Fallout 4's selected CLFM value, which may be a palette coordinate rather than RGB.</summary>
    public Fallout4HairColorSource? Fallout4HairColor { get; init; }

    // Hair length scaling factor (from LNAM subrecord, typically 0.0–1.0)
    public float? HairLength { get; init; }

    // Equipment (resolved from NPC_ CNTO inventory → ARMO biped models)
    public List<EquippedItem>? EquippedItems { get; init; }

    // Weapon (resolved from packages + inventory, rendered in holster or equipped space by class)
    public WeaponVisual? WeaponVisual { get; init; }

    /// <summary>Default ammunition selected independently of the weapon record's Fallout ammo link.</summary>
    public OriginalSkyrimAmmunitionVisual? Ammunition { get; init; }
    /// <summary>Equipment-only preparation gaps consumed only when a full view includes the selected weapon.</summary>
    public IReadOnlyList<string> AmmunitionIssues { get; init; } = [];

    // Body meshes (from RACE body parts section, after NAM1)
    public string? UpperBodyNifPath { get; init; }
    public string? LowerBodyNifPath { get; init; }
    public string? HandNifPath { get; init; }
    public string? FootNifPath { get; init; }
    public string? TailNifPath { get; init; }
    public string? LeftHandNifPath { get; init; }
    public string? RightHandNifPath { get; init; }
    public string? BodyTexturePath { get; init; }
    public string? LowerBodyTexturePath { get; init; }
    public string? HandTexturePath { get; init; }
    public string? FootTexturePath { get; init; }
    public string? TailTexturePath { get; init; }
    public string? SkeletonNifPath { get; init; }

    // Body EGT paths (for body/hand skin tinting via FaceGen texture morphs)
    public string? BodyEgtPath { get; init; }
    public string? LeftHandEgtPath { get; init; }
    public string? RightHandEgtPath { get; init; }

    internal NpcAppearance CloneWithTextureVariant(
        float[]? textureCoeffs,
        string? renderVariantLabel)
    {
        return new NpcAppearance
        {
            Game = Game,
            AssetUses = AssetUses,
            NpcFormId = NpcFormId,
            EditorId = EditorId,
            FullName = FullName,
            IsFemale = IsFemale,
            UsesOppositeGenderAnimations = UsesOppositeGenderAnimations,
            BehaviorProjectPath = BehaviorProjectPath,
            BehaviorProjectIssues = BehaviorProjectIssues,
            RenderVariantLabel = renderVariantLabel,
            BaseHeadNifPath = BaseHeadNifPath,
            BaseHeadTriPath = BaseHeadTriPath,
            HeadDiffuseOverride = HeadDiffuseOverride,
            FaceGenNifPath = FaceGenNifPath,
            AuthoredFaceGenMap0Path = AuthoredFaceGenMap0Path,
            FaceGenMap0Outcome = FaceGenMap0Outcome,
            FaceGenSymmetricCoeffs = FaceGenSymmetricCoeffs,
            FaceGenAsymmetricCoeffs = FaceGenAsymmetricCoeffs,
            FaceGenTextureCoeffs = textureCoeffs,
            NpcFaceGenTextureCoeffs = NpcFaceGenTextureCoeffs,
            RaceFaceGenTextureCoeffs = RaceFaceGenTextureCoeffs,
            HairNifPath = HairNifPath,
            HairTexturePath = HairTexturePath,
            LeftEyeNifPath = LeftEyeNifPath,
            RightEyeNifPath = RightEyeNifPath,
            EyeTexturePath = EyeTexturePath,
            EarNifPath = EarNifPath,
            EarTexturePath = EarTexturePath,
            MouthNifPath = MouthNifPath,
            LowerTeethNifPath = LowerTeethNifPath,
            UpperTeethNifPath = UpperTeethNifPath,
            TongueNifPath = TongueNifPath,
            MouthTexturePath = MouthTexturePath,
            LowerTeethTexturePath = LowerTeethTexturePath,
            UpperTeethTexturePath = UpperTeethTexturePath,
            TongueTexturePath = TongueTexturePath,
            HeadPartNifPaths = HeadPartNifPaths,
            HeadParts = HeadParts,
            BaseHeadPartFormId = BaseHeadPartFormId,
            DefaultHeadParts = DefaultHeadParts,
            SourcePreparationIssues = SourcePreparationIssues,
            SkinFormId = SkinFormId,
            DefaultOutfitFormId = DefaultOutfitFormId,
            Weight = Weight,
            BodyTint = BodyTint,
            Fallout4BodyTint = Fallout4BodyTint,
            Fallout4Face = Fallout4Face,
            Fallout4FaceRangePath = Fallout4FaceRangePath,
            Fallout4HeadSlots = Fallout4HeadSlots,
            FalloutMotionFolders = FalloutMotionFolders,
            FalloutMotionNotes = FalloutMotionNotes,
            SkyrimHeadSlots = SkyrimHeadSlots,
            SkinParts = SkinParts,
            SkyrimAbilities = SkyrimAbilities,
            SkyrimScripts = SkyrimScripts,
            HairColor = HairColor,
            Fallout4HairColor = Fallout4HairColor,
            HairLength = HairLength,
            EquippedItems = EquippedItems,
            WeaponVisual = WeaponVisual,
            Ammunition = Ammunition,
            AmmunitionIssues = AmmunitionIssues,
            UpperBodyNifPath = UpperBodyNifPath,
            LowerBodyNifPath = LowerBodyNifPath,
            HandNifPath = HandNifPath,
            FootNifPath = FootNifPath,
            TailNifPath = TailNifPath,
            LeftHandNifPath = LeftHandNifPath,
            RightHandNifPath = RightHandNifPath,
            BodyTexturePath = BodyTexturePath,
            LowerBodyTexturePath = LowerBodyTexturePath,
            HandTexturePath = HandTexturePath,
            FootTexturePath = FootTexturePath,
            TailTexturePath = TailTexturePath,
            SkeletonNifPath = SkeletonNifPath,
            BodyEgtPath = BodyEgtPath,
            LeftHandEgtPath = LeftHandEgtPath,
            RightHandEgtPath = RightHandEgtPath
        };
    }
}
