namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>What a finding of an Oblivion PSP block resource reader is.</summary>
internal enum OblivionPspFindingClass
{
    /// <summary>A stored value outside its measured domain: read and shown, the finding listed with it.</summary>
    ValueFinding,

    /// <summary>An authored oddity measured in retail: shown as stored and counted.</summary>
    ContentNote
}
