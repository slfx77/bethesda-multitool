using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Travels.Saves;

/// <summary>
///     One record store as its container lists it, before any record is read: what a game's own store choice needs.
/// </summary>
/// <param name="Name">The store name the MIDlet gave it (FreeJ2ME-Plus <c>recordName</c>); a numbered folder's name.</param>
/// <param name="LastModified">
///     The container's last-modified time in milliseconds since 1970-01-01 UTC, as MIDP reports it; null when the
///     container keeps none (a numbered folder).
/// </param>
/// <param name="Owner">The owning MIDlet-Name the container recorded, or null.</param>
/// <param name="Container">How the store sits on disk.</param>
/// <param name="PrimaryPath">The store's own file (<c>.rms</c>) or folder: the path a saved-game row opens.</param>
/// <param name="Ids">The record ids the container lists, ascending.</param>
internal sealed record J2meRecordStoreInfo(
    string Name,
    long? LastModified,
    string? Owner,
    J2meStoreContainer Container,
    string PrimaryPath,
    ImmutableArray<int> Ids);
