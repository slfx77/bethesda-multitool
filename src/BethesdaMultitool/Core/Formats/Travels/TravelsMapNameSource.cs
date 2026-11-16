namespace BethesdaMultitool.Core.Formats.Travels;

/// <summary>Where a Stormhold-engine game keeps its 37 map names when it ships no <c>dungnamesin.dat</c>.</summary>
internal enum TravelsMapNameSource
{
    /// <summary>
    ///     Only <c>dungnamesin.dat</c> (Stormhold): without it the maps are numbered and nothing else of the install is read
    ///     for names.
    /// </summary>
    NameTable = 0,

    /// <summary>
    ///     <c>dungnamesin.dat</c> when the install ships it, else the one 37-entry string list a class initializer of the
    ///     MIDlet stores in a static field (Dawnstar, <c>i.class</c> on retail), read by <see cref="TravelsMapNameLiteral" />.
    /// </summary>
    ClassLiteral = 1
}
