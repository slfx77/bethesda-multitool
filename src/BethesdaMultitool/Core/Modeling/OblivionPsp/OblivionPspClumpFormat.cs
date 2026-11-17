using System.Globalization;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Scene.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Models.Catalog;

namespace BethesdaMultitool.Core.Modeling.OblivionPsp;

/// <summary>
///     The static description of the Oblivion PSP member model reader, <c>bmt.oblivionpsp.clump</c>: its
///     format id (the member document's own), its input forms and its format metadata. A member model is a CLUMP resource,
///     or the first CLUMP of an RWS resource, of a <c>GR.ARC</c> member, served by <see cref="OblivionPspMemberSource" />.
/// </summary>
internal static class OblivionPspClumpFormat
{
    /// <summary>The reader's format id: the member document's (<see cref="OblivionPspMemberModel.FormatId" />).</summary>
    public const string FormatId = OblivionPspMemberModel.FormatId;

    /// <summary>The reader's display name.</summary>
    public const string DisplayName = "Oblivion PSP clump";

    /// <summary>The inputs a member model is read from, for refusals.</summary>
    public const string InputForms =
        OblivionPspZoneSceneFormat.InputForms + ", with --entry <member>/<NNNN>.clump or .rws";

    /// <summary>The supported-variant description.</summary>
    public const string Variant =
        "a CLUMP resource, or the first CLUMP of an RWS resource, of a GR.ARC member, read through its pack " +
        "(OblivionPspMemberSource): placed at the identity, unlit, textures bound through the member's context";

    /// <summary>The unit policy: the zone document's.</summary>
    public const string UnitPolicy = OblivionPspZoneSceneFormat.UnitPolicy;

    /// <summary>The document rule: the zone path's emission of one placement at the identity.</summary>
    public static ModelStaticAdmissionRule DocumentRule { get; } = new("bmt.oblivionpsp.clump.document",
        "a model the member source serves",
        "the zone path's emission of one placement at the identity (OblivionPspPlacedObjectModel.AppendClump), the " +
        "member's texture context, no light, clump order; a model read outside its pack is refused");

    /// <summary>The format metadata the catalog and <c>mesh formats</c> read.</summary>
    public static ModelSourceFormatMetadata Metadata { get; } = new(DisplayName, [Variant],
        OblivionPspWorldFrame.DocumentUnits, UnitPolicy, [DocumentRule, OblivionPspZoneSceneFormat.BlendRule]);

    /// <summary>
    ///     Resolves the game option as the zone reader does: absent, <c>auto</c> or <c>OblivionPsp</c> (any case) keeps the
    ///     model; anything else throws, naming a member model.
    /// </summary>
    /// <param name="appOptions">The read's app options.</param>
    /// <exception cref="ArgumentException">The game option names another game.</exception>
    public static void RequireOblivionPsp(IReadOnlyDictionary<string, string> appOptions)
    {
        ArgumentNullException.ThrowIfNull(appOptions);
        if (!appOptions.TryGetValue(BethesdaModelRegistration.GameOption, out var value) ||
            string.Equals(value.Trim(), "auto", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(value.Trim(), nameof(BethesdaGame.OblivionPsp), StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"The {BethesdaModelRegistration.GameOption} option '{value}' names a game other than Oblivion PSP, but " +
                $"an Oblivion PSP pack member belongs only to Oblivion PSP (use oblivionpsp or auto)."),
            nameof(appOptions));
    }
}
