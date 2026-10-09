using System.Globalization;
using Slfx77.Multitool.Core.Models.Export;

namespace BethesdaMultitool.Core.Modeling.Scene;

/// <summary>
///     Maps <c>scene convert</c>'s <c>--layers</c> and <c>--include</c> onto Shared's <see cref="ModelLayerSelection" />
///     (design sections 3.3 and 3.8; cut-2 SCENE-3D plan, slice S0), before any document is read.
/// </summary>
/// <remarks>
///     <para>
///         <c>--layers</c>: <c>default</c> (or omitted) selects the source defaults, <c>all</c> writes every alternative,
///         and a comma-separated id list selects exactly those ids (design R15). <c>--include</c>: a comma-separated
///         (and repeatable) list of the five default-off <see cref="SceneLayerKinds.IncludeKinds" />, case-insensitive, each
///         at most once; <c>ceilings</c>, already on by default, is not one of them.
///     </para>
///     <para>
///         The mapping: no include keeps the <c>--layers</c> selection unchanged; an include with the default layers is an
///         explicit selection of the included kinds' ids (<c>scene.lights</c> and so on) followed by every default-on kind's
///         id (<see cref="SceneLayerKinds.DefaultOnKinds" />: <c>scene.ceilings</c>), which by the scene convention
///         (<see cref="SceneLayerKinds" />) draws everything the default draws plus the included content; an include with
///         an id list appends the included kinds' ids, then the default-on kinds' ids, that the list does not already
///         name, so an export with <c>--include</c> keeps its ceilings; an include with <c>all</c> is a usage error, because
///         <c>all</c> already writes every layer set as its own alternative.
///     </para>
///     <para>
///         Leaving the ceilings out of an export: an explicit <c>--layers</c> id list that does not name
///         <c>scene.ceilings</c> (exact, R15), for example <c>--layers scene.markers</c>, which selects a set every scene
///         reader leaves empty today and so draws exactly the unlayered content. An <c>--exclude</c> option is deferred:
///         "the defaults without <c>scene.ceilings</c>" with nothing included is an explicit selection of no id, which
///         Shared's <c>ModelLayerSelection</c> refuses (an explicit selection requires at least one id), and the shell maps
///         its options before any document is read.
///     </para>
/// </remarks>
internal static class SceneLayerOptions
{
    /// <summary>The <c>--layers</c> value that selects the source defaults.</summary>
    public const string DefaultLayers = "default";

    /// <summary>The <c>--layers</c> value that writes every alternative.</summary>
    public const string AllLayers = "all";

    /// <summary>The usage error of <c>--include</c> beside <c>--layers all</c>.</summary>
    public const string IncludeWithAllLayers =
        "--include cannot be combined with --layers all: all already writes every layer set, the included kinds' among them.";

    /// <summary>
    ///     Parses the <c>--include</c> values: each value is split on commas, every part is trimmed and lower-cased, and
    ///     must name a kind once.
    /// </summary>
    /// <param name="values">The option's values as typed (null or empty for none).</param>
    /// <param name="kinds">The kinds in the order typed.</param>
    /// <param name="error">The usage error, or null.</param>
    /// <returns>True when every part names a distinct kind.</returns>
    public static bool TryParseInclude(IReadOnlyList<string>? values, out IReadOnlyList<string> kinds, out string? error)
    {
        var parsed = new List<string>();
        kinds = parsed;
        error = null;
        if (values is null)
        {
            return true;
        }

        foreach (var value in values)
        {
            foreach (var part in (value ?? string.Empty).Split(','))
            {
                var kind = part.Trim().ToLowerInvariant();
                if (kind.Length == 0)
                {
                    error = "--include takes a comma-separated list of " +
                            string.Join(", ", SceneLayerKinds.IncludeKinds) + "; an empty item is not a kind.";
                    return false;
                }

                if (!SceneLayerKinds.IsIncludeKind(kind))
                {
                    error = SceneLayerKinds.IsKind(kind)
                        ? string.Create(CultureInfo.InvariantCulture,
                            $"--include: '{part.Trim()}' is already drawn by default; --include names a default-off " +
                            $"kind ({string.Join(", ", SceneLayerKinds.IncludeKinds)}).")
                        : string.Create(CultureInfo.InvariantCulture,
                            $"--include: '{part.Trim()}' is not a scene content kind " +
                            $"({string.Join(", ", SceneLayerKinds.IncludeKinds)}).");
                    return false;
                }

                if (parsed.Contains(kind, StringComparer.Ordinal))
                {
                    error = "--include names '" + kind + "' more than once.";
                    return false;
                }

                parsed.Add(kind);
            }
        }

        return true;
    }

    /// <summary>
    ///     Parses the <c>--layers</c> value: <c>default</c>, <c>all</c> (both case-insensitive), or a comma-separated list
    ///     of exact (case-sensitive, trimmed) layer ids, each at most once.
    /// </summary>
    /// <param name="value">The option's value as typed, or null for the default.</param>
    /// <param name="mode">The selection mode.</param>
    /// <param name="ids">The ids of an explicit selection, else empty.</param>
    /// <param name="error">The usage error, or null.</param>
    /// <returns>True when the value is well formed.</returns>
    public static bool TryParseLayers(string? value, out ModelLayerSelectionMode mode, out IReadOnlyList<string> ids,
        out string? error)
    {
        var parsed = new List<string>();
        ids = parsed;
        error = null;
        mode = ModelLayerSelectionMode.Default;
        if (value is null || string.Equals(value.Trim(), DefaultLayers, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(value.Trim(), AllLayers, StringComparison.OrdinalIgnoreCase))
        {
            mode = ModelLayerSelectionMode.All;
            return true;
        }

        foreach (var part in value.Split(','))
        {
            var id = part.Trim();
            if (id.Length == 0)
            {
                error = "--layers takes default, all, or a comma-separated list of layer ids; an empty id is not one.";
                return false;
            }

            if (parsed.Contains(id, StringComparer.Ordinal))
            {
                error = "--layers names the layer '" + id + "' more than once.";
                return false;
            }

            parsed.Add(id);
        }

        mode = ModelLayerSelectionMode.Explicit;
        return true;
    }

    /// <summary>Creates the selection (see the type remarks), or returns the usage error.</summary>
    /// <param name="layers">The <c>--layers</c> value, or null.</param>
    /// <param name="include">The <c>--include</c> values, or null.</param>
    /// <param name="selection">The selection, or null on a usage error.</param>
    /// <param name="error">The usage error, or null.</param>
    /// <returns>True when both options are well formed and compatible.</returns>
    public static bool TryCreate(string? layers, IReadOnlyList<string>? include,
        out ModelLayerSelection? selection, out string? error)
    {
        selection = null;
        if (!TryParseLayers(layers, out var mode, out var ids, out error) ||
            !TryParseInclude(include, out var kinds, out error))
        {
            return false;
        }

        if (kinds.Count == 0)
        {
            selection = mode == ModelLayerSelectionMode.Explicit
                ? new ModelLayerSelection(mode, ids)
                : new ModelLayerSelection(mode);
            return true;
        }

        if (mode == ModelLayerSelectionMode.All)
        {
            error = IncludeWithAllLayers;
            return false;
        }

        var explicitIds = new List<string>(ids);
        foreach (var kind in kinds.Concat(SceneLayerKinds.DefaultOnKinds))
        {
            var id = SceneLayerKinds.LayerId(kind);
            if (!explicitIds.Contains(id, StringComparer.Ordinal))
            {
                explicitIds.Add(id);
            }
        }

        selection = new ModelLayerSelection(ModelLayerSelectionMode.Explicit, explicitIds);
        return true;
    }

    /// <summary>Creates the selection (see the type remarks).</summary>
    /// <param name="layers">The <c>--layers</c> value, or null.</param>
    /// <param name="include">The <c>--include</c> values, or null.</param>
    /// <returns>The selection.</returns>
    /// <exception cref="ArgumentException">A value is malformed, or the two options are incompatible.</exception>
    public static ModelLayerSelection Create(string? layers, IReadOnlyList<string>? include)
    {
        return TryCreate(layers, include, out var selection, out var error)
            ? selection!
            : throw new ArgumentException(error, nameof(include));
    }
}
