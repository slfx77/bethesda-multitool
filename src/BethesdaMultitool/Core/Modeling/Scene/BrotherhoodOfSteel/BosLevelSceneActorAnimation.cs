using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     One distinct rest animation of a level's placed actors (BoS level plan, slice S9c): where its section was found,
///     the parsed .anm, its frame-0 sample and the palette the scene skins with, or why it cannot be used.
/// </summary>
internal sealed class BosLevelSceneActorAnimation
{
    /// <summary>The frame the scene draws: the first frame of the rest loop (the spawn and state pushes start at 0).</summary>
    public const double DrawnFrame = 0.0;

    /// <summary>The animation's tag (a slot tag of the actor record's set).</summary>
    public required uint Tag { get; init; }

    /// <summary>Where the section was found (the resident clumps in load order), or null when in none.</summary>
    public BosLevelSceneObjectHome? Home { get; init; }

    /// <summary>The parsed animation, or null.</summary>
    public BosAnimation? Animation { get; init; }

    /// <summary>The sample at <see cref="DrawnFrame" />, or null.</summary>
    public BosAnimationSample? Sample { get; init; }

    /// <summary>The palette in double before any quantization, or null.</summary>
    public BosSkeletonPose? Skeleton { get; init; }

    /// <summary>
    ///     The palette the scene skins with: PS2 the s16 words read back as VU1 program 58 reads them
    ///     (<see cref="BosSkeletonPose.Quantized" />), Xbox the doubles (its palette is 12 floats per bone, not quantized).
    ///     Null when the animation cannot be used.
    /// </summary>
    public IReadOnlyList<BosBoneMatrix>? Palette { get; init; }

    /// <summary>PS2: the palette's s16 words, 12 per bone in bone order (empty on the Xbox or when not usable).</summary>
    public IReadOnlyList<short> Words { get; init; } = [];

    /// <summary>
    ///     Why the animation cannot be used (its section in no resident clump, past the section bound, refused by
    ///     <see cref="BosAnimation" />, or a rotation that does not normalize), or null.
    /// </summary>
    public string? Problem { get; init; }

    /// <summary>
    ///     True when no resident clump holds the tag: 0x0012F878 then leaves the slot at 0 and the push is skipped, so
    ///     the actor has no channel and the engine draws its bind pose.
    /// </summary>
    public bool IsUnresolved => Home is null;

    /// <summary>True when the palette is usable.</summary>
    public bool IsUsable => Palette is not null;

    /// <summary>The placements posed with it.</summary>
    public int Placements { get; set; }
}

/// <summary>
///     The rest animations of one level read, each loaded once (BoS level plan, slice S9c): the tag is searched in the
///     resident clumps in the console's load order (<see cref="BosLevelSceneObjectResidents" />, the first holding it
///     answering, as 0x0012F878 resolves a slot through the loaded clumps), the section parsed strictly
///     (<see cref="BosAnimationTail.None" />), sampled at frame 0 and its palette built.
/// </summary>
/// <remarks>
///     ⚑ Retail: every placed actor's rest animation lies in its level clump and parses strictly (2,568 PS2, 2,501 Xbox;
///     91 and 85 distinct tags). ⚠ Xbox resolution order: nine tags the Xbox-only <c>resx/c1/CRB_1a/CRB_1a_a.clp</c>
///     carries with other bytes than the level clumps (verifier census_v2.py) are resolved through the load order, which
///     does not include that clump, so the level clump's bytes are drawn: CRB_1a's two and CRTR_B's one actor resting in
///     CE57DE84 take <c>CRB_1a.clp</c>'s and <c>CRTR_B.clp</c>'s 10-key content (CRB_1a_a.clp's has 73 keys), and CRB_2's
///     and CRB_4's one each in BA9560E1 their own clump's (S9c scratch/scripts/crb1a_dups.py). When the game loads
///     CRB_1a_a.clp is not traced.
/// </remarks>
internal sealed class BosLevelSceneActorAnimations(BosLevelSceneObjectResidents residents, BosPlatform platform)
{
    private readonly Dictionary<uint, BosLevelSceneActorAnimation> _byTag = new();

    /// <summary>Every animation asked for, in first-use order.</summary>
    public List<BosLevelSceneActorAnimation> All { get; } = [];

    /// <summary>The animation of a tag, loaded once (see the type summary).</summary>
    /// <param name="tag">The slot tag (not 0).</param>
    /// <returns>The animation, usable or with its problem.</returns>
    public BosLevelSceneActorAnimation Get(uint tag)
    {
        if (!_byTag.TryGetValue(tag, out var animation))
        {
            animation = Load(tag);
            _byTag.Add(tag, animation);
            All.Add(animation);
        }

        return animation;
    }

    private BosLevelSceneActorAnimation Load(uint tag)
    {
        var culture = CultureInfo.InvariantCulture;
        var home = residents.Find(tag);
        if (home is null)
        {
            return new BosLevelSceneActorAnimation
            {
                Tag = tag,
                Problem = string.Create(culture,
                    $"animation tag 0x{tag:X8} is in no resident clump: the slot stays 0 and nothing is pushed")
            };
        }

        if (!residents.TryRead(home, BosLevelSceneFormat.MaximumObjectSectionBytes, out var bytes, out var error))
        {
            return new BosLevelSceneActorAnimation { Tag = tag, Home = home, Problem = error };
        }

        var name = string.Create(culture, $"#{tag:X8}");
        if (!BosAnimation.TryParse(bytes, name, BosAnimationTail.None, out var animation, out error))
        {
            return new BosLevelSceneActorAnimation { Tag = tag, Home = home, Problem = "refused: " + error };
        }

        var sample = BosAnimationSampler.Sample(animation, BosLevelSceneActorAnimation.DrawnFrame);
        if (!BosSkeletonPose.TryBuild(animation, sample, out var skeleton, out error))
        {
            return new BosLevelSceneActorAnimation
            {
                Tag = tag, Home = home, Animation = animation, Sample = sample, Problem = error
            };
        }

        var ps2 = platform == BosPlatform.Ps2;
        return new BosLevelSceneActorAnimation
        {
            Tag = tag,
            Home = home,
            Animation = animation,
            Sample = sample,
            Skeleton = skeleton,
            Palette = ps2 ? skeleton.Quantized() : skeleton.Bones,
            Words = ps2 ? skeleton.Bones.SelectMany(BosSkeletonPose.Quantize).ToArray() : []
        };
    }
}
