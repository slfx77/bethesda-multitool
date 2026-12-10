namespace BethesdaMultitool.Core.Formats.Travels.Saves;

/// <summary>How a phone or emulator kept a MIDP record store on disk.</summary>
internal enum J2meStoreContainer
{
    /// <summary>
    ///     FreeJ2ME-Plus (seen on 1.52): <c>save/rms/&lt;MIDlet-Name&gt;/&lt;base&gt;.rms</c>, JSON naming the store and
    ///     its record ids, beside one <c>&lt;base&gt;.&lt;id&gt;</c> file of raw bytes per record.
    /// </summary>
    FreeJ2mePlus,

    /// <summary>A folder of one file per record, named by the record id (<c>1</c>, <c>2</c>, ... or <c>1.bin</c>).</summary>
    NumberedFolder
}
