using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds;

/// <summary>
///     A classic game's world adapter opened over one install: the Shared world viewer's document source, which owns what
///     it opened (files, archives, caches, generators) until it is disposed.
/// </summary>
/// <remarks>
///     The Shared generation, cancellation and threading rules of <see cref="IWorldDocumentSource" /> apply unchanged.
///     Disposal may wait for a load in progress to observe its cancellation; afterwards every load throws
///     <see cref="ObjectDisposedException" />.
/// </remarks>
internal interface IClassicWorldDocumentSource : IWorldDocumentSource, IAsyncDisposable
{
}
