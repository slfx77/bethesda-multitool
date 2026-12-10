using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Travels.Saves;

/// <summary>A record store with its records read: each record's bytes exactly as the MIDlet added them.</summary>
/// <param name="Info">The store as its container lists it.</param>
/// <param name="Records">Record bytes by record id.</param>
internal sealed record J2meRecordStore(J2meRecordStoreInfo Info, ImmutableDictionary<int, byte[]> Records);
