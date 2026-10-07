using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors.Dialogue;

/// <summary>The rig's reading of an appearance against the composition planner's face-part selection.</summary>
public sealed class ActorSpeechPartPlannerTests
{
    /// <summary>
    ///     Parts come in the planner's order (head, mouth, lower teeth, upper teeth, tongue, left eye, right eye); a blank
    ///     path makes the kind absent; the ear, hair and head parts stay visible as other head meshes. The head keeps the
    ///     appearance's own TRI even where the .tri beside its .nif would name another file, and every other part takes
    ///     the .tri beside its .nif. Wrong reading rejected: deriving the head TRI would name headhuman.tri.
    /// </summary>
    [Fact]
    public void FollowsTheCompositionPlannersFacePartSelection()
    {
        var plan = ActorSpeechPartPlanner.Plan(MixedAppearance());

        Assert.Equal(
            [
                ActorSpeechPartKind.Head, ActorSpeechPartKind.Mouth, ActorSpeechPartKind.TeethLower,
                ActorSpeechPartKind.Tongue, ActorSpeechPartKind.EyeLeft
            ],
            plan.Requests.Select(static request => request.Kind));
        Assert.Equal(@"meshes\characters\head\custom.tri", plan.Requests[0].TriPath);
        Assert.Equal(@"meshes\characters\head\mouthhuman.tri", plan.Requests[1].TriPath);
        Assert.Equal(@"meshes\characters\head\eyelefthuman.tri", plan.Requests[4].TriPath);
        Assert.Equal([ActorSpeechPartKind.TeethUpper, ActorSpeechPartKind.EyeRight], plan.Absent);
        Assert.Equal(
            [@"meshes\characters\head\earhuman.nif", @"meshes\characters\hair\hairm.nif", @"meshes\characters\head\eyebrowm.nif"],
            plan.OtherHeadMeshes);
    }

    /// <summary>
    ///     A head whose appearance carries no TRI is planned without one, because the composition's morph loader
    ///     (NpcHeadMorphTargetLoader) takes BaseHeadTriPath as given and loads no head morph target without it; the mouth
    ///     beside it still takes the .tri beside its .nif. Wrong reading rejected: the round-6 stage derived headhuman.tri
    ///     here, a TRI the composition never applies. An empty appearance plans nothing and a null one is refused.
    /// </summary>
    [Fact]
    public void AHeadWithoutAnAppearanceTriIsPlannedWithoutOne()
    {
        var withoutTri = ActorSpeechPartPlanner.Plan(new NpcAppearance
        {
            BaseHeadNifPath = @"meshes\characters\head\headhuman.nif",
            MouthNifPath = @"meshes\characters\head\mouthhuman.nif"
        });
        var empty = ActorSpeechPartPlanner.Plan(new NpcAppearance());

        Assert.Equal([ActorSpeechPartKind.Head, ActorSpeechPartKind.Mouth],
            withoutTri.Requests.Select(static request => request.Kind));
        Assert.Null(withoutTri.Requests[0].TriPath);
        Assert.Equal(@"meshes\characters\head\mouthhuman.tri", withoutTri.Requests[1].TriPath);
        Assert.Empty(empty.Requests);
        Assert.Equal(7, empty.Absent.Count);
        Assert.Empty(empty.OtherHeadMeshes);
        Assert.Throws<ArgumentNullException>(() => ActorSpeechPartPlanner.Plan(null!));
    }

    /// <summary>
    ///     The control the hand-written expectations above cannot give: NpcCompositionPlanner.CreatePlan itself, run
    ///     head-only over an empty archive set (nothing is read, and EGM, EGT, equipment and weapon work are off), places
    ///     each appearance's face meshes in its head plan as the base head, then RaceFacePartPaths (ear, mouth, teeth,
    ///     tongue), then EyeNifPaths. The speech requests must be exactly that sequence without the ear, in the same order,
    ///     and the other head meshes exactly the ear the plan placed, the plan's hair and its non-blank head parts. The
    ///     appearances cover every part present, null and blank parts, a missing head and an empty appearance. Wrong
    ///     readings rejected: any reordering of the speech parts (eyes before the mouth, the two teeth swapped), dropping
    ///     a part the composition places or keeping one it skips fails against the planner's own output, and so does a
    ///     later change to BuildHeadPlan's order that this reader does not follow.
    /// </summary>
    [Fact]
    public void RequestsAreTheCompositionPlannersOwnFacePartsWithoutTheEar()
    {
        using var archives = MeshArchiveSet.Open(new AssetSourcePlan([]));
        using var textures = new NifTextureResolver();
        var options = new NpcCompositionOptions
        {
            HeadOnly = true,
            IncludeEquipment = false,
            IncludeWeapon = false,
            ApplyEgm = false,
            ApplyEgt = false
        };

        foreach (var appearance in ControlAppearances())
        {
            var head = NpcCompositionPlanner.CreatePlan(appearance, archives, textures, new NpcCompositionCaches(),
                options).Head;
            var plan = ActorSpeechPartPlanner.Plan(appearance);
            var placed = new List<string>();
            if (head.BaseHeadNifPath is { } baseHead)
            {
                placed.Add(baseHead);
            }

            placed.AddRange(head.RaceFacePartPaths);
            placed.AddRange(head.EyeNifPaths);
            var others = placed.Where(path => path == appearance.EarNifPath).ToList();
            if (!string.IsNullOrWhiteSpace(head.HairNifPath))
            {
                others.Add(head.HairNifPath);
            }

            others.AddRange(head.HeadPartNifPaths.Where(static path => !string.IsNullOrWhiteSpace(path)));

            Assert.Equal(placed.Where(path => path != appearance.EarNifPath),
                plan.Requests.Select(static request => request.NifPath));
            Assert.Equal(others, plan.OtherHeadMeshes);
        }
    }

    /// <summary>The first test's appearance: no upper teeth, a blank right eye, an explicit head TRI, a blank head part.</summary>
    private static NpcAppearance MixedAppearance() => new()
    {
        BaseHeadNifPath = @"meshes\characters\head\headhuman.nif",
        BaseHeadTriPath = @"meshes\characters\head\custom.tri",
        EarNifPath = @"meshes\characters\head\earhuman.nif",
        MouthNifPath = @"meshes\characters\head\mouthhuman.nif",
        LowerTeethNifPath = @"meshes\characters\head\teethlowerhuman.nif",
        UpperTeethNifPath = null,
        TongueNifPath = @"meshes\characters\head\tonguehuman.nif",
        LeftEyeNifPath = @"meshes\characters\head\eyelefthuman.nif",
        RightEyeNifPath = "  ",
        HairNifPath = @"meshes\characters\hair\hairm.nif",
        HeadPartNifPaths = [@"meshes\characters\head\eyebrowm.nif", ""]
    };

    /// <summary>The planner control's appearances: every part, the mixed one, no head or hair, and nothing at all.</summary>
    private static NpcAppearance[] ControlAppearances() =>
    [
        new NpcAppearance
        {
            BaseHeadNifPath = @"meshes\characters\head\headhuman.nif",
            BaseHeadTriPath = @"meshes\characters\head\headhuman.tri",
            EarNifPath = @"meshes\characters\head\earhuman.nif",
            MouthNifPath = @"meshes\characters\head\mouthhuman.nif",
            LowerTeethNifPath = @"meshes\characters\head\teethlowerhuman.nif",
            UpperTeethNifPath = @"meshes\characters\head\teethupperhuman.nif",
            TongueNifPath = @"meshes\characters\head\tonguehuman.nif",
            LeftEyeNifPath = @"meshes\characters\head\eyelefthuman.nif",
            RightEyeNifPath = @"meshes\characters\head\eyerighthuman.nif",
            HairNifPath = @"meshes\characters\hair\hairm.nif",
            HeadPartNifPaths = [@"meshes\characters\head\eyebrowm.nif", @"meshes\characters\head\beardm.nif"]
        },
        MixedAppearance(),
        new NpcAppearance
        {
            EarNifPath = @"meshes\characters\head\earhuman.nif",
            MouthNifPath = @"meshes\characters\head\mouthhuman.nif",
            RightEyeNifPath = @"meshes\characters\head\eyerighthuman.nif"
        },
        new NpcAppearance()
    ];
}
