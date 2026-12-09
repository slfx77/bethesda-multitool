using System.Globalization;
using System.Text;
using System.Text.Json;

namespace BethesdaMultitool.Core.Worlds.Capture;

/// <summary>What a fact of a capture receipt decides when two captures are compared.</summary>
internal enum ClassicCaptureFactKind
{
    /// <summary>The captured game and catalog entry.</summary>
    Entry,

    /// <summary>The install inputs the capture hashed (relative path, length, SHA-256).</summary>
    Inputs,

    /// <summary>The preparation, GPU, placement and output budgets, and the presenter's composition limits.</summary>
    Budgets,

    /// <summary>The viewer's display settings: faithful texture filtering and the layer sets turned off.</summary>
    Display,

    /// <summary>
    ///     The output size, framing and aspects, the distance fade, output alpha and clip policy, and explicit camera pose.
    /// </summary>
    Request,

    /// <summary>The Direct3D 12 adapter that drew the capture.</summary>
    Adapter,

    /// <summary>The palette light route's program revision and the environments the composed document names.</summary>
    Lighting
}

/// <summary>One fact of a capture receipt that must be equal in two captures for their pixels to be comparable.</summary>
/// <param name="Kind">What the fact decides.</param>
/// <param name="Path">The fact's path in the receipt (for an input, its index; its path is the value).</param>
/// <param name="Value">The value as text: raw JSON for a number or a boolean, the string itself for a string.</param>
internal sealed record ClassicCaptureFact(ClassicCaptureFactKind Kind, string Path, string Value);

/// <summary>
///     A <c>render classic-world</c> capture receipt (schema <see cref="Schema" />, <see cref="SchemaV3" />,
///     <see cref="SchemaV2" /> or <see cref="SchemaV1" />,
///     written by the Windows build's <c>ClassicWorldNativeCapture</c>), read for the classic capture parity gate (plan
///     slice B15).
/// </summary>
/// <remarks>
///     <para>
///         <see cref="Facts" /> are what two captures must share before their pixels are compared: the entry, the inputs
///         (each named relative to the install root, so a moved install still compares), every budget, the display
///         settings, the request and the adapter. <see cref="Context" /> is every other leaf of the receipt except the
///         timings and the output's own paths and digests, each by its path (<c>composition.models[0].materials</c>);
///         a comparison reports how it differs and never refuses on it.
///     </para>
///     <para>
///         Read with <see cref="JsonDocument" /> only: the CLI is trimmed and reflection serialization throws in it. A
///         receipt written before 2026-10-10 carries no display settings; it was captured with the viewer's defaults, so it
///         reads as faithful filtering off and no layer set turned off.
///     </para>
///     <para>
///         <b>Palette lights</b> (schema v2, palette light Stage A): two <see cref="ClassicCaptureFactKind.Lighting" />
///         facts, the program revision and the environments (each id, digest and the state the capture's eye selected,
///         ordered by id), both <see cref="None" /> when the composed document carries no program. A v1 receipt predates
///         the route and drew no program, so it reads as <see cref="None" /> too: an accepted v1 capture of a world that
///         draws no program stays comparable, and one whose world now draws programs (a Redguard terrain) refuses until it
///         is accepted again. The rest of the <c>paletteLight</c> object (programmed materials, the camera members'
///         presence, the filtering statement) is context; every member of an environment belongs to the environments fact.
///     </para>
///     <para>
///         Schema v3 records effective framing as a request fact: fill or source-aspect, the preferred aspect (null for
///         fill), and the actual camera aspect. Older receipts without a preferred aspect filled the target; a v2 receipt
///         from the initial source-framing route already records its preferred aspect. Neither inherits a newer default.
///     </para>
///     <para>
///         Schema v4 (D9) records <see cref="DistanceFadePath" />, a request fact as the framing is: on or off for a
///         Stormhold or Dawnstar scene drawn with or without its fog, none for every other game. A v1, v2 or v3 receipt
///         records none and reads as none: no scene drew a fade before v4. A v4 receipt without it, or with another
///         value, is malformed, and so is an older one that records it.
///     </para>
///     <para>
///         <see cref="DisplayBlendsDigestPath" /> is a request fact too: the stock display-blend declaration decides
///         pixels (a Shadowkey zone's effects mixed on display-encoded values), so two captures under different
///         declarations are not taken under equal conditions. A receipt without the member reads as <see cref="None" />
///         (every receipt before it, and every capture without a declaration); a v4 receipt may record it, 64 uppercase
///         hexadecimal digits; an older receipt that records it is malformed.
///     </para>
///     <para>
///         <see cref="GameLensPath" /> is a request fact as well: the strength of Stormhold's or Dawnstar's game depth
///         scale (<c>render classic-world --game-lens</c>) decides pixels, so a capture under the lens and one without
///         it, or under another strength, are not taken under equal conditions, and the capture gate replays the
///         strength. A receipt without the member reads as <see cref="None" /> (no lens: every receipt before it, every
///         capture at strength 0 and every other game); a v4 receipt may record it, a finite number above 0 and at most
///         1; an older receipt that records it is malformed.
///     </para>
///     <para>
///         <see cref="LensStatePath" /> records the palette light lens state the route used at the capture's camera
///         (design d20 3.7): Stormhold's or Dawnstar's Game lens eases with the pose, so two captures at different poses
///         under the lens are not taken under equal conditions. A receipt without the member reads as
///         <see cref="None" /> (no lens control: every receipt before it, every capture without the lens, every other
///         game); a v4 receipt may record it, an object with a <c>fade</c> and an <c>artFade</c> from 0 to 1 and a
///         finite three-number <c>ahead</c>; an older receipt that records it is malformed.
///     </para>
/// </remarks>
internal sealed class ClassicCaptureReceipt
{
    /// <summary>The receipt schema the capture writes.</summary>
    internal const string Schema = "bmt-classic-world-native-capture-v4";

    /// <summary>The schema with effective framing, before the distance fade became a required request fact.</summary>
    internal const string SchemaV3 = "bmt-classic-world-native-capture-v3";

    /// <summary>The schema with palette lights, before effective framing became a required request fact.</summary>
    internal const string SchemaV2 = "bmt-classic-world-native-capture-v2";

    /// <summary>The schema before palette light programs, which this reader also accepts.</summary>
    internal const string SchemaV1 = "bmt-classic-world-native-capture-v1";

    /// <summary>The value of a fact the receipt does not record (an input's digest, an explicit pose).</summary>
    internal const string None = "(none)";

    /// <summary>The fact naming the game.</summary>
    internal const string ProfilePath = "profile";

    /// <summary>The fact naming the entry.</summary>
    internal const string EntryIdPath = "entry.id";

    /// <summary>The fact recording faithful texture filtering.</summary>
    internal const string PointSampledPath = "composition.pointSampledTextures";

    /// <summary>The fact recording the layer sets turned off.</summary>
    internal const string HiddenLayerSetsPath = "composition.hiddenLayerSets";

    /// <summary>The fact recording whether the picture fills the target or contains the source aspect.</summary>
    internal const string FramingPolicyPath = "request.framingPolicy";

    /// <summary>The fact recording the preferred source aspect, or null when the target is filled.</summary>
    internal const string PreferredAspectRatioPath = "request.preferredAspectRatio";

    /// <summary>The fact recording the actual camera aspect after integer viewport fitting.</summary>
    internal const string AspectRatioPath = "request.aspectRatio";

    /// <summary>The fact recording whether the scene drew its distance fade (D9): on, off or none.</summary>
    internal const string DistanceFadePath = "request.distanceFade";

    /// <summary>The fact recording the stock display-blend declaration's digest, or <see cref="None" /> without one.</summary>
    internal const string DisplayBlendsDigestPath = "request.displayBlendsDigest";

    /// <summary>The fact recording the Game lens's strength (above 0, at most 1), or <see cref="None" />.</summary>
    internal const string GameLensPath = "request.gameLens";

    /// <summary>A Stormhold or Dawnstar scene drawn with its fog.</summary>
    internal const string FadeOn = "on";

    /// <summary>A Stormhold or Dawnstar scene drawn without its fog (<c>--no-fog</c>).</summary>
    internal const string FadeOff = "off";

    /// <summary>A scene that draws no fade: every other game, and every receipt before schema v4.</summary>
    internal const string FadeNone = "none";

    /// <summary>The effective policy for a picture that fills the entire target.</summary>
    internal const string FillPolicy = "fill";

    /// <summary>The effective policy for a picture contained within its preferred source aspect.</summary>
    internal const string SourceAspectPolicy = "source-aspect";

    /// <summary>The fact recording the explicit camera pose.</summary>
    internal const string ExplicitPosePath = "camera.explicitPose";

    /// <summary>The fact recording the adapter.</summary>
    internal const string AdapterPath = "adapter.name";

    /// <summary>The fact recording the palette light route's program revision.</summary>
    internal const string ProgramRevisionPath = "paletteLight.programRevision";

    /// <summary>The fact recording the palette light environments and the states drawn.</summary>
    internal const string EnvironmentsPath = "paletteLight.environments";

    /// <summary>The fact recording the lens state the route used at the capture's camera, or <see cref="None" />.</summary>
    internal const string LensStatePath = "paletteLight.lens";

    private const string PaletteLightMember = "paletteLight";

    private const string EntryMember = "entry";
    private const string RequestMember = "request";
    private const string OutputMember = "output";
    private const string CompositionMember = "composition";
    private const string BudgetsPath = "request.budgets";
    private const string MaximumPlacementsPath = "composition.maximumPlacements";
    private const string ExcludedStatesPath = "composition.excludedStates";
    private const string WidthMember = "width";
    private const string HeightMember = "height";

    /// <summary>The request members that must be equal (the size is also checked against the image).</summary>
    private static readonly string[] RequestMembers =
        [WidthMember, HeightMember, "ignoreOutputAlpha", "backgroundAlpha", "loopClip", "frameFromRestPose"];

    /// <summary>Subtrees that are facts, timings or the output's own identity, so never context.</summary>
    private static readonly string[] NonContextPrefixes =
    [
        "schema", ProfilePath, "inputs", EntryIdPath, "request.width", "request.height", "request.ignoreOutputAlpha",
        "request.backgroundAlpha", "request.loopClip", "request.frameFromRestPose", BudgetsPath, MaximumPlacementsPath,
        ExcludedStatesPath, PointSampledPath, HiddenLayerSetsPath, ExplicitPosePath, AdapterPath, "elapsedMilliseconds",
        "captureState", OutputMember, "nativeDisposalSucceeded", "inputHashesUnchanged", ProgramRevisionPath,
        EnvironmentsPath, FramingPolicyPath, PreferredAspectRatioPath, AspectRatioPath, DistanceFadePath,
        DisplayBlendsDigestPath, GameLensPath, LensStatePath
    ];

    /// <summary>Reads every member the comparison needs from a parsed receipt.</summary>
    /// <param name="root">The receipt's root object.</param>
    /// <exception cref="InvalidDataException">A required member is missing or has the wrong kind.</exception>
    private ClassicCaptureReceipt(JsonElement root, string schema)
    {
        SchemaVersion = schema;
        Profile = RequiredString(root, string.Empty, ProfilePath);
        InstallRoot = RequiredString(root, string.Empty, "installRoot");
        EntryId = RequiredString(Required(root, string.Empty, EntryMember, JsonValueKind.Object), EntryMember, "id");
        Adapter = RequiredString(Required(root, string.Empty, "adapter", JsonValueKind.Object), "adapter", "name");
        CaptureState = RequiredString(root, string.Empty, "captureState");
        NativeDisposalSucceeded = RequiredBoolean(root, string.Empty, "nativeDisposalSucceeded");
        InputHashesUnchanged = RequiredBoolean(root, string.Empty, "inputHashesUnchanged");
        var request = Required(root, string.Empty, RequestMember, JsonValueKind.Object);
        RequestWidth = RequiredInt32(request, RequestMember, WidthMember);
        RequestHeight = RequiredInt32(request, RequestMember, HeightMember);
        var output = Required(root, string.Empty, OutputMember, JsonValueKind.Object);
        OutputWidth = RequiredInt32(output, OutputMember, WidthMember);
        OutputHeight = RequiredInt32(output, OutputMember, HeightMember);
        PngSha256 = RequiredString(output, OutputMember, "pngSha256");
        RgbaSha256 = RequiredString(output, OutputMember, "rgbaSha256");
        var facts = ReadFacts(root, request, new ReceiptIdentity(Profile, EntryId, InstallRoot, Adapter));
        ReadFraming(request, schema, facts);
        ReadDistanceFade(request, schema, facts);
        ReadDisplayBlends(request, schema, facts);
        ReadGameLens(request, schema, facts);
        ReadPaletteLight(root, schema, facts);
        ReadLensState(root, schema, facts);
        Facts = facts.AsReadOnly();
        Context = ReadContext(root).AsReadOnly();
    }

    /// <summary>
    ///     The receipt's schema: <see cref="Schema" />, <see cref="SchemaV3" />, <see cref="SchemaV2" /> or
    ///     <see cref="SchemaV1" />.
    /// </summary>
    internal string SchemaVersion { get; }

    /// <summary>The game, as the profile names it (Arena, Daggerfall, Battlespire, Redguard, Shadowkey).</summary>
    internal string Profile { get; }

    /// <summary>The captured catalog entry's id.</summary>
    internal string EntryId { get; }

    /// <summary>The install root the capture opened.</summary>
    internal string InstallRoot { get; }

    /// <summary>The adapter's description.</summary>
    internal string Adapter { get; }

    /// <summary>The capture state; <c>completed</c> for a published capture.</summary>
    internal string CaptureState { get; }

    /// <summary>Whether the native capture retired its device.</summary>
    internal bool NativeDisposalSucceeded { get; }

    /// <summary>Whether every hashed input still had its digest when the capture was published.</summary>
    internal bool InputHashesUnchanged { get; }

    /// <summary>The requested width, in pixels.</summary>
    internal int RequestWidth { get; }

    /// <summary>The requested height, in pixels.</summary>
    internal int RequestHeight { get; }

    /// <summary>The published image's width, in pixels.</summary>
    internal int OutputWidth { get; }

    /// <summary>The published image's height, in pixels.</summary>
    internal int OutputHeight { get; }

    /// <summary>The SHA-256 the receipt recorded for the PNG file's bytes.</summary>
    internal string PngSha256 { get; }

    /// <summary>The SHA-256 the receipt recorded for the captured RGBA8 pixels.</summary>
    internal string RgbaSha256 { get; }

    /// <summary>The facts two captures must share, in receipt order; every path occurs once.</summary>
    internal IReadOnlyList<ClassicCaptureFact> Facts { get; }

    /// <summary>Every other leaf (path and value text), in receipt order; every path occurs once.</summary>
    internal IReadOnlyList<KeyValuePair<string, string>> Context { get; }

    /// <summary>Parses a receipt.</summary>
    /// <param name="utf8Json">The receipt's UTF-8 JSON.</param>
    /// <returns>The receipt.</returns>
    /// <exception cref="InvalidDataException">
    ///     The bytes are not JSON, the schema is unsupported, or a required member is missing or has the wrong
    ///     kind.
    /// </exception>
    internal static ClassicCaptureReceipt Parse(ReadOnlyMemory<byte> utf8Json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(utf8Json);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The capture receipt is not JSON: " + exception.Message, exception);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("The capture receipt is not a JSON object.");
            var schema = RequiredString(root, string.Empty, "schema");
            if (!string.Equals(schema, Schema, StringComparison.Ordinal) &&
                !string.Equals(schema, SchemaV3, StringComparison.Ordinal) &&
                !string.Equals(schema, SchemaV2, StringComparison.Ordinal) &&
                !string.Equals(schema, SchemaV1, StringComparison.Ordinal))
            {
                throw new InvalidDataException("The capture receipt's schema is '" + schema + "'; this comparer reads " +
                                               Schema + ", " + SchemaV3 + ", " + SchemaV2 + " and " + SchemaV1 + ".");
            }
            return new ClassicCaptureReceipt(root, schema);
        }
    }

    /// <summary>Reads the facts in a fixed order.</summary>
    /// <param name="root">The receipt.</param>
    /// <param name="request">Its request object.</param>
    /// <param name="identity">The members already read: profile, entry, install root and adapter.</param>
    /// <returns>The facts.</returns>
    private static List<ClassicCaptureFact> ReadFacts(JsonElement root, JsonElement request, ReceiptIdentity identity)
    {
        var facts = new List<ClassicCaptureFact>
        {
            new(ClassicCaptureFactKind.Entry, ProfilePath, identity.Profile),
            new(ClassicCaptureFactKind.Entry, EntryIdPath, identity.EntryId)
        };
        ReadInputs(Required(root, string.Empty, "inputs", JsonValueKind.Array), identity.InstallRoot, facts);
        var budgets = new List<KeyValuePair<string, string>>();
        Flatten(Required(request, RequestMember, "budgets", JsonValueKind.Object), BudgetsPath, budgets);
        foreach (var budget in budgets)
            facts.Add(new ClassicCaptureFact(ClassicCaptureFactKind.Budgets, budget.Key, budget.Value));
        var composition = Required(root, string.Empty, CompositionMember, JsonValueKind.Object);
        facts.Add(new ClassicCaptureFact(ClassicCaptureFactKind.Budgets, MaximumPlacementsPath,
            RequiredScalar(composition, CompositionMember, "maximumPlacements", JsonValueKind.Number)));
        facts.Add(new ClassicCaptureFact(ClassicCaptureFactKind.Budgets, ExcludedStatesPath,
            RequiredString(composition, CompositionMember, "excludedStates")));
        facts.Add(new ClassicCaptureFact(ClassicCaptureFactKind.Display, PointSampledPath, PointSampled(composition)));
        facts.Add(new ClassicCaptureFact(ClassicCaptureFactKind.Display, HiddenLayerSetsPath,
            HiddenLayerSets(composition)));
        foreach (var member in RequestMembers)
        {
            facts.Add(new ClassicCaptureFact(ClassicCaptureFactKind.Request, Join(RequestMember, member),
                RequiredScalar(request, RequestMember, member, JsonValueKind.Undefined)));
        }

        facts.Add(new ClassicCaptureFact(ClassicCaptureFactKind.Request, ExplicitPosePath, ExplicitPose(root)));
        facts.Add(new ClassicCaptureFact(ClassicCaptureFactKind.Adapter, AdapterPath, identity.Adapter));
        return facts;
    }

    /// <summary>Normalizes historical full-target captures and current source framing into strict request facts.</summary>
    /// <param name="request">The request recorded by the native capture.</param>
    /// <param name="schema">The already admitted receipt schema.</param>
    /// <param name="facts">The request facts to append.</param>
    private static void ReadFraming(JsonElement request, string schema, List<ClassicCaptureFact> facts)
    {
        // v3 and v4 both require the framing facts; only older receipts may leave them out.
        var current = string.Equals(schema, Schema, StringComparison.Ordinal) ||
                      string.Equals(schema, SchemaV3, StringComparison.Ordinal);
        var hasPreferred = request.TryGetProperty("preferredAspectRatio", out var preferred);
        if (!hasPreferred && current)
        {
            throw Malformed(PreferredAspectRatioPath, "a finite positive number or null");
        }
        double? preferredAspect = hasPreferred && preferred.ValueKind != JsonValueKind.Null
            ? PositiveDouble(preferred, PreferredAspectRatioPath) : null;
        var policy = preferredAspect.HasValue ? SourceAspectPolicy : FillPolicy;
        if (request.TryGetProperty("framingPolicy", out var recorded))
        {
            if (recorded.ValueKind != JsonValueKind.String ||
                !string.Equals(recorded.GetString(), policy, StringComparison.Ordinal))
            {
                throw Malformed(FramingPolicyPath, "'" + policy + "' consistent with the preferred aspect");
            }
        }
        else if (current)
        {
            throw Malformed(FramingPolicyPath, "'fill' or 'source-aspect'");
        }
        if (!request.TryGetProperty("aspectRatio", out var aspect) || aspect.ValueKind != JsonValueKind.Number ||
            !aspect.TryGetSingle(out var cameraAspect) || !float.IsFinite(cameraAspect) || cameraAspect <= 0)
        {
            throw Malformed(AspectRatioPath, "a finite positive camera aspect");
        }
        facts.Add(new ClassicCaptureFact(ClassicCaptureFactKind.Request, FramingPolicyPath, policy));
        facts.Add(new ClassicCaptureFact(ClassicCaptureFactKind.Request, PreferredAspectRatioPath,
            preferredAspect?.ToString("R", CultureInfo.InvariantCulture) ?? "null"));
        facts.Add(new ClassicCaptureFact(ClassicCaptureFactKind.Request, AspectRatioPath,
            cameraAspect.ToString("R", CultureInfo.InvariantCulture)));
    }

    /// <summary>
    ///     Adds the distance fade fact (D9), a request fact as the framing is: a v4 receipt must record on, off or none; a
    ///     v1, v2 or v3 receipt records none and reads as none, since no scene drew a fade before v4.
    /// </summary>
    /// <param name="request">The request recorded by the native capture.</param>
    /// <param name="schema">The already admitted receipt schema.</param>
    /// <param name="facts">The request facts to append.</param>
    /// <exception cref="InvalidDataException">
    ///     A v4 receipt records no fade or another value, or an older receipt records one.
    /// </exception>
    private static void ReadDistanceFade(JsonElement request, string schema, List<ClassicCaptureFact> facts)
    {
        var fade = FadeNone;
        var present = request.TryGetProperty("distanceFade", out var recorded);
        if (string.Equals(schema, Schema, StringComparison.Ordinal))
        {
            var value = present && recorded.ValueKind == JsonValueKind.String ? recorded.GetString() : null;
            fade = value switch
            {
                FadeOn => FadeOn,
                FadeOff => FadeOff,
                FadeNone => FadeNone,
                _ => throw Malformed(DistanceFadePath, "'on', 'off' or 'none'")
            };
        }
        else if (present)
        {
            throw new InvalidDataException("Capture receipt member '" + DistanceFadePath + "' is recorded only by " +
                                           Schema + " receipts.");
        }

        facts.Add(new ClassicCaptureFact(ClassicCaptureFactKind.Request, DistanceFadePath, fade));
    }

    /// <summary>
    ///     Adds the display-blend fact, a request fact as the fade is: the digest a v4 receipt records, else
    ///     <see cref="None" /> (every receipt written before display blends, and every capture without a declaration).
    /// </summary>
    /// <param name="request">The request recorded by the native capture.</param>
    /// <param name="schema">The already admitted receipt schema.</param>
    /// <param name="facts">The request facts to append.</param>
    /// <exception cref="InvalidDataException">
    ///     The member is not 64 uppercase hexadecimal digits, or a receipt older than v4 records it.
    /// </exception>
    private static void ReadDisplayBlends(JsonElement request, string schema, List<ClassicCaptureFact> facts)
    {
        var digest = None;
        if (request.TryGetProperty("displayBlendsDigest", out var recorded))
        {
            if (!string.Equals(schema, Schema, StringComparison.Ordinal))
            {
                throw new InvalidDataException("Capture receipt member '" + DisplayBlendsDigestPath +
                                               "' is recorded only by " + Schema + " receipts.");
            }

            var value = recorded.ValueKind == JsonValueKind.String ? recorded.GetString() : null;
            if (value is not { Length: 64 } ||
                !value.All(static digit => digit is >= '0' and <= '9' or >= 'A' and <= 'F'))
            {
                throw Malformed(DisplayBlendsDigestPath, "64 uppercase hexadecimal digits");
            }

            digest = value;
        }

        facts.Add(new ClassicCaptureFact(ClassicCaptureFactKind.Request, DisplayBlendsDigestPath, digest));
    }

    /// <summary>
    ///     Adds the Game lens fact, a request fact as the fade is: the strength a v4 receipt records, as the shortest
    ///     round-trip invariant text, else <see cref="None" /> (every receipt written before the member, every capture
    ///     without the lens).
    /// </summary>
    /// <param name="request">The request recorded by the native capture.</param>
    /// <param name="schema">The already admitted receipt schema.</param>
    /// <param name="facts">The request facts to append.</param>
    /// <exception cref="InvalidDataException">
    ///     The member is not a finite number above 0 and at most 1, or a receipt older than v4 records it.
    /// </exception>
    private static void ReadGameLens(JsonElement request, string schema, List<ClassicCaptureFact> facts)
    {
        var strength = None;
        if (request.TryGetProperty("gameLens", out var recorded))
        {
            if (!string.Equals(schema, Schema, StringComparison.Ordinal))
            {
                throw new InvalidDataException("Capture receipt member '" + GameLensPath + "' is recorded only by " +
                                               Schema + " receipts.");
            }

            if (recorded.ValueKind != JsonValueKind.Number || !recorded.TryGetDouble(out var value) ||
                !double.IsFinite(value) || value <= 0 || value > 1)
            {
                throw Malformed(GameLensPath, "a finite number above 0 and at most 1");
            }

            strength = value.ToString("R", CultureInfo.InvariantCulture);
        }

        facts.Add(new ClassicCaptureFact(ClassicCaptureFactKind.Request, GameLensPath, strength));
    }

    /// <summary>Reads a finite positive source aspect without accepting strings or overflowing JSON numbers.</summary>
    /// <param name="value">The recorded numeric value.</param>
    /// <param name="path">Its request path for a refusal.</param>
    /// <returns>The exact admitted double.</returns>
    private static double PositiveDouble(JsonElement value, string path)
    {
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out var number) ||
            !double.IsFinite(number) || number <= 0)
        {
            throw Malformed(path, "a finite positive number");
        }
        return number;
    }

    /// <summary>
    ///     Adds the two palette light facts (see the type remarks): <see cref="None" /> for a v1 receipt and for a v2/v3 receipt
    ///     with no programmed material, else the revision and each environment as <c>id=digest@state</c>, joined by
    ///     <c>;</c> in receipt order (the capture writes them ordered by id).
    /// </summary>
    /// <param name="root">The receipt.</param>
    /// <param name="schema">Its schema.</param>
    /// <param name="facts">The facts to add to.</param>
    /// <exception cref="InvalidDataException">A v2/v3 receipt's palette light object is missing or malformed.</exception>
    private static void ReadPaletteLight(JsonElement root, string schema, List<ClassicCaptureFact> facts)
    {
        var revision = None;
        var environments = None;
        if (!string.Equals(schema, SchemaV1, StringComparison.Ordinal))
        {
            var light = Required(root, string.Empty, PaletteLightMember, JsonValueKind.Object);
            var programmed = RequiredInt32(light, PaletteLightMember, "programmedMaterials");
            var list = Required(light, PaletteLightMember, "environments", JsonValueKind.Array);
            if (programmed > 0)
            {
                revision = RequiredString(light, PaletteLightMember, "programRevision");
                var parts = new List<string>();
                var index = 0;
                foreach (var environment in list.EnumerateArray())
                {
                    var prefix = string.Create(CultureInfo.InvariantCulture, $"{EnvironmentsPath}[{index}]");
                    if (environment.ValueKind != JsonValueKind.Object) throw Malformed(prefix, "an object");
                    parts.Add(RequiredString(environment, prefix, "id") + "=" +
                              OptionalString(environment, prefix, "digest") + "@" +
                              OptionalString(environment, prefix, "state"));
                    index++;
                }

                environments = parts.Count == 0 ? None : string.Join(";", parts);
            }
        }

        facts.Add(new ClassicCaptureFact(ClassicCaptureFactKind.Lighting, ProgramRevisionPath, revision));
        facts.Add(new ClassicCaptureFact(ClassicCaptureFactKind.Lighting, EnvironmentsPath, environments));
    }

    /// <summary>
    ///     Adds the lens state fact (see the type remarks): <see cref="None" /> without the member, else
    ///     <c>fade=F;ahead=X,Y,Z;artFade=A</c>, each number as the shortest round-trip invariant text.
    /// </summary>
    /// <param name="root">The receipt.</param>
    /// <param name="schema">Its schema.</param>
    /// <param name="facts">The facts to add to.</param>
    /// <exception cref="InvalidDataException">
    ///     The member is malformed, or a receipt older than v4 records it.
    /// </exception>
    private static void ReadLensState(JsonElement root, string schema, List<ClassicCaptureFact> facts)
    {
        var state = None;
        if (root.TryGetProperty(PaletteLightMember, out var light) && light.ValueKind == JsonValueKind.Object &&
            light.TryGetProperty("lens", out var lens))
        {
            if (!string.Equals(schema, Schema, StringComparison.Ordinal))
            {
                throw new InvalidDataException("Capture receipt member '" + LensStatePath + "' is recorded only by " +
                                               Schema + " receipts.");
            }

            if (lens.ValueKind != JsonValueKind.Object)
            {
                throw Malformed(LensStatePath, "an object");
            }

            var fade = LensNumber(lens, "fade");
            var artFade = LensNumber(lens, "artFade");
            if (!lens.TryGetProperty("ahead", out var ahead) || ahead.ValueKind != JsonValueKind.Array ||
                ahead.GetArrayLength() != 3)
            {
                throw Malformed(LensStatePath + ".ahead", "an array of three finite numbers");
            }

            var axes = ahead.EnumerateArray().Select(static axis =>
                axis.ValueKind == JsonValueKind.Number && axis.TryGetDouble(out var value) && double.IsFinite(value)
                    ? value.ToString("R", CultureInfo.InvariantCulture)
                    : throw Malformed(LensStatePath + ".ahead", "an array of three finite numbers")).ToArray();
            state = "fade=" + fade + ";ahead=" + string.Join(",", axes) + ";artFade=" + artFade;
        }

        facts.Add(new ClassicCaptureFact(ClassicCaptureFactKind.Lighting, LensStatePath, state));
    }

    /// <summary>One of the lens state's two fades, a finite number from 0 to 1, as round-trip invariant text.</summary>
    private static string LensNumber(JsonElement lens, string name)
    {
        if (!lens.TryGetProperty(name, out var member) || member.ValueKind != JsonValueKind.Number ||
            !member.TryGetDouble(out var value) || !double.IsFinite(value) || value < 0 || value > 1)
        {
            throw Malformed(LensStatePath + "." + name, "a finite number from 0 to 1");
        }

        return value.ToString("R", CultureInfo.InvariantCulture);
    }

    /// <summary>Reads the inputs: their count, then each one's relative path, length, digest and note.</summary>
    /// <param name="inputs">The inputs array.</param>
    /// <param name="installRoot">The install root.</param>
    /// <param name="facts">The facts to add to.</param>
    private static void ReadInputs(JsonElement inputs, string installRoot, List<ClassicCaptureFact> facts)
    {
        facts.Add(new ClassicCaptureFact(ClassicCaptureFactKind.Inputs, "inputs.count",
            inputs.GetArrayLength().ToString(CultureInfo.InvariantCulture)));
        var index = 0;
        foreach (var input in inputs.EnumerateArray())
        {
            var prefix = string.Create(CultureInfo.InvariantCulture, $"inputs[{index}]");
            if (input.ValueKind != JsonValueKind.Object) throw Malformed(prefix, "an object");
            facts.Add(new ClassicCaptureFact(ClassicCaptureFactKind.Inputs, prefix + ".path",
                RelativeInputPath(RequiredString(input, prefix, "path"), installRoot)));
            facts.Add(new ClassicCaptureFact(ClassicCaptureFactKind.Inputs, prefix + ".length",
                RequiredScalar(input, prefix, "length", JsonValueKind.Number)));
            facts.Add(new ClassicCaptureFact(ClassicCaptureFactKind.Inputs, prefix + ".sha256",
                OptionalString(input, prefix, "sha256")));
            facts.Add(new ClassicCaptureFact(ClassicCaptureFactKind.Inputs, prefix + ".note",
                OptionalString(input, prefix, "note")));
            index++;
        }
    }

    /// <summary>Every leaf outside the facts, timings and output identity.</summary>
    /// <param name="root">The receipt.</param>
    /// <returns>The context leaves, each path once.</returns>
    private static List<KeyValuePair<string, string>> ReadContext(JsonElement root)
    {
        var leaves = new List<KeyValuePair<string, string>>();
        Flatten(root, string.Empty, leaves);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var context = new List<KeyValuePair<string, string>>(leaves.Count);
        foreach (var leaf in leaves)
        {
            if (IsContext(leaf.Key) && seen.Add(leaf.Key)) context.Add(leaf);
        }

        return context;
    }

    /// <summary>Whether a leaf path is context: not under any fact, timing or output prefix.</summary>
    /// <param name="path">The leaf path.</param>
    /// <returns>True for context.</returns>
    private static bool IsContext(string path)
    {
        foreach (var prefix in NonContextPrefixes)
        {
            if (IsUnder(path, prefix)) return false;
        }

        return true;
    }

    /// <summary>Whether a path is a prefix itself or lies below it (as a member or an element).</summary>
    /// <param name="path">The path.</param>
    /// <param name="prefix">The prefix.</param>
    /// <returns>True when the path is at or below the prefix.</returns>
    private static bool IsUnder(string path, string prefix)
    {
        if (!path.StartsWith(prefix, StringComparison.Ordinal)) return false;
        return path.Length == prefix.Length || path[prefix.Length] is '.' or '[';
    }

    /// <summary>Flattens a JSON value into its leaves; an empty object or array is a leaf of its own.</summary>
    /// <param name="element">The value.</param>
    /// <param name="path">Its path; empty for the root.</param>
    /// <param name="leaves">The leaves to add to.</param>
    private static void Flatten(JsonElement element, string path, List<KeyValuePair<string, string>> leaves)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                FlattenObject(element, path, leaves);
                break;
            case JsonValueKind.Array:
                FlattenArray(element, path, leaves);
                break;
            default:
                leaves.Add(new KeyValuePair<string, string>(path, Scalar(element)));
                break;
        }
    }

    /// <summary>Flattens an object's members.</summary>
    /// <param name="element">The object.</param>
    /// <param name="path">Its path.</param>
    /// <param name="leaves">The leaves to add to.</param>
    private static void FlattenObject(JsonElement element, string path, List<KeyValuePair<string, string>> leaves)
    {
        var members = 0;
        foreach (var property in element.EnumerateObject())
        {
            members++;
            Flatten(property.Value, Join(path, property.Name), leaves);
        }

        if (members == 0) leaves.Add(new KeyValuePair<string, string>(path, "{}"));
    }

    /// <summary>Flattens an array's elements.</summary>
    /// <param name="element">The array.</param>
    /// <param name="path">Its path.</param>
    /// <param name="leaves">The leaves to add to.</param>
    private static void FlattenArray(JsonElement element, string path, List<KeyValuePair<string, string>> leaves)
    {
        var index = 0;
        foreach (var item in element.EnumerateArray())
        {
            Flatten(item, string.Create(CultureInfo.InvariantCulture, $"{path}[{index}]"), leaves);
            index++;
        }

        if (index == 0) leaves.Add(new KeyValuePair<string, string>(path, "[]"));
    }

    /// <summary>A member's path below its parent's.</summary>
    /// <param name="parent">The parent's path; empty for the root.</param>
    /// <param name="name">The member.</param>
    /// <returns>The member's path.</returns>
    private static string Join(string parent, string name)
    {
        return parent.Length == 0 ? name : parent + "." + name;
    }

    /// <summary>A scalar's text: the string itself, or the raw JSON of a number, boolean or null.</summary>
    /// <param name="element">The scalar.</param>
    /// <returns>The text.</returns>
    private static string Scalar(JsonElement element)
    {
        return element.ValueKind == JsonValueKind.String ? element.GetString() ?? string.Empty : element.GetRawText();
    }

    /// <summary>An input's path relative to the install root, so an install moved elsewhere still compares.</summary>
    /// <param name="path">The recorded path: a file under the root, or the marker entry when no alternative existed.</param>
    /// <param name="installRoot">The install root.</param>
    /// <returns>The relative path, or the recorded text when it is not a fully qualified path.</returns>
    private static string RelativeInputPath(string path, string installRoot)
    {
        return Path.IsPathFullyQualified(path) && Path.IsPathFullyQualified(installRoot)
            ? Path.GetRelativePath(installRoot, path)
            : path;
    }

    /// <summary>The faithful-filtering setting; absent (a receipt from before 2026-10-10) reads as the default, false.</summary>
    /// <param name="composition">The composition object.</param>
    /// <returns>"true" or "false".</returns>
    private static string PointSampled(JsonElement composition)
    {
        if (!composition.TryGetProperty("pointSampledTextures", out var value)) return "false";
        return value.ValueKind switch
        {
            JsonValueKind.True or JsonValueKind.False => value.GetRawText(),
            _ => throw Malformed(PointSampledPath, "a boolean")
        };
    }

    /// <summary>
    ///     The layer sets turned off as one canonical text (ordinal order, each once, comma-separated), since the viewer
    ///     treats them as a set; absent (a receipt from before 2026-10-10) reads as none, the default.
    /// </summary>
    /// <param name="composition">The composition object.</param>
    /// <returns>The canonical text, or <see cref="None" />.</returns>
    private static string HiddenLayerSets(JsonElement composition)
    {
        if (!composition.TryGetProperty("hiddenLayerSets", out var value)) return None;
        if (value.ValueKind != JsonValueKind.Array) throw Malformed(HiddenLayerSetsPath, "an array of strings");
        var ids = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var id in value.EnumerateArray())
        {
            if (id.ValueKind != JsonValueKind.String) throw Malformed(HiddenLayerSetsPath, "an array of strings");
            ids.Add(id.GetString() ?? string.Empty);
        }

        return ids.Count == 0 ? None : string.Join(",", ids);
    }

    /// <summary>The explicit pose as one text (each member's raw number in receipt order), or <see cref="None" />.</summary>
    /// <param name="root">The receipt.</param>
    /// <returns>The pose text.</returns>
    private static string ExplicitPose(JsonElement root)
    {
        if (!root.TryGetProperty("camera", out var camera) || camera.ValueKind != JsonValueKind.Object ||
            !camera.TryGetProperty("explicitPose", out var pose) || pose.ValueKind == JsonValueKind.Null)
            return None;
        if (pose.ValueKind != JsonValueKind.Object) throw Malformed(ExplicitPosePath, "an object");
        var text = new StringBuilder();
        foreach (var property in pose.EnumerateObject())
        {
            if (text.Length > 0) text.Append(';');
            text.Append(property.Name).Append('=').Append(Scalar(property.Value));
        }

        return text.ToString();
    }

    /// <summary>A required object or array member.</summary>
    /// <param name="parent">The object holding it.</param>
    /// <param name="parentPath">The holder's path, for the message; empty for the root.</param>
    /// <param name="name">The member.</param>
    /// <param name="kind">The kind it must have: <see cref="JsonValueKind.Object" /> or <see cref="JsonValueKind.Array" />.</param>
    /// <returns>The member's value.</returns>
    private static JsonElement Required(JsonElement parent, string parentPath, string name, JsonValueKind kind)
    {
        if (!parent.TryGetProperty(name, out var value) || value.ValueKind != kind)
            throw Malformed(Join(parentPath, name), kind == JsonValueKind.Array ? "an array" : "an object");
        return value;
    }

    /// <summary>A required string member.</summary>
    /// <param name="parent">The object holding it.</param>
    /// <param name="parentPath">The holder's path, for the message; empty for the root.</param>
    /// <param name="name">The member.</param>
    /// <returns>The string.</returns>
    private static string RequiredString(JsonElement parent, string parentPath, string name)
    {
        if (!parent.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
            throw Malformed(Join(parentPath, name), "a string");
        return value.GetString() ?? string.Empty;
    }

    /// <summary>An optional string member, or <see cref="None" /> when it is absent or null.</summary>
    /// <param name="parent">The object holding it.</param>
    /// <param name="parentPath">The holder's path, for the message.</param>
    /// <param name="name">The member.</param>
    /// <returns>The string or <see cref="None" />.</returns>
    private static string OptionalString(JsonElement parent, string parentPath, string name)
    {
        if (!parent.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null) return None;
        if (value.ValueKind != JsonValueKind.String) throw Malformed(Join(parentPath, name), "a string or null");
        return value.GetString() ?? string.Empty;
    }

    /// <summary>A required boolean member.</summary>
    /// <param name="parent">The object holding it.</param>
    /// <param name="parentPath">The holder's path, for the message; empty for the root.</param>
    /// <param name="name">The member.</param>
    /// <returns>The boolean.</returns>
    private static bool RequiredBoolean(JsonElement parent, string parentPath, string name)
    {
        if (!parent.TryGetProperty(name, out var value) ||
            value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw Malformed(Join(parentPath, name), "a boolean");
        return value.GetBoolean();
    }

    /// <summary>A required 32-bit integer member.</summary>
    /// <param name="parent">The object holding it.</param>
    /// <param name="parentPath">The holder's path, for the message.</param>
    /// <param name="name">The member.</param>
    /// <returns>The integer.</returns>
    private static int RequiredInt32(JsonElement parent, string parentPath, string name)
    {
        if (!parent.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number ||
            !value.TryGetInt32(out var number))
            throw Malformed(Join(parentPath, name), "a 32-bit integer");
        return number;
    }

    /// <summary>A required scalar member's text.</summary>
    /// <param name="parent">The object holding it.</param>
    /// <param name="parentPath">The holder's path, for the message.</param>
    /// <param name="name">The member.</param>
    /// <param name="kind">The kind it must have, or <see cref="JsonValueKind.Undefined" /> for any scalar.</param>
    /// <returns>The scalar's text.</returns>
    private static string RequiredScalar(JsonElement parent, string parentPath, string name, JsonValueKind kind)
    {
        if (!parent.TryGetProperty(name, out var value) ||
            value.ValueKind is JsonValueKind.Object or JsonValueKind.Array or JsonValueKind.Undefined ||
            (kind != JsonValueKind.Undefined && value.ValueKind != kind))
            throw Malformed(Join(parentPath, name), kind == JsonValueKind.Number ? "a number" : "a scalar");
        return Scalar(value);
    }

    /// <summary>The exception for a missing or malformed member.</summary>
    /// <param name="path">The member's path.</param>
    /// <param name="expected">What it should be.</param>
    /// <returns>The exception.</returns>
    private static InvalidDataException Malformed(string path, string expected)
    {
        return new InvalidDataException("Capture receipt member '" + path + "' is missing or is not " + expected + ".");
    }

    /// <summary>The receipt members read before its facts.</summary>
    /// <param name="Profile">The game.</param>
    /// <param name="EntryId">The entry id.</param>
    /// <param name="InstallRoot">The install root.</param>
    /// <param name="Adapter">The adapter's description.</param>
    private sealed record ReceiptIdentity(string Profile, string EntryId, string InstallRoot, string Adapter);
}
