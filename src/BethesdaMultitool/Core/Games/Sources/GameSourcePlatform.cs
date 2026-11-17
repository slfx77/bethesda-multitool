namespace BethesdaMultitool.Core.Games.Sources;

/// <summary>
///     The platform a game install was made for, as its program proves it (a master found without its program
///     reports <see cref="Unknown" />).
/// </summary>
internal enum GameSourcePlatform
{
    /// <summary>No program proved the platform.</summary>
    Unknown,

    /// <summary>Windows or DOS.</summary>
    Pc,

    /// <summary>The original Xbox.</summary>
    Xbox,

    /// <summary>The Xbox 360.</summary>
    Xbox360,

    /// <summary>The PlayStation 2.</summary>
    PlayStation2,

    /// <summary>The PlayStation 3.</summary>
    PlayStation3,

    /// <summary>The PlayStation Portable.</summary>
    Psp,

    /// <summary>The Nokia N-Gage (Symbian).</summary>
    NGage
}
