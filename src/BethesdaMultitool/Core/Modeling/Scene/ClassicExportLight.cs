using System.Globalization;
using BethesdaMultitool.Core.Worlds;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene;

/// <summary>
///     Whether a classic game's export carries the game's light (the default) or the plain unlit colors: the one choice
///     the workflows parse from <c>--light game|none</c> (and the GUI's "Game light" checkbox) and hand every reader
///     through <see cref="ClassicExportLight.AppOption" />.
/// </summary>
internal enum ClassicExportLightMode
{
    /// <summary>The game's light baked at one reference state (<c>--light game</c>, the default).</summary>
    Game,

    /// <summary>The plain unlit colors (<c>--light none</c>, the unchecked "Game light" box).</summary>
    None
}

/// <summary>
///     Lowers a classic export's palette light programs before EITHER writer sees the document (LIT-EXPORT design 2026-11-11,
///     stage 1): Shared's GLB and Blender writers do not read <see cref="SceneMaterialSource.PaletteLight" /> and would
///     write a programmed material in its default palette, so BMT bakes first and both writers receive the same lit
///     document. Also holds the export light choice and the export's light row.
/// </summary>
/// <remarks>
///     <para>
///         <b>The lowering.</b> <see cref="Lower(ModelDocument, Func{string, ScenePaletteLightEnvironment}, string, string, CancellationToken)" />
///         calls Shared's public <see cref="ScenePaletteLightBake.Bake" /> at
///         <see cref="ScenePaletteLightBakeMoment.Static" />: the eye-attached lights, eye ranges, view-depth terms, grid
///         bonuses and posts are dropped (stated approximation A1; A2 for Arena's 2,048 eye range) and named in the row.
///         The bake leaves a programmed mesh drawn by several nodes as its fallback (Shared request R4 is not available),
///         so every further node drawing such a mesh first gets its own index; after the bake, a copy whose baked mesh is
///         identical to the original's or to an earlier kept copy of the same mesh is dropped and its node points at that
///         mesh (the design's sharing rule: nodes that resolve to identical rows share one mesh). The baked variants keep
///         the source sampler; each is given a Nearest copy of it, so a viewer fetches the baked palette colors instead of
///         blending neighbors (A7 states the residual for viewers that ignore the sampler).
///     </para>
///     <para>
///         <b>What stays as it was.</b> A document whose primitives name no program comes back as the same instance.
///         Otherwise every original node, mesh, material, image and sampler keeps its index; nodes are rebuilt only where
///         they now draw a copy (every constructor field and init property kept), meshes only where the bake changed them,
///         and materials, images and samplers are only appended (the bake's variants and images, this step's Nearest
///         samplers). Scenes, animations, skins, units, basis, native states, layer sets, palettes, cameras, extras,
///         source identity, provenance and reflected faces are carried by reference. The programmed source materials stay
///         in the list (the bake keeps them, unreferenced by the baked primitives).
///     </para>
///     <para>
///         <b>The row.</b> The design (5.5) wants a <c>material.palette-light-baked</c> feature row in each writer's
///         fidelity report and the GLB's <c>multitoolFidelity</c> carrier. Writers build those rows themselves and take no
///         rows from a reader (Shared request R2, Stage B, not available), so stage 1 states the record as the document's
///         FIRST diagnostic (the convert report shows the first sixteen source diagnostics), with the same code.
///     </para>
/// </remarks>
internal static class ClassicExportLight
{
    /// <summary>The app option key a reader reads the choice from; absent means the read is not an export.</summary>
    public const string AppOption = "bmt.light";

    /// <summary>The option value of <see cref="ClassicExportLightMode.Game" />.</summary>
    public const string GameValue = "game";

    /// <summary>The option value of <see cref="ClassicExportLightMode.None" />.</summary>
    public const string NoneValue = "none";

    /// <summary>The row code of a lit export (design 5.5).</summary>
    public const string BakedCode = "material.palette-light-baked";

    /// <summary>The row code of an export the game's light was not applied to (design 5.5).</summary>
    public const string NotAppliedCode = "material.palette-light-not-applied";

    /// <summary>The reason of an unlit export (<c>--light none</c>).</summary>
    public const string UnlitExportReason = "unlit export requested";

    /// <summary>The reason a Battlespire level without its LEVELS.TXT line exports unlit (L4_OLD).</summary>
    public const string NoLevelsLineReason = "no LEVELS.TXT line names this level";

    /// <summary>The reason a Redguard map no WORLD.INI world registers exports raw (HIDEOUT).</summary>
    public const string NoWorldReason = "no WORLD.INI world registers this map";

    /// <summary>
    ///     The reason a Redguard map exports raw when WORLD.INI is absent or refused (the reader adds the registry's status
    ///     and reason): whether a world registers the map is not known.
    /// </summary>
    public const string NoRegistryReason = "WORLD.INI could not be read, so no world's light is known for this map";

    /// <summary>The reason an Arena exterior read as a file exports raw.</summary>
    public const string NoSkyMomentReason = "no sky moment for a file without its location";

    /// <summary>The moment every stage 1 export is baked at.</summary>
    public const string StaticMoment = "static";

    /// <summary>The largest output-to-input triangle ratio a split may reach per primitive (Shared's default).</summary>
    private const double SplitBudget = 9;

    /// <summary>Parses an option value: <c>game</c> or <c>none</c>, ignoring case.</summary>
    /// <param name="text">The value, or null.</param>
    /// <param name="mode">The choice when the value parses, else <see cref="ClassicExportLightMode.Game" />.</param>
    /// <returns>Whether the value parses.</returns>
    public static bool TryParseMode(string? text, out ClassicExportLightMode mode)
    {
        if (string.Equals(text, GameValue, StringComparison.OrdinalIgnoreCase))
        {
            mode = ClassicExportLightMode.Game;
            return true;
        }

        if (string.Equals(text, NoneValue, StringComparison.OrdinalIgnoreCase))
        {
            mode = ClassicExportLightMode.None;
            return true;
        }

        mode = ClassicExportLightMode.Game;
        return false;
    }

    /// <summary>The option value of a choice.</summary>
    /// <param name="mode">The choice.</param>
    /// <returns><c>game</c> or <c>none</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The choice is not defined.</exception>
    public static string OptionValue(ClassicExportLightMode mode)
    {
        return mode switch
        {
            ClassicExportLightMode.Game => GameValue,
            ClassicExportLightMode.None => NoneValue,
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };
    }

    /// <summary>The choice a read was given, or null when the read is not an export (no <see cref="AppOption" />).</summary>
    /// <param name="appOptions">The read's app options.</param>
    /// <returns>The choice, or null.</returns>
    /// <exception cref="ArgumentNullException">The options are null.</exception>
    /// <exception cref="ArgumentException">The option holds a value other than <c>game</c> or <c>none</c>.</exception>
    public static ClassicExportLightMode? ModeOf(IReadOnlyDictionary<string, string> appOptions)
    {
        ArgumentNullException.ThrowIfNull(appOptions);
        if (!appOptions.TryGetValue(AppOption, out var value))
        {
            return null;
        }

        return TryParseMode(value, out var mode)
            ? mode
            : throw new ArgumentException("The " + AppOption + " option is '" + value + "'; it takes " + GameValue +
                                          " or " + NoneValue + ".", nameof(appOptions));
    }

    /// <summary>
    ///     The default (first) state id every environment the document's programmed primitives name agrees on, or null
    ///     for a document whose primitives name no program.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="resolve">Resolves environment ids.</param>
    /// <returns>The state id, or null.</returns>
    /// <exception cref="InvalidOperationException">An environment does not resolve, or two disagree on their first state.</exception>
    public static string? DefaultStateId(ModelDocument document, Func<string, ScenePaletteLightEnvironment?> resolve)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(resolve);
        string? found = null;
        foreach (var mesh in document.Meshes)
        {
            foreach (var primitive in mesh.Primitives)
            {
                if (ProgramOf(document, primitive) is not { } program)
                {
                    continue;
                }

                var environment = resolve(program.Environment) ??
                                  throw new InvalidOperationException("The palette light environment " +
                                                                      program.Environment + " does not resolve.");
                var state = environment.States[0].Id;
                if (found is not null && !string.Equals(found, state, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("The document's palette light environments start in different " +
                                                        "states (" + found + ", " + state + "); name the state.");
                }

                found = state;
            }
        }

        return found;
    }

    /// <summary>Lowers a document through the export's registry (see the type remarks).</summary>
    /// <param name="document">The read document.</param>
    /// <param name="registry">The export's registry, which the reader published the document's environments to.</param>
    /// <param name="stateId">The state every environment is baked in.</param>
    /// <param name="stateDescription">The state in words, for the row (for example "interior: NORMAL.LGT, level lights").</param>
    /// <param name="cancellationToken">Cancels between primitives.</param>
    /// <returns>The same instance when no primitive names a program, else the lit document.</returns>
    /// <exception cref="ArgumentException">A state does not exist in a program's environment, or a text is blank.</exception>
    /// <exception cref="InvalidDataException">The document fails palette light validation (an environment does not resolve).</exception>
    public static ModelDocument Lower(ModelDocument document, ClassicPaletteLightRegistry registry, string stateId,
        string stateDescription, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(registry);
        return Lower(document, registry.Resolve, stateId, stateDescription, cancellationToken);
    }

    /// <summary>Lowers a document (see the type remarks).</summary>
    /// <param name="document">The read document.</param>
    /// <param name="resolve">Resolves the environment ids the document's programs name.</param>
    /// <param name="stateId">The state every environment is baked in.</param>
    /// <param name="stateDescription">The state in words, for the row.</param>
    /// <param name="cancellationToken">Cancels between primitives.</param>
    /// <returns>The same instance when no primitive names a program, else the lit document.</returns>
    /// <exception cref="ArgumentException">A state does not exist in a program's environment, or a text is blank.</exception>
    /// <exception cref="InvalidDataException">The document fails palette light validation (an environment does not resolve).</exception>
    public static ModelDocument Lower(ModelDocument document, Func<string, ScenePaletteLightEnvironment?> resolve,
        string stateId, string stateDescription, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(resolve);
        ArgumentException.ThrowIfNullOrWhiteSpace(stateId);
        ArgumentException.ThrowIfNullOrWhiteSpace(stateDescription);
        if (!document.Meshes.Any(mesh => IsProgrammed(document, mesh)))
        {
            return document;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var originalMeshes = document.Meshes.Count;
        var meshes = document.Meshes.ToList();
        var nodes = document.Nodes.ToArray();
        var origins = new List<int>();
        var drawn = new HashSet<int>();
        for (var node = 0; node < nodes.Length; node++)
        {
            if (nodes[node].MeshIndex is not { } mesh || (uint)mesh >= (uint)originalMeshes ||
                !IsProgrammed(document, document.Meshes[mesh]))
            {
                continue;
            }

            if (drawn.Add(mesh))
            {
                continue;
            }

            origins.Add(mesh);
            meshes.Add(document.Meshes[mesh]);
            nodes[node] = Rebind(nodes[node], meshes.Count - 1);
        }

        var split = origins.Count == 0
            ? document
            : Rebuild(document, nodes, meshes, document.Materials, document.Samplers, document.Diagnostics);
        var dropped = StaticDrops(split, resolve);
        var baked = ScenePaletteLightBake.Bake(split, resolve, stateId, ScenePaletteLightBakeMoment.Static,
            SplitBudget, cancellationToken);
        var result = baked.Document;

        // The sharing rule: a copy whose baked mesh equals the original's, or an earlier kept copy of the same mesh,
        // is dropped and its node points at that mesh. Kept copies are appended after the original meshes.
        var finalMeshes = result.Meshes.Take(originalMeshes).ToList();
        var kept = new Dictionary<int, List<int>>();
        var target = new int[origins.Count];
        for (var copy = 0; copy < origins.Count; copy++)
        {
            var origin = origins[copy];
            var candidate = result.Meshes[originalMeshes + copy];
            if (!kept.TryGetValue(origin, out var siblings))
            {
                kept[origin] = siblings = [];
            }

            int? same = SameMesh(finalMeshes[origin], candidate) ? origin : null;
            foreach (var sibling in siblings)
            {
                if (same is not null)
                {
                    break;
                }

                if (SameMesh(finalMeshes[sibling], candidate))
                {
                    same = sibling;
                }
            }

            if (same is null)
            {
                finalMeshes.Add(candidate);
                same = finalMeshes.Count - 1;
                siblings.Add(same.Value);
            }

            target[copy] = same.Value;
        }

        var finalNodes = document.Nodes.ToArray();
        for (var node = 0; node < finalNodes.Length; node++)
        {
            if (nodes[node].MeshIndex is { } mesh && mesh >= originalMeshes)
            {
                var final = target[mesh - originalMeshes];
                finalNodes[node] = final == document.Nodes[node].MeshIndex
                    ? document.Nodes[node]
                    : Rebind(document.Nodes[node], final);
            }
        }

        var materials = result.Materials.ToList();
        var samplers = result.Samplers.ToList();
        for (var index = document.Materials.Count; index < materials.Count; index++)
        {
            var material = materials[index];
            if (material.Texture is not { } binding)
            {
                continue;
            }

            var nearest = NearestSampler(samplers, binding.SamplerIndex);
            if (nearest != binding.SamplerIndex)
            {
                materials[index] = WithTexture(material, binding with { SamplerIndex = nearest });
            }
        }

        var row = BakedRow(stateId, stateDescription, dropped, baked.ExactTriangles, baked.ApproximatedTriangles,
            baked.UnsupportedTriangles, baked.LargestProvedColorDifference, baked.LargestObservedColorDifference);
        return Rebuild(result, finalNodes, finalMeshes, materials, samplers, [row, .. result.Diagnostics]);
    }

    /// <summary>The row of a lit export (design 5.5): Information when every triangle is exact, else a Warning.</summary>
    /// <param name="stateId">The state the light is baked in.</param>
    /// <param name="stateDescription">The state in words (the world, level or moment and its tables).</param>
    /// <param name="dropped">The stages the static moment drops, by name (for example "post IndexRemapByPointer").</param>
    /// <param name="exact">Triangles exact by proof.</param>
    /// <param name="approximated">Triangles with a proved bound.</param>
    /// <param name="unsupported">Triangles without a proved bound.</param>
    /// <param name="provedDifference">The largest proved per-channel bound over approximated triangles, of 255.</param>
    /// <param name="observedDifference">The largest observed (not proved) difference over unsupported triangles, of 255.</param>
    /// <returns>The row, code <see cref="BakedCode" />.</returns>
    /// <exception cref="ArgumentException">A text is blank, or a dropped name is blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A count or difference is negative.</exception>
    public static SceneDiagnostic BakedRow(string stateId, string stateDescription, IEnumerable<string> dropped,
        int exact, int approximated, int unsupported, int provedDifference, int observedDifference)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stateId);
        ArgumentException.ThrowIfNullOrWhiteSpace(stateDescription);
        ArgumentNullException.ThrowIfNull(dropped);
        ArgumentOutOfRangeException.ThrowIfNegative(exact);
        ArgumentOutOfRangeException.ThrowIfNegative(approximated);
        ArgumentOutOfRangeException.ThrowIfNegative(unsupported);
        ArgumentOutOfRangeException.ThrowIfNegative(provedDifference);
        ArgumentOutOfRangeException.ThrowIfNegative(observedDifference);
        var names = dropped.ToArray();
        if (names.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("A dropped stage needs a name.", nameof(dropped));
        }

        var isExact = approximated == 0 && unsupported == 0;
        var text = string.Create(CultureInfo.InvariantCulture,
            $"The game's light is baked into the textures in state {stateId} ({stateDescription}), at the {StaticMoment} moment (no camera); lit materials sample Nearest. Dropped: {(names.Length == 0 ? "nothing" : string.Join(", ", names))}. Triangles: {exact} exact, {approximated} approximated (largest proved difference {provedDifference} of 255), {unsupported} without a proved bound (largest observed difference {observedDifference} of 255: observed, not a bound). Outcome {(isExact ? "Exact" : "Degraded")}.");
        return new SceneDiagnostic(BakedCode, DocumentText.Raw(text),
            isExact ? SceneDiagnosticSeverity.Information : SceneDiagnosticSeverity.Warning);
    }

    /// <summary>
    ///     The row of an export the game's light was not applied to (design 5.5): Information for
    ///     <see cref="UnlitExportReason" />, a Warning for a document that could not be lit.
    /// </summary>
    /// <param name="reason">Why (<see cref="UnlitExportReason" />, <see cref="NoLevelsLineReason" />,
    ///     <see cref="NoWorldReason" />, <see cref="NoRegistryReason" />, <see cref="NoSkyMomentReason" /> or a reader's
    ///     own).</param>
    /// <returns>The row, code <see cref="NotAppliedCode" />.</returns>
    /// <exception cref="ArgumentException">The reason is blank.</exception>
    public static SceneDiagnostic NotAppliedRow(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        var requested = string.Equals(reason, UnlitExportReason, StringComparison.Ordinal);
        return new SceneDiagnostic(NotAppliedCode,
            DocumentText.Raw("The game's light is not applied: " + reason + "."),
            requested ? SceneDiagnosticSeverity.Information : SceneDiagnosticSeverity.Warning);
    }

    /// <summary>A copy of a document with a row as its FIRST diagnostic and every other member kept.</summary>
    /// <param name="document">The document.</param>
    /// <param name="row">The row.</param>
    /// <returns>The copy.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The document already holds the most diagnostics.</exception>
    public static ModelDocument WithRow(ModelDocument document, SceneDiagnostic row)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(row);
        return Rebuild(document, document.Nodes, document.Meshes, document.Materials, document.Samplers,
            [row, .. document.Diagnostics]);
    }

    /// <summary>The program a primitive's material carries, or null.</summary>
    private static ScenePaletteLightProgram? ProgramOf(ModelDocument document, ScenePrimitive primitive)
    {
        return primitive.MaterialIndex is { } index && (uint)index < (uint)document.Materials.Count
            ? document.Materials[index].Source?.PaletteLight
            : null;
    }

    /// <summary>Whether any primitive of a mesh names a program.</summary>
    private static bool IsProgrammed(ModelDocument document, SceneMesh mesh)
    {
        return mesh.Primitives.Any(primitive => ProgramOf(document, primitive) is not null);
    }

    /// <summary>
    ///     The stages the static moment drops over every programmed primitive the bake will lower (meshes some node
    ///     draws), by Shared's names: the rule of <c>ScenePaletteLightBake.StaticForm</c>, which reports them only as text.
    ///     Eye-attached lights and eye ranges count only in a light set some term of the program reads.
    /// </summary>
    private static string[] StaticDrops(ModelDocument document, Func<string, ScenePaletteLightEnvironment?> resolve)
    {
        var dropped = new HashSet<string>(StringComparer.Ordinal);
        var drawn = new HashSet<int>();
        foreach (var node in document.Nodes)
        {
            if (node.MeshIndex is { } mesh && (uint)mesh < (uint)document.Meshes.Count)
            {
                drawn.Add(mesh);
            }
        }

        foreach (var mesh in drawn)
        {
            foreach (var primitive in document.Meshes[mesh].Primitives)
            {
                if (ProgramOf(document, primitive) is not { } program)
                {
                    continue;
                }

                foreach (var term in program.Row.Terms)
                {
                    if (term.Kind is ScenePaletteLightTermKind.ViewDepthLinear or
                        ScenePaletteLightTermKind.ChebyshevGridBonus)
                    {
                        dropped.Add(term.Kind.ToString());
                    }
                }

                if (program.Post is { } post)
                {
                    dropped.Add("post " + post.Kind);
                }

                if (resolve(program.Environment) is not { } environment)
                {
                    continue;
                }

                // Only the light sets a term of this program reads: a program without a light term (Arena's look (a), a
                // Constant row) drops none of the environment's eye-attached lights or eye ranges.
                var read = program.Row.Terms.Select(static term => term.LightSet).OfType<string>()
                    .ToHashSet(StringComparer.Ordinal);
                foreach (var set in environment.LightSets.Where(set => read.Contains(set.Id)))
                {
                    if (set.EyeRange is not null)
                    {
                        dropped.Add("eye range");
                    }

                    if (set.Lights.Any(static light => light.Attachment == ScenePaletteLightAttachment.Eye))
                    {
                        dropped.Add("eye-attached lights");
                    }
                }
            }
        }

        return dropped.Order(StringComparer.Ordinal).ToArray();
    }

    /// <summary>
    ///     Whether two baked meshes are the same: the same instance, or the same name, extras, rest weights and, per
    ///     primitive, the same instance or the same bake output (name, vertices, indices, material, color encoding, normal
    ///     mode and extras, with every other member the same reference or empty on both).
    /// </summary>
    private static bool SameMesh(SceneMesh a, SceneMesh b)
    {
        if (ReferenceEquals(a, b))
        {
            return true;
        }

        if (!string.Equals(a.Name, b.Name, StringComparison.Ordinal) ||
            !string.Equals(a.ExtrasJson, b.ExtrasJson, StringComparison.Ordinal) ||
            !SameSequence(a.MorphWeights, b.MorphWeights) || a.Primitives.Count != b.Primitives.Count)
        {
            return false;
        }

        for (var index = 0; index < a.Primitives.Count; index++)
        {
            if (!SamePrimitive(a.Primitives[index], b.Primitives[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Whether two primitives are the same instance or the same bake output (see <see cref="SameMesh" />).</summary>
    private static bool SamePrimitive(ScenePrimitive a, ScenePrimitive b)
    {
        if (ReferenceEquals(a, b))
        {
            return true;
        }

        return string.Equals(a.Name, b.Name, StringComparison.Ordinal) && a.MaterialIndex == b.MaterialIndex &&
               a.ColorEncoding == b.ColorEncoding && a.NormalMode == b.NormalMode && a.Purpose == b.Purpose &&
               a.PrimaryColorAttributeIndex == b.PrimaryColorAttributeIndex &&
               string.Equals(a.ExtrasJson, b.ExtrasJson, StringComparison.Ordinal) &&
               ReferenceEquals(a.SkinInfluences, b.SkinInfluences) && ReferenceEquals(a.Tangents, b.Tangents) &&
               ReferenceEquals(a.Faces, b.Faces) && ReferenceEquals(a.PointIndices, b.PointIndices) &&
               ReferenceEquals(a.NormalProvenance, b.NormalProvenance) &&
               a.MorphTargets.SequenceEqual(b.MorphTargets) && a.Attributes.SequenceEqual(b.Attributes) &&
               a.AdditionalTextureCoordinates.SequenceEqual(b.AdditionalTextureCoordinates) &&
               a.Indices.SequenceEqual(b.Indices) && a.Vertices.SequenceEqual(b.Vertices);
    }

    /// <summary>Whether two optional float lists are both null or hold the same values.</summary>
    private static bool SameSequence(IReadOnlyList<float>? a, IReadOnlyList<float>? b)
    {
        return a is null ? b is null : b is not null && a.SequenceEqual(b);
    }

    /// <summary>The index of a Nearest copy of a sampler (its wraps, Nearest both ways, no anisotropy), appended once.</summary>
    private static int NearestSampler(List<SceneSampler> samplers, int sourceIndex)
    {
        var source = samplers[sourceIndex];
        var nearest = new SceneSampler(source.WrapU, source.WrapV, SceneTextureFilter.Nearest, SceneTextureFilter.Nearest);
        if (source == nearest)
        {
            return sourceIndex;
        }

        var found = samplers.IndexOf(nearest);
        if (found >= 0)
        {
            return found;
        }

        samplers.Add(nearest);
        return samplers.Count - 1;
    }

    /// <summary>A copy of a material with another base binding and every other field and init property kept.</summary>
    private static SceneMaterial WithTexture(SceneMaterial source, SceneTextureBinding texture)
    {
        return new SceneMaterial(source.Name, source.BaseColor, texture, source.AlphaMode, source.AlphaCutoff,
            source.DoubleSided, source.Unlit, source.ExtrasJson)
        {
            LightingModel = source.LightingModel,
            Source = source.Source,
            RenderState = source.RenderState,
            NormalTexture = source.NormalTexture,
            NormalScale = source.NormalScale,
            MetallicRoughnessTexture = source.MetallicRoughnessTexture,
            MetallicFactor = source.MetallicFactor,
            RoughnessFactor = source.RoughnessFactor,
            IndexOfRefraction = source.IndexOfRefraction,
            TransmissionFactor = source.TransmissionFactor,
            TransmissionTexture = source.TransmissionTexture,
            ClearcoatFactor = source.ClearcoatFactor,
            ClearcoatRoughnessFactor = source.ClearcoatRoughnessFactor,
            ClearcoatTexture = source.ClearcoatTexture,
            ClearcoatRoughnessTexture = source.ClearcoatRoughnessTexture,
            ClearcoatNormalTexture = source.ClearcoatNormalTexture,
            ClearcoatNormalScale = source.ClearcoatNormalScale,
            SpecularTexture = source.SpecularTexture,
            SpecularFactor = source.SpecularFactor,
            SpecularColorTexture = source.SpecularColorTexture,
            SpecularColorFactor = source.SpecularColorFactor,
            OcclusionTexture = source.OcclusionTexture,
            OcclusionStrength = source.OcclusionStrength,
            EmissiveTexture = source.EmissiveTexture,
            EmissiveFactor = source.EmissiveFactor,
            EmissiveStrength = source.EmissiveStrength
        };
    }

    /// <summary>
    ///     A copy of a node drawing another mesh, with its transform form (Granny 2 frame, linear slot, TRS or matrix),
    ///     every other constructor field and every init property kept (Shared's node-copy pattern).
    /// </summary>
    private static SceneNode Rebind(SceneNode source, int mesh)
    {
        if (source.Granny2Transform is { } granny2)
        {
            return new SceneNode(source.Name, granny2, source.Children, mesh, source.ExtrasJson, source.SkinIndex,
                source.Presentation, source.MorphWeights, source.CameraIndex)
            {
                Visible = source.Visible, WorldComposition = source.WorldComposition,
                RestPoseProvenance = source.RestPoseProvenance, RigidSkinBinding = source.RigidSkinBinding,
                Role = source.Role, Billboard = source.Billboard
            };
        }

        if (source.LocalLinearTrs is { } linear)
        {
            return new SceneNode(source.Name, linear, source.Children, mesh, source.ExtrasJson, source.SkinIndex,
                source.Presentation, source.MorphWeights, source.CameraIndex)
            {
                Visible = source.Visible, WorldComposition = source.WorldComposition,
                RestPoseProvenance = source.RestPoseProvenance, RigidSkinBinding = source.RigidSkinBinding,
                Role = source.Role, Billboard = source.Billboard
            };
        }

        if (source.LocalTrs is { } trs)
        {
            return new SceneNode(source.Name, trs, source.Children, mesh, source.ExtrasJson, source.SkinIndex,
                source.Presentation, source.MorphWeights, source.CameraIndex)
            {
                Visible = source.Visible, WorldComposition = source.WorldComposition,
                RestPoseProvenance = source.RestPoseProvenance, RigidSkinBinding = source.RigidSkinBinding,
                Role = source.Role, Billboard = source.Billboard
            };
        }

        return new SceneNode(source.Name, source.LocalTransform, source.Children, mesh, source.ExtrasJson,
            source.SkinIndex, source.Presentation, source.MorphWeights, source.CameraIndex)
        {
            Visible = source.Visible, WorldComposition = source.WorldComposition,
            RestPoseProvenance = source.RestPoseProvenance, RigidSkinBinding = source.RigidSkinBinding,
            Role = source.Role, Billboard = source.Billboard
        };
    }

    /// <summary>A document with other nodes, meshes, materials, samplers and diagnostics and every other member kept.</summary>
    private static ModelDocument Rebuild(ModelDocument source, IEnumerable<SceneNode> nodes,
        IEnumerable<SceneMesh> meshes, IEnumerable<SceneMaterial> materials, IEnumerable<SceneSampler> samplers,
        IEnumerable<SceneDiagnostic> diagnostics)
    {
        return new ModelDocument(source.SourceFormat, source.Name, source.Scenes, nodes, meshes, materials,
                source.Images, samplers, source.Animations, source.DefaultSceneIndex, source.SourceIdentity,
                source.ExtrasJson, source.Skins, diagnostics, source.Units, source.SourceBasis, source.NativeStates,
                source.LayerSets, source.Palettes, source.Cameras)
            { SourceProvenance = source.SourceProvenance, ReflectedFaces = source.ReflectedFaces };
    }
}
