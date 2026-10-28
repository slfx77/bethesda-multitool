using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds;

/// <summary>
///     The palette light environments a classic world source's documents name (Shared's palette light programs, Stage A),
///     resolved by environment id for the draw route factory: one registry per Explore &gt; Maps pane, shared by every
///     source the pane shows, and one per capture.
/// </summary>
/// <remarks>
///     <para>
///         <b>Why one per pane.</b> The pane builds one 3D presenter from the first source that opens a scene and keeps it
///         for every later source, and the presenter's draw route factory is fixed when it is built. So the factory
///         resolves through this registry, which every source of the pane fills, lit or not: a document without programs
///         gets an empty route, and a lit source shown second still resolves.
///     </para>
///     <para>
///         <b>Keys and lifetime.</b> An environment is registered by the source generation that built it and its id. An id
///         names one content: registering the same id again with the same <see cref="ScenePaletteLightEnvironment.Digest" />
///         (a model read again, or another generation reading the same files) is accepted, a different digest is refused.
///         An environment stays resolvable while any generation that registered it lives, so a composition the presenter
///         prepares again resolves; <see cref="Retire" /> removes a generation when its source is disposed.
///     </para>
///     <para>
///         <b>Threads.</b> Sources register on the thread pool while their models load, and the route factory resolves on
///         the native owner thread; every member takes one lock and does no other work.
///     </para>
/// </remarks>
internal sealed class ClassicPaletteLightRegistry
{
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly Lock _sync = new();

    /// <summary>The environments currently resolvable.</summary>
    public int Count
    {
        get
        {
            lock (_sync) return _entries.Count;
        }
    }

    /// <summary>Registers an environment for a source generation.</summary>
    /// <param name="generation">The nonnegative generation of the source whose document names it.</param>
    /// <param name="environment">The environment.</param>
    /// <exception cref="ArgumentNullException">The environment is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The generation is negative.</exception>
    /// <exception cref="InvalidOperationException">The id is registered with other content.</exception>
    public void Register(long generation, ScenePaletteLightEnvironment environment)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        ArgumentNullException.ThrowIfNull(environment);
        lock (_sync)
        {
            if (_entries.TryGetValue(environment.Id, out var known))
            {
                if (!string.Equals(known.Environment.Digest, environment.Digest, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("The palette light environment " + environment.Id +
                                                        " is registered with other content (digest " +
                                                        known.Environment.Digest + ", not " + environment.Digest +
                                                        "); an id must name one content.");
                }

                known.Generations.Add(generation);
                return;
            }

            _entries.Add(environment.Id, new Entry(environment, [generation]));
        }
    }

    /// <summary>The environment an id names, or null; the resolver the draw route factory takes.</summary>
    /// <param name="id">The environment id a program names.</param>
    /// <returns>The environment, or null for an id no living generation registered.</returns>
    public ScenePaletteLightEnvironment? Resolve(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        lock (_sync)
        {
            return _entries.TryGetValue(id, out var entry) ? entry.Environment : null;
        }
    }

    /// <summary>The environments a generation registered, ordered by id.</summary>
    /// <param name="generation">The generation.</param>
    /// <returns>The environments.</returns>
    public IReadOnlyList<ScenePaletteLightEnvironment> Registered(long generation)
    {
        lock (_sync)
        {
            return _entries.Values.Where(entry => entry.Generations.Contains(generation))
                .Select(static entry => entry.Environment)
                .OrderBy(static environment => environment.Id, StringComparer.Ordinal).ToArray();
        }
    }

    /// <summary>Releases a generation: every environment no other living generation registered stops resolving.</summary>
    /// <param name="generation">The retired generation.</param>
    public void Retire(long generation)
    {
        lock (_sync)
        {
            foreach (var (id, entry) in _entries.ToArray())
            {
                if (entry.Generations.Remove(generation) && entry.Generations.Count == 0)
                {
                    _entries.Remove(id);
                }
            }
        }
    }

    /// <summary>A registered environment and the generations that registered it.</summary>
    /// <param name="Environment">The environment.</param>
    /// <param name="Generations">The living generations that registered it.</param>
    private sealed record Entry(ScenePaletteLightEnvironment Environment, HashSet<long> Generations);
}
