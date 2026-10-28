using System.Globalization;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Models.Catalog;

namespace BethesdaMultitool.Core.Modeling.Scene.OblivionPsp;

/// <summary>
///     The static description of the Oblivion PSP zone scene reader, <c>bmt.oblivionpsp.world</c> (psp-zone-export): its
///     format id (the world document's own), its input forms and its format metadata. A zone is a pack entry of a
///     <c>GR.ARC</c>, served by <see cref="OblivionPspZoneSource" />; its document is the one the 3D view draws.
/// </summary>
internal static class OblivionPspZoneSceneFormat
{
    /// <summary>The reader's format id: the world document's (<see cref="OblivionPspWorldModelBuilder.FormatId" />).</summary>
    public const string FormatId = OblivionPspWorldModelBuilder.FormatId;

    /// <summary>The reader's display name.</summary>
    public const string DisplayName = "Oblivion PSP zone";

    /// <summary>The three inputs a zone is read from, for refusals.</summary>
    public const string InputForms =
        "a GR.ARC pack, the extracted UMD build folder (the folder holding PSP_GAME, or PSP_GAME or USRDIR inside it) " +
        "or the UMD image (.iso, .chd)";

    /// <summary>The supported-variant description.</summary>
    public const string Variant =
        "a GR.ARC pack entry whose first chunk is a 0x071C class registry declaring a CZone (281 of the 690 entries of " +
        "the six dated builds), read through its pack's world catalog: the render world, the placed objects and the sky " +
        "domes, textures bound through the zone's own dictionaries, the pack's persistent streams and its loose NAME.txd";

    /// <summary>The unit policy.</summary>
    public const string UnitPolicy =
        "RenderWare world units, one meter each (Assumed, the world view's OblivionPspWorldFrame.DocumentUnits), +Y up and " +
        "right-handed as stored; the document is the 3D view's, so its units and basis are the view's";

    /// <summary>The document rule: the reader returns the 3D view's document unchanged.</summary>
    public static ModelStaticAdmissionRule DocumentRule { get; } = new("bmt.oblivionpsp.zone.document",
        "a zone of the pack's world catalog with a view, read through OblivionPspZoneSource",
        "the document Explore > Maps draws for the zone (OblivionPspWorldModelBuilder.Build over the geometry the world " +
        "source loads): world, placements and sky domes (each an identity root with the camera-centered sky " +
        "presentation), materials as the GE draws them (table entries 2, 3 and 5 Additive), native rows and the " +
        "default-off scene.editor set; a zone entry read outside its pack is refused, since its textures bind through " +
        "the whole pack");

    /// <summary>The blend rule: what the deferred table entries draw (<see cref="OblivionPspBlendTableRules" />).</summary>
    public static ModelStaticAdmissionRule BlendRule { get; } = new("bmt.oblivionpsp.zone.blend-table",
        "a deferred or in-place-table placed atomic (0xA06 b of 1 to 0xFFFF, or 0x10000 and up)",
        "drawn by what its table entry draws in the pack's build family: entries 2, 3 and 5 Additive (ALPHA(ADD, " +
        "SRC_ALPHA, FIX) with DFIX 0xFFFFFF, Read and Emulated), 4 Opaque, 0, 1 and 6 Blend; the June 2006 build's " +
        "subtractive entry 3 Blend with a warning; the GLB writer lowers Additive to transmission or a brightness-alpha " +
        "blend (Shared's rows)");

    /// <summary>The format metadata the catalog and <c>scene info</c> read.</summary>
    public static ModelSourceFormatMetadata Metadata { get; } = new(DisplayName, [Variant],
        OblivionPspWorldFrame.DocumentUnits, UnitPolicy, [SceneDimension.ThreeDRule, DocumentRule, BlendRule]);

    /// <summary>
    ///     Resolves the game option: absent, <c>auto</c> or <c>OblivionPsp</c> (any case) keeps the zone; anything else
    ///     throws.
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
                $"an Oblivion PSP zone belongs only to Oblivion PSP (use oblivionpsp or auto)."),
            nameof(appOptions));
    }
}
