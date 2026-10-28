using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling;

/// <summary>
///     The per-item cache scope every registered BMT model reader accepts (cut-1c plan sections 2 and 7, slice 8): the
///     one scope <see cref="BethesdaModelRegistration.CreateCache" /> creates, so a batch that mixes NIF, Starfield,
///     Shadowkey and classic XnGine items needs no per-format factory. The operation creates one per item and disposes
///     it after the read and all companion work.
/// </summary>
/// <remarks>
///     <para>
///         The NIF part (<see cref="Nif" />) is the <see cref="NifModelReadCache" /> the NIF reader binds to its
///         occurrence and accounts its texture companions and DDX relayout outputs against (256 MiB by default); the NIF
///         reader unwraps it, so a composite that already served another item is refused exactly as a reused
///         <see cref="NifModelReadCache" /> is.
///     </para>
///     <para>
///         The classic readers retain their per-read companion allowance and share successfully read raw bytes through
///         <see cref="Classic" /> when several nested meshes use this same scope. This additional retention is bounded
///         by 64 MiB and 256 occurrences and ends with the scope; it does not cache resolution, decoded pixels or palette
///         choices. Shadowkey keeps its zone files in its own per-read set, and Starfield and Shadowkey mesh readers
///         resolve no companion and take no state from this scope.
///     </para>
/// </remarks>
public sealed class BethesdaModelReadCache : IModelReadCacheScope
{
    /// <summary>Creates a scope whose NIF part has the default 256 MiB companion budget.</summary>
    public BethesdaModelReadCache()
        : this(NifModelReadCache.DefaultMaximumCompanionBytes)
    {
    }

    /// <summary>Creates a scope whose NIF part has an explicit companion budget.</summary>
    /// <param name="maximumNifCompanionBytes">The positive budget for NIF texture bytes and relayout outputs.</param>
    /// <exception cref="ArgumentOutOfRangeException">The budget is not positive.</exception>
    public BethesdaModelReadCache(long maximumNifCompanionBytes)
    {
        Nif = new NifModelReadCache(maximumNifCompanionBytes);
    }

    /// <summary>The NIF reader's per-item scope: its occurrence binding, companion digests and accounting.</summary>
    public NifModelReadCache Nif { get; }

    /// <summary>The bounded raw companion store shared by nested classic mesh reads within this scope only.</summary>
    internal XnGineCompanionReadCache Classic { get; } = new();

    /// <summary>Releases both parts, dropping their borrowed references, buffers and accounting and refusing later reads.</summary>
    public ValueTask DisposeAsync()
    {
        Classic.Dispose();
        return Nif.DisposeAsync();
    }
}
