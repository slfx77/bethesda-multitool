using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>Where an exterior object of an RMB block sits in the record (<see cref="DaggerfallRmbSceneObject" />).</summary>
internal enum DaggerfallRmbSceneObjectKind
{
    /// <summary>A model of a sub-block's exterior set, placed by FALL.EXE's sub-block composition.</summary>
    SubBlockModel,

    /// <summary>
    ///     A flat of a sub-block's exterior set, composed by FALL.EXE's sub-block rule (turned with the sub-block like a model
    ///     offset, RE-31) and drawn or kept as a marker by <see cref="DaggerfallRmbSceneFlatPlan" />.
    /// </summary>
    SubBlockFlat,

    /// <summary>One of the block's own (misc) models, placed at the far-edge origin.</summary>
    MiscModel,

    /// <summary>One of the block's own (misc) flats, placed at the far-edge origin (<see cref="DaggerfallRmbSceneFlatPlan" />).</summary>
    MiscFlat
}

/// <summary>
///     One exterior object of an RMB block as the scene orders it (<see cref="DaggerfallRmbSceneBlock.Objects" />): per
///     sub-block in order its exterior models, then its exterior flats; then the block's own models, then its own flats.
/// </summary>
/// <param name="Ordinal">The object's index in that order.</param>
/// <param name="Kind">Where the object sits.</param>
/// <param name="SubBlock">The sub-block index, or -1 for the block's own objects.</param>
/// <param name="Index">The object's index in its list.</param>
/// <param name="Model">The model record of a model, else null.</param>
/// <param name="Flat">The flat record of a flat, else null.</param>
internal sealed record DaggerfallRmbSceneObject(
    int Ordinal,
    DaggerfallRmbSceneObjectKind Kind,
    int SubBlock,
    int Index,
    DaggerfallRmbModel? Model,
    DaggerfallRmbFlat? Flat)
{
    /// <summary>The identity prefix of a sub-block's objects.</summary>
    public const string SubBlockPrefix = "sub:";

    /// <summary>The identity prefix of the block's own objects.</summary>
    public const string MiscPrefix = "misc/";

    /// <summary>
    ///     The object's identity inside its block: <c>sub:&lt;i&gt;/model:&lt;k&gt;</c>, <c>sub:&lt;i&gt;/flat:&lt;k&gt;</c>,
    ///     <c>misc/model:&lt;k&gt;</c> or <c>misc/flat:&lt;k&gt;</c>. A placement's identity is this, prefixed
    ///     <c>block:&lt;cell&gt;/</c> in a location (<see cref="DaggerfallRmbScenePlacedBlock.IdentityPrefix" />).
    /// </summary>
    public string LocalIdentity
    {
        get
        {
            var culture = CultureInfo.InvariantCulture;
            var index = Index.ToString(culture);
            return Kind switch
            {
                DaggerfallRmbSceneObjectKind.SubBlockModel => SubBlockPrefix + SubBlock.ToString(culture) + "/model:" + index,
                DaggerfallRmbSceneObjectKind.SubBlockFlat => SubBlockPrefix + SubBlock.ToString(culture) + "/flat:" + index,
                DaggerfallRmbSceneObjectKind.MiscModel => MiscPrefix + "model:" + index,
                _ => MiscPrefix + "flat:" + index
            };
        }
    }

    /// <summary>Whether the object is a model (a sub-block's or the block's own).</summary>
    public bool IsModel => Kind is DaggerfallRmbSceneObjectKind.SubBlockModel or DaggerfallRmbSceneObjectKind.MiscModel;
}
