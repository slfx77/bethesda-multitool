using BethesdaMultitool.Core.Modeling.Nif;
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
///         The classic readers (<c>bmt.xngine.3d</c>, <c>bmt.redguard.3dc</c>) keep their companion files in a per-read
///         store bounded by the 64 MiB classic allowance (<c>XnGineCompanionFiles</c>, cut-1c slice 7), the Shadowkey
///         zone reader keeps its zone files in its own per-read set (<c>ShadowkeyZoneSet</c>), and the Starfield and
///         Shadowkey mesh readers resolve no companion, so none of them takes state from the scope: they accept it as
///         they accept any scope, and the composite holds no classic member. A classic reader that needs per-item state
///         across its read adds a member here rather than a second factory.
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

    /// <summary>Releases the scope: the NIF part forgets its binding, digests and accounting and refuses later reads.</summary>
    public ValueTask DisposeAsync()
    {
        return Nif.DisposeAsync();
    }
}
