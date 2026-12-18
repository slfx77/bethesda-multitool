using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     How an actor tile is drawn, apart from the actor itself: the producer and its revision, the composition switches,
///     the camera, the cell and the display scale. Two tiles may share pixels only when every field is equal, so the
///     recipe is part of <see cref="ActorThumbnailKey" />.
///     <para>
///         There is deliberately no inventory-generation field. Tile producers leave the actor service's generation
///         argument null, so a key cannot describe a generated inventory and a generated preview can neither produce
///         nor reuse a tile. Native tiles have a separate renderer identity and persist only with complete source
///         receipts and the canonical native presentation profile.
///     </para>
/// </summary>
internal readonly record struct ActorThumbnailRecipe
{
    /// <summary>The CPU producer: <see cref="NpcBrowserService.RenderSprite" /> rasterized by NifSpriteRenderer.</summary>
    internal const string CpuSpriteRenderer = "npc-browser-render-sprite/nif-sprite-cpu";

    /// <summary>Raised whenever the CPU tile's pixels change for the same inputs.</summary>
    /// <remarks>
    ///     2: FO3/FNV hair and eyebrows layer their slot-2 LayerMap over the base (FalloutHairLayerBaker). 3: FO3/FNV
    ///     hair and eyebrows that blend draw the engine's blend with their authored test (FalloutHairAlphaPolicy), not
    ///     the coverage dither. 3 also redraws tiles composed before the FO3/FNV armor pick of 70854ecbe
    ///     (TESNPC::InitDefaultWorn), which raised no revision.
    /// </remarks>
    internal const int CpuSpriteRevision = 3;

    /// <summary>The full-actor native viewer capture; never aliases the legacy CPU head-only tile.</summary>
    internal const string NativeFullActorRenderer = "npc-browser-actor-portrait/bethesda-viewer-native";

    /// <summary>
    ///     The same native capture framed on the whole actor, head to feet (<c>generate-actor-thumbnails --full-body</c>).
    ///     Its own identity keeps these tiles apart from the portraits; they are never stored.
    /// </summary>
    internal const string NativeWholeActorRenderer = "npc-browser-actor-whole/bethesda-viewer-native";

    /// <summary>A Redguard actor's rest mesh drawn whole by the model camera, people included.</summary>
    internal const string RedguardWholeModelRenderer = "redguard-actor/whole-model-native";

    /// <summary>Equipped portrait including original Skyrim weapon rigs, templated clothing, ammunition and hidden sheathed staffs; the game's display transform with four samples.</summary>
    /// <remarks>
    ///     20: FO3/NV actors end with a plain clamp; hair and eyebrows use the engine hair programs. 21: FO3/NV hair and
    ///     eyebrows that blend take the engine's blend with their authored test instead of alpha to coverage, whose
    ///     ramp half-covered alpha-0 hairline texels; tested hair writes depth (FalloutHairAlphaPolicy). 21 also redraws portraits composed
    ///     before the FO3/FNV armor pick of 70854ecbe (TESNPC::InitDefaultWorn: Red Lucy wears her duster), which raised
    ///     no revision; a stored tile is verified only by its record content and read receipts, so it would still hit.
    ///     22: every actor ends with the plain clamp (owner ruling of December 17, 2026); a revision-21 tile of any game
    ///     but Fallout 3, New Vegas or Skyrim was drawn through GammaAces.
    /// </remarks>
    internal const int NativeFullActorRevision = 22;

    /// <summary>
    ///     The Actors tab's single-view default azimuth: its PNG export resolves views with this default
    ///     (NpcBrowserWorkflowService.RenderPngViewsAsync and NpcBrowserService.BatchRenderPngAsync).
    /// </summary>
    internal const float ActorsTabDefaultAzimuth = 90f;

    /// <summary>The Actors tab's elevation slider default (SingleFileTab.xaml, NpcElevationSlider Value="0").</summary>
    internal const float ActorsTabDefaultElevation = 0f;

    /// <summary>Validates and records one recipe.</summary>
    /// <param name="renderer">The producer's identity; tiles of different producers never alias.</param>
    /// <param name="revision">The producer's revision, raised when its output changes for the same inputs.</param>
    /// <param name="headOnly">Whether the composition omits the body.</param>
    /// <param name="noEquip">Whether the composition omits armor and clothing.</param>
    /// <param name="noWeapon">Whether the composition omits the weapon.</param>
    /// <param name="azimuth">The camera azimuth in degrees.</param>
    /// <param name="elevation">The camera elevation in degrees.</param>
    /// <param name="cellPixels">The tile's longest edge in device pixels.</param>
    /// <param name="deviceScale">The display scale the tile is presented at.</param>
    /// <param name="previewPlayerLevel">The leveled-list preview level, or null for none.</param>
    internal ActorThumbnailRecipe(string renderer, int revision, bool headOnly, bool noEquip, bool noWeapon,
        float azimuth, float elevation, int cellPixels, double deviceScale, ushort? previewPlayerLevel)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(renderer);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(revision);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cellPixels);
        if (!float.IsFinite(azimuth))
        {
            throw new ArgumentOutOfRangeException(nameof(azimuth), azimuth, "The azimuth must be finite.");
        }

        if (!float.IsFinite(elevation))
        {
            throw new ArgumentOutOfRangeException(nameof(elevation), elevation, "The elevation must be finite.");
        }

        if (!double.IsFinite(deviceScale) || deviceScale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(deviceScale), deviceScale,
                "The display scale must be positive and finite.");
        }

        Renderer = renderer;
        Revision = revision;
        HeadOnly = headOnly;
        NoEquip = noEquip;
        NoWeapon = noWeapon;
        Azimuth = azimuth;
        Elevation = elevation;
        CellPixels = cellPixels;
        DeviceScale = deviceScale;
        PreviewPlayerLevel = previewPlayerLevel;
    }

    /// <summary>The producer's identity.</summary>
    internal string Renderer { get; }

    /// <summary>The producer's output revision.</summary>
    internal int Revision { get; }

    /// <summary>Whether the composition omits the body.</summary>
    internal bool HeadOnly { get; }

    /// <summary>Whether the composition omits armor and clothing.</summary>
    internal bool NoEquip { get; }

    /// <summary>Whether the composition omits the weapon.</summary>
    internal bool NoWeapon { get; }

    /// <summary>The camera azimuth in degrees.</summary>
    internal float Azimuth { get; }

    /// <summary>The camera elevation in degrees.</summary>
    internal float Elevation { get; }

    /// <summary>The tile's longest edge in device pixels, used as the producer's image dimension.</summary>
    internal int CellPixels { get; }

    /// <summary>The display scale the tile is presented at; it does not change the rasterized pixels.</summary>
    internal double DeviceScale { get; }

    /// <summary>The leveled-list preview level, or null for none.</summary>
    internal ushort? PreviewPlayerLevel { get; }

    /// <summary>Whether people are framed whole instead of as a head-and-shoulders portrait.</summary>
    internal bool WholeBody => Renderer is NativeWholeActorRenderer or RedguardWholeModelRenderer;

    /// <summary>Whether the native viewer capture draws the tile, as a portrait or whole.</summary>
    internal bool IsNativeActor => Renderer is NativeFullActorRenderer or NativeWholeActorRenderer;

    /// <summary>
    ///     The A3 tile: the Actors tab's PNG export with "Full Body" cleared and every other control at its default (armor
    ///     and weapon on, the front single view at elevation 0, no preview level), at the gallery's cell size. The camera
    ///     is resolved through the same <see cref="CameraConfig" /> call the export makes, so a tile's pixels equal
    ///     <c>RenderPng(formId, headOnly: true, noEquip: false, noWeapon: false, cellPixels, 90, 0)</c> decoded, which is
    ///     what the A5 parity gate can compare.
    /// </summary>
    /// <param name="cellPixels">The gallery's decoded edge in device pixels.</param>
    /// <param name="deviceScale">The display scale the gallery presents at.</param>
    /// <returns>The recipe every A3 tile of one gallery shares.</returns>
    internal static ActorThumbnailRecipe ActorsTabHead(int cellPixels, double deviceScale)
    {
        var front = new CameraConfig { ElevationDeg = ActorsTabDefaultElevation, ElevationOverridden = true }
            .ResolveViews(ActorsTabDefaultAzimuth)[0];
        return new ActorThumbnailRecipe(CpuSpriteRenderer, CpuSpriteRevision, headOnly: true, noEquip: false,
            noWeapon: false, front.Azimuth, front.Elevation, cellPixels, deviceScale, previewPlayerLevel: null);
    }

    /// <summary>Composes the complete equipped actor, then frames qualified humanoids facing image-right; others remain whole.</summary>
    /// <param name="cellPixels">Square native image dimension, between 1 and 4096.</param>
    /// <param name="deviceScale">The display scale at which the existing gallery presents the pixels.</param>
    /// <returns>A distinct native recipe using the qualified source-authored initial actor pose.</returns>
    internal static ActorThumbnailRecipe ActorsTabFullNative(int cellPixels, double deviceScale)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(cellPixels, 4096);
        return new ActorThumbnailRecipe(NativeFullActorRenderer, NativeFullActorRevision,
            headOnly: false, noEquip: false, noWeapon: false, azimuth: BethesdaActorPortraitPolicy.AzimuthDegrees, elevation: 0f,
            cellPixels, deviceScale, previewPlayerLevel: null);
    }

    /// <summary>
    ///     <see cref="ActorsTabFullNative" /> with the camera on the whole actor: people are framed head to feet as
    ///     creatures already are, so a check of bodies, clothes and weapons can see them.
    /// </summary>
    /// <param name="cellPixels">Square native image dimension, between 1 and 4096.</param>
    /// <returns>The whole-body recipe; it shares the portrait's revision.</returns>
    internal static ActorThumbnailRecipe ActorsTabWholeBodyNative(int cellPixels)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(cellPixels, 4096);
        return new ActorThumbnailRecipe(NativeWholeActorRenderer, NativeFullActorRevision,
            headOnly: false, noEquip: false, noWeapon: false, azimuth: BethesdaActorPortraitPolicy.AzimuthDegrees, elevation: 0f,
            cellPixels, deviceScale: 1, previewPlayerLevel: null);
    }

    /// <summary>
    ///     Revision 4 distinguishes whole creatures, upright people and the prisoner's face-up rest pose.
    ///     Portraits use the actor camera. Whole creatures use the orthographic model camera.
    /// </summary>
    internal static ActorThumbnailRecipe RedguardRestMesh(int cellPixels)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(cellPixels, 4096);
        return new ActorThumbnailRecipe("redguard-actor/rest-mesh-native", 4, headOnly: false, noEquip: false,
            noWeapon: false, azimuth: 135f, elevation: 35.26439f, cellPixels, deviceScale: 1, previewPlayerLevel: null);
    }

    /// <summary><see cref="RedguardRestMesh" /> with people drawn whole by the orthographic model camera, as creatures are.</summary>
    /// <param name="cellPixels">Square native image dimension, between 1 and 4096.</param>
    /// <returns>The whole-model recipe.</returns>
    internal static ActorThumbnailRecipe RedguardWholeModel(int cellPixels)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(cellPixels, 4096);
        return new ActorThumbnailRecipe(RedguardWholeModelRenderer, 1, headOnly: false, noEquip: false,
            noWeapon: false, azimuth: 135f, elevation: 35.26439f, cellPixels, deviceScale: 1, previewPlayerLevel: null);
    }

    /// <summary>
    ///     The original first Fallout critter frame in the south-east view, fitted into a transparent square.
    ///     Revision 2: the view changed from the art id's own rotation (north-east, the critter's back).
    /// </summary>
    internal static ActorThumbnailRecipe FalloutCritterSprite(int cellPixels)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(cellPixels, 4096);
        return new ActorThumbnailRecipe("fallout-critter/frm", 2, headOnly: false, noEquip: false,
            noWeapon: false, azimuth: 0, elevation: 0, cellPixels, deviceScale: 1, previewPlayerLevel: null);
    }

    /// <summary>
    ///     The original Daggerfall creature's first texture frame, fitted into a transparent square. Revision 2: the
    ///     Ghost and the Wraith are drawn as the stated translucent shade (<c>DaggerfallSpectralTexels</c>), no longer
    ///     through ART_PAL.COL's reserved yellow entries 1..31.
    /// </summary>
    internal static ActorThumbnailRecipe DaggerfallCreatureSprite(int cellPixels)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(cellPixels, 4096);
        return new ActorThumbnailRecipe("daggerfall-creature/texture", 2, headOnly: false, noEquip: false,
            noWeapon: false, azimuth: 0, elevation: 0, cellPixels, deviceScale: 1, previewPlayerLevel: null);
    }
}
